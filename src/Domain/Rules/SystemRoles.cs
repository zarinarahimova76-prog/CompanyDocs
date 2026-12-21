namespace CompanyDocs.Domain.Rules;

/// <summary>Роли системы и их ранг. Роль определяет полномочия, но не даёт доступа к чужим документам.</summary>
public static class SystemRoles
{
    public const string SuperAdmin = nameof(SuperAdmin);
    public const string Director = nameof(Director);
    public const string DeputyDirector = nameof(DeputyDirector);
    public const string DepartmentHead = nameof(DepartmentHead);
    public const string TeamLead = nameof(TeamLead);
    public const string Accountant = nameof(Accountant);
    public const string HRManager = nameof(HRManager);
    public const string Employee = nameof(Employee);

    public static readonly IReadOnlyList<string> All =
        [SuperAdmin, Director, DeputyDirector, DepartmentHead, TeamLead, Accountant, HRManager, Employee];

    public static bool IsValid(string? role) => role is not null && All.Contains(role);

    /// <summary>Чем больше ранг, тем выше положение в иерархии.</summary>
    public static int Rank(string role) => role switch
    {
        SuperAdmin => 100,
        Director => 90,
        DeputyDirector => 80,
        DepartmentHead => 60,
        HRManager => 50,
        TeamLead => 40,
        Accountant => 30,
        _ => 10,
    };

    /// <summary>Руководство: сюда могут писать сотрудники любого отдела.</summary>
    public static bool IsManagement(string role) => role is Director or DeputyDirector or DepartmentHead;
}
