namespace CompanyDocs.Domain.Rules;

/// <summary>Правила управления компанией, структурой и сотрудниками.</summary>
public static class OrganizationPolicy
{
    static bool IsTop(string role) => role is SystemRoles.SuperAdmin or SystemRoles.Director or SystemRoles.DeputyDirector;

    public static bool CanEditCompany(Actor a) => a.Role is SystemRoles.SuperAdmin or SystemRoles.Director;

    public static bool CanCreateCompany(Actor a) => a.Role == SystemRoles.SuperAdmin;

    public static bool CanManageDepartments(Actor a) => IsTop(a.Role);

    public static bool CanManageTeams(Actor a, int departmentId) =>
        IsTop(a.Role) || (a.Role == SystemRoles.DepartmentHead && a.DepartmentId == departmentId);

    public static bool CanManageEmployees(Actor a) =>
        a.Role is SystemRoles.SuperAdmin or SystemRoles.Director or SystemRoles.DeputyDirector or SystemRoles.HRManager;

    /// <summary>
    /// Назначить можно только роль строго ниже своей; SuperAdmin через API не назначается никому.
    /// Поэтому никто не может повысить себя до Director или SuperAdmin.
    /// </summary>
    public static bool CanAssignRole(Actor a, string newRole) =>
        CanManageEmployees(a)
        && SystemRoles.IsValid(newRole)
        && newRole != SystemRoles.SuperAdmin
        && SystemRoles.Rank(a.Role) > SystemRoles.Rank(newRole);

    /// <summary>Управлять можно только другими сотрудниками, которые ниже по рангу.</summary>
    public static bool CanManageUser(Actor a, int targetUserId, string targetRole) =>
        CanManageEmployees(a) && a.UserId != targetUserId && SystemRoles.Rank(a.Role) > SystemRoles.Rank(targetRole);
}
