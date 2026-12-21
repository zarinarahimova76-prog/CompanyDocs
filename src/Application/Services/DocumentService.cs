using CompanyDocs.Application.Abstractions;
using CompanyDocs.Application.Common;
using CompanyDocs.Application.Dtos;
using CompanyDocs.Domain.Entities;
using CompanyDocs.Domain.Enums;
using CompanyDocs.Domain.Rules;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CompanyDocs.Application.Services;

public sealed class DocumentOptions
{
    public long MaxFileSizeBytes { get; set; } = 25L * 1024 * 1024;
}

/// <summary>Запись в журнал аудита. Сохраняется вместе с бизнес-операцией одним SaveChanges.</summary>
public sealed class AuditTrail(IAppDbContext db, ICurrentUser current, TimeProvider clock)
{
    public void Record(Actor actor, Document document, AuditAction action, int? targetUserId = null, string? details = null) =>
        db.AuditLogs.Add(new DocumentAuditLog
        {
            CompanyId = actor.CompanyId, Document = document, ActorUserId = actor.UserId, Action = action,
            TargetUserId = targetUserId, Details = details, IpAddress = current.IpAddress,
            OccurredAt = clock.GetUtcNow().UtcDateTime,
        });
}

public interface IDocumentService
{
    Task<DocumentDetailsDto> CreateAsync(CreateDocumentCommand command, CancellationToken ct = default);
    Task<PagedResult<DocumentSummaryDto>> ListReceivedAsync(DocumentListQuery query, CancellationToken ct = default);
    Task<PagedResult<DocumentSummaryDto>> ListSentAsync(DocumentListQuery query, CancellationToken ct = default);
    Task<DocumentDetailsDto> GetAsync(int id, CancellationToken ct = default);
    Task<IReadOnlyList<RecipientDto>> AddRecipientsAsync(int id, RecipientSelection selection, CancellationToken ct = default);
    Task RevokeRecipientAsync(int id, int userId, CancellationToken ct = default);
    Task<DownloadResult> DownloadAsync(int id, CancellationToken ct = default);
    Task AcknowledgeAsync(int id, CancellationToken ct = default);
    Task DeleteAsync(int id, CancellationToken ct = default);
    Task<PagedResult<AuditLogDto>> GetHistoryAsync(int id, PageQuery query, CancellationToken ct = default);
    Task<PagedResult<AuditEntryDto>> ListAuditAsync(AuditQuery query, CancellationToken ct = default);
    Task<IReadOnlyList<CommentDto>> GetCommentsAsync(int id, CancellationToken ct = default);
    Task<CommentDto> AddCommentAsync(int id, AddCommentRequest request, CancellationToken ct = default);
}

