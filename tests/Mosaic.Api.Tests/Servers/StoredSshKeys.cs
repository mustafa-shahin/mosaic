using Mosaic.Api.Secrets;
using Mosaic.Api.Ssh;
using Mosaic.Domain.Servers;
using Mosaic.Persistence;

namespace Mosaic.Api.Tests.Servers;

// a real key, so its fingerprint is unique, with its private half sealed in a row of secrets as GenerateSshKey seals it
internal static class StoredSshKeys
{
    // added and not saved, so the test decides when the rows are written
    public static SshKey Add(
        ManagementDbContext context, MasterKey masterKey, string name, DateTimeOffset createdAt, Guid? id = null)
    {
        var keyId = id ?? Guid.CreateVersion7();
        var pair = SshKeys.GenerateKeyPair(keyId);
        var secret = new SecretStore(context, new SecretCipher(masterKey)).Create(pair.PrivateKey, createdAt);
        var key = SshKey.Create(keyId, name, SshKeys.SshKeyType, pair.PublicLine, pair.Fingerprint, secret.Id, createdAt);

        context.SshKeys.Add(key);

        return key;
    }
}
