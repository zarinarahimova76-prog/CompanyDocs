using System.Security.Cryptography;
using System.Text;
using CompanyDocs.Application.Abstractions;
using CompanyDocs.Domain.Rules;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyDocs.Application.Common;

public class PageQuery
{
    int _page = 1, _size = 20;
    public int Page { get => _page; set => _page = Math.Max(1, value); }
    public int PageSize { get => _size; set => _size = Math.Clamp(value, 1, 100); }
    /// <summary>Поле сортировки (допустимые значения зависят от списка).</summary>
    public string? SortBy { get; set; }
    public bool Desc { get; set; } = true;
    public int Skip => (Page - 1) * PageSize;
}

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => (int)Math.Ceiling(TotalCount / (double)PageSize);
}

/// <summary>Пользователь вместе с единственной ролью.</summary>
public sealed record UserView
{
    public int Id { get; init; }
    public int CompanyId { get; init; }
    public int? DepartmentId { get; init; }
    public int? TeamId { get; init; }
    public string FullName { get; init; } = "";
    public string Email { get; init; } = "";
    public string? Position { get; init; }
    public bool IsBlocked { get; init; }
    public string Role { get; init; } = "";
}

public static class UserQueries
{
    public static IQueryable<UserView> WithRole(this IAppDbContext db) =>
        from u in db.Users
        join ur in db.UserRoles on u.Id equals ur.UserId
        join r in db.Roles on ur.RoleId equals r.Id
        // Инициализатор свойств (а не конструктор), чтобы EF мог дальше фильтровать и сортировать запрос.
        select new UserView
        {
            Id = u.Id, CompanyId = u.CompanyId, DepartmentId = u.DepartmentId, TeamId = u.TeamId, FullName = u.FullName,
            Email = u.Email!, Position = u.Position, IsBlocked = u.IsBlocked, Role = r.Name!,
        };
}

public interface IActorProvider
{
    /// <summary>Текущий пользователь. Роль, отдел и команда всегда берутся из БД, а не из токена.</summary>
    Task<Actor> GetActorAsync(CancellationToken ct = default);
}

public sealed class ActorProvider(IAppDbContext db, ICurrentUser current) : IActorProvider
{
    public async Task<Actor> GetActorAsync(CancellationToken ct = default)
    {
        var id = current.UserId ?? throw new UnauthorizedException();
        var u = await db.WithRole().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (u is null || u.IsBlocked) throw new UnauthorizedException("Учётная запись недоступна.");
        return new Actor(u.Id, u.CompanyId, u.Role, u.DepartmentId, u.TeamId);
    }
}

/// <summary>Запускает FluentValidation и бросает ValidationException (-> 400 ProblemDetails).</summary>
public sealed class RequestValidator(IServiceProvider sp)
{
    public async Task ValidateAsync<T>(T request, CancellationToken ct = default)
    {
        var validator = sp.GetService<IValidator<T>>();
        if (validator is not null) await validator.ValidateAndThrowAsync(request, ct);
    }
}

public static class TokenGenerator
{
    public static string NewToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)).Replace('+', '-').Replace('/', '_').TrimEnd('=');

    public static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