public sealed class DocumentService(IAppDbContext db, IActorProvider actors, IFileStorageService storage, AuditTrail audit,
    RequestValidator validator, IOptions<DocumentOptions> options, TimeProvider clock, ILogger<DocumentService> logger) : IDocumentService
{
    sealed record Rule(DistributionType Type, int TargetId, string Role);
    sealed record RecipientPlan(IReadOnlyList<int> UserIds, IReadOnlyList<Rule> Rules);

    // ============================================================ создание и отправка

    public async Task<DocumentDetailsDto> CreateAsync(CreateDocumentCommand cmd, CancellationToken ct = default)
    {
        var actor = await actors.GetActorAsync(ct);
        RequireAllowed(DistributionPolicy.CanWorkWithDocuments(actor));
        await validator.ValidateAsync(cmd, ct);

        var content = cmd.FileContent!;
        if (!content.CanSeek) throw new BadRequestException("Поток файла должен поддерживать перемотку.");
        var header = new byte[512];
        content.Position = 0;
        var read = await content.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, ct);
        content.Position = 0;
        var problems = FileUploadRules.Validate(cmd.FileName, cmd.ContentType, cmd.FileLength, header.AsSpan(0, read), options.Value.MaxFileSizeBytes);
        if (problems.Count > 0)
            throw new ValidationException(problems.Select(p => new ValidationFailure("File", p)));

        var plan = await PlanAsync(actor, cmd.Confidentiality, cmd.Recipients, ct);

        var stored = await storage.SaveAsync(content, actor.CompanyId, ct);
        try
        {
            if (stored.SizeBytes > options.Value.MaxFileSizeBytes)
                throw new ValidationException([new ValidationFailure("File", "Файл больше допустимого размера.")]);

            var now = clock.GetUtcNow().UtcDateTime;
            var doc = new Document
            {
                CompanyId = actor.CompanyId, SenderId = actor.UserId, Title = cmd.Title.Trim(),
                Description = cmd.Description?.Trim(), Category = cmd.Category, Confidentiality = cmd.Confidentiality,
                Distribution = cmd.Recipients.Distribution,
                OriginalFileName = FileUploadRules.SanitizeDisplayName(cmd.FileName),
                StorageKey = stored.Key, ContentType = cmd.ContentType.Split(';')[0].Trim().ToLowerInvariant(),
                SizeBytes = stored.SizeBytes, Sha256 = stored.Sha256,
            };
            db.Documents.Add(doc);
            audit.Record(actor, doc, AuditAction.DocumentUploaded, details: $"{doc.Category}/{doc.Confidentiality}");
            AddRecipients(actor, doc, plan, now, existing: []);
            await db.SaveChangesAsync(ct);
            return await BuildDetailsAsync(doc, actor, null, ct);
        }
        catch
        {
            await storage.DeleteAsync(stored.Key, CancellationToken.None); // не оставляем «осиротевший» файл
            throw;
        }
    }

    public async Task<IReadOnlyList<RecipientDto>> AddRecipientsAsync(int id, RecipientSelection selection, CancellationToken ct = default)
    {
        var actor = await actors.GetActorAsync(ct);
        var (doc, _) = await LoadAccessibleAsync(actor, id, ct);
        RequireSender(actor, doc);
        await validator.ValidateAsync(selection, ct);

        var plan = await PlanAsync(actor, doc.Confidentiality, selection, ct);
        var existing = await db.DocumentRecipients.Where(r => r.DocumentId == id).ToListAsync(ct);
        await db.DocumentPermissions.Where(p => p.DocumentId == id).LoadAsync(ct); // заполняет doc.Permissions
        AddRecipients(actor, doc, plan, clock.GetUtcNow().UtcDateTime, existing);
        audit.Record(actor, doc, AuditAction.PermissionsChanged, details: $"{selection.Distribution}: +{plan.UserIds.Count}");
        await db.SaveChangesAsync(ct);
        return await RecipientsOfAsync(id, ct);
    }

    public async Task RevokeRecipientAsync(int id, int userId, CancellationToken ct = default)
    {
        var actor = await actors.GetActorAsync(ct);
        var (doc, _) = await LoadAccessibleAsync(actor, id, ct);
        RequireSender(actor, doc);
        var rec = await db.DocumentRecipients.FirstOrDefaultAsync(r => r.DocumentId == id && r.RecipientUserId == userId, ct)
                  ?? throw new NotFoundException("Получатель не найден.");
        if (!rec.HasAccess) return; // уже отозван
        rec.Revoke(clock.GetUtcNow().UtcDateTime);
        audit.Record(actor, doc, AuditAction.AccessRevoked, userId);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Раскрывает выбор отправителя в конкретных получателей, проверяя политику доступа.</summary>
    async Task<RecipientPlan> PlanAsync(Actor actor, ConfidentialityLevel level, RecipientSelection sel, CancellationToken ct)
    {
        RequireAllowed(DistributionPolicy.CanDistribute(actor, sel.Distribution, level));

        var candidates = db.WithRole().Where(u => u.CompanyId == actor.CompanyId && !u.IsBlocked
                                                  && u.Id != actor.UserId && u.Role != SystemRoles.SuperAdmin);
        List<UserView> users;
        var rules = new List<Rule>();

        switch (sel.Distribution)
        {
            case DistributionType.SelectedUsers:
            {
                var ids = sel.UserIds.Distinct().Where(i => i != actor.UserId).ToList();
                users = await candidates.Where(u => ids.Contains(u.Id)).ToListAsync(ct);
                // Одинаковое сообщение для «нет такого» и «из другой компании»: чужие id не раскрываются.
                if (users.Count != ids.Count) throw new BadRequestException("Один или несколько получателей не найдены.");
                foreach (var u in users)
                    RequireAllowed(DistributionPolicy.CanSendToUser(actor, new RecipientInfo(u.Id, u.Role, u.DepartmentId, u.TeamId)));
                rules.AddRange(users.Select(u => new Rule(DistributionType.SelectedUsers, u.Id, "")));
                break;
            }
            case DistributionType.SelectedRoles:
            {
                var roles = sel.Roles.Distinct().ToList();
                RequireAllowed(DistributionPolicy.CanTargetRoles(actor, roles));
                users = await candidates.Where(u => roles.Contains(u.Role)).ToListAsync(ct);
                rules.AddRange(roles.Select(r => new Rule(DistributionType.SelectedRoles, 0, r)));
                break;
            }
            case DistributionType.Department:
            {
                var deptId = sel.DepartmentId!.Value;
                if (!await db.Departments.AnyAsync(d => d.Id == deptId && d.CompanyId == actor.CompanyId, ct))
                    throw new BadRequestException("Отдел не найден.");
                RequireAllowed(DistributionPolicy.CanTargetDepartment(actor, deptId));
                users = await candidates.Where(u => u.DepartmentId == deptId).ToListAsync(ct);
                rules.Add(new Rule(DistributionType.Department, deptId, ""));
                break;
            }
            case DistributionType.Team:
            {
                var teamId = sel.TeamId!.Value;
                var team = await db.Teams.Where(t => t.Id == teamId && t.Department.CompanyId == actor.CompanyId)
                               .Select(t => new { t.Id, t.DepartmentId }).FirstOrDefaultAsync(ct)
                           ?? throw new BadRequestException("Команда не найдена.");
                RequireAllowed(DistributionPolicy.CanTargetTeam(actor, team.Id, team.DepartmentId));
                users = await candidates.Where(u => u.TeamId == teamId).ToListAsync(ct);
                rules.Add(new Rule(DistributionType.Team, teamId, ""));
                break;
            }
            default: // EntireCompany
                users = await candidates.ToListAsync(ct);
                rules.Add(new Rule(DistributionType.EntireCompany, 0, ""));
                break;
        }

        if (users.Count == 0) throw new BadRequestException("Не найдено ни одного получателя.");
        return new RecipientPlan(users.Select(u => u.Id).ToList(), rules);
    }

    void AddRecipients(Actor actor, Document doc, RecipientPlan plan, DateTime now, IReadOnlyCollection<DocumentRecipient> existing)
    {
        var byUser = existing.ToDictionary(r => r.RecipientUserId);
        foreach (var userId in plan.UserIds)
        {
            if (byUser.TryGetValue(userId, out var rec))
            {
                if (rec.HasAccess) continue; // повторно не добавляем
                rec.Restore(now);
                audit.Record(actor, doc, AuditAction.AccessRestored, userId);
            }
            else
            {
                doc.Recipients.Add(new DocumentRecipient { RecipientUserId = userId, SentAt = now, Status = DeliveryStatus.Sent });
                audit.Record(actor, doc, AuditAction.DocumentSent, userId);
            }
        }
        foreach (var r in plan.Rules)
        {
            if (doc.Permissions.Any(p => p.TargetType == r.Type && p.TargetId == r.TargetId && p.TargetRole == r.Role)) continue;
            doc.Permissions.Add(new DocumentPermission { TargetType = r.Type, TargetId = r.TargetId, TargetRole = r.Role, GrantedByUserId = actor.UserId });
        }
    }

    // ============================================================ ДОСТУП (единственное место проверки)

    /// <summary>
    /// Документ доступен, если он в компании пользователя, не удалён и пользователь —
    /// отправитель либо получатель с неотозванным доступом. Иначе 404 (не 403), чтобы не раскрывать существование.
    /// Роль пользователя сама по себе доступа не даёт. Используется во всех операциях с конкретным документом.
    /// </summary>
    async Task<(Document Doc, DocumentRecipient? Recipient)> LoadAccessibleAsync(Actor actor, int id, CancellationToken ct)
    {
        var doc = await db.Documents.Include(d => d.Sender)
                      .FirstOrDefaultAsync(d => d.Id == id && d.CompanyId == actor.CompanyId && !d.IsDeleted, ct)
                  ?? throw new NotFoundException("Документ не найден.");
        if (doc.SenderId == actor.UserId) return (doc, null);

        var rec = await db.DocumentRecipients.FirstOrDefaultAsync(r => r.DocumentId == id && r.RecipientUserId == actor.UserId, ct);
        if (rec is null || !rec.HasAccess) throw new NotFoundException("Документ не найден.");
        return (doc, rec);
    }

    static void RequireSender(Actor actor, Document doc)
    {
        if (doc.SenderId != actor.UserId) throw new ForbiddenException("Это действие доступно только отправителю документа.");
    }

    static void RequireAllowed(PolicyResult r)
    {
        if (!r.Allowed) throw new ForbiddenException(r.Reason ?? "Действие запрещено политикой доступа.");
    }

    // ============================================================ просмотр, скачивание, подтверждение

    public async Task<DocumentDetailsDto> GetAsync(int id, CancellationToken ct = default)
    {
        var actor = await actors.GetActorAsync(ct);
        var (doc, rec) = await LoadAccessibleAsync(actor, id, ct);
        if (rec is not null)
        {
            audit.Record(actor, doc, AuditAction.DocumentViewed);
            await SaveRecipientChangeAsync(rec, r => r.MarkViewed(clock.GetUtcNow().UtcDateTime), ct);
        }
        return await BuildDetailsAsync(doc, actor, rec, ct);
    }

    public async Task<DownloadResult> DownloadAsync(int id, CancellationToken ct = default)
    {
        var actor = await actors.GetActorAsync(ct);
        var (doc, rec) = await LoadAccessibleAsync(actor, id, ct); // проверка доступа при КАЖДОМ скачивании
        Stream stream;
        try { stream = await storage.OpenReadAsync(doc.StorageKey, ct); }
        catch (FileNotFoundException)
        {
            logger.LogError("Файл документа {DocumentId} отсутствует в хранилище", doc.Id);
            throw new NotFoundException("Файл документа недоступен.");
        }

        audit.Record(actor, doc, AuditAction.DocumentDownloaded);
        if (rec is not null) await SaveRecipientChangeAsync(rec, r => r.MarkDownloaded(clock.GetUtcNow().UtcDateTime), ct);
        else await db.SaveChangesAsync(ct);
        return new DownloadResult { Content = stream, FileName = doc.OriginalFileName, ContentType = doc.ContentType, Length = doc.SizeBytes };
    }

    public async Task AcknowledgeAsync(int id, CancellationToken ct = default)
    {
        var actor = await actors.GetActorAsync(ct);
        var (doc, rec) = await LoadAccessibleAsync(actor, id, ct);
        if (rec is null) throw new BadRequestException("Отправитель не подтверждает получение собственного документа.");
        audit.Record(actor, doc, AuditAction.DocumentAcknowledged);
        await SaveRecipientChangeAsync(rec, r => r.Acknowledge(clock.GetUtcNow().UtcDateTime), ct);
    }

    /// <summary>Применяет изменение и сохраняет; при конкурентном изменении перечитывает строку и повторяет.</summary>
    async Task SaveRecipientChangeAsync(DocumentRecipient rec, Action<DocumentRecipient> mutate, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            mutate(rec);
            try { await db.SaveChangesAsync(ct); return; }
            catch (DbUpdateConcurrencyException ex) when (attempt < 2)
            {
                foreach (var e in ex.Entries) await e.ReloadAsync(ct);
                if (!rec.HasAccess) throw new NotFoundException("Документ не найден."); // доступ отозвали параллельно
            }
        }
    }

    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        var actor = await actors.GetActorAsync(ct);
        var (doc, _) = await LoadAccessibleAsync(actor, id, ct);
        RequireSender(actor, doc);
        doc.IsDeleted = true;
        doc.DeletedAt = clock.GetUtcNow().UtcDateTime;
        audit.Record(actor, doc, AuditAction.DocumentDeleted);
        await db.SaveChangesAsync(ct);
        await storage.DeleteAsync(doc.StorageKey, ct); // метаданные и аудит остаются, файл удаляется
    }

    // ============================================================ списки

    public async Task<PagedResult<DocumentSummaryDto>> ListReceivedAsync(DocumentListQuery q, CancellationToken ct = default)
    {
        var actor = await actors.GetActorAsync(ct);
        var query = db.DocumentRecipients.Where(r => r.RecipientUserId == actor.UserId && r.Status != DeliveryStatus.Revoked
                                                     && !r.Document.IsDeleted && r.Document.CompanyId == actor.CompanyId);
        if (q.Category is not null) query = query.Where(r => r.Document.Category == q.Category);
        if (q.Confidentiality is not null) query = query.Where(r => r.Document.Confidentiality == q.Confidentiality);
        if (q.Status is not null) query = query.Where(r => r.Status == q.Status);
        if (q.From is not null) query = query.Where(r => r.SentAt >= q.From);
        if (q.To is not null) query = query.Where(r => r.SentAt <= q.To);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim().ToLower();
            query = query.Where(r => r.Document.Title.ToLower().Contains(s));
        }
        var total = await query.CountAsync(ct);
        query = (q.SortBy?.ToLowerInvariant(), q.Desc) switch
        {
            ("title", true) => query.OrderByDescending(r => r.Document.Title),
            ("title", false) => query.OrderBy(r => r.Document.Title),
            ("category", true) => query.OrderByDescending(r => r.Document.Category).ThenByDescending(r => r.SentAt),
            ("category", false) => query.OrderBy(r => r.Document.Category).ThenByDescending(r => r.SentAt),
            (_, false) => query.OrderBy(r => r.SentAt).ThenBy(r => r.Id),
            _ => query.OrderByDescending(r => r.SentAt).ThenByDescending(r => r.Id),
        };
        var items = await query.Skip(q.Skip).Take(q.PageSize)
            .Select(r => new DocumentSummaryDto(r.Document.Id, r.Document.Title, r.Document.Category, r.Document.Confidentiality,
                r.Document.Distribution, r.Document.OriginalFileName, r.Document.SizeBytes, r.SentAt,
                new SenderDto(r.Document.Sender.Id, r.Document.Sender.FullName, r.Document.Sender.Position),
                r.Status, null, null))
            .ToListAsync(ct);
        return new PagedResult<DocumentSummaryDto>(items, q.Page, q.PageSize, total);
    }

    public async Task<PagedResult<DocumentSummaryDto>> ListSentAsync(DocumentListQuery q, CancellationToken ct = default)
    {
        var actor = await actors.GetActorAsync(ct);
        var query = db.Documents.Where(d => d.SenderId == actor.UserId && d.CompanyId == actor.CompanyId && !d.IsDeleted);
        if (q.Category is not null) query = query.Where(d => d.Category == q.Category);
        if (q.Confidentiality is not null) query = query.Where(d => d.Confidentiality == q.Confidentiality);
        if (q.Status is not null) query = query.Where(d => d.Recipients.Any(r => r.Status == q.Status));
        if (q.From is not null) query = query.Where(d => d.CreatedAt >= q.From);
        if (q.To is not null) query = query.Where(d => d.CreatedAt <= q.To);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim().ToLower();
            query = query.Where(d => d.Title.ToLower().Contains(s));
        }
        var total = await query.CountAsync(ct);
        query = (q.SortBy?.ToLowerInvariant(), q.Desc) switch
        {
            ("title", true) => query.OrderByDescending(d => d.Title),
            ("title", false) => query.OrderBy(d => d.Title),
            ("category", true) => query.OrderByDescending(d => d.Category).ThenByDescending(d => d.CreatedAt),
            ("category", false) => query.OrderBy(d => d.Category).ThenByDescending(d => d.CreatedAt),
            (_, false) => query.OrderBy(d => d.CreatedAt).ThenBy(d => d.Id),
            _ => query.OrderByDescending(d => d.CreatedAt).ThenByDescending(d => d.Id),
        };
        var items = await query.Skip(q.Skip).Take(q.PageSize)
            .Select(d => new DocumentSummaryDto(d.Id, d.Title, d.Category, d.Confidentiality, d.Distribution,
                d.OriginalFileName, d.SizeBytes, d.CreatedAt, new SenderDto(d.Sender.Id, d.Sender.FullName, d.Sender.Position),
                null, d.Recipients.Count(r => r.Status != DeliveryStatus.Revoked), d.Recipients.Count(r => r.ViewedAt != null)))
            .ToListAsync(ct);
        return new PagedResult<DocumentSummaryDto>(items, q.Page, q.PageSize, total);
    }

    // ============================================================ история и комментарии

    public async Task<PagedResult<AuditLogDto>> GetHistoryAsync(int id, PageQuery q, CancellationToken ct = default)
    {
        var actor = await actors.GetActorAsync(ct);
        var (doc, _) = await LoadAccessibleAsync(actor, id, ct);
        RequireSender(actor, doc); // историю действий видит только отправитель

        var logs = db.AuditLogs.Where(l => l.DocumentId == id && l.CompanyId == actor.CompanyId);
        var total = await logs.CountAsync(ct);
        var items = await (from l in logs
                           join a in db.Users on l.ActorUserId equals a.Id
                           join t in db.Users on l.TargetUserId equals (int?)t.Id into tj
                           from tu in tj.DefaultIfEmpty()
                           orderby l.OccurredAt descending, l.Id descending
                           select new AuditLogDto(l.Id, l.Action, l.ActorUserId, a.FullName, l.TargetUserId,
                               tu == null ? null : tu.FullName, l.Details, l.OccurredAt))
            .Skip(q.Skip).Take(q.PageSize).ToListAsync(ct);
        return new PagedResult<AuditLogDto>(items, q.Page, q.PageSize, total);
    }

    /// <summary>
    /// Сводный журнал по всем документам, где текущий пользователь отправитель. Это то же правило, что и у истории
    /// отдельного документа (<see cref="GetHistoryAsync"/>): чужие документы и действия по ним не видны.
    /// </summary>
    public async Task<PagedResult<AuditEntryDto>> ListAuditAsync(AuditQuery q, CancellationToken ct = default)
    {
        var actor = await actors.GetActorAsync(ct);
        RequireAllowed(DistributionPolicy.CanWorkWithDocuments(actor));

        var logs = from l in db.AuditLogs
                   join d in db.Documents on l.DocumentId equals d.Id
                   where l.CompanyId == actor.CompanyId && d.CompanyId == actor.CompanyId && d.SenderId == actor.UserId
                   select new { l, d };
        if (q.Action is not null) logs = logs.Where(x => x.l.Action == q.Action);
        if (q.DocumentId is not null) logs = logs.Where(x => x.l.DocumentId == q.DocumentId);
        if (q.From is not null) logs = logs.Where(x => x.l.OccurredAt >= q.From);
        if (q.To is not null) logs = logs.Where(x => x.l.OccurredAt <= q.To);

        var joined = from x in logs
                     join a in db.Users on x.l.ActorUserId equals a.Id
                     join t in db.Users on x.l.TargetUserId equals (int?)t.Id into tj
                     from tu in tj.DefaultIfEmpty()
                     select new { x.l, x.d, ActorName = a.FullName, TargetName = tu == null ? null : tu.FullName };
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim().ToLower();
            joined = joined.Where(x => x.d.Title.ToLower().Contains(s) || x.ActorName.ToLower().Contains(s)
                                       || (x.TargetName != null && x.TargetName.ToLower().Contains(s)));
        }

        var total = await joined.CountAsync(ct);
        var items = await joined.OrderByDescending(x => x.l.OccurredAt).ThenByDescending(x => x.l.Id)
            .Skip(q.Skip).Take(q.PageSize)
            .Select(x => new AuditEntryDto(x.l.Id, x.l.Action, x.d.Id, x.d.Title, x.l.ActorUserId, x.ActorName,
                x.l.TargetUserId, x.TargetName, x.l.Details, x.l.OccurredAt))
            .ToListAsync(ct);
        return new PagedResult<AuditEntryDto>(items, q.Page, q.PageSize, total);
    }

    public async Task<IReadOnlyList<CommentDto>> GetCommentsAsync(int id, CancellationToken ct = default)
    {
        var actor = await actors.GetActorAsync(ct);
        await LoadAccessibleAsync(actor, id, ct);
        return await db.Comments.Where(c => c.DocumentId == id).OrderBy(c => c.CreatedAt).ThenBy(c => c.Id)
            .Select(c => new CommentDto(c.Id, c.AuthorId, c.Author.FullName, c.Text, c.CreatedAt)).ToListAsync(ct);
    }

    public async Task<CommentDto> AddCommentAsync(int id, AddCommentRequest request, CancellationToken ct = default)
    {
        var actor = await actors.GetActorAsync(ct);
        var (doc, _) = await LoadAccessibleAsync(actor, id, ct);
        await validator.ValidateAsync(request, ct);
        var allowed = await db.Companies.Where(c => c.Id == actor.CompanyId).Select(c => c.AllowDocumentComments).FirstAsync(ct);
        if (!allowed) throw new ForbiddenException("Политика компании не разрешает комментарии к документам.");

        var comment = new DocumentComment { DocumentId = id, AuthorId = actor.UserId, Text = request.Text.Trim() };
        db.Comments.Add(comment);
        audit.Record(actor, doc, AuditAction.CommentAdded);
        await db.SaveChangesAsync(ct);
        var name = await db.Users.Where(u => u.Id == actor.UserId).Select(u => u.FullName).FirstAsync(ct);
        return new CommentDto(comment.Id, actor.UserId, name, comment.Text, comment.CreatedAt);
    }

    // ============================================================ DTO

    async Task<DocumentDetailsDto> BuildDetailsAsync(Document doc, Actor actor, DocumentRecipient? rec, CancellationToken ct)
    {
        var isSender = doc.SenderId == actor.UserId;
        IReadOnlyList<RecipientDto>? recipients = null;
        IReadOnlyList<PermissionDto>? permissions = null;
        if (isSender)
        {
            recipients = await RecipientsOfAsync(doc.Id, ct);
            permissions = await db.DocumentPermissions.Where(p => p.DocumentId == doc.Id)
                .Select(p => new PermissionDto(p.TargetType, p.TargetId, p.TargetRole == "" ? null : p.TargetRole)).ToListAsync(ct);
        }
        var sender = await db.Users.Where(u => u.Id == doc.SenderId)
            .Select(u => new SenderDto(u.Id, u.FullName, u.Position)).FirstAsync(ct);
        return new DocumentDetailsDto(doc.Id, doc.Title, doc.Description, doc.Category, doc.Confidentiality, doc.Distribution,
            doc.OriginalFileName, doc.ContentType, doc.SizeBytes, doc.CreatedAt, sender, isSender, rec?.Status, recipients, permissions);
    }

    async Task<IReadOnlyList<RecipientDto>> RecipientsOfAsync(int documentId, CancellationToken ct) =>
        await db.DocumentRecipients.Where(r => r.DocumentId == documentId).OrderBy(r => r.RecipientUser.FullName)
            .Select(r => new RecipientDto(r.RecipientUserId, r.RecipientUser.FullName, r.Status, r.SentAt,
                r.ViewedAt, r.DownloadedAt, r.AcknowledgedAt, r.RevokedAt)).ToListAsync(ct);
}
