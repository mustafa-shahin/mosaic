namespace Mosaic.Contracts.Auditing;

// an audit row saves these values as fact names in its details column, so never change a value later:
// rows saved before the change keep the old name, and the screen finds no text for it
public static class AuditDetailNames
{
    public const string Fingerprint = "core.ssh_key.fingerprint";
    public const string Permission = "core.access.permission";
    public const string Request = "core.access.request";
}
