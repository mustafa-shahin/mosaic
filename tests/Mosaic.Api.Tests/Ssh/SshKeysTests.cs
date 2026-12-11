using System.Text;
using Mosaic.Api.Ssh;
using Renci.SshNet;
using Renci.SshNet.Security;

namespace Mosaic.Api.Tests.Ssh;

public sealed class SshKeysTests
{
    // recorded from ssh-keygen -lf, because a person compares the two texts character by character
    [Fact]
    public void AKnownKey_GivesTheFingerprintThatSshKeygenPrints()
    {
        var publicKey = Convert.FromBase64String(
            "AAAAC3NzaC1lZDI1NTE5AAAAIOQwwrx9+0oKQmNSBXpgHzQSua66rqTObItgBgDj7qQZ");

        var fingerprint = SshKeys.Fingerprint(publicKey);

        Assert.Equal("SHA256:mwQ6ne/bR/v8Q9ObUczJWKnUBLfHohMJrFsW9VekGks", fingerprint);
    }

    // SSH.NET logs in to servers with this text later, so it must read it and find the public half of the line
    [Fact]
    public void ANewKey_IsReadBySshNetWithThePublicHalfOfItsLine()
    {
        var key = SshKeys.GenerateKeyPair(Guid.CreateVersion7());

        using var stream = new MemoryStream(key.PrivateKey);
        using var file = new PrivateKeyFile(stream);
        var publicHalf = ((KeyHostAlgorithm)file.HostKeyAlgorithms.First()).Data;

        Assert.Equal(key.PublicLine.Split(' ')[1], Convert.ToBase64String(publicHalf));
    }

    [Fact]
    public void ANewKey_EndsItsLineWithMosaicAndItsId()
    {
        var sshKeyId = Guid.CreateVersion7();

        var key = SshKeys.GenerateKeyPair(sshKeyId);

        Assert.EndsWith($"mosaic:{sshKeyId}", key.PublicLine, StringComparison.Ordinal);
    }

    // OpenSSH refuses a key file whose END line is cut or that has no line break after it
    [Fact]
    public void ANewKey_EndsItsKeyFileWithTheEndLineAndALineBreak()
    {
        var key = SshKeys.GenerateKeyPair(Guid.CreateVersion7());

        Assert.EndsWith("-----END OPENSSH PRIVATE KEY-----\n", Encoding.ASCII.GetString(key.PrivateKey), StringComparison.Ordinal);
    }

    // a record prints every member, so a log line with the pair must not show the key file
    [Fact]
    public void ThePair_PrintsNoPrivateKey()
    {
        var key = SshKeys.GenerateKeyPair(Guid.CreateVersion7());

        Assert.DoesNotContain("PRIVATE KEY", key.ToString(), StringComparison.Ordinal);
    }
}
