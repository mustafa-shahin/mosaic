using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Mosaic.Api.Secrets;

namespace Mosaic.Api.Tests.Secrets;

public sealed class SecretCipherTests
{
    private static readonly MasterKey Key = KeyFrom(ApiFactory.EncryptionKey);

    private static readonly byte[] Hello = "hello"u8.ToArray();

    [Fact]
    public void AValue_StartsWithTheFormatAndTheKeyId()
    {
        var value = new SecretCipher(Key).Seal(Hello, SecretId());

        Assert.Equal(SecretLayout.Format, value[0]);
        Assert.Equal(Key.Id, SecretLayout.KeyId(value).ToArray());
    }

    [Fact]
    public void AValue_IsTheOverheadLongerThanThePlainBytes()
    {
        var value = new SecretCipher(Key).Seal(Hello, SecretId());

        Assert.Equal(SecretLayout.Overhead + Hello.Length, value.Length);
    }

    // decrypted by AesGcm itself, with the associated data written out by hand
    [Fact]
    public void AValue_OpensWithTheFormatTheKeyIdAndWhatItIsBoundTo()
    {
        var boundTo = SecretId();

        var value = new SecretCipher(Key).Seal(Hello, boundTo);

        Assert.Equal(Hello, Decrypt(value, [SecretLayout.Format, .. Key.Id, .. boundTo]));
    }

    [Fact]
    public void AValue_DoesNotOpenForAnotherSecret()
    {
        var value = new SecretCipher(Key).Seal(Hello, SecretId());

        Assert.Throws<AuthenticationTagMismatchException>(
            () => Decrypt(value, [SecretLayout.Format, .. Key.Id, .. SecretId()]));
    }

    // one nonce used twice under one key gives away both values
    [Fact]
    public void TheSameValueSealedTwice_GetsTwoNonces()
    {
        var cipher = new SecretCipher(Key);
        var boundTo = SecretId();

        var first = cipher.Seal(Hello, boundTo);
        var second = cipher.Seal(Hello, boundTo);

        Assert.NotEqual(SecretLayout.Nonce(first).ToArray(), SecretLayout.Nonce(second).ToArray());
        Assert.NotEqual(SecretLayout.Ciphertext(first).ToArray(), SecretLayout.Ciphertext(second).ToArray());
    }

    [Fact]
    public void Open_GivesBackThePlainBytes()
    {
        var cipher = new SecretCipher(Key);
        var boundTo = SecretId();

        var value = cipher.Seal(Hello, boundTo);

        Assert.Equal(Hello, cipher.Open(value, boundTo));
    }

    [Fact]
    public void Open_RefusesAValueSealedForAnotherSecret()
    {
        var cipher = new SecretCipher(Key);

        var value = cipher.Seal(Hello, SecretId());

        Assert.ThrowsAny<CryptographicException>(() => cipher.Open(value, SecretId()));
    }

    [Fact]
    public void Open_RefusesAValueWithAnyByteChanged()
    {
        var cipher = new SecretCipher(Key);
        var boundTo = SecretId();

        var value = cipher.Seal(Hello, boundTo);

        for (var index = 0; index < value.Length; index++)
        {
            byte[] changed = [.. value];
            changed[index] ^= 0x01;

            Assert.ThrowsAny<CryptographicException>(() => cipher.Open(changed, boundTo));
        }
    }

    [Fact]
    public void Open_GivesBackAnEmptyValue()
    {
        var cipher = new SecretCipher(Key);
        var boundTo = SecretId();

        var value = cipher.Seal([], boundTo);

        Assert.Empty(cipher.Open(value, boundTo));
    }

    [Fact]
    public void Open_RefusesAValueShorterThanTheOverhead()
    {
        var failure = Assert.Throws<CryptographicException>(
            () => new SecretCipher(Key).Open(new byte[SecretLayout.Overhead - 1], SecretId()));

        Assert.Contains($"only {SecretLayout.Overhead - 1} bytes", failure.Message, StringComparison.Ordinal);
    }

    // Decrypt's tag failure would refuse this value too, so only the exact type proves the check ran first
    [Fact]
    public void Open_RefusesAnUnknownFormat()
    {
        var cipher = new SecretCipher(Key);
        var boundTo = SecretId();
        var value = cipher.Seal(Hello, boundTo);

        value[0] = 0x02;

        var failure = Assert.Throws<CryptographicException>(() => cipher.Open(value, boundTo));
        Assert.Contains("0x02", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Open_RefusesAValueSealedWithAnotherKey_AndNamesBothKeys()
    {
        var other = KeyFrom(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        var boundTo = SecretId();
        var value = new SecretCipher(other).Seal(Hello, boundTo);

        var failure = Assert.Throws<CryptographicException>(() => new SecretCipher(Key).Open(value, boundTo));

        Assert.Contains(Convert.ToHexString(other.Id), failure.Message, StringComparison.Ordinal);
        Assert.Contains(Convert.ToHexString(Key.Id), failure.Message, StringComparison.Ordinal);
    }

    private static MasterKey KeyFrom(string configured) => MasterKey.Read(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { [MasterKey.Setting] = configured })
        .Build());

    private static byte[] SecretId() => Guid.CreateVersion7().ToByteArray(bigEndian: true);

    private static byte[] Decrypt(byte[] value, byte[] associatedData)
    {
        var plain = new byte[SecretLayout.Ciphertext(value).Length];

        using var aes = new AesGcm(Key.AesKey, SecretLayout.TagBytes);
        aes.Decrypt(SecretLayout.Nonce(value), SecretLayout.Ciphertext(value), SecretLayout.Tag(value), plain, associatedData);

        return plain;
    }
}
