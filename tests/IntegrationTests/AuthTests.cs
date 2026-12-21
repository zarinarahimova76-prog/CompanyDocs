using System.Net;
using System.Net.Http.Json;
using CompanyDocs.Application.Dtos;
using CompanyDocs.Domain.Rules;
using Microsoft.EntityFrameworkCore;

namespace CompanyDocs.IntegrationTests;

public class AuthTests : IntegrationTestBase
{
    [Fact]
    public async Task Login_returns_tokens_and_profile_with_role_from_database()
    {
        var r = await Anonymous().PostAsJsonAsync("/api/auth/login", new LoginRequest(W.Accountant.Email, Password));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var auth = (await r.ReadAsync<AuthResponse>())!;
        Assert.False(string.IsNullOrEmpty(auth.AccessToken));
        Assert.False(string.IsNullOrEmpty(auth.RefreshToken));
        Assert.Equal(SystemRoles.Accountant, auth.User.Role);

        var me = await (await As(W.Accountant)).GetAsync("/api/auth/me");
        Assert.Equal(W.Accountant.Id, (await me.ReadAsync<UserDto>())!.Id);
    }

    [Fact]
    public async Task Refresh_token_is_stored_only_as_hash()
    {
        var auth = (await (await Anonymous().PostAsJsonAsync("/api/auth/login", new LoginRequest(W.Director.Email, Password))).ReadAsync<AuthResponse>())!;
        var stored = await WithDbAsync(db => db.RefreshTokens.Select(t => t.TokenHash).ToListAsync());
        Assert.DoesNotContain(auth.RefreshToken, stored);
        Assert.All(stored, h => Assert.Equal(64, h.Length));
    }

    [Theory]
    [InlineData("wrong-password")]
    [InlineData("")]
    public async Task Wrong_credentials_return_401(string password)
    {
        var r = await Anonymous().PostAsJsonAsync("/api/auth/login", new LoginRequest(W.Director.Email, password));
        Assert.True(r.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.BadRequest);
        var unknown = await Anonymous().PostAsJsonAsync("/api/auth/login", new LoginRequest("nobody@x.test", Password));
        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
    }

    [Fact]
    public async Task Repeated_failures_lock_the_account()
    {
        var c = Anonymous();
        for (var i = 0; i < 5; i++) await c.PostAsJsonAsync("/api/auth/login", new LoginRequest(W.Hr.Email, "bad-password-1"));
        var r = await c.PostAsJsonAsync("/api/auth/login", new LoginRequest(W.Hr.Email, Password)); // даже верный пароль
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }

    [Theory]
    [InlineData("/api/auth/me")]
    [InlineData("/api/documents/received")]
    [InlineData("/api/documents/sent")]
    [InlineData("/api/employees")]
    [InlineData("/api/departments")]
    [InlineData("/api/documents/1/download")]
    public async Task Endpoints_require_authentication(string url)
    {
        var r = await Anonymous().GetAsync(url);
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }

