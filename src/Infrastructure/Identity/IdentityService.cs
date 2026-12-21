using CompanyDocs.Application.Abstractions;
using CompanyDocs.Application.Common;
using CompanyDocs.Domain.Entities;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Identity;

namespace CompanyDocs.Infrastructure.Identity;

public sealed class IdentityService(UserManager<ApplicationUser> users) : IIdentityService
{
    public async Task<int> CreateUserAsync(NewUserData data, string password, string role, CancellationToken ct = default)
    {
        var user = new ApplicationUser
        {
            UserName = data.Email, Email = data.Email, EmailConfirmed = true, FullName = data.FullName,
            Position = data.Position, CompanyId = data.CompanyId, DepartmentId = data.DepartmentId, TeamId = data.TeamId,
        };
        var created = await users.CreateAsync(user, password);
        if (!created.Succeeded)
        {
            if (created.Errors.Any(e => e.Code is "DuplicateUserName" or "DuplicateEmail"))
                throw new ConflictException("Пользователь с таким email уже существует.");
            throw new ValidationException(created.Errors.Select(e =>
                new ValidationFailure(e.Code.StartsWith("Password") ? "Password" : "Email", e.Description)));
        }
        var inRole = await users.AddToRoleAsync(user, role);
        if (!inRole.Succeeded)
        {
            await users.DeleteAsync(user);
            throw new InvalidOperationException("Не удалось назначить роль: " + string.Join("; ", inRole.Errors.Select(e => e.Description)));
        }
        return user.Id;
    }

    public async Task<CredentialResult> CheckCredentialsAsync(string email, string password, CancellationToken ct = default)
    {
        var user = await users.FindByEmailAsync(email);
        if (user is null) return new CredentialResult(CredentialStatus.Invalid, null);
        if (await users.IsLockedOutAsync(user)) return new CredentialResult(CredentialStatus.LockedOut, null);

        if (!await users.CheckPasswordAsync(user, password))
        {
            await users.AccessFailedAsync(user);
            return new CredentialResult(await users.IsLockedOutAsync(user) ? CredentialStatus.LockedOut : CredentialStatus.Invalid, null);
        }
        await users.ResetAccessFailedCountAsync(user);
        return user.IsBlocked
            ? new CredentialResult(CredentialStatus.Blocked, null)
            : new CredentialResult(CredentialStatus.Success, user.Id);
    }

    public async Task SetRoleAsync(int userId, string role, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId.ToString()) ?? throw new NotFoundException("Сотрудник не найден.");
        var current = await users.GetRolesAsync(user);
        var removed = await users.RemoveFromRolesAsync(user, current);
        var added = removed.Succeeded ? await users.AddToRoleAsync(user, role) : removed;
        if (!added.Succeeded) throw new InvalidOperationException("Не удалось изменить роль.");
        await users.UpdateSecurityStampAsync(user); // выданные ранее access-токены перестают действовать
    }

    public async Task SetBlockedAsync(int userId, bool blocked, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId.ToString()) ?? throw new NotFoundException("Сотрудник не найден.");
        user.IsBlocked = blocked;
        var r = await users.UpdateAsync(user);
        if (!r.Succeeded) throw new InvalidOperationException("Не удалось обновить пользователя.");
        await users.UpdateSecurityStampAsync(user);
    }

    public async Task<string> GetSecurityStampAsync(int userId, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId.ToString()) ?? throw new NotFoundException("Сотрудник не найден.");
        return await users.GetSecurityStampAsync(user) ?? "";
    }
}
