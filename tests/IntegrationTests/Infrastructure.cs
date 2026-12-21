using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CompanyDocs.Application.Abstractions;
using CompanyDocs.Application.Dtos;
using CompanyDocs.Domain.Entities;
using CompanyDocs.Domain.Enums;
using CompanyDocs.Domain.Rules;
using CompanyDocs.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace CompanyDocs.IntegrationTests;

public static class Json
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    public static Task<T?> ReadAsync<T>(this HttpResponseMessage r) => r.Content.ReadFromJsonAsync<T>(Options);
}

/// <summary>Приложение в памяти: SQLite вместо PostgreSQL, временный каталог для файлов.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    readonly SqliteConnection _connection = new("DataSource=:memory:");
    public string StorageRoot { get; } = Path.Combine(Path.GetTempPath(), "companydocs-tests-" + Guid.NewGuid().ToString("N"));
    public const long MaxFileBytes = 1024 * 1024; // 1 МБ для быстрых тестов лимита

    public ApiFactory() => _connection.Open();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", "Host=unused");
        builder.UseSetting("Jwt:SigningKey", "integration-tests-signing-key-0123456789-abcdef");
        builder.UseSetting("FileStorage:RootPath", StorageRoot);
        builder.UseSetting("Documents:MaxFileSizeBytes", MaxFileBytes.ToString());
        builder.UseSetting("RateLimiting:AuthPermitPerMinute", "100000");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
            services.AddDbContext<AppDbContext>(o => o.UseSqlite(_connection));
            services.Configure<PasswordHasherOptions>(o => o.IterationCount = 1000); // быстрее тесты
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        using var scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureCreated();
        return host;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing) return;
        _connection.Dispose();
        try { Directory.Delete(StorageRoot, true); } catch { /* не критично */ }
    }
}

static class ServiceCollectionExt
{
    public static void RemoveAll<T>(this IServiceCollection s)
    {
        foreach (var d in s.Where(x => x.ServiceType == typeof(T)).ToList()) s.Remove(d);
    }
}

public sealed record TestUser(int Id, string Email, string Role, int CompanyId);

/// <summary>Типовая организация для сценариев. Компания A — основная, компания B — «чужая».</summary>
public sealed class World
{
    public int CompanyA, CompanyB, Finance, It, TeamAlpha, TeamBeta;
    public TestUser SuperAdmin = null!, Director = null!, Deputy = null!, Accountant = null!, FinanceEmployee = null!,
        DeptHeadIt = null!, TeamLead = null!, DevAlpha = null!, DevBeta = null!, Hr = null!, DirectorB = null!, EmployeeB = null!;
    public IEnumerable<TestUser> CompanyAUsers => [Director, Deputy, Accountant, FinanceEmployee, DeptHeadIt, TeamLead, DevAlpha, DevBeta, Hr];
}

public abstract class IntegrationTestBase : IAsyncLifetime
{
    public const string Password = "Passw0rd!Test1";
    protected static readonly byte[] PdfBytes = "%PDF-1.7\n% test document \u2713\n"u8.ToArray();

    protected ApiFactory Factory { get; } = new();
    protected World W { get; } = new();
    int _counter;

    public async Task InitializeAsync() => await SeedWorldAsync();

    public Task DisposeAsync()
    {
        Factory.Dispose();
        return Task.CompletedTask;
    }

    // ---------------------------------------------------------------- данные

    async Task SeedWorldAsync()
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var a = new Company { Name = "Компания A" };
        var b = new Company { Name = "Компания B" };
        db.Companies.AddRange(a, b);
        await db.SaveChangesAsync();
        var finance = new Department { CompanyId = a.Id, Name = "Финансы" };
        var it = new Department { CompanyId = a.Id, Name = "IT" };
        db.Departments.AddRange(finance, it);
        await db.SaveChangesAsync();
        var alpha = new Team { DepartmentId = it.Id, Name = "Alpha" };
        var beta = new Team { DepartmentId = it.Id, Name = "Beta" };
        db.Teams.AddRange(alpha, beta);
        await db.SaveChangesAsync();

