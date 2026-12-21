using CompanyDocs.Application.Common;
using CompanyDocs.Application.Dtos;
using CompanyDocs.Application.Services;
using CompanyDocs.Domain.Rules;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyDocs.Api.Controllers;

// Атрибуты [Authorize(Roles)] — грубый фильтр по роли из токена. Окончательное решение принимает сервис
// по данным из БД (OrganizationPolicy), поэтому устаревший или подделанный claim ничего не даёт.

[ApiController]
[Route("api/companies")]
public sealed class CompaniesController(ICompanyService companies) : ControllerBase
{
    [HttpPost, Authorize(Roles = SystemRoles.SuperAdmin)]
    public async Task<ActionResult<CreateCompanyResponse>> Create(CreateCompanyRequest request, CancellationToken ct)
    {
        var result = await companies.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = result.Company.Id }, result);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<CompanyDto>> Get(int id, CancellationToken ct) => await companies.GetAsync(id, ct);

    [HttpPut("{id:int}")]
    public async Task<ActionResult<CompanyDto>> Update(int id, UpdateCompanyRequest request, CancellationToken ct) =>
        await companies.UpdateAsync(id, request, ct);
}

[ApiController]
[Route("api/departments")]
public sealed class DepartmentsController(IDepartmentService departments) : ControllerBase
{
    [HttpPost, Authorize(Roles = $"{SystemRoles.SuperAdmin},{SystemRoles.Director},{SystemRoles.DeputyDirector}")]
    public async Task<ActionResult<DepartmentDto>> Create(SaveDepartmentRequest request, CancellationToken ct)
    {
        var d = await departments.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = d.Id }, d);
    }

    [HttpGet]
    public async Task<IReadOnlyList<DepartmentDto>> List(CancellationToken ct) => await departments.ListAsync(ct);

    [HttpGet("{id:int}")]
    public async Task<ActionResult<DepartmentDto>> Get(int id, CancellationToken ct) => await departments.GetAsync(id, ct);

    [HttpPut("{id:int}"), Authorize(Roles = $"{SystemRoles.SuperAdmin},{SystemRoles.Director},{SystemRoles.DeputyDirector}")]
    public async Task<ActionResult<DepartmentDto>> Update(int id, SaveDepartmentRequest request, CancellationToken ct) =>
        await departments.UpdateAsync(id, request, ct);
}

[ApiController]
[Route("api/teams")]
public sealed class TeamsController(ITeamService teams) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<TeamDto>> Create(SaveTeamRequest request, CancellationToken ct)
    {
        var t = await teams.CreateAsync(request, ct);
        return CreatedAtAction(nameof(List), new { departmentId = t.DepartmentId }, t);
    }

    [HttpGet]
    public async Task<IReadOnlyList<TeamDto>> List([FromQuery] int? departmentId, CancellationToken ct) =>
        await teams.ListAsync(departmentId, ct);

    [HttpPut("{id:int}")]
    public async Task<ActionResult<TeamDto>> Update(int id, SaveTeamRequest request, CancellationToken ct) =>
        await teams.UpdateAsync(id, request, ct);
}

[ApiController]
[Route("api/employees")]
public sealed class EmployeesController(IEmployeeService employees) : ControllerBase
{
    const string Managers = $"{SystemRoles.SuperAdmin},{SystemRoles.Director},{SystemRoles.DeputyDirector},{SystemRoles.HRManager}";

    [HttpPost("invite"), Authorize(Roles = Managers)]
    public async Task<ActionResult<InvitationDto>> Invite(InviteEmployeeRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await employees.InviteAsync(request, ct));

    [HttpGet]
    public async Task<PagedResult<UserDto>> List([FromQuery] EmployeeListQuery query, CancellationToken ct) =>
        await employees.ListAsync(query, ct);

    [HttpGet("{id:int}")]
    public async Task<ActionResult<UserDto>> Get(int id, CancellationToken ct) => await employees.GetAsync(id, ct);

    [HttpPut("{id:int}"), Authorize(Roles = Managers)]
    public async Task<ActionResult<UserDto>> Update(int id, UpdateEmployeeRequest request, CancellationToken ct) =>
        await employees.UpdateAsync(id, request, ct);

    [HttpPatch("{id:int}/role"), Authorize(Roles = Managers)]
    public async Task<ActionResult<UserDto>> ChangeRole(int id, ChangeRoleRequest request, CancellationToken ct) =>
        await employees.ChangeRoleAsync(id, request, ct);

    [HttpPost("{id:int}/block"), Authorize(Roles = Managers)]
    public async Task<IActionResult> Block(int id, CancellationToken ct)
    {
        await employees.SetBlockedAsync(id, true, ct);
        return NoContent();
    }

    [HttpPost("{id:int}/unblock"), Authorize(Roles = Managers)]
    public async Task<IActionResult> Unblock(int id, CancellationToken ct)
    {
        await employees.SetBlockedAsync(id, false, ct);
        return NoContent();
    }

    /// <summary>Увольнение: блокирует учётную запись и снимает с отдела и команды. Документы и аудит сохраняются.</summary>
    [HttpDelete("{id:int}"), Authorize(Roles = Managers)]
    public async Task<IActionResult> Dismiss(int id, CancellationToken ct)
    {
        await employees.DismissAsync(id, ct);
        return NoContent();
    }
}
