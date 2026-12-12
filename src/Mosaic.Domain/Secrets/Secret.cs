using Mosaic.Domain.Common;

namespace Mosaic.Domain.Secrets;

// one sealed value; whoever owns a secret points at its row, never the other way round
public sealed class Secret : Entity
{
    public const int KeyIdBytes = 8;

    private Secret()
    {
    }

    // computed by the database from the value, so it is null until the row is saved
    public byte[] KeyId { get; private set; } = null!;

    public byte[] Value { get; private set; } = null!;

    // the id comes from the caller, because the value is sealed for it before the row exists
    public static Secret Create(Guid id, byte[] value, DateTimeOffset now) => new()
    {
        Id = id,
        Value = value,
        CreatedAt = now,
    };
}
