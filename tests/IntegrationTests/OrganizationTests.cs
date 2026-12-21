using System.Net;
using System.Net.Http.Json;
using CompanyDocs.Application.Common;
using CompanyDocs.Application.Dtos;
using CompanyDocs.Domain.Rules;

namespace CompanyDocs.IntegrationTests;

public class OrganizationTests : IntegrationTestBase
{
    [Fact]
    public async Task Only_management_creates_departments_and_names_are_unique()
    {
        var created = await (await As(W.Director)).PostAsJsonAsync("/api/departments", new SaveDepartmentRequest("Юридический отдел", "Договоры", null));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var dept = (await created.ReadAsync<DepartmentDto>())!;

        Assert.Equal(HttpStatusCode.Conflict, (await (await As(W.Deputy)).PostAsJsonAsync("/api/departments", new SaveDepartmentRequest("Юридический отдел", null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await As(W.FinanceEmployee)).PostAsJsonAsync("/api/departments", new SaveDepartmentRequest("Хакеры", null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await As(W.Hr)).PutAsJsonAsync($"/api/departments/{dept.Id}", new SaveDepartmentRequest("Переименован", null, null))).StatusCode);

        var list = (await (await (await As(W.FinanceEmployee)).GetAsync("/api/departments")).ReadAsync<List<DepartmentDto>>())!;
        Assert.Contains(list, d => d.Id == dept.Id); // справочник доступен всем сотрудникам компании
    }

    [Fact]
    public async Task Department_head_must_have_department_head_role_and_joins_the_department()
    {
        var director = await As(W.Director);
        Assert.Equal(HttpStatusCode.BadRequest, (await director.PutAsJsonAsync($"/api/departments/{W.Finance}",
            new SaveDepartmentRequest("Финансы", null, W.FinanceEmployee.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await director.PutAsJsonAsync($"/api/departments/{W.Finance}",
            new SaveDepartmentRequest("Финансы", null, W.EmployeeB.Id))).StatusCode); // чужая компания

        var head = await NewUserAsync(W.CompanyA, SystemRoles.DepartmentHead);
        var ok = await director.PutAsJsonAsync($"/api/departments/{W.Finance}", new SaveDepartmentRequest("Финансы", null, head.Id));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal(head.Id, (await ok.ReadAsync<DepartmentDto>())!.HeadUserId);
        var user = (await (await director.GetAsync($"/api/employees/{head.Id}")).ReadAsync<UserDto>())!;
        Assert.Equal(W.Finance, user.DepartmentId);
    }

    [Fact]
    public async Task Department_of_another_company_is_not_found()
    {
        var other = await WithDbAsync(async db =>
        {
            var d = new CompanyDocs.Domain.Entities.Department { CompanyId = W.CompanyB, Name = "Чужой" };
            db.Departments.Add(d);
            await db.SaveChangesAsync();
            return d.Id;
        });
        var director = await As(W.Director);
        Assert.Equal(HttpStatusCode.NotFound, (await director.GetAsync($"/api/departments/{other}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await director.PutAsJsonAsync($"/api/departments/{other}", new SaveDepartmentRequest("X", null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await director.PostAsJsonAsync("/api/teams", new SaveTeamRequest(other, "Команда", null))).StatusCode);
    }

    [Fact]
    public async Task Department_head_manages_teams_only_in_own_department()
    {
        var head = await As(W.DeptHeadIt);
        var created = await head.PostAsJsonAsync("/api/teams", new SaveTeamRequest(W.It, "Gamma", null));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var team = (await created.ReadAsync<TeamDto>())!;

        Assert.Equal(HttpStatusCode.Forbidden, (await head.PostAsJsonAsync("/api/teams", new SaveTeamRequest(W.Finance, "Чужая", null))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await head.PostAsJsonAsync("/api/teams", new SaveTeamRequest(W.It, "Gamma", null))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await As(W.DevAlpha)).PostAsJsonAsync("/api/teams", new SaveTeamRequest(W.It, "Delta", null))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await head.PutAsJsonAsync($"/api/teams/{team.Id}", new SaveTeamRequest(W.It, "Gamma-2", null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await head.PutAsJsonAsync($"/api/teams/{team.Id}", new SaveTeamRequest(W.Finance, "Gamma-2", null))).StatusCode);

        var list = (await (await head.GetAsync($"/api/teams?departmentId={W.It}")).ReadAsync<List<TeamDto>>())!;
        Assert.Equal(3, list.Count);
    }

    [Fact]
    public async Task Team_lead_assignment_requires_team_lead_role()
    {
        var head = await As(W.DeptHeadIt);
        Assert.Equal(HttpStatusCode.BadRequest, (await head.PutAsJsonAsync($"/api/teams/{W.TeamBeta}", new SaveTeamRequest(W.It, "Beta", W.DevBeta.Id))).StatusCode);
        var lead = await NewUserAsync(W.CompanyA, SystemRoles.TeamLead);
        var ok = await head.PutAsJsonAsync($"/api/teams/{W.TeamBeta}", new SaveTeamRequest(W.It, "Beta", lead.Id));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var user = (await (await (await As(W.Director)).GetAsync($"/api/employees/{lead.Id}")).ReadAsync<UserDto>())!;
        Assert.Equal(W.TeamBeta, user.TeamId);
        Assert.Equal(W.It, user.DepartmentId);
    }

    [Fact]
    public async Task Hr_moves_employee_between_departments_and_team_must_match_department()
    {
        var hr = await As(W.Hr);
        var moved = await hr.PutAsJsonAsync($"/api/employees/{W.FinanceEmployee.Id}",
            new UpdateEmployeeRequest("Иванов Иван", "Аналитик", W.It, W.TeamBeta));
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
        var u = (await moved.ReadAsync<UserDto>())!;
        Assert.Equal((W.It, W.TeamBeta, "Аналитик"), (u.DepartmentId, u.TeamId, u.Position));

        Assert.Equal(HttpStatusCode.BadRequest, (await hr.PutAsJsonAsync($"/api/employees/{W.FinanceEmployee.Id}",
            new UpdateEmployeeRequest("Иванов Иван", null, W.Finance, W.TeamBeta))).StatusCode); // команда из другого отдела
        Assert.Equal(HttpStatusCode.BadRequest, (await hr.PutAsJsonAsync($"/api/employees/{W.FinanceEmployee.Id}",
            new UpdateEmployeeRequest("Иванов Иван", null, 987654, null))).StatusCode);

        // HR не управляет теми, кто выше или равен по рангу
        Assert.Equal(HttpStatusCode.Forbidden, (await hr.PutAsJsonAsync($"/api/employees/{W.DeptHeadIt.Id}", new UpdateEmployeeRequest("X Y", null, null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await As(W.TeamLead)).PutAsJsonAsync($"/api/employees/{W.DevAlpha.Id}", new UpdateEmployeeRequest("X Y", null, null, null))).StatusCode);
    }

    [Fact]
    public async Task Moving_a_team_lead_clears_their_leadership()
    {
        var hr = await As(W.Director);
        await hr.PutAsJsonAsync($"/api/employees/{W.TeamLead.Id}", new UpdateEmployeeRequest("Руководитель", null, W.Finance, null));
        var teams = (await (await hr.GetAsync($"/api/teams?departmentId={W.It}")).ReadAsync<List<TeamDto>>())!;
        Assert.Null(teams.Single(t => t.Id == W.TeamAlpha).LeadUserId);
    }

    [Fact]
    public async Task Dismissal_blocks_user_and_removes_from_structure_but_keeps_documents()
    {
        var doc = await SendAsync(await As(W.DevAlpha), new Upload(UserIds: [W.TeamLead.Id]));
        var director = await As(W.Director);
        Assert.Equal(HttpStatusCode.NoContent, (await director.DeleteAsync($"/api/employees/{W.DevAlpha.Id}")).StatusCode);
        var u = (await (await director.GetAsync($"/api/employees/{W.DevAlpha.Id}")).ReadAsync<UserDto>())!;
        Assert.True(u.IsBlocked);
        Assert.Null(u.DepartmentId);
        Assert.Null(u.TeamId);
        Assert.Equal(HttpStatusCode.OK, (await (await As(W.TeamLead)).GetAsync($"/api/documents/{doc.Id}")).StatusCode);

        // обычные сотрудники заблокированных не видят, управляющие видят
        Assert.Equal(HttpStatusCode.NotFound, (await (await As(W.FinanceEmployee)).GetAsync($"/api/employees/{W.DevAlpha.Id}")).StatusCode);
    }

    [Fact]
    public async Task Employee_list_supports_filter_paging_sorting_and_stays_inside_company()
    {
        var director = await As(W.Director);
        var all = (await (await director.GetAsync("/api/employees?pageSize=100")).ReadAsync<PagedResult<UserDto>>())!;
        Assert.All(all.Items, u => Assert.Equal(W.CompanyA, u.CompanyId));
        Assert.DoesNotContain(all.Items, u => u.Id == W.EmployeeB.Id);
        Assert.Equal(10, all.TotalCount); // 9 пользователей + SuperAdmin

        var page = (await (await director.GetAsync("/api/employees?pageSize=3&page=2&sortBy=email&desc=false")).ReadAsync<PagedResult<UserDto>>())!;
        Assert.Equal(3, page.Items.Count);
        Assert.Equal(page.Items.Select(i => i.Email).Order(StringComparer.Ordinal), page.Items.Select(i => i.Email));

        var dept = (await (await director.GetAsync($"/api/employees?departmentId={W.It}")).ReadAsync<PagedResult<UserDto>>())!;
        Assert.Equal(4, dept.TotalCount);
        var employees = (await (await director.GetAsync("/api/employees?role=Employee")).ReadAsync<PagedResult<UserDto>>())!;
        Assert.Equal(3, employees.TotalCount);
        var search = (await (await director.GetAsync("/api/employees?search=accountant")).ReadAsync<PagedResult<UserDto>>())!;
        Assert.Equal(W.Accountant.Id, Assert.Single(search.Items).Id);
    }

    [Fact]
    public async Task Company_editing_is_limited_and_isolated()
    {
        var director = await As(W.Director);
        Assert.Equal(HttpStatusCode.OK, (await director.PutAsJsonAsync($"/api/companies/{W.CompanyA}", new UpdateCompanyRequest("Новое имя", "Описание", true))).StatusCode);
        Assert.Equal("Новое имя", (await (await director.GetAsync($"/api/companies/{W.CompanyA}")).ReadAsync<CompanyDto>())!.Name);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await As(W.Deputy)).PutAsJsonAsync($"/api/companies/{W.CompanyA}", new UpdateCompanyRequest("Взлом", null, true))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await director.PutAsJsonAsync($"/api/companies/{W.CompanyB}", new UpdateCompanyRequest("Взлом", null, true))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await (await As(W.FinanceEmployee)).GetAsync($"/api/companies/{W.CompanyA}")).StatusCode);
    }

    [Fact]
    public async Task Only_superadmin_creates_companies_and_new_director_works_in_isolation()
    {
        var request = new CreateCompanyRequest("Новая компания", "Описание", "boss@new-company.test");
        Assert.Equal(HttpStatusCode.Forbidden, (await (await As(W.Director)).PostAsJsonAsync("/api/companies", request)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await As(W.FinanceEmployee)).PostAsJsonAsync("/api/companies", request)).StatusCode);

        var created = await (await As(W.SuperAdmin)).PostAsJsonAsync("/api/companies", request);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var result = (await created.ReadAsync<CreateCompanyResponse>())!;
        Assert.Equal(SystemRoles.Director, result.DirectorInvitation.Role);

        var anon = Anonymous();
        var accepted = await anon.PostAsJsonAsync("/api/auth/accept-invitation", new AcceptInvitationRequest(result.DirectorInvitation.Token, "Новый Директор", Password));
        Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
        var director = (await accepted.ReadAsync<UserDto>())!;
        Assert.Equal(result.Company.Id, director.CompanyId);

        var login = (await (await anon.PostAsJsonAsync("/api/auth/login", new LoginRequest("boss@new-company.test", Password))).ReadAsync<AuthResponse>())!;
        var c = Factory.CreateClient();
        c.DefaultRequestHeaders.Authorization = new("Bearer", login.AccessToken);
        var staff = (await (await c.GetAsync("/api/employees")).ReadAsync<PagedResult<UserDto>>())!;
        Assert.Equal(director.Id, Assert.Single(staff.Items).Id); // видит только свою компанию
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/companies/{W.CompanyA}")).StatusCode);
    }
}
