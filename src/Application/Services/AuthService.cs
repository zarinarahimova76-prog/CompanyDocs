using CompanyDocs.Application.Abstractions;
using CompanyDocs.Application.Common;
using CompanyDocs.Application.Dtos;
using CompanyDocs.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CompanyDocs.Application.Services;

public interface IAuthService
{
    Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct = default);
    Task<AuthResponse> RefreshAsync(RefreshRequest request, CancellationToken ct = default);
    Task LogoutAsync(RefreshRequest request, CancellationToken ct = default);
    Task<UserDto> GetCurrentAsync(CancellationToken ct = default);
    Task<UserDto> AcceptInvitationAsync(AcceptInvitationRequest request, CancellationToken ct = default);
}

public sealed class AuthService(IAppDbContext db, IIdentityService identity, ITokenService tokens, ICurrentUser current,
    RequestValidator validator, TimeProvider clock) : IAuthService
{
    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        await validator.ValidateAsync(request, ct);
        var result = await identity.CheckCredentialsAsync(request.Email, request.Password, ct);
        switch (result.Status)
        {
            case CredentialStatus.LockedOut: throw new UnauthorizedException("Слишком много неудачных попыток. Повторите позже.");
            case CredentialStatus.Blocked: throw new UnauthorizedException("Учётная запись заблокирована.");
            case not CredentialStatus.Success: throw new UnauthorizedException("Неверный email или пароль.");
        }
        return (await IssueAsync(result.UserId!.Value, ct)).Response;
    }

    public async Task<AuthResponse> RefreshAsync(RefreshRequest request, CancellationToken ct = default)
    {
        await validator.ValidateAsync(request, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var hash = TokenGenerator.Hash(request.RefreshToken);
        var stored = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct)
                     ?? throw new UnauthorizedException("Недействительный refresh-токен.");

        if (stored.RevokedAt is not null)
        {
            // Повторное использование уже заменённого токена: считаем его украденным и закрываем все сессии.
            var active = await db.RefreshTokens.Where(t => t.UserId == stored.UserId && t.RevokedAt == null).ToListAsync(ct);
            foreach (var t in active) t.RevokedAt = now;
            await db.SaveChangesAsync(ct);
            throw new UnauthorizedException("Недействительный refresh-токен.");
        }
        if (stored.ExpiresAt <= now) throw new UnauthorizedException("Срок действия refresh-токена истёк.");

        var user = await db.WithRole().FirstOrDefaultAsync(u => u.Id == stored.UserId, ct);
        if (user is null || user.IsBlocked) throw new UnauthorizedException("Учётная запись недоступна.");

        var (response, newHash) = await IssueAsync(user.Id, ct, save: false);
        stored.RevokedAt = now;
        stored.ReplacedByTokenHash = newHash;
        await db.SaveChangesAsync(ct);
        return response;
    }

    public async Task LogoutAsync(RefreshRequest request, CancellationToken ct = default)
    {
        var userId = current.UserId ?? throw new UnauthorizedException();
        await validator.ValidateAsync(request, ct);
        var hash = TokenGenerator.Hash(request.RefreshToken);
        var stored = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash && t.UserId == userId, ct);
        if (stored is { RevokedAt: null })
        {
            stored.RevokedAt = clock.GetUtcNow().UtcDateTime;
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task<UserDto> GetCurrentAsync(CancellationToken ct = default)
    {
        var id = current.UserId ?? throw new UnauthorizedException();
        var user = await db.WithRole().FirstOrDefaultAsync(u => u.Id == id, ct);
        return user is null || user.IsBlocked ? throw new UnauthorizedException() : ToDto(user);
    }

    public async Task<UserDto> AcceptInvitationAsync(AcceptInvitationRequest request, CancellationToken ct = default)
    {
        await validator.ValidateAsync(request, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var hash = TokenGenerator.Hash(request.Token);
        var invitation = await db.Invitations.FirstOrDefaultAsync(i => i.TokenHash == hash, ct);
        if (invitation is null || invitation.AcceptedAt is not null || invitation.ExpiresAt <= now)
            throw new BadRequestException("Приглашение недействительно или истекло.");

        var id = await identity.CreateUserAsync(
            new NewUserData(invitation.Email, request.FullName.Trim(), null, invitation.CompanyId, invitation.DepartmentId, invitation.TeamId),
            request.Password, invitation.Role, ct);
        invitation.AcceptedAt = now;
        await db.SaveChangesAsync(ct);
        return ToDto((await db.WithRole().FirstAsync(u => u.Id == id, ct)));
    }

    async Task<(AuthResponse Response, string RefreshHash)> IssueAsync(int userId, CancellationToken ct, bool save = true)
    {
        var user = await db.WithRole().FirstAsync(u => u.Id == userId, ct);
        var stamp = await identity.GetSecurityStampAsync(userId, ct);
        var access = tokens.CreateAccessToken(user.Id, user.Email, user.Role, user.CompanyId, stamp);

        var raw = TokenGenerator.NewToken();
        var hash = TokenGenerator.Hash(raw);
        var expires = clock.GetUtcNow().UtcDateTime.Add(tokens.RefreshTokenLifetime);
        db.RefreshTokens.Add(new RefreshToken { UserId = userId, TokenHash = hash, ExpiresAt = expires, CreatedByIp = current.IpAddress });
        if (save) await db.SaveChangesAsync(ct);
        return (new AuthResponse(access.Token, access.ExpiresAt, raw, expires, ToDto(user)), hash);
    }

    internal static UserDto ToDto(UserView u) =>
        new(u.Id, u.Email, u.FullName, u.Position, u.Role, u.CompanyId, u.DepartmentId, u.TeamId, u.IsBlocked);
}
