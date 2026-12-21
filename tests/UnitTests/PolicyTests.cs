using CompanyDocs.Domain.Enums;
using CompanyDocs.Domain.Rules;

namespace CompanyDocs.UnitTests;

public class DistributionPolicyTests
{
    static Actor A(string role, int? dept = 1, int? team = null) => new(1, 1, role, dept, team);

    [Theory]
    [InlineData(SystemRoles.Director, DistributionType.EntireCompany, ConfidentialityLevel.HighlyConfidential, true)]
    [InlineData(SystemRoles.DeputyDirector, DistributionType.EntireCompany, ConfidentialityLevel.Confidential, true)]
    [InlineData(SystemRoles.Employee, DistributionType.EntireCompany, ConfidentialityLevel.Internal, false)]
    [InlineData(SystemRoles.Accountant, DistributionType.EntireCompany, ConfidentialityLevel.Internal, false)]
    [InlineData(SystemRoles.Employee, DistributionType.Department, ConfidentialityLevel.Internal, false)]
    [InlineData(SystemRoles.Employee, DistributionType.Team, ConfidentialityLevel.Internal, false)]
    [InlineData(SystemRoles.Employee, DistributionType.SelectedUsers, ConfidentialityLevel.HighlyConfidential, true)]
    [InlineData(SystemRoles.Accountant, DistributionType.SelectedRoles, ConfidentialityLevel.Confidential, true)]
    [InlineData(SystemRoles.DepartmentHead, DistributionType.EntireCompany, ConfidentialityLevel.Internal, true)]
    [InlineData(SystemRoles.DepartmentHead, DistributionType.EntireCompany, ConfidentialityLevel.Confidential, false)]
    [InlineData(SystemRoles.DepartmentHead, DistributionType.Department, ConfidentialityLevel.HighlyConfidential, false)]
    [InlineData(SystemRoles.TeamLead, DistributionType.Team, ConfidentialityLevel.Confidential, true)]
    [InlineData(SystemRoles.TeamLead, DistributionType.Department, ConfidentialityLevel.Internal, false)]
    [InlineData(SystemRoles.HRManager, DistributionType.EntireCompany, ConfidentialityLevel.Internal, true)]
    [InlineData(SystemRoles.SuperAdmin, DistributionType.SelectedUsers, ConfidentialityLevel.Internal, false)]
    public void CanDistribute_matrix(string role, DistributionType type, ConfidentialityLevel level, bool expected) =>
        Assert.Equal(expected, DistributionPolicy.CanDistribute(A(role), type, level).Allowed);

    [Fact]
    public void Denied_result_carries_reason() =>
        Assert.False(string.IsNullOrWhiteSpace(
            DistributionPolicy.CanDistribute(A(SystemRoles.Employee), DistributionType.EntireCompany, ConfidentialityLevel.Internal).Reason));

    [Fact]
    public void Accountant_can_send_to_director_and_deputy_in_other_department()
    {
        var accountant = A(SystemRoles.Accountant, dept: 1);
        Assert.True(DistributionPolicy.CanSendToUser(accountant, new RecipientInfo(2, SystemRoles.Director, null, null)).Allowed);
        Assert.True(DistributionPolicy.CanSendToUser(accountant, new RecipientInfo(3, SystemRoles.DeputyDirector, null, null)).Allowed);
    }

    [Fact]
    public void Employee_can_send_inside_own_department_only()
    {
        var emp = A(SystemRoles.Employee, dept: 1);
        Assert.True(DistributionPolicy.CanSendToUser(emp, new RecipientInfo(2, SystemRoles.Employee, 1, null)).Allowed);
        Assert.False(DistributionPolicy.CanSendToUser(emp, new RecipientInfo(3, SystemRoles.Employee, 2, null)).Allowed);
        Assert.False(DistributionPolicy.CanSendToUser(A(SystemRoles.Employee, dept: null), new RecipientInfo(3, SystemRoles.Employee, null, null)).Allowed);
    }

    [Fact]
    public void TeamLead_can_send_to_own_team_members_only()
    {
        var lead = A(SystemRoles.TeamLead, dept: 1, team: 10);
        Assert.True(DistributionPolicy.CanSendToUser(lead, new RecipientInfo(2, SystemRoles.Employee, 1, 10)).Allowed);
        Assert.False(DistributionPolicy.CanSendToUser(lead, new RecipientInfo(3, SystemRoles.Employee, 1, 11)).Allowed);
    }

    [Fact]
    public void Low_roles_may_only_target_management_roles()
    {
        var acc = A(SystemRoles.Accountant);
        Assert.True(DistributionPolicy.CanTargetRoles(acc, [SystemRoles.Director, SystemRoles.DeputyDirector]).Allowed);
        Assert.False(DistributionPolicy.CanTargetRoles(acc, [SystemRoles.Employee]).Allowed);
        Assert.True(DistributionPolicy.CanTargetRoles(A(SystemRoles.Director), [SystemRoles.Employee]).Allowed);
    }

