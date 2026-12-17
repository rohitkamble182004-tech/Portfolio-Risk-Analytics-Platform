namespace PortfolioRisk.Application.Authorization;

public static class PermissionConstants
{
    public const string OrganizationRead = "organization.read";
    public const string OrganizationManage = "organization.manage";
    public const string UsersRead = "users.read";
    public const string UsersManage = "users.manage";
    public const string RolesRead = "roles.read";
    public const string RolesManage = "roles.manage";
    public const string PortfolioRead = "portfolio.read";
    public const string PortfolioWrite = "portfolio.write";
    public const string PortfolioDelete = "portfolio.delete";
    public const string RiskCalculate = "risk.calculate";
    public const string SimulationRun = "simulation.run";
    public const string RiskLimitsRead = "risklimits.read";
    public const string RiskLimitsManage = "risklimits.manage";
    public const string AuditRead = "audit.read";
    public const string RecommendationsRead = "recommendations.read";

    public static readonly IReadOnlyList<string> All =
    [
        OrganizationRead,
        OrganizationManage,
        UsersRead,
        UsersManage,
        RolesRead,
        RolesManage,
        PortfolioRead,
        PortfolioWrite,
        PortfolioDelete,
        RiskCalculate,
        SimulationRun,
        RiskLimitsRead,
        RiskLimitsManage,
        AuditRead,
        RecommendationsRead,
    ];
}

public static class RoleNames
{
    public const string OrganizationOwner = "OrganizationOwner";
    public const string OrganizationAdmin = "OrganizationAdmin";
    public const string Member = "Member";
    public const string Auditor = "Auditor";
}
