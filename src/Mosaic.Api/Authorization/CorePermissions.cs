using Mosaic.Domain.Authorization;

namespace Mosaic.Api.Authorization;

// No key for user administration (even listing users), editing roles or wiping the database, so no role can grant them.
public static class CorePermissions
{
    public const string ViewProjectsKey = "core.projects.view";
    public static readonly Permission ViewProjects = new(ViewProjectsKey);
    public const string ManageProjectsKey = "core.projects.manage";
    public static readonly Permission ManageProjects = new(ManageProjectsKey);

    public const string ViewServersKey = "core.servers.view";
    public static readonly Permission ViewServers = new(ViewServersKey);
    public const string ManageServersKey = "core.servers.manage";
    public static readonly Permission ManageServers = new(ManageServersKey);

    public const string ViewAppsKey = "core.apps.view";
    public static readonly Permission ViewApps = new(ViewAppsKey);
    public const string ManageAppsKey = "core.apps.manage";
    public static readonly Permission ManageApps = new(ManageAppsKey);

    // Provision creates an app on a server and Deploy only touches one that exists, so a role can grant deploying alone.
    public const string ProvisionKey = "core.apps.provision";
    public static readonly Permission Provision = new(ProvisionKey);
    public const string DeployKey = "core.apps.deploy";
    public static readonly Permission Deploy = new(DeployKey);
    public const string PlaceDeploymentLockKey = "core.apps.lock";
    public static readonly Permission PlaceDeploymentLock = new(PlaceDeploymentLockKey);

    public const string ViewSecretsKey = "core.secrets.view";
    public static readonly Permission ViewSecrets = new(ViewSecretsKey);

    public const string ViewSystemKey = "core.system.view";
    public static readonly Permission ViewSystem = new(ViewSystemKey);
    public const string ManageSystemKey = "core.system.manage";
    public static readonly Permission ManageSystem = new(ManageSystemKey);
    public const string ManageIntegrationsKey = "core.integrations.manage";
    public static readonly Permission ManageIntegrations = new(ManageIntegrationsKey);

    public const string ViewAuditKey = "core.audit.view";
    public static readonly Permission ViewAudit = new(ViewAuditKey);

    public static IReadOnlyList<Permission> All { get; } =
    [
        ViewProjects, ManageProjects,
        ViewServers, ManageServers,
        ViewApps, ManageApps, Provision, Deploy, PlaceDeploymentLock,
        ViewSecrets,
        ViewSystem, ManageSystem, ManageIntegrations,
        ViewAudit,
    ];
}
