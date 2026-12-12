using Mosaic.Domain.Common;

namespace Mosaic.Domain.Secrets;

// the installation's canary: a known value sealed under the master key, opened at every start to prove the key
public sealed class EncryptionState : Timestamped
{
    // every start that writes a canary uses this key, so two starts at once leave one row
    public const int SingleRowId = 1;

    private EncryptionState()
    {
    }

    public int Id { get; private set; }

    public byte[] Canary { get; private set; } = null!;

    // cut out of the canary by the database, so a query can read which key sealed it
    public byte[] CanaryKeyId { get; private set; } = null!;
}
