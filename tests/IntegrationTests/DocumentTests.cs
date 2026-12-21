using System.Net;
using System.Net.Http.Json;
using CompanyDocs.Application.Dtos;
using CompanyDocs.Application.Common;
using CompanyDocs.Domain.Entities;
using CompanyDocs.Domain.Enums;
using CompanyDocs.Domain.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyDocs.IntegrationTests;

public class DocumentAccessTests : IntegrationTestBase
{
    // ---- сценарий 1 и 2: бухгалтер отправляет отчёт директору, посторонний пробует открыть по известному ID

    [Fact]
    public async Task Accountant_sends_report_to_director_and_deputy_and_nobody_else_can_open_it()
    {
        var accountant = await As(W.Accountant);
        var doc = await SendAsync(accountant, new Upload(UserIds: [W.Director.Id, W.Deputy.Id]));
        Assert.True(doc.IsSender);
        Assert.Equal(2, doc.Recipients!.Count);
        Assert.All(doc.Recipients, r => Assert.Equal(DeliveryStatus.Sent, r.Status));

        foreach (var allowed in new[] { W.Director, W.Deputy })
        {
            var c = await As(allowed);
            Assert.True((await ListAsync(c, "/api/documents/received")).Contains(doc.Id));
            Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/api/documents/{doc.Id}")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/api/documents/{doc.Id}/download")).StatusCode);
        }

        // Посторонние, знающие ID, получают 404 на любую операцию (а не 403: существование документа не раскрывается).
        foreach (var outsider in new[] { W.FinanceEmployee, W.DeptHeadIt, W.TeamLead, W.DevAlpha, W.Hr, W.EmployeeB, W.DirectorB })
        {
            var c = await As(outsider);
            Assert.False((await ListAsync(c, "/api/documents/received")).Contains(doc.Id), outsider.Role);
            Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/documents/{doc.Id}")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/documents/{doc.Id}/download")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/documents/{doc.Id}/history")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/documents/{doc.Id}/comments")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsync($"/api/documents/{doc.Id}/acknowledge", null)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await c.DeleteAsync($"/api/documents/{doc.Id}")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await c.DeleteAsync($"/api/documents/{doc.Id}/recipients/{W.Director.Id}")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsJsonAsync($"/api/documents/{doc.Id}/recipients",
                new RecipientSelection { Distribution = DistributionType.EntireCompany })).StatusCode);
        }

        // отправитель видит документ в «Отправленных», но не в «Полученных»
        Assert.True((await ListAsync(accountant, "/api/documents/sent")).Contains(doc.Id));
        Assert.False((await ListAsync(accountant, "/api/documents/received")).Contains(doc.Id));
    }

    [Fact]
    public async Task Director_role_alone_does_not_open_documents_of_others()
    {
        // Директор не получатель документа сотрудников → не видит его, несмотря на высокую роль.
        var doc = await SendAsync(await As(W.Accountant), new Upload(UserIds: [W.FinanceEmployee.Id]));
        var director = await As(W.Director);
        Assert.Equal(HttpStatusCode.NotFound, (await director.GetAsync($"/api/documents/{doc.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await director.GetAsync($"/api/documents/{doc.Id}/download")).StatusCode);
    }

    // ---- сценарий 3: сотрудник без полномочий не может отправить всей компании

    [Theory]
    [InlineData(DistributionType.EntireCompany)]
    [InlineData(DistributionType.Department)]
    [InlineData(DistributionType.Team)]
    public async Task Employee_cannot_use_broad_distribution(DistributionType type)
    {
        var employee = await As(W.FinanceEmployee);
        var r = await UploadAsync(employee, new Upload(Distribution: type, Confidentiality: ConfidentialityLevel.Internal,
            DepartmentId: W.Finance, TeamId: W.TeamAlpha));
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        Assert.Empty((await ListAsync(employee, "/api/documents/sent")).Items); // ничего не создано
        Assert.False(Directory.Exists(Factory.StorageRoot) && Directory.GetFiles(Factory.StorageRoot, "*", SearchOption.AllDirectories).Length > 0);
    }

    [Fact]
    public async Task Accountant_cannot_send_to_entire_company()
    {
        var r = await UploadAsync(await As(W.Accountant), new Upload(Distribution: DistributionType.EntireCompany, Confidentiality: ConfidentialityLevel.Internal));
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }

    [Fact]
    public async Task Employee_may_send_only_to_own_department_or_management()
    {
        var accountant = await As(W.Accountant);
        Assert.Equal(HttpStatusCode.Created, (await UploadAsync(accountant, new Upload(UserIds: [W.FinanceEmployee.Id]))).StatusCode);   // свой отдел
        Assert.Equal(HttpStatusCode.Created, (await UploadAsync(accountant, new Upload(UserIds: [W.DeptHeadIt.Id]))).StatusCode);        // руководство
        Assert.Equal(HttpStatusCode.Forbidden, (await UploadAsync(accountant, new Upload(UserIds: [W.DevAlpha.Id]))).StatusCode);        // чужой отдел
        Assert.Equal(HttpStatusCode.Forbidden, (await UploadAsync(accountant, new Upload(Distribution: DistributionType.SelectedRoles, Roles: ["Employee"]))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await UploadAsync(accountant, new Upload(Distribution: DistributionType.SelectedRoles, Roles: ["Director", "DeputyDirector"]))).StatusCode);
    }

    // ---- сценарий 4: другая компания

    [Fact]
    public async Task User_of_another_company_cannot_access_or_be_addressed()
    {
        var doc = await SendAsync(await As(W.Director), new Upload(Distribution: DistributionType.EntireCompany, Confidentiality: ConfidentialityLevel.Internal));
        var other = await As(W.EmployeeB);
        Assert.False((await ListAsync(other, "/api/documents/received")).Contains(doc.Id));
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/documents/{doc.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/documents/{doc.Id}/download")).StatusCode);

        // нельзя адресовать пользователя другой компании (ответ не отличается от «нет такого пользователя»)
        var r = await UploadAsync(await As(W.Director), new Upload(UserIds: [W.EmployeeB.Id]));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await UploadAsync(await As(W.Director), new Upload(UserIds: [999999]))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await UploadAsync(await As(W.Director),
            new Upload(Distribution: DistributionType.Department, DepartmentId: W.Finance == 0 ? 1 : (await OtherCompanyDepartmentAsync())))).StatusCode);
    }

    async Task<int> OtherCompanyDepartmentAsync() => await WithDbAsync(async db =>
    {
        var d = new Department { CompanyId = W.CompanyB, Name = "Чужой отдел" };
        db.Departments.Add(d);
        await db.SaveChangesAsync();
        return d.Id;
    });

    [Fact]
    public async Task Company_wide_distribution_does_not_leak_to_other_companies()
    {
        var doc = await SendAsync(await As(W.Director), new Upload(Distribution: DistributionType.EntireCompany, Confidentiality: ConfidentialityLevel.Internal));
        // получатели: все активные сотрудники A, кроме отправителя и SuperAdmin → 8
        Assert.Equal(8, doc.Recipients!.Count);
        foreach (var u in W.CompanyAUsers.Where(u => u.Id != W.Director.Id))
            Assert.True((await ListAsync(await As(u), "/api/documents/received")).Contains(doc.Id), u.Role);
        Assert.Empty((await ListAsync(await As(W.DirectorB), "/api/documents/received")).Items);
        Assert.False((await ListAsync(await As(W.Director), "/api/documents/received")).Contains(doc.Id));
        Assert.False((await ListAsync(await As(W.SuperAdmin), "/api/documents/received")).Contains(doc.Id)); // SuperAdmin не получатель
    }

    // ---- сценарий 5: получатель скачивает

    [Fact]
    public async Task Recipient_downloads_exact_file_with_safe_headers_and_status_is_tracked()
    {
        var content = PdfBytes.Concat(Enumerable.Range(0, 5000).Select(i => (byte)(i % 251))).ToArray();
        var accountant = await As(W.Accountant);
        var doc = await SendAsync(accountant, new Upload(UserIds: [W.Director.Id], Content: content, FileName: "Годовой отчёт 2026.pdf"));

        var director = await As(W.Director);
        var response = await director.GetAsync($"/api/documents/{doc.Id}/download");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(content, await response.Content.ReadAsByteArrayAsync());
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("nosniff", response.Headers.GetValues("X-Content-Type-Options"));
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());

        var details = (await (await accountant.GetAsync($"/api/documents/{doc.Id}")).ReadAsync<DocumentDetailsDto>())!;
        var rec = Assert.Single(details.Recipients!);
        Assert.Equal(DeliveryStatus.Viewed, rec.Status);
        Assert.NotNull(rec.ViewedAt);
        Assert.NotNull(rec.DownloadedAt);

        var received = (await ListAsync(director, "/api/documents/received")).Items.Single(i => i.Id == doc.Id);
        Assert.Equal(DeliveryStatus.Viewed, received.MyStatus);
        Assert.Equal(W.Accountant.Id, received.Sender.Id);
    }

    [Fact]
    public async Task Opening_card_marks_viewed_but_recipient_does_not_see_other_recipients()
    {
        var doc = await SendAsync(await As(W.Accountant), new Upload(UserIds: [W.Director.Id, W.Deputy.Id]));
        var card = (await (await (await As(W.Director)).GetAsync($"/api/documents/{doc.Id}")).ReadAsync<DocumentDetailsDto>())!;
        Assert.False(card.IsSender);
        Assert.Equal(DeliveryStatus.Viewed, card.MyStatus);
        Assert.Null(card.Recipients);
        Assert.Null(card.Permissions);
    }

    [Fact]
    public async Task Acknowledge_sets_status_and_sender_cannot_acknowledge()
    {
        var accountant = await As(W.Accountant);
        var doc = await SendAsync(accountant, new Upload(UserIds: [W.Director.Id]));
        var director = await As(W.Director);
        Assert.Equal(HttpStatusCode.NoContent, (await director.PostAsync($"/api/documents/{doc.Id}/acknowledge", null)).StatusCode);
        var rec = Assert.Single((await (await accountant.GetAsync($"/api/documents/{doc.Id}")).ReadAsync<DocumentDetailsDto>())!.Recipients!);
        Assert.Equal(DeliveryStatus.Acknowledged, rec.Status);
        Assert.NotNull(rec.AcknowledgedAt);
        Assert.Equal(HttpStatusCode.BadRequest, (await accountant.PostAsync($"/api/documents/{doc.Id}/acknowledge", null)).StatusCode);
    }

    // ---- сценарии 6 и 7: отзыв доступа

    [Fact]
    public async Task Sender_revokes_access_and_recipient_can_no_longer_download()
    {
        var accountant = await As(W.Accountant);
        var doc = await SendAsync(accountant, new Upload(UserIds: [W.Director.Id, W.Deputy.Id]));
        var director = await As(W.Director);
        Assert.Equal(HttpStatusCode.OK, (await director.GetAsync($"/api/documents/{doc.Id}/download")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await accountant.DeleteAsync($"/api/documents/{doc.Id}/recipients/{W.Director.Id}")).StatusCode);

        // повторные попытки с ранее выданным токеном: доступа нет
        Assert.Equal(HttpStatusCode.NotFound, (await director.GetAsync($"/api/documents/{doc.Id}/download")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await director.GetAsync($"/api/documents/{doc.Id}")).StatusCode);
        Assert.False((await ListAsync(director, "/api/documents/received")).Contains(doc.Id));
        Assert.Equal(HttpStatusCode.NotFound, (await director.PostAsync($"/api/documents/{doc.Id}/acknowledge", null)).StatusCode);

        // второй получатель не затронут
        Assert.Equal(HttpStatusCode.OK, (await (await As(W.Deputy)).GetAsync($"/api/documents/{doc.Id}/download")).StatusCode);

        var details = (await (await accountant.GetAsync($"/api/documents/{doc.Id}")).ReadAsync<DocumentDetailsDto>())!;
        Assert.Equal(DeliveryStatus.Revoked, details.Recipients!.Single(r => r.UserId == W.Director.Id).Status);
    }

    [Fact]
    public async Task Only_sender_can_revoke_and_unknown_recipient_is_not_found()
    {
        var accountant = await As(W.Accountant);
        var doc = await SendAsync(accountant, new Upload(UserIds: [W.Director.Id, W.Deputy.Id]));
        Assert.Equal(HttpStatusCode.Forbidden, (await (await As(W.Deputy)).DeleteAsync($"/api/documents/{doc.Id}/recipients/{W.Director.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await accountant.DeleteAsync($"/api/documents/{doc.Id}/recipients/{W.Hr.Id}")).StatusCode);
    }

    [Fact]
    public async Task Revoked_recipient_can_be_granted_access_again_without_duplicates()
    {
        var accountant = await As(W.Accountant);
        var doc = await SendAsync(accountant, new Upload(UserIds: [W.Director.Id]));
        await accountant.DeleteAsync($"/api/documents/{doc.Id}/recipients/{W.Director.Id}");
        var director = await As(W.Director);
        Assert.Equal(HttpStatusCode.NotFound, (await director.GetAsync($"/api/documents/{doc.Id}/download")).StatusCode);

        var add = await accountant.PostAsJsonAsync($"/api/documents/{doc.Id}/recipients",
            new RecipientSelection { Distribution = DistributionType.SelectedUsers, UserIds = [W.Director.Id] });
        Assert.Equal(HttpStatusCode.OK, add.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await director.GetAsync($"/api/documents/{doc.Id}/download")).StatusCode);

        // повторное добавление не создаёт дубликатов
        await accountant.PostAsJsonAsync($"/api/documents/{doc.Id}/recipients",
            new RecipientSelection { Distribution = DistributionType.SelectedUsers, UserIds = [W.Director.Id] });
        Assert.Equal(1, await WithDbAsync(db => db.DocumentRecipients.CountAsync(r => r.DocumentId == doc.Id)));
        Assert.Equal(1, await WithDbAsync(db => db.DocumentPermissions.CountAsync(p => p.DocumentId == doc.Id)));
    }

    [Fact]
    public async Task Adding_recipients_later_respects_policy_and_gives_access()
    {
        var accountant = await As(W.Accountant);
        var doc = await SendAsync(accountant, new Upload(UserIds: [W.Director.Id]));
        Assert.Equal(HttpStatusCode.Forbidden, (await accountant.PostAsJsonAsync($"/api/documents/{doc.Id}/recipients",
            new RecipientSelection { Distribution = DistributionType.EntireCompany })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await As(W.Director)).PostAsJsonAsync($"/api/documents/{doc.Id}/recipients",
            new RecipientSelection { Distribution = DistributionType.SelectedUsers, UserIds = [W.Hr.Id] })).StatusCode); // получатель не вправе делиться
        Assert.Equal(HttpStatusCode.OK, (await accountant.PostAsJsonAsync($"/api/documents/{doc.Id}/recipients",
            new RecipientSelection { Distribution = DistributionType.SelectedUsers, UserIds = [W.Deputy.Id] })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await (await As(W.Deputy)).GetAsync($"/api/documents/{doc.Id}")).StatusCode);
    }

    // ---- распространение по ролям, отделам, командам

    [Fact]
    public async Task Role_distribution_reaches_only_users_with_that_role()
    {
        var doc = await SendAsync(await As(W.Director), new Upload(Distribution: DistributionType.SelectedRoles, Roles: [SystemRoles.Accountant, SystemRoles.HRManager]));
        Assert.Equal(2, doc.Recipients!.Count);
        Assert.True((await ListAsync(await As(W.Accountant), "/api/documents/received")).Contains(doc.Id));
        Assert.True((await ListAsync(await As(W.Hr), "/api/documents/received")).Contains(doc.Id));
        Assert.False((await ListAsync(await As(W.FinanceEmployee), "/api/documents/received")).Contains(doc.Id));
        Assert.False((await ListAsync(await As(W.Deputy), "/api/documents/received")).Contains(doc.Id));
    }

    [Fact]
    public async Task Department_head_sends_to_own_department_only()
    {
        var head = await As(W.DeptHeadIt);
        var doc = await SendAsync(head, new Upload(Distribution: DistributionType.Department, DepartmentId: W.It, Confidentiality: ConfidentialityLevel.Internal));
        Assert.Equal(new[] { W.TeamLead.Id, W.DevAlpha.Id, W.DevBeta.Id }.Order(), doc.Recipients!.Select(r => r.UserId).Order());
        Assert.False((await ListAsync(await As(W.FinanceEmployee), "/api/documents/received")).Contains(doc.Id));

        Assert.Equal(HttpStatusCode.Forbidden, (await UploadAsync(head, new Upload(Distribution: DistributionType.Department, DepartmentId: W.Finance,
            Confidentiality: ConfidentialityLevel.Internal))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await UploadAsync(head, new Upload(Distribution: DistributionType.Department, DepartmentId: W.It,
            Confidentiality: ConfidentialityLevel.HighlyConfidential))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await UploadAsync(head, new Upload(Distribution: DistributionType.EntireCompany,
            Confidentiality: ConfidentialityLevel.Confidential))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await UploadAsync(head, new Upload(Distribution: DistributionType.EntireCompany,
            Confidentiality: ConfidentialityLevel.Internal))).StatusCode);
    }

    [Fact]
    public async Task Team_lead_sends_technical_spec_to_own_team_only()
    {
        var lead = await As(W.TeamLead);
        var doc = await SendAsync(lead, new Upload(Title: "ТЗ", Category: DocumentCategory.Technical, Distribution: DistributionType.Team, TeamId: W.TeamAlpha));
        Assert.Equal(W.DevAlpha.Id, Assert.Single(doc.Recipients!).UserId);
        Assert.False((await ListAsync(await As(W.DevBeta), "/api/documents/received")).Contains(doc.Id));
        Assert.Equal(HttpStatusCode.Forbidden, (await UploadAsync(lead, new Upload(Distribution: DistributionType.Team, TeamId: W.TeamBeta))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await UploadAsync(lead, new Upload(Distribution: DistributionType.Department, DepartmentId: W.It))).StatusCode);
    }

    [Fact]
    public async Task Nobody_to_send_to_is_a_bad_request()
    {
        // в команде Beta только DevBeta; если отправитель — единственный участник, получателей нет
        var r = await UploadAsync(await As(W.DevBeta), new Upload(Distribution: DistributionType.SelectedUsers, UserIds: [W.DevBeta.Id]));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task Blocked_users_do_not_receive_company_wide_documents()
    {
        await (await As(W.Director)).PostAsync($"/api/employees/{W.DevBeta.Id}/block", null);
        var doc = await SendAsync(await As(W.Director), new Upload(Distribution: DistributionType.EntireCompany, Confidentiality: ConfidentialityLevel.Internal));
        Assert.DoesNotContain(doc.Recipients!, r => r.UserId == W.DevBeta.Id);
    }

    [Fact]
    public async Task SuperAdmin_has_no_access_to_documents()
    {
        var admin = await As(W.SuperAdmin);
        Assert.Equal(HttpStatusCode.Forbidden, (await UploadAsync(admin, new Upload(UserIds: [W.Director.Id]))).StatusCode);
        var doc = await SendAsync(await As(W.Director), new Upload(Distribution: DistributionType.EntireCompany, Confidentiality: ConfidentialityLevel.Internal));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/documents/{doc.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/documents/{doc.Id}/download")).StatusCode);
    }

    // ---- удаление

    [Fact]
    public async Task Only_sender_can_delete_and_file_is_removed_from_storage()
    {
        var accountant = await As(W.Accountant);
        var doc = await SendAsync(accountant, new Upload(UserIds: [W.Director.Id]));
        var files = () => Directory.GetFiles(Factory.StorageRoot, "*", SearchOption.AllDirectories);
        Assert.Single(files());

        var director = await As(W.Director);
        Assert.Equal(HttpStatusCode.Forbidden, (await director.DeleteAsync($"/api/documents/{doc.Id}")).StatusCode);
        Assert.Single(files());

        Assert.Equal(HttpStatusCode.NoContent, (await accountant.DeleteAsync($"/api/documents/{doc.Id}")).StatusCode);
        Assert.Empty(files());
        Assert.Equal(HttpStatusCode.NotFound, (await director.GetAsync($"/api/documents/{doc.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await accountant.GetAsync($"/api/documents/{doc.Id}/download")).StatusCode);
        Assert.False((await ListAsync(accountant, "/api/documents/sent")).Contains(doc.Id));

        // метаданные и аудит сохраняются (мягкое удаление)
        Assert.True(await WithDbAsync(db => db.Documents.AnyAsync(d => d.Id == doc.Id && d.IsDeleted)));
        Assert.True(await WithDbAsync(db => db.AuditLogs.AnyAsync(l => l.DocumentId == doc.Id && l.Action == AuditAction.DocumentDeleted)));
    }
}

public class DocumentFileTests : IntegrationTestBase
{
    [Theory]
    [InlineData("virus.exe", "application/octet-stream")]
    [InlineData("run.sh", "text/x-shellscript")]
    [InlineData("page.html", "text/html")]
    [InlineData("archive.zip", "application/zip")]
    [InlineData("noextension", "application/pdf")]
    public async Task Disallowed_file_types_are_rejected(string name, string mime)
    {
        var r = await UploadAsync(await As(W.Accountant), new Upload(UserIds: [W.Director.Id], FileName: name, ContentType: mime));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.False(Directory.Exists(Factory.StorageRoot) && Directory.GetFiles(Factory.StorageRoot, "*", SearchOption.AllDirectories).Length > 0);
    }

    [Fact]
    public async Task Mime_must_match_extension_and_content_must_match_signature()
    {
        var c = await As(W.Accountant);
        Assert.Equal(HttpStatusCode.BadRequest, (await UploadAsync(c, new Upload(UserIds: [W.Director.Id], ContentType: "image/png"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await UploadAsync(c, new Upload(UserIds: [W.Director.Id], Content: "MZ\x90\0\x03\0\0\0"u8.ToArray()))).StatusCode); // exe под видом pdf
        Assert.Equal(HttpStatusCode.BadRequest, (await UploadAsync(c, new Upload(UserIds: [W.Director.Id], Content: []))).StatusCode);
    }

    [Fact]
    public async Task Too_large_file_is_rejected()
    {
        var big = PdfBytes.Concat(new byte[ApiFactory.MaxFileBytes + 10]).ToArray();
        var r = await UploadAsync(await As(W.Accountant), new Upload(UserIds: [W.Director.Id], Content: big));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task Original_file_name_never_reaches_disk_and_traversal_is_neutralised()
    {
        var doc = await SendAsync(await As(W.Accountant), new Upload(UserIds: [W.Director.Id], FileName: "../../../etc/evil.pdf"));
        Assert.Equal("evil.pdf", doc.FileName);

        var files = Directory.GetFiles(Factory.StorageRoot, "*", SearchOption.AllDirectories);
        var path = Assert.Single(files);
        Assert.StartsWith(Path.GetFullPath(Factory.StorageRoot), Path.GetFullPath(path));
        Assert.DoesNotContain("evil", path);
        Assert.Matches(@"[0-9a-f]{32}\.bin$", path);
        Assert.Equal(PdfBytes.Length, new FileInfo(path).Length);
        if (!OperatingSystem.IsWindows())
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path)); // не исполняемый
        Assert.False(Directory.Exists(Path.Combine(AppContext.BaseDirectory, "wwwroot", "uploads")));

        // файл недоступен по прямому URL
        var direct = await Anonymous().GetAsync("/storage/" + Path.GetFileName(path));
        Assert.True(direct.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Metadata_is_stored_in_database_including_checksum()
    {
        var doc = await SendAsync(await As(W.Accountant), new Upload(UserIds: [W.Director.Id], Title: "  Бюджет  "));
        var row = await WithDbAsync(db => db.Documents.AsNoTracking().FirstAsync(d => d.Id == doc.Id));
        Assert.Equal("Бюджет", row.Title);
        Assert.Equal(PdfBytes.Length, row.SizeBytes);
        Assert.Equal(64, row.Sha256.Length);
        Assert.Equal("application/pdf", row.ContentType);
        Assert.Equal(W.CompanyA, row.CompanyId);
        Assert.Equal(W.Accountant.Id, row.SenderId);
    }
}

public class DocumentAuditAndListTests : IntegrationTestBase
{
    [Fact]
    public async Task Audit_feed_shows_only_documents_sent_by_caller_and_supports_filters()
    {
        var accountant = await As(W.Accountant);
        var mine = await SendAsync(accountant, new Upload(Title: "Alpha report", UserIds: [W.Director.Id]));
        var foreign = await SendAsync(await As(W.Hr), new Upload(Title: "Beta secret", UserIds: [W.Director.Id]));
        var director = await As(W.Director);
        await director.GetAsync($"/api/documents/{mine.Id}/download");
        await director.GetAsync($"/api/documents/{foreign.Id}/download");

        var all = (await (await accountant.GetAsync("/api/audit?pageSize=100")).ReadAsync<PagedResult<AuditEntryDto>>())!;
        Assert.NotEmpty(all.Items);
        Assert.All(all.Items, e => Assert.Equal(mine.Id, e.DocumentId)); // чужие документы не видны
        Assert.Contains(all.Items, e => e.Action == AuditAction.DocumentDownloaded && e.ActorUserId == W.Director.Id);

        var filtered = (await (await accountant.GetAsync("/api/audit?action=DocumentDownloaded")).ReadAsync<PagedResult<AuditEntryDto>>())!;
        Assert.Single(filtered.Items);
        var byDoc = (await (await accountant.GetAsync($"/api/audit?documentId={foreign.Id}")).ReadAsync<PagedResult<AuditEntryDto>>())!;
        Assert.Empty(byDoc.Items);
        var search = (await (await accountant.GetAsync("/api/audit?search=ALPHA")).ReadAsync<PagedResult<AuditEntryDto>>())!;
        Assert.Equal(all.TotalCount, search.TotalCount);

        Assert.Equal(HttpStatusCode.Unauthorized, (await Anonymous().GetAsync("/api/audit")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await As(W.SuperAdmin)).GetAsync("/api/audit")).StatusCode);
        var none = (await (await director.GetAsync("/api/audit")).ReadAsync<PagedResult<AuditEntryDto>>())!;
        Assert.Empty(none.Items); // получатель, не отправитель, ничего не видит
    }

    [Fact]
    public async Task History_records_full_lifecycle_and_is_visible_only_to_sender()
    {
        var accountant = await As(W.Accountant);
        var doc = await SendAsync(accountant, new Upload(UserIds: [W.Director.Id, W.Deputy.Id]));
        var director = await As(W.Director);
        await director.GetAsync($"/api/documents/{doc.Id}");
        await director.GetAsync($"/api/documents/{doc.Id}/download");
        await director.PostAsync($"/api/documents/{doc.Id}/acknowledge", null);
        await accountant.DeleteAsync($"/api/documents/{doc.Id}/recipients/{W.Deputy.Id}");

        var page = (await (await accountant.GetAsync($"/api/documents/{doc.Id}/history")).ReadAsync<PagedResult<AuditLogDto>>())!;
        var actions = page.Items.Select(i => i.Action).ToList();
        Assert.Contains(AuditAction.DocumentUploaded, actions);
        Assert.Equal(2, actions.Count(a => a == AuditAction.DocumentSent));
        Assert.Contains(AuditAction.DocumentViewed, actions);
        Assert.Contains(AuditAction.DocumentDownloaded, actions);
        Assert.Contains(AuditAction.DocumentAcknowledged, actions);
        Assert.Contains(AuditAction.AccessRevoked, actions);
        var revoked = page.Items.Single(i => i.Action == AuditAction.AccessRevoked);
        Assert.Equal(W.Accountant.Id, revoked.ActorUserId);
        Assert.Equal(W.Deputy.Id, revoked.TargetUserId);
        Assert.Equal(W.Director.Id, page.Items.First(i => i.Action == AuditAction.DocumentDownloaded).ActorUserId);
        Assert.True(page.Items.SequenceEqual(page.Items.OrderByDescending(i => i.OccurredAt).ThenByDescending(i => i.Id))); // новые сверху

        // получатель историю не видит (знает о документе → 403), посторонний — 404
        Assert.Equal(HttpStatusCode.Forbidden, (await director.GetAsync($"/api/documents/{doc.Id}/history")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await (await As(W.Hr)).GetAsync($"/api/documents/{doc.Id}/history")).StatusCode);
    }

    [Fact]
    public async Task Audit_log_is_append_only()
    {
        await SendAsync(await As(W.Accountant), new Upload(UserIds: [W.Director.Id]));
        await WithDbAsync(async db =>
        {
            var log = await db.AuditLogs.FirstAsync();
            log.Details = "подмена";
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
            return 0;
        });
        await WithDbAsync(async db =>
        {
            db.AuditLogs.Remove(await db.AuditLogs.FirstAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
            return 0;
        });
        Assert.True(await WithDbAsync(db => db.AuditLogs.CountAsync()) >= 2);
    }

    [Fact]
    public async Task Audit_details_never_contain_secrets_or_file_content()
    {
        await SendAsync(await As(W.Accountant), new Upload(UserIds: [W.Director.Id]));
        var all = await WithDbAsync(db => db.AuditLogs.Select(l => (l.Details ?? "")).ToListAsync());
        Assert.All(all, d => { Assert.DoesNotContain("Bearer", d); Assert.DoesNotContain("%PDF", d); Assert.DoesNotContain(Password, d); });
    }

    [Fact]
    public async Task Concurrent_modification_of_recipient_is_detected()
    {
        var doc = await SendAsync(await As(W.Accountant), new Upload(UserIds: [W.Director.Id]));
        await using var s1 = Factory.Services.CreateAsyncScope();
        await using var s2 = Factory.Services.CreateAsyncScope();
        var db1 = s1.ServiceProvider.GetRequiredService<CompanyDocs.Infrastructure.Persistence.AppDbContext>();
        var db2 = s2.ServiceProvider.GetRequiredService<CompanyDocs.Infrastructure.Persistence.AppDbContext>();
        var a = await db1.DocumentRecipients.FirstAsync(r => r.DocumentId == doc.Id);
        var b = await db2.DocumentRecipients.FirstAsync(r => r.DocumentId == doc.Id);
        a.MarkViewed(DateTime.UtcNow);
        await db1.SaveChangesAsync();
        b.Revoke(DateTime.UtcNow);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db2.SaveChangesAsync());
    }

    [Fact]
    public async Task Lists_support_paging_filtering_and_sorting()
    {
        var accountant = await As(W.Accountant);
        foreach (var (title, cat, conf) in new[]
                 {
                     ("Beta", DocumentCategory.Financial, ConfidentialityLevel.Confidential),
                     ("Alpha", DocumentCategory.HR, ConfidentialityLevel.Internal),
                     ("Gamma", DocumentCategory.Financial, ConfidentialityLevel.Internal),
                 })
            await SendAsync(accountant, new Upload(Title: title, Category: cat, Confidentiality: conf, UserIds: [W.Director.Id]));

        var director = await As(W.Director);
        var page1 = await ListAsync(director, "/api/documents/received?pageSize=2&sortBy=title&desc=false");
        Assert.Equal(3, page1.TotalCount);
        Assert.Equal(["Alpha", "Beta"], page1.Items.Select(i => i.Title));
        var page2 = await ListAsync(director, "/api/documents/received?page=2&pageSize=2&sortBy=title&desc=false");
        Assert.Equal(["Gamma"], page2.Items.Select(i => i.Title));

        Assert.Equal(2, (await ListAsync(director, "/api/documents/received?category=Financial")).TotalCount);
        Assert.Equal(1, (await ListAsync(director, "/api/documents/received?category=Financial&confidentiality=Confidential")).TotalCount);
        Assert.Equal(1, (await ListAsync(director, "/api/documents/received?search=ALPH")).TotalCount); // поиск без учёта регистра (lower() в SQLite — только ASCII; на PostgreSQL работает и для кириллицы)
        Assert.Equal(1, (await ListAsync(director, "/api/documents/received?search=alph")).TotalCount);
        Assert.Equal(0, (await ListAsync(director, "/api/documents/received?status=Acknowledged")).TotalCount);
        Assert.Equal(3, (await ListAsync(director, "/api/documents/received?status=Sent")).TotalCount);
        Assert.Equal(100, (await ListAsync(director, "/api/documents/received?pageSize=100000")).PageSize); // размер страницы ограничен

        var sent = await ListAsync(accountant, "/api/documents/sent?sortBy=title");
        Assert.Equal(3, sent.TotalCount);
        Assert.All(sent.Items, i => { Assert.Equal(1, i.RecipientCount); Assert.Equal(0, i.ViewedCount); });
    }

    [Fact]
    public async Task Comments_are_visible_only_to_participants_and_follow_company_policy()
    {
        var accountant = await As(W.Accountant);
        var doc = await SendAsync(accountant, new Upload(UserIds: [W.Director.Id]));
        var director = await As(W.Director);

        var created = await director.PostAsJsonAsync($"/api/documents/{doc.Id}/comments", new AddCommentRequest("Принято в работу"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var list = (await (await accountant.GetAsync($"/api/documents/{doc.Id}/comments")).ReadAsync<List<CommentDto>>())!;
        Assert.Equal("Принято в работу", Assert.Single(list).Text);
        Assert.Equal(HttpStatusCode.BadRequest, (await director.PostAsJsonAsync($"/api/documents/{doc.Id}/comments", new AddCommentRequest(" "))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await (await As(W.Hr)).PostAsJsonAsync($"/api/documents/{doc.Id}/comments", new AddCommentRequest("я посторонний"))).StatusCode);

        // политика компании отключает комментарии
        var put = await director.PutAsJsonAsync($"/api/companies/{W.CompanyA}", new UpdateCompanyRequest("Компания A", null, false));
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await director.PostAsJsonAsync($"/api/documents/{doc.Id}/comments", new AddCommentRequest("ещё"))).StatusCode);
    }
}

public class ApiBehaviourTests : IntegrationTestBase
{
    [Fact]
    public async Task Errors_are_problem_details_with_correlation_id()
    {
        var c = await As(W.Director);
        c.DefaultRequestHeaders.Add("X-Correlation-ID", "test-correlation-123");
        var r = await c.GetAsync("/api/documents/424242");
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
        Assert.Equal("application/problem+json", r.Content.Headers.ContentType?.MediaType);
        Assert.Equal("test-correlation-123", r.Headers.GetValues("X-Correlation-ID").Single());
        var body = await r.Content.ReadAsStringAsync();
        Assert.Contains("test-correlation-123", body);
        Assert.DoesNotContain("Exception", body);
        Assert.DoesNotContain(" at ", body);
    }

    [Fact]
    public async Task Validation_errors_return_400_with_field_details()
    {
        var r = await (await As(W.Director)).PostAsJsonAsync("/api/departments", new SaveDepartmentRequest("", null, null));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Contains("Name", await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Security_headers_are_present()
    {
        var r = await Anonymous().GetAsync("/health/live");
        Assert.Contains("nosniff", r.Headers.GetValues("X-Content-Type-Options"));
        Assert.True(r.Headers.Contains("X-Correlation-ID"));
    }

    [Fact]
    public async Task Health_endpoints_are_public_and_report_healthy()
    {
        Assert.Equal(HttpStatusCode.OK, (await Anonymous().GetAsync("/health/live")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Anonymous().GetAsync("/health/ready")).StatusCode);
    }

    [Fact]
    public async Task Swagger_is_hidden_outside_development_unless_enabled()
    {
        var r = await Anonymous().GetAsync("/swagger/v1/swagger.json");
        Assert.True(r.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized); // главное — не 200
    }
}
