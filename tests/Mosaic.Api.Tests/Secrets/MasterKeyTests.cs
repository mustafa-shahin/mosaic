using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Mosaic.Api.Secrets;

namespace Mosaic.Api.Tests.Secrets;

public sealed class MasterKeyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    // worked out apart from MasterKey, so a changed label or length fails here before a stored value stops opening
    [Fact]
    public void TheTestKey_GivesItsRecordedAesKeyAndId()
    {
        var key = MasterKey.Read(Configured(ApiFactory.EncryptionKey));

        Assert.Equal("6E43C64F622BFD1A294D36CAD618867202EFF1C16BC3FDFB6A8EBB68ECE32F2E", Convert.ToHexString(key.AesKey));
        Assert.Equal("A44C0F974C17EA31", Convert.ToHexString(key.Id));
    }

    // with one label for both, HKDF's 8 bytes would be the first 8 bytes of the AES key
    [Fact]
    public void TheId_IsNotPartOfTheAesKey()
    {
        var key = MasterKey.Read(Configured(ApiFactory.EncryptionKey));

        Assert.NotEqual(key.AesKey[..8], key.Id);
    }

    [Fact]
    public void TheSameKey_GivesTheSameIdOnEveryRead()
    {
        var configured = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

        Assert.Equal(MasterKey.Read(Configured(configured)).Id, MasterKey.Read(Configured(configured)).Id);
    }

    [Fact]
    public void TwoKeys_GiveTwoIds()
    {
        var first = MasterKey.Read(Configured(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))));
        var second = MasterKey.Read(Configured(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))));

        Assert.NotEqual(first.Id, second.Id);
    }

    [Fact]
    public void NeitherValue_IsTakenFromTheKeyItself()
    {
        var bytes = Convert.FromBase64String(ApiFactory.EncryptionKey);

        var key = MasterKey.Read(Configured(ApiFactory.EncryptionKey));

        Assert.NotEqual(bytes, key.AesKey);
        Assert.NotEqual(bytes[..8], key.Id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AMissingKey_IsRefused(string? configured)
    {
        var failure = Assert.Throws<InvalidOperationException>(() => MasterKey.Read(Configured(configured)));

        Assert.StartsWith($"{MasterKey.Setting} is not configured.", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AValueThatIsNotBase64_IsRefused()
    {
        var failure = Assert.Throws<InvalidOperationException>(() => MasterKey.Read(Configured("not a key!")));

        Assert.StartsWith($"{MasterKey.Setting} is not base64.", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AKeyOf31Bytes_IsRefusedWithoutItsValue()
    {
        var configured = Convert.ToBase64String(RandomNumberGenerator.GetBytes(31));

        var failure = Assert.Throws<InvalidOperationException>(() => MasterKey.Read(Configured(configured)));

        Assert.StartsWith($"{MasterKey.Setting} is only 31 bytes.", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(configured, failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AKeyOfZeroBytesOnly_IsRefused()
    {
        var configured = Convert.ToBase64String(new byte[32]);

        var failure = Assert.Throws<InvalidOperationException>(() => MasterKey.Read(Configured(configured)));

        Assert.StartsWith($"{MasterKey.Setting} contains all the same bytes.", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AKeyWhoseLastByteDiffers_IsRead()
    {
        var bytes = new byte[32];
        bytes[^1] = 1;

        var key = MasterKey.Read(Configured(Convert.ToBase64String(bytes)));

        Assert.Equal(8, key.Id.Length);
    }

    // CreateClient builds the host, so a refusal to start surfaces here
    [Fact]
    public void WithoutAKey_TheApiRefusesToStart()
    {
        var failure = Assert.Throws<InvalidOperationException>(() => factory
            .WithWebHostBuilder(builder => builder.UseSetting(MasterKey.Setting, ""))
            .CreateClient());

        Assert.StartsWith($"{MasterKey.Setting} is not configured.", failure.Message, StringComparison.Ordinal);
    }

    private static IConfiguration Configured(string? value) => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { [MasterKey.Setting] = value })
        .Build();
}
