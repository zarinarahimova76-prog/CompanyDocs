using CompanyDocs.Application.Abstractions;
using CompanyDocs.Application.Common;
using CompanyDocs.Application.Dtos;
using CompanyDocs.Domain.Entities;
using CompanyDocs.Domain.Rules;
using Microsoft.EntityFrameworkCore;

namespace CompanyDocs.Application.Services;

// =============================================================== компания

public interface ICompanyService
{
    Task<CompanyDto> GetAsync(int id, CancellationToken ct = default);
    Task<CompanyDto> UpdateAsync(int id, UpdateCompanyRequest request, CancellationToken ct = default);
    Task<CreateCompanyResponse> CreateAsync(CreateCompanyRequest request, CancellationToken ct = default);
}

public sealed class CompanyService(IAppDbContext db, IActorProvider actors, RequestValidator validator, TimeProvider clock) : ICompanyService
{
    public async Task<CompanyDto> GetAsync(int id, CancellationToken ct = default)
    {
        var actor = await actors.GetActorAsync(ct);
        var c = await db.Companies.FirstOrDefaultAsync(x => x.Id == id && x.Id == actor.CompanyId, ct)
                ?? throw new NotFoundException("Компания не найдена.");
        return ToDto(c);
    }

    public async Task<CompanyDto> UpdateAsync(int id, UpdateCompanyRequest request, CancellationToken ct = default)
    {
        var actor = await actors.GetActorAsync(ct);
        var c = await db.Companies.FirstOrDefaultAsync(x => x.Id == id && x.Id == actor.CompanyId, ct)
                ?? throw new NotFoundException("Компания не найдена.");
        if (!OrganizationPolicy.CanEditCompany(actor)) throw new ForbiddenException();
        await validator.ValidateAsync(request, ct);
        c.Name = request.Name.Trim();
        c.Description = request.Description?.Trim();
        c.AllowDocumentComments = request.AllowDocumentComments;
        await db.SaveChangesAsync(ct);
        return ToDto(c);
    }

    public async Task<CreateCompanyResponse> CreateAsync(CreateCompanyRequest request, CancellationToken ct = default)
    {
        var actor = await actors.GetActorAsync(ct);
        if (!OrganizationPolicy.CanCreateCompany(actor)) throw new ForbiddenException();
        await validator.ValidateAsync(request, ct);

        var email = request.DirectorEmail.Trim();
        if (await db.Users.AnyAsync(u => u.NormalizedEmail == email.ToUpper(), ct))
            throw new ConflictException("Пользователь с таким email уже существует.");

        var company = new Company { Name = request.Name.Trim(), Description = request.Description?.Trim() };
        db.Companies.Add(company);
        await db.SaveChangesAsync(ct);

        var raw = TokenGenerator.NewToken();
        var invitation = new Invitation
        {
            CompanyId = company.Id, Email = email, Role = SystemRoles.Director, InvitedByUserId = actor.UserId,
            TokenHash = TokenGenerator.Hash(raw), ExpiresAt = clock.GetUtcNow().UtcDateTime.AddDays(7),
        };
        db.Invitations.Add(invitation);
        await db.SaveChangesAsync(ct);
        return new CreateCompanyResponse(ToDto(company), new InvitationDto(invitation.Id, email, invitation.Role, raw, invitation.ExpiresAt));
    }

    static CompanyDto ToDto(Company c) => new(c.Id, c.Name, c.Description, c.AllowDocumentComments);
}

// =============================================================== отделы

public interface IDepartmentService
{
    Task<DepartmentDto> CreateAsync(SaveDepartmentRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<DepartmentDto>> ListAsync(CancellationToken ct = default);
    Task<DepartmentDto> GetAsync(int id, CancellationToken ct = default);
    Task<DepartmentDto> UpdateAsync(int id, SaveDepartmentRequest request, CancellationToken ct = default);
}

public sealed class DepartmentService(IAppDbContext db, IActorProvider actors, RequestValidator validator) : IDepartmentService
{
    public async Task<DepartmentDto> CreateAsync(SaveDepartmentRequest request, CancellationToken ct = default)
    {
        var actor = await actors.GetActorAsync(ct);
        if (!OrganizationPolicy.CanManageDepartments(actor)) throw new ForbiddenException();
        await validator.ValidateAsync(request, ct);
        var name = request.Name.Trim();
        if (await db.Departments.AnyAsync(d => d.CompanyId == actor.CompanyId && d.Name == name, ct))
            throw new ConflictException("Отдел с таким названием уже существует.");

        var dept = new Department { CompanyId = actor.CompanyId, Name = name, Description = request.Description?.Trim() };
        db.Departments.Add(dept);
        await AssignHeadAsync(dept, request.HeadUserId, actor, ct);
        await db.SaveChangesAsync(ct);
        return await ToDtoAsync(dept.Id, ct);
    }

