using CompanyDocs.Domain.Enums;

namespace CompanyDocs.Domain.Rules;

/// <summary>Кто выполняет действие (данные всегда читаются из БД, не из токена).</summary>
public sealed record Actor(int UserId, int CompanyId, string Role, int? DepartmentId, int? TeamId);

/// <summary>Потенциальный получатель документа.</summary>
public sealed record RecipientInfo(int UserId, string Role, int? DepartmentId, int? TeamId);

public readonly record struct PolicyResult(bool Allowed, string? Reason = null)
{
    public static PolicyResult Ok { get; } = new(true);
    public static PolicyResult Deny(string reason) => new(false, reason);
}

/// <summary>
/// Единое место правил: кто и каким способом может распространять документы.
/// Роль даёт право ОТПРАВЛЯТЬ определённым способом, но не даёт права ЧИТАТЬ чужие документы.
/// </summary>
public static class DistributionPolicy
{
    static bool IsTop(string role) => role is SystemRoles.Director or SystemRoles.DeputyDirector;

    public static PolicyResult CanWorkWithDocuments(Actor a) =>
        a.Role == SystemRoles.SuperAdmin
            ? PolicyResult.Deny("Технический администратор не работает с документами компании.")
            : PolicyResult.Ok;

    public static PolicyResult CanDistribute(Actor a, DistributionType type, ConfidentialityLevel level)
    {
        var basic = CanWorkWithDocuments(a);
        if (!basic.Allowed) return basic;

        var allowedByRole = type switch
        {
            DistributionType.SelectedUsers or DistributionType.SelectedRoles => true,
            DistributionType.Department => IsTop(a.Role) || a.Role is SystemRoles.HRManager or SystemRoles.DepartmentHead,
            DistributionType.Team => IsTop(a.Role) || a.Role is SystemRoles.DepartmentHead or SystemRoles.TeamLead,
            DistributionType.EntireCompany => IsTop(a.Role) || a.Role is SystemRoles.HRManager or SystemRoles.DepartmentHead,
            _ => false,
        };
        if (!allowedByRole)
            return PolicyResult.Deny($"Роль {a.Role} не может использовать способ распространения {type}.");

        var broad = type is DistributionType.Department or DistributionType.Team or DistributionType.EntireCompany;
        if (broad && level == ConfidentialityLevel.HighlyConfidential && !IsTop(a.Role))
            return PolicyResult.Deny("Строго конфиденциальный документ нельзя рассылать массово: выберите конкретных людей или роли.");
        if (type == DistributionType.EntireCompany && !IsTop(a.Role) && level != ConfidentialityLevel.Internal)
            return PolicyResult.Deny("Конфиденциальные документы всей компании может отправлять только руководство.");
        return PolicyResult.Ok;
    }

    public static PolicyResult CanTargetRoles(Actor a, IEnumerable<string> roles)
    {
        if (IsTop(a.Role) || a.Role == SystemRoles.HRManager) return PolicyResult.Ok;
        var forbidden = roles.FirstOrDefault(r => r is not (SystemRoles.Director or SystemRoles.DeputyDirector));
        return forbidden is null
            ? PolicyResult.Ok
            : PolicyResult.Deny($"Роль {a.Role} может адресовать документ по ролям только Director и DeputyDirector, а не {forbidden}.");
    }

    public static PolicyResult CanTargetDepartment(Actor a, int departmentId) =>
        IsTop(a.Role) || a.Role == SystemRoles.HRManager || (a.Role == SystemRoles.DepartmentHead && a.DepartmentId == departmentId)
            ? PolicyResult.Ok
            : PolicyResult.Deny("Нельзя отправить документ в чужой отдел.");

    public static PolicyResult CanTargetTeam(Actor a, int teamId, int teamDepartmentId) =>
        IsTop(a.Role)
        || (a.Role == SystemRoles.DepartmentHead && a.DepartmentId == teamDepartmentId)
        || (a.Role == SystemRoles.TeamLead && a.TeamId == teamId)
            ? PolicyResult.Ok
            : PolicyResult.Deny("Нельзя отправить документ в чужую команду.");

    public static PolicyResult CanSendToUser(Actor a, RecipientInfo r)
    {
        if (IsTop(a.Role) || a.Role == SystemRoles.HRManager) return PolicyResult.Ok;
        if (SystemRoles.IsManagement(r.Role)) return PolicyResult.Ok; // обращение «наверх»

        var allowed = a.Role switch
        {
            SystemRoles.DepartmentHead => a.DepartmentId is not null && r.DepartmentId == a.DepartmentId,
            SystemRoles.TeamLead => a.TeamId is not null && r.TeamId == a.TeamId,
            _ => a.DepartmentId is not null && r.DepartmentId == a.DepartmentId, // Employee, Accountant
        };
        return allowed
            ? PolicyResult.Ok
            : PolicyResult.Deny("Политика доступа не позволяет отправлять документы этому сотруднику.");
    }
}
