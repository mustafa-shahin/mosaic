using System.Security.Cryptography;

namespace Mosaic.Api.Secrets;

public sealed class SecretCipher(MasterKey masterKey)
{
    // boundTo is what the value belongs to, such as its secret's id, so a value copied to another row does not open
    public byte[] Seal(ReadOnlySpan<byte> plain, ReadOnlySpan<byte> boundTo)
    {
        var value = new byte[SecretLayout.Overhead + plain.Length];

        value[0] = SecretLayout.Format;
        masterKey.Id.CopyTo(SecretLayout.KeyId(value));
        RandomNumberGenerator.Fill(SecretLayout.Nonce(value));

        // one per call, an instance keeps one OpenSSL state on Linux that two requests at once would mix
        using var aes = new AesGcm(masterKey.AesKey, SecretLayout.TagBytes);

        aes.Encrypt(
            nonce: SecretLayout.Nonce(value),
            plaintext: plain,
            ciphertext: SecretLayout.Ciphertext(value),
            tag: SecretLayout.Tag(value),
            associatedData: AssociatedData(value, boundTo));

        return value;
    }

    public byte[] Open(byte[] value, ReadOnlySpan<byte> boundTo)
    {
        // a shorter value would make the windows below throw an error that names no cause
        if (value.Length < SecretLayout.Overhead)
        {
            throw Refuse($"is only {value.Length} bytes, and every sealed value has at least {SecretLayout.Overhead}");
        }

        if (value[0] != SecretLayout.Format)
        {
            throw Refuse($"has the format 0x{value[0]:X2}, and this version reads only 0x{SecretLayout.Format:X2}");
        }

        // a key id says nothing about its key, so the message may name both
        if (!masterKey.Id.SequenceEqual(SecretLayout.KeyId(value)))
        {
            throw Refuse($"has the key id {Convert.ToHexString(SecretLayout.KeyId(value))}, "
                + $"and the key in {MasterKey.Setting} has the id {Convert.ToHexString(masterKey.Id)}");
        }

        var plain = new byte[SecretLayout.Ciphertext(value).Length];

        using var aes = new AesGcm(masterKey.AesKey, SecretLayout.TagBytes);

        // Decrypt throws when the tag does not match, so a changed value never comes back as a secret
        aes.Decrypt(
            nonce: SecretLayout.Nonce(value),
            ciphertext: SecretLayout.Ciphertext(value),
            tag: SecretLayout.Tag(value),
            plaintext: plain,
            associatedData: AssociatedData(value, boundTo));

        return plain;
    }

    // the header as stored, so a changed format byte or key id also fails the tag
    private static byte[] AssociatedData(Span<byte> value, ReadOnlySpan<byte> boundTo) =>
        [.. SecretLayout.Header(value), .. boundTo];

    // Decrypt's tag failure derives from it too, so a caller catches every refusal with one type
    private static CryptographicException Refuse(string reason) => new($"A stored value {reason}.");
}