    public async Task<IReadOnlyList<DepartmentDto>> ListAsync(CancellationToken ct = default)
    {
        var actor = await actors.GetActorAsync(ct);
        return await Project(db.Departments.Where(d => d.CompanyId == actor.CompanyId).OrderBy(d => d.Name)).ToListAsync(ct);
    }

    public async Task<DepartmentDto> GetAsync(int id, CancellationToken ct = default)
    {
        var actor = await actors.GetActorAsync(ct);
        return await Project(db.Departments.Where(d => d.CompanyId == actor.CompanyId && d.Id == id)).FirstOrDefaultAsync(ct)
               ?? throw new NotFoundException("Отдел не найден.");
    }

    public async Task<DepartmentDto> UpdateAsync(int id, SaveDepartmentRequest request, CancellationToken ct = default)
    {
        var actor = await actors.GetActorAsync(ct);
        var dept = await db.Departments.FirstOrDefaultAsync(d => d.Id == id && d.CompanyId == actor.CompanyId, ct)
                   ?? throw new NotFoundException("Отдел не найден.");
        if (!OrganizationPolicy.CanManageDepartments(actor)) throw new ForbiddenException();
        await validator.ValidateAsync(request, ct);
        var name = request.Name.Trim();
        if (await db.Departments.AnyAsync(d => d.CompanyId == actor.CompanyId && d.Name == name && d.Id != id, ct))
            throw new ConflictException("Отдел с таким названием уже существует.");
        dept.Name = name;
        dept.Description = request.Description?.Trim();
        await AssignHeadAsync(dept, request.HeadUserId, actor, ct);
        await db.SaveChangesAsync(ct);
        return await ToDtoAsync(id, ct);
    }

    async Task AssignHeadAsync(Department dept, int? headUserId, Actor actor, CancellationToken ct)
    {
        if (headUserId is null) { dept.HeadUserId = null; return; }
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == headUserId && u.CompanyId == actor.CompanyId, ct)
                   ?? throw new BadRequestException("Сотрудник не найден.");
        var role = await db.WithRole().Where(u => u.Id == user.Id).Select(u => u.Role).FirstAsync(ct);
        if (role != SystemRoles.DepartmentHead)
            throw new BadRequestException("Руководителем отдела может быть только сотрудник с ролью DepartmentHead.");
        dept.HeadUserId = user.Id;
        user.Department = dept; // руководитель принадлежит своему отделу
    }

    // Фильтрация и сортировка выполняются ДО проекции в DTO: EF не умеет фильтровать по полям конструктора.
    IQueryable<DepartmentDto> Project(IQueryable<Department> query) =>
        query.Select(d => new DepartmentDto(d.Id, d.Name, d.Description, d.HeadUserId, d.Teams.Count,
            db.Users.Count(u => u.DepartmentId == d.Id && !u.IsBlocked)));

    async Task<DepartmentDto> ToDtoAsync(int id, CancellationToken ct) =>
        await Project(db.Departments.Where(d => d.Id == id)).FirstAsync(ct);
}

// =============================================================== команды

