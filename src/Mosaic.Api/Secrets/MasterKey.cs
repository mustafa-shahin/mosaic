using System.Security.Cryptography;
using Mosaic.Domain.Secrets;

namespace Mosaic.Api.Secrets;

public sealed class MasterKey
{
    public const string Setting = "Encryption:Key";

    private const int AesKeyBytes = 32;

    // as long as the AES key made from it, so a short word typed in as the key is refused
    private const int MinimumBytes = AesKeyBytes;

    internal const int IdBytes = Secret.KeyIdBytes;

    // never changed: every stored value carries an id and a key made from these labels; u8 makes the
    // compiler turn each label into UTF-8 bytes once, when it builds the DLL, so HKDF receives bytes directly
    private static ReadOnlySpan<byte> AesKeyLabel => "mosaic.secrets.aes-256-gcm"u8;

    // a label of its own, because with the AES key's label these 8 bytes would be the AES key's first 8
    private static ReadOnlySpan<byte> IdLabel => "mosaic.master-key.id"u8;

    private MasterKey(byte[] aesKey, byte[] id)
    {
        AesKey = aesKey;
        Id = id;
    }

    internal byte[] AesKey { get; }

    // stored in front of each encrypted value, so reading can tell which key made it before it decrypts,
    // for example the old or the new key during a key change
    internal byte[] Id { get; }

    public static MasterKey Read(IConfiguration configuration)
    {
        var configured = configuration[Setting];

        if (string.IsNullOrWhiteSpace(configured))
        {
            throw Refuse("is not configured");
        }

        byte[] bytes;

        try
        {
            bytes = Convert.FromBase64String(configured);
        }
        catch (FormatException)
        {
            throw Refuse("is not base64");
        }

        if (bytes.Length < MinimumBytes)
        {
            throw Refuse($"is only {bytes.Length} bytes");
        }

        var allSameValue = bytes.Distinct().Count() == 1;
        if (allSameValue)
        {
            throw Refuse("contains all the same bytes");
        }

        try
        {
            var aesKey = new byte[AesKeyBytes];
            HKDF.DeriveKey(HashAlgorithmName.SHA256, bytes, aesKey, salt: [], info: AesKeyLabel);

            var id = new byte[IdBytes];
            HKDF.DeriveKey(HashAlgorithmName.SHA256, bytes, id, salt: [], info: IdLabel);

            // AesKey encrypts and decrypts the secrets and is never stored; Id goes in front of each encrypted value
            return new MasterKey(aesKey, id);
        }
        finally
        {
            // the decoded setting is the master key itself, so it is cleared once both values are made
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    // never the value itself, which would end up in the log of whoever starts the API
    private static InvalidOperationException Refuse(string reason) => new(
        $"{Setting} {reason}. It must be at least {MinimumBytes} random bytes in base64, such as the output of "
        + $"'openssl rand -base64 32'. On a developer's machine it is set with 'dotnet user-secrets set {Setting} <key>'.");
}