    [Fact]
    public void Department_and_team_targets_are_scoped()
    {
        Assert.True(DistributionPolicy.CanTargetDepartment(A(SystemRoles.DepartmentHead, dept: 1), 1).Allowed);
        Assert.False(DistributionPolicy.CanTargetDepartment(A(SystemRoles.DepartmentHead, dept: 1), 2).Allowed);
        Assert.True(DistributionPolicy.CanTargetDepartment(A(SystemRoles.Director), 2).Allowed);
        Assert.True(DistributionPolicy.CanTargetTeam(A(SystemRoles.TeamLead, 1, 10), 10, 1).Allowed);
        Assert.False(DistributionPolicy.CanTargetTeam(A(SystemRoles.TeamLead, 1, 10), 11, 1).Allowed);
        Assert.True(DistributionPolicy.CanTargetTeam(A(SystemRoles.DepartmentHead, 1), 11, 1).Allowed);
        Assert.False(DistributionPolicy.CanTargetTeam(A(SystemRoles.DepartmentHead, 1), 12, 2).Allowed);
    }
}

public class OrganizationPolicyTests
{
    static Actor A(string role, int id = 1) => new(id, 1, role, null, null);

    [Theory]
    [InlineData(SystemRoles.Director, SystemRoles.DeputyDirector, true)]
    [InlineData(SystemRoles.Director, SystemRoles.Director, false)]      // нельзя создать второго директора
    [InlineData(SystemRoles.Director, SystemRoles.SuperAdmin, false)]    // SuperAdmin не назначается через API
    [InlineData(SystemRoles.SuperAdmin, SystemRoles.Director, true)]
    [InlineData(SystemRoles.SuperAdmin, SystemRoles.SuperAdmin, false)]
    [InlineData(SystemRoles.DeputyDirector, SystemRoles.Director, false)]
    [InlineData(SystemRoles.HRManager, SystemRoles.Employee, true)]
    [InlineData(SystemRoles.HRManager, SystemRoles.DepartmentHead, false)]
    [InlineData(SystemRoles.Employee, SystemRoles.Employee, false)]      // нет права управлять сотрудниками
    [InlineData(SystemRoles.TeamLead, SystemRoles.Employee, false)]
    public void CanAssignRole(string actor, string role, bool expected) =>
        Assert.Equal(expected, OrganizationPolicy.CanAssignRole(A(actor), role));

    [Fact]
    public void Cannot_assign_unknown_role() => Assert.False(OrganizationPolicy.CanAssignRole(A(SystemRoles.Director), "Hacker"));

    [Fact]
    public void Cannot_manage_self_or_equal_or_higher()
    {
        Assert.False(OrganizationPolicy.CanManageUser(A(SystemRoles.Director, 1), 1, SystemRoles.Director));
        Assert.False(OrganizationPolicy.CanManageUser(A(SystemRoles.DeputyDirector, 1), 2, SystemRoles.Director));
        Assert.False(OrganizationPolicy.CanManageUser(A(SystemRoles.HRManager, 1), 2, SystemRoles.HRManager));
        Assert.True(OrganizationPolicy.CanManageUser(A(SystemRoles.Director, 1), 2, SystemRoles.Employee));
    }

    [Fact]
    public void Company_and_structure_rights()
    {
        Assert.True(OrganizationPolicy.CanEditCompany(A(SystemRoles.Director)));
        Assert.False(OrganizationPolicy.CanEditCompany(A(SystemRoles.DeputyDirector)));
        Assert.True(OrganizationPolicy.CanCreateCompany(A(SystemRoles.SuperAdmin)));
        Assert.False(OrganizationPolicy.CanCreateCompany(A(SystemRoles.Director)));
        Assert.True(OrganizationPolicy.CanManageDepartments(A(SystemRoles.DeputyDirector)));
        Assert.False(OrganizationPolicy.CanManageDepartments(A(SystemRoles.Employee)));
        Assert.True(OrganizationPolicy.CanManageTeams(new Actor(1, 1, SystemRoles.DepartmentHead, 5, null), 5));
        Assert.False(OrganizationPolicy.CanManageTeams(new Actor(1, 1, SystemRoles.DepartmentHead, 5, null), 6));
    }

    [Fact]
    public void Ranks_are_strictly_ordered_for_hierarchy()
    {
        var order = new[] { SystemRoles.SuperAdmin, SystemRoles.Director, SystemRoles.DeputyDirector, SystemRoles.DepartmentHead,
            SystemRoles.HRManager, SystemRoles.TeamLead, SystemRoles.Accountant, SystemRoles.Employee };
        for (var i = 0; i < order.Length - 1; i++)
            Assert.True(SystemRoles.Rank(order[i]) > SystemRoles.Rank(order[i + 1]), $"{order[i]} должен быть выше {order[i + 1]}");
    }
}
