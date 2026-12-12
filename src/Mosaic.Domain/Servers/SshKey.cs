using Mosaic.Domain.Common;

namespace Mosaic.Domain.Servers;

// a login key that Mosaic made; its private half is a row in secrets
public sealed class SshKey : Entity
{
    public const int NameMaxLength = 100;

    private SshKey()
    {
    }

    public string Name { get; private set; } = null!;

    // computed by the database as lower(name), so it is null until the row is saved
    public string LowerName { get; private set; } = null!;

    public string Algorithm { get; private set; } = null!;

    public string PublicKey { get; private set; } = null!;

    public string Fingerprint { get; private set; } = null!;

    public Guid PrivateKeySecretId { get; private set; }

    // the id comes from the caller, because the public line names it before the row exists
    public static SshKey Create(
        Guid id,
        string name,
        string algorithm,
        string publicKey,
        string fingerprint,
        Guid privateKeySecretId,
        DateTimeOffset now) => new()
        {
            Id = id,
            Name = name,
            Algorithm = algorithm,
            PublicKey = publicKey,
            Fingerprint = fingerprint,
            PrivateKeySecretId = privateKeySecretId,
            CreatedAt = now,
        };
}