        W.CompanyA = a.Id; W.CompanyB = b.Id; W.Finance = finance.Id; W.It = it.Id; W.TeamAlpha = alpha.Id; W.TeamBeta = beta.Id;
        W.SuperAdmin = await NewUserAsync(a.Id, SystemRoles.SuperAdmin);
        W.Director = await NewUserAsync(a.Id, SystemRoles.Director);
        W.Deputy = await NewUserAsync(a.Id, SystemRoles.DeputyDirector);
        W.Accountant = await NewUserAsync(a.Id, SystemRoles.Accountant, finance.Id);
        W.FinanceEmployee = await NewUserAsync(a.Id, SystemRoles.Employee, finance.Id);
        W.DeptHeadIt = await NewUserAsync(a.Id, SystemRoles.DepartmentHead, it.Id);
        W.TeamLead = await NewUserAsync(a.Id, SystemRoles.TeamLead, it.Id, alpha.Id);
        W.DevAlpha = await NewUserAsync(a.Id, SystemRoles.Employee, it.Id, alpha.Id);
        W.DevBeta = await NewUserAsync(a.Id, SystemRoles.Employee, it.Id, beta.Id);
        W.Hr = await NewUserAsync(a.Id, SystemRoles.HRManager);
        W.DirectorB = await NewUserAsync(b.Id, SystemRoles.Director);
        W.EmployeeB = await NewUserAsync(b.Id, SystemRoles.Employee);

        (await db.Departments.FindAsync(it.Id))!.HeadUserId = W.DeptHeadIt.Id;
        (await db.Teams.FindAsync(alpha.Id))!.LeadUserId = W.TeamLead.Id;
        await db.SaveChangesAsync();
    }

    protected async Task<TestUser> NewUserAsync(int companyId, string role, int? deptId = null, int? teamId = null)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();
        var email = $"{role.ToLower()}{Interlocked.Increment(ref _counter)}@c{companyId}.test";
        var id = await identity.CreateUserAsync(new NewUserData(email, $"{role} {_counter}", role, companyId, deptId, teamId), Password, role);
        return new TestUser(id, email, role, companyId);
    }

    // ---------------------------------------------------------------- HTTP

    protected HttpClient Anonymous() => Factory.CreateClient();

    protected async Task<HttpClient> As(TestUser user)
    {
        var client = Factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(user.Email, Password));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var auth = await login.ReadAsync<AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        return client;
    }

    protected sealed record Upload(string Title = "Финансовый отчёт", string FileName = "report.pdf", string ContentType = "application/pdf",
        byte[]? Content = null, DistributionType Distribution = DistributionType.SelectedUsers, int[]? UserIds = null,
        string[]? Roles = null, int? DepartmentId = null, int? TeamId = null,
        DocumentCategory Category = DocumentCategory.Financial, ConfidentialityLevel Confidentiality = ConfidentialityLevel.Confidential);

    protected Task<HttpResponseMessage> UploadAsync(HttpClient client, Upload u)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(u.Content ?? PdfBytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(u.ContentType);
        form.Add(file, "File", u.FileName);
        form.Add(new StringContent(u.Title), "Title");
        form.Add(new StringContent(u.Category.ToString()), "Category");
        form.Add(new StringContent(u.Confidentiality.ToString()), "Confidentiality");
        form.Add(new StringContent(u.Distribution.ToString()), "Distribution");
        foreach (var id in u.UserIds ?? []) form.Add(new StringContent(id.ToString()), "UserIds");
        foreach (var r in u.Roles ?? []) form.Add(new StringContent(r), "Roles");
        if (u.DepartmentId is { } d) form.Add(new StringContent(d.ToString()), "DepartmentId");
        if (u.TeamId is { } t) form.Add(new StringContent(t.ToString()), "TeamId");
        return client.PostAsync("/api/documents", form);
    }

    protected async Task<DocumentDetailsDto> SendAsync(HttpClient client, Upload u)
    {
        var r = await UploadAsync(client, u);
        Assert.True(r.StatusCode == HttpStatusCode.Created, $"Ожидался 201, получен {(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
        return (await r.ReadAsync<DocumentDetailsDto>())!;
    }

    protected static async Task<HttpStatusCode> StatusOf(Task<HttpResponseMessage> request) => (await request).StatusCode;

    protected async Task<PagedResult> ListAsync(HttpClient c, string path)
    {
        var r = await c.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return (await r.ReadAsync<PagedResult>())!;
    }

    protected sealed record PagedResult(List<DocumentSummaryDto> Items, int Page, int PageSize, int TotalCount)
    {
        public bool Contains(int id) => Items.Any(i => i.Id == id);
    }

    protected async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
}