public interface ITeamService
{
    Task<TeamDto> CreateAsync(SaveTeamRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<TeamDto>> ListAsync(int? departmentId, CancellationToken ct = default);
    Task<TeamDto> UpdateAsync(int id, SaveTeamRequest request, CancellationToken ct = default);
}

public sealed class TeamService(IAppDbContext db, IActorProvider actors, RequestValidator validator) : ITeamService
{
    public async Task<TeamDto> CreateAsync(SaveTeamRequest request, CancellationToken ct = default)
    {
        var actor = await actors.GetActorAsync(ct);
        await validator.ValidateAsync(request, ct);
        var dept = await db.Departments.FirstOrDefaultAsync(d => d.Id == request.DepartmentId && d.CompanyId == actor.CompanyId, ct)
                   ?? throw new NotFoundException("Отдел не найден.");
        if (!OrganizationPolicy.CanManageTeams(actor, dept.Id)) throw new ForbiddenException();
        var name = request.Name.Trim();
        if (await db.Teams.AnyAsync(t => t.DepartmentId == dept.Id && t.Name == name, ct))
            throw new ConflictException("Команда с таким названием уже существует в отделе.");

        var team = new Team { DepartmentId = dept.Id, Name = name };
        db.Teams.Add(team);
        await AssignLeadAsync(team, dept, request.LeadUserId, actor, ct);
        await db.SaveChangesAsync(ct);
        return await ToDtoAsync(team.Id, ct);
    }

    public async Task<IReadOnlyList<TeamDto>> ListAsync(int? departmentId, CancellationToken ct = default)
    {
        var actor = await actors.GetActorAsync(ct);
        return await db.Teams
            .Where(t => t.Department.CompanyId == actor.CompanyId && (departmentId == null || t.DepartmentId == departmentId))
            .OrderBy(t => t.Name)
            .Select(t => new TeamDto(t.Id, t.DepartmentId, t.Name, t.LeadUserId, db.Users.Count(u => u.TeamId == t.Id && !u.IsBlocked)))
            .ToListAsync(ct);
    }

    public async Task<TeamDto> UpdateAsync(int id, SaveTeamRequest request, CancellationToken ct = default)
    {
        var actor = await actors.GetActorAsync(ct);
        await validator.ValidateAsync(request, ct);
        var team = await db.Teams.Include(t => t.Department)
                       .FirstOrDefaultAsync(t => t.Id == id && t.Department.CompanyId == actor.CompanyId, ct)
                   ?? throw new NotFoundException("Команда не найдена.");
        if (!OrganizationPolicy.CanManageTeams(actor, team.DepartmentId)) throw new ForbiddenException();
        if (request.DepartmentId != team.DepartmentId)
            throw new BadRequestException("Перенос команды в другой отдел не поддерживается.");
        var name = request.Name.Trim();
        if (await db.Teams.AnyAsync(t => t.DepartmentId == team.DepartmentId && t.Name == name && t.Id != id, ct))
            throw new ConflictException("Команда с таким названием уже существует в отделе.");
        team.Name = name;
        await AssignLeadAsync(team, team.Department, request.LeadUserId, actor, ct);
        await db.SaveChangesAsync(ct);
        return await ToDtoAsync(id, ct);
    }

    async Task AssignLeadAsync(Team team, Department dept, int? leadUserId, Actor actor, CancellationToken ct)
    {
        if (leadUserId is null) { team.LeadUserId = null; return; }
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == leadUserId && u.CompanyId == actor.CompanyId, ct)
                   ?? throw new BadRequestException("Сотрудник не найден.");
        var role = await db.WithRole().Where(u => u.Id == user.Id).Select(u => u.Role).FirstAsync(ct);
        if (role != SystemRoles.TeamLead)
            throw new BadRequestException("Руководителем команды может быть только сотрудник с ролью TeamLead.");
        team.LeadUserId = user.Id;
        user.Team = team;
        user.DepartmentId = dept.Id;
    }

    async Task<TeamDto> ToDtoAsync(int id, CancellationToken ct) =>
        await db.Teams.Where(t => t.Id == id)
            .Select(t => new TeamDto(t.Id, t.DepartmentId, t.Name, t.LeadUserId, db.Users.Count(u => u.TeamId == t.Id && !u.IsBlocked)))
            .FirstAsync(ct);
}

// =============================================================== сотрудники

public interface IEmployeeService
{
    Task<InvitationDto> InviteAsync(InviteEmployeeRequest request, CancellationToken ct = default);
    Task<PagedResult<UserDto>> ListAsync(EmployeeListQuery query, CancellationToken ct = default);
    Task<UserDto> GetAsync(int id, CancellationToken ct = default);
    Task<UserDto> UpdateAsync(int id, UpdateEmployeeRequest request, CancellationToken ct = default);
    Task<UserDto> ChangeRoleAsync(int id, ChangeRoleRequest request, CancellationToken ct = default);
    Task SetBlockedAsync(int id, bool blocked, CancellationToken ct = default);
    Task DismissAsync(int id, CancellationToken ct = default);
}

