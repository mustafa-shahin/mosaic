using Mosaic.Domain.Secrets;
using Mosaic.Persistence;

namespace Mosaic.Api.Secrets;

// the only code that seals plain bytes into a row of secrets
public sealed class SecretStore(ManagementDbContext database, SecretCipher cipher)
{
    // added and not saved, so the caller saves the secret, its owner and the audit row in one save
    public Secret Create(ReadOnlySpan<byte> plain, DateTimeOffset now)
    {
        var id = Guid.CreateVersion7();
        var value = cipher.Seal(plain, id.ToByteArray(bigEndian: true));
        var secret = Secret.Create(id, value, now);

        database.Secrets.Add(secret);

        return secret;
    }
}
