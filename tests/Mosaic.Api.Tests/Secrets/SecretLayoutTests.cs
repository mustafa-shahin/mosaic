using Mosaic.Api.Secrets;

namespace Mosaic.Api.Tests.Secrets;

public sealed class SecretLayoutTests
{
    // every stored value has its parts at these places, so a change here leaves them unreadable
    [Fact]
    public void EachPart_HasAFixedPlace()
    {
        var value = new byte[SecretLayout.Overhead + 5];

        value[0] = SecretLayout.Format;
        SecretLayout.KeyId(value).Fill(0xA1);
        SecretLayout.Nonce(value).Fill(0xB2);
        SecretLayout.Ciphertext(value).Fill(0xC3);
        SecretLayout.Tag(value).Fill(0xD4);

        Assert.Equal(
            "01"
            + "A1A1A1A1A1A1A1A1"
            + "B2B2B2B2B2B2B2B2B2B2B2B2"
            + "C3C3C3C3C3"
            + "D4D4D4D4D4D4D4D4D4D4D4D4D4D4D4D4",
            Convert.ToHexString(value));
    }
}