public sealed class EmployeeService(IAppDbContext db, IActorProvider actors, IIdentityService identity,
    RequestValidator validator, TimeProvider clock) : IEmployeeService
{
    public async Task<InvitationDto> InviteAsync(InviteEmployeeRequest request, CancellationToken ct = default)
    {
        var actor = await actors.GetActorAsync(ct);
        if (!OrganizationPolicy.CanManageEmployees(actor)) throw new ForbiddenException();
        await validator.ValidateAsync(request, ct);
        if (!OrganizationPolicy.CanAssignRole(actor, request.Role))
            throw new ForbiddenException("Нельзя приглашать сотрудника с такой ролью.");

        var (deptId, teamId) = await ResolvePlacementAsync(actor.CompanyId, request.DepartmentId, request.TeamId, ct);
        var email = request.Email.Trim();
        var now = clock.GetUtcNow().UtcDateTime;
        if (await db.Users.AnyAsync(u => u.NormalizedEmail == email.ToUpper(), ct)
            || await db.Invitations.AnyAsync(i => i.Email.ToUpper() == email.ToUpper() && i.AcceptedAt == null && i.ExpiresAt > now, ct))
            throw new ConflictException("Пользователь или приглашение с таким email уже существует.");

        var raw = TokenGenerator.NewToken();
        var invitation = new Invitation
        {
            CompanyId = actor.CompanyId, Email = email, Role = request.Role, DepartmentId = deptId, TeamId = teamId,
            InvitedByUserId = actor.UserId, TokenHash = TokenGenerator.Hash(raw), ExpiresAt = now.AddDays(7),
        };
        db.Invitations.Add(invitation);
        await db.SaveChangesAsync(ct);
        return new InvitationDto(invitation.Id, email, invitation.Role, raw, invitation.ExpiresAt);
    }

    public async Task<PagedResult<UserDto>> ListAsync(EmployeeListQuery q, CancellationToken ct = default)
    {
        var actor = await actors.GetActorAsync(ct);
        var query = db.WithRole().Where(u => u.CompanyId == actor.CompanyId);
        // Заблокированных видят только те, кто управляет сотрудниками.
        if (!OrganizationPolicy.CanManageEmployees(actor)) query = query.Where(u => !u.IsBlocked);
        if (q.DepartmentId is not null) query = query.Where(u => u.DepartmentId == q.DepartmentId);
        if (q.TeamId is not null) query = query.Where(u => u.TeamId == q.TeamId);
        if (!string.IsNullOrWhiteSpace(q.Role)) query = query.Where(u => u.Role == q.Role);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim().ToLower();
            query = query.Where(u => u.FullName.ToLower().Contains(s) || u.Email.ToLower().Contains(s));
        }
        var total = await query.CountAsync(ct);
        query = (q.SortBy?.ToLowerInvariant(), q.Desc) switch
        {
            ("email", true) => query.OrderByDescending(u => u.Email),
            ("email", false) => query.OrderBy(u => u.Email),
            ("role", true) => query.OrderByDescending(u => u.Role).ThenBy(u => u.FullName),
            ("role", false) => query.OrderBy(u => u.Role).ThenBy(u => u.FullName),
            (_, true) => query.OrderByDescending(u => u.FullName),
            _ => query.OrderBy(u => u.FullName),
        };
        var items = await query.Skip(q.Skip).Take(q.PageSize).ToListAsync(ct);
        return new PagedResult<UserDto>(items.Select(AuthService.ToDto).ToList(), q.Page, q.PageSize, total);
    }

    public async Task<UserDto> GetAsync(int id, CancellationToken ct = default)
    {
        var actor = await actors.GetActorAsync(ct);
        var u = await db.WithRole().FirstOrDefaultAsync(x => x.Id == id && x.CompanyId == actor.CompanyId, ct);
        if (u is null || (u.IsBlocked && !OrganizationPolicy.CanManageEmployees(actor))) throw new NotFoundException("Сотрудник не найден.");
        return AuthService.ToDto(u);
    }

    public async Task<UserDto> UpdateAsync(int id, UpdateEmployeeRequest request, CancellationToken ct = default)
    {
        var (actor, view, user) = await LoadManagedAsync(id, ct);
        await validator.ValidateAsync(request, ct);
        var (deptId, teamId) = await ResolvePlacementAsync(actor.CompanyId, request.DepartmentId, request.TeamId, ct);
        user.FullName = request.FullName.Trim();
        user.Position = request.Position?.Trim();
        if (user.DepartmentId != deptId || user.TeamId != teamId) await ClearLeadershipAsync(id, ct);
        user.DepartmentId = deptId;
        user.TeamId = teamId;
        user.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        return AuthService.ToDto((await db.WithRole().FirstAsync(x => x.Id == id, ct)));
    }

    public async Task<UserDto> ChangeRoleAsync(int id, ChangeRoleRequest request, CancellationToken ct = default)
    {
        var (actor, view, _) = await LoadManagedAsync(id, ct);
        await validator.ValidateAsync(request, ct);
        if (!OrganizationPolicy.CanAssignRole(actor, request.Role))
            throw new ForbiddenException("Нельзя назначить такую роль.");
        if (view.Role != request.Role)
        {
            await ClearLeadershipAsync(id, ct);
            await db.SaveChangesAsync(ct);
            await identity.SetRoleAsync(id, request.Role, ct); // обновляет и SecurityStamp: старые токены перестают действовать
        }
        return AuthService.ToDto((await db.WithRole().FirstAsync(x => x.Id == id, ct)));
    }

    public async Task SetBlockedAsync(int id, bool blocked, CancellationToken ct = default)
    {
        await LoadManagedAsync(id, ct);
        await identity.SetBlockedAsync(id, blocked, ct);
        if (blocked) await RevokeRefreshTokensAsync(id, ct);
    }

    public async Task DismissAsync(int id, CancellationToken ct = default)
    {
        var (_, _, user) = await LoadManagedAsync(id, ct);
        await ClearLeadershipAsync(id, ct);
        user.DepartmentId = null;
        user.TeamId = null;
        await db.SaveChangesAsync(ct);
        await identity.SetBlockedAsync(id, true, ct);
        await RevokeRefreshTokensAsync(id, ct);
    }

    /// <summary>Загружает сотрудника своей компании и проверяет, что actor вправе им управлять.</summary>
    async Task<(Actor Actor, UserView View, ApplicationUser User)> LoadManagedAsync(int id, CancellationToken ct)
    {
        var actor = await actors.GetActorAsync(ct);
        var view = await db.WithRole().FirstOrDefaultAsync(u => u.Id == id && u.CompanyId == actor.CompanyId, ct)
                   ?? throw new NotFoundException("Сотрудник не найден.");
        if (!OrganizationPolicy.CanManageUser(actor, id, view.Role)) throw new ForbiddenException();
        var user = await db.Users.FirstAsync(u => u.Id == id, ct);
        return (actor, view, user);
    }

    async Task<(int? DeptId, int? TeamId)> ResolvePlacementAsync(int companyId, int? deptId, int? teamId, CancellationToken ct)
    {
        if (teamId is not null)
        {
            var team = await db.Teams.FirstOrDefaultAsync(t => t.Id == teamId && t.Department.CompanyId == companyId, ct)
                       ?? throw new BadRequestException("Команда не найдена.");
            if (deptId is not null && deptId != team.DepartmentId)
                throw new BadRequestException("Команда принадлежит другому отделу.");
            return (team.DepartmentId, team.Id);
        }
        if (deptId is not null && !await db.Departments.AnyAsync(d => d.Id == deptId && d.CompanyId == companyId, ct))
            throw new BadRequestException("Отдел не найден.");
        return (deptId, null);
    }

    async Task ClearLeadershipAsync(int userId, CancellationToken ct)
    {
        foreach (var d in await db.Departments.Where(d => d.HeadUserId == userId).ToListAsync(ct)) d.HeadUserId = null;
        foreach (var t in await db.Teams.Where(t => t.LeadUserId == userId).ToListAsync(ct)) t.LeadUserId = null;
    }

    async Task RevokeRefreshTokensAsync(int userId, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var t in await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null).ToListAsync(ct)) t.RevokedAt = now;
        await db.SaveChangesAsync(ct);
    }
}
