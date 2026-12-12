namespace Mosaic.Api.Secrets;

// a stored value: format byte, key id, nonce, ciphertext, tag
internal static class SecretLayout
{
    // a later layout gets its own number, so reading can tell which layout a stored value has
    public const byte Format = 0x01;

    private const int FormatBytes = 1;

    private const int KeyIdBytes = MasterKey.IdBytes;

    // the only nonce size .NET's AES-GCM accepts
    private const int NonceBytes = 12;

    // the longest tag AES-GCM allows, shorter tags are easier to forge
    public const int TagBytes = 16;

    private const int KeyIdStart = FormatBytes;

    private const int NonceStart = KeyIdStart + KeyIdBytes;

    private const int CiphertextStart = NonceStart + NonceBytes;

    public const int Overhead = FormatBytes + KeyIdBytes + NonceBytes + TagBytes;

    // the format byte and the key id
    public static Span<byte> Header(Span<byte> value) => value[..NonceStart];

    public static Span<byte> KeyId(Span<byte> value) => value[KeyIdStart..NonceStart];

    public static Span<byte> Nonce(Span<byte> value) => value[NonceStart..CiphertextStart];

    // the ciphertext is as long as the plain bytes, so the tag is found from the end
    public static Span<byte> Ciphertext(Span<byte> value) => value[CiphertextStart..^TagBytes];

    public static Span<byte> Tag(Span<byte> value) => value[^TagBytes..];
}