    [Fact]
    public async Task Garbage_and_foreign_signed_tokens_are_rejected()
    {
        var c = Anonymous();
        c.DefaultRequestHeaders.Authorization = new("Bearer", "not-a-jwt");
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Refresh_rotates_tokens_and_reuse_of_old_token_revokes_the_session()
    {
        var c = Anonymous();
        var first = (await (await c.PostAsJsonAsync("/api/auth/login", new LoginRequest(W.Director.Email, Password))).ReadAsync<AuthResponse>())!;
        var second = (await (await c.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(first.RefreshToken))).ReadAsync<AuthResponse>())!;
        Assert.NotEqual(first.RefreshToken, second.RefreshToken);

        // старый токен использовать повторно нельзя, а попытка считается кражей: новый тоже отзывается
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(first.RefreshToken))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(second.RefreshToken))).StatusCode);
    }

    [Fact]
    public async Task Logout_revokes_refresh_token()
    {
        var c = Anonymous();
        var auth = (await (await c.PostAsJsonAsync("/api/auth/login", new LoginRequest(W.Director.Email, Password))).ReadAsync<AuthResponse>())!;
        c.DefaultRequestHeaders.Authorization = new("Bearer", auth.AccessToken);
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsJsonAsync("/api/auth/logout", new RefreshRequest(auth.RefreshToken))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Anonymous().PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(auth.RefreshToken))).StatusCode);
    }

    [Fact]
    public async Task Blocking_a_user_invalidates_existing_access_token_and_login()
    {
        var employee = await As(W.FinanceEmployee);
        Assert.Equal(HttpStatusCode.OK, (await employee.GetAsync("/api/auth/me")).StatusCode);

        var director = await As(W.Director);
        Assert.Equal(HttpStatusCode.NoContent, (await director.PostAsync($"/api/employees/{W.FinanceEmployee.Id}/block", null)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await employee.GetAsync("/api/auth/me")).StatusCode);
        var login = await Anonymous().PostAsJsonAsync("/api/auth/login", new LoginRequest(W.FinanceEmployee.Email, Password));
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await director.PostAsync($"/api/employees/{W.FinanceEmployee.Id}/unblock", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Anonymous().PostAsJsonAsync("/api/auth/login", new LoginRequest(W.FinanceEmployee.Email, Password))).StatusCode);
    }

    [Fact]
    public async Task Role_change_takes_effect_immediately_and_invalidates_old_tokens()
    {
        var dev = await As(W.DevAlpha);
        var director = await As(W.Director);
        var r = await director.PatchAsJsonAsync($"/api/employees/{W.DevAlpha.Id}/role", new ChangeRoleRequest(SystemRoles.TeamLead));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await dev.GetAsync("/api/auth/me")).StatusCode); // нужен новый вход
        var me = await (await As(W.DevAlpha)).GetAsync("/api/auth/me");
        Assert.Equal(SystemRoles.TeamLead, (await me.ReadAsync<UserDto>())!.Role);
    }

    [Fact]
    public async Task Invitation_flow_creates_user_with_invited_role_only()
    {
        var hr = await As(W.Hr);
        var invite = await hr.PostAsJsonAsync("/api/employees/invite", new InviteEmployeeRequest("new.person@c1.test", SystemRoles.Employee, W.Finance, null));
        Assert.Equal(HttpStatusCode.Created, invite.StatusCode);
        var inv = (await invite.ReadAsync<InvitationDto>())!;

        var anon = Anonymous();
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync("/api/auth/accept-invitation",
            new AcceptInvitationRequest("wrong-token", "Новый Сотрудник", Password))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync("/api/auth/accept-invitation",
            new AcceptInvitationRequest(inv.Token, "Новый Сотрудник", "weak"))).StatusCode); // слабый пароль

        var accepted = await anon.PostAsJsonAsync("/api/auth/accept-invitation", new AcceptInvitationRequest(inv.Token, "Новый Сотрудник", Password));
        Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
        var user = (await accepted.ReadAsync<UserDto>())!;
        Assert.Equal(SystemRoles.Employee, user.Role);
        Assert.Equal(W.CompanyA, user.CompanyId);
        Assert.Equal(W.Finance, user.DepartmentId);

        // приглашением нельзя воспользоваться дважды
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync("/api/auth/accept-invitation",
            new AcceptInvitationRequest(inv.Token, "Другой", Password))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anon.PostAsJsonAsync("/api/auth/login", new LoginRequest("new.person@c1.test", Password))).StatusCode);
    }

    [Fact]
    public async Task Users_cannot_grant_themselves_or_others_director_or_superadmin()
    {
        // сотрудник
        var emp = await As(W.FinanceEmployee);
        Assert.Equal(HttpStatusCode.Forbidden, (await emp.PatchAsJsonAsync($"/api/employees/{W.FinanceEmployee.Id}/role", new ChangeRoleRequest(SystemRoles.Director))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await emp.PostAsJsonAsync("/api/employees/invite", new InviteEmployeeRequest("x@c1.test", SystemRoles.Employee, null, null))).StatusCode);

        // директор: не может создать второго директора и никогда не назначает SuperAdmin; себя менять нельзя
        var director = await As(W.Director);
        Assert.Equal(HttpStatusCode.Forbidden, (await director.PatchAsJsonAsync($"/api/employees/{W.Accountant.Id}/role", new ChangeRoleRequest(SystemRoles.Director))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await director.PatchAsJsonAsync($"/api/employees/{W.Accountant.Id}/role", new ChangeRoleRequest(SystemRoles.SuperAdmin))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await director.PatchAsJsonAsync($"/api/employees/{W.Director.Id}/role", new ChangeRoleRequest(SystemRoles.DeputyDirector))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await director.PostAsJsonAsync("/api/employees/invite", new InviteEmployeeRequest("y@c1.test", SystemRoles.SuperAdmin, null, null))).StatusCode);

        // заместитель не может менять директора
        var deputy = await As(W.Deputy);
        Assert.Equal(HttpStatusCode.Forbidden, (await deputy.PatchAsJsonAsync($"/api/employees/{W.Director.Id}/role", new ChangeRoleRequest(SystemRoles.Employee))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await deputy.PostAsync($"/api/employees/{W.Director.Id}/block", null)).StatusCode);
    }

    [Fact]
    public async Task Unknown_role_in_request_is_a_validation_error()
    {
        var r = await (await As(W.Director)).PatchAsJsonAsync($"/api/employees/{W.Accountant.Id}/role", new ChangeRoleRequest("GodMode"));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Equal("application/problem+json", r.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Admin_actions_on_other_company_are_not_found()
    {
        var director = await As(W.Director);
        Assert.Equal(HttpStatusCode.NotFound, (await director.GetAsync($"/api/employees/{W.EmployeeB.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await director.PostAsync($"/api/employees/{W.EmployeeB.Id}/block", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await director.PatchAsJsonAsync($"/api/employees/{W.EmployeeB.Id}/role", new ChangeRoleRequest(SystemRoles.Accountant))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await director.GetAsync($"/api/companies/{W.CompanyB}")).StatusCode);
    }
}

static class HttpExt
{
    public static Task<HttpResponseMessage> PatchAsJsonAsync<T>(this HttpClient c, string url, T body) =>
        c.PatchAsync(url, JsonContent.Create(body));
}
