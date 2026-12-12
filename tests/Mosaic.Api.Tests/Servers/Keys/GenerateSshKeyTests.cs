using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Mosaic.Api.Authorization;
using Mosaic.Api.Secrets;
using Mosaic.Api.Servers.Keys;
using Mosaic.Api.Validation;
using Mosaic.Contracts;
using Mosaic.Contracts.Auditing;
using Mosaic.Contracts.Servers;
using Mosaic.Domain.Auditing;
using Mosaic.Domain.Errors;
using Mosaic.Domain.Identity;
using Mosaic.Persistence;

namespace Mosaic.Api.Tests.Servers.Keys;

[Collection<PostgresCollectionDefinition>]
[Trait("Requires", "Docker")]
public sealed class GenerateSshKeyTests(PostgresFixture postgres)
{
    private const string PrivateKeyText = "PRIVATE KEY";

    private static readonly DateTimeOffset Now = new(2026, 12, 10, 21, 0, 0, TimeSpan.Zero);

    private static readonly AuditOrigin TestAuditOrigin =
        new(IPAddress.Parse("203.0.113.7"), "51e82f01e6b0966e2cc88ad6e173b22f");

    private static readonly MasterKey Key = MasterKey.Read(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { [MasterKey.Setting] = ApiFactory.EncryptionKey })
        .Build());

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheOwner_GeneratesAKeyWithItsSecretAndItsRow()
    {
        await postgres.ResetAsync(Token);
        var owner = await Seed(Owner());

        var result = await Generate(owner.Id, "Deploy key");

        await using var scope = postgres.CreateScope();
        var key = await Context(scope).SshKeys.SingleAsync(Token);
        var secret = await Context(scope).Secrets.SingleAsync(Token);
        var row = Assert.Single(await postgres.AuditRowsAsync(Token));

        Assert.Equal(key.Id, result.Id);
        Assert.Equal("Deploy key", result.Name);
        Assert.Equal(key.Fingerprint, result.Fingerprint);
        Assert.Equal(key.PublicKey, result.PublicKey);
        Assert.Equal(secret.Id, key.PrivateKeySecretId);

        Assert.Equal(AuditActions.GenerateSshKey, row.Action);
        Assert.Equal(AuditOutcome.Succeeded, row.Outcome);
        Assert.Equal(owner.Id, row.ActorId);
        Assert.Equal("Bruce Wayne", row.ActorName);
        Assert.Equal("bruce.wayne@example.com", row.ActorEmail);
        Assert.Equal(AuditTargets.SshKey, row.TargetType);
        Assert.Equal(key.Id, row.TargetId);
        Assert.Equal("Deploy key", row.TargetName);

        Assert.NotNull(row.Details);
        var fact = Assert.Single(row.Details);

        Assert.Equal(AuditDetailNames.Fingerprint, fact.Name);
        Assert.Equal(key.Fingerprint, fact.Value);

        // the secret opens to the private key, so its text in the clear anywhere else would be a leak
        var opened = Encoding.UTF8.GetString(new SecretCipher(Key).Open(secret.Value, secret.Id.ToByteArray(bigEndian: true)));

        Assert.Contains(PrivateKeyText, opened, StringComparison.Ordinal);
        Assert.DoesNotContain(PrivateKeyText, Encoding.Latin1.GetString(secret.Value), StringComparison.Ordinal);
        Assert.DoesNotContain(PrivateKeyText, JsonSerializer.Serialize(result, MosaicJson.Options), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AMemberWithoutTheRole_IsRefusedWithItsRow()
    {
        await postgres.ResetAsync(Token);
        var member = await Seed(Member());

        var refusal = await Assert.ThrowsAsync<NotPermittedException>(() => Generate(member.Id, "Deploy key"));

        Assert.Equal(ErrorCodes.NotPermitted, refusal.Code);

        var row = Assert.Single(await postgres.AuditRowsAsync(Token));

        Assert.Equal(AuditActions.GenerateSshKey, row.Action);
        Assert.Equal(AuditOutcome.Failed, row.Outcome);
        Assert.Equal(ErrorCodes.NotPermitted, row.ErrorCode);
        Assert.Equal(member.Id, row.ActorId);
        Assert.Null(row.TargetType);

        await using var scope = postgres.CreateScope();

        Assert.False(await Context(scope).SshKeys.AnyAsync(Token));
        Assert.False(await Context(scope).Secrets.AnyAsync(Token));
    }

    // the owner passes without a role, so only a member whose permission comes from a role needs the roles loaded
    [Fact]
    public async Task AMemberWhoseRoleGrantsIt_GeneratesAKey()
    {
        await postgres.ResetAsync(Token);
        var member = Member();
        member.AddRole(Role.Create("Server managers", null, [CorePermissions.ManageServers], Now));
        await Seed(member);

        var result = await Generate(member.Id, "Deploy key");

        var row = Assert.Single(await postgres.AuditRowsAsync(Token));

        Assert.Equal(AuditOutcome.Succeeded, row.Outcome);
        Assert.Equal(member.Id, row.ActorId);
        Assert.Equal(result.Id, row.TargetId);
    }

    [Fact]
    public async Task AnEmptyName_IsRefusedWithItsRow()
    {
        await postgres.ResetAsync(Token);
        var owner = await Seed(Owner());

        var refusal = await Assert.ThrowsAsync<ValidationException>(() => Generate(owner.Id, "   "));

        Assert.Equal(ErrorCodes.Required, Assert.Single(refusal.FieldErrors["name"]).Code);

        var row = Assert.Single(await postgres.AuditRowsAsync(Token));

        Assert.Equal(AuditOutcome.Failed, row.Outcome);
        Assert.Equal(ErrorCodes.ValidationFailed, row.ErrorCode);
        Assert.Equal(owner.Id, row.ActorId);
    }

    // the stored name differs only in case, so a check on the name as typed would miss it and leave it to the index
    [Fact]
    public async Task ANameTakenInAnotherCase_IsRefusedWithItsRow()
    {
        await postgres.ResetAsync(Token);
        var owner = await Seed(Owner());
        await Generate(owner.Id, "Backup key");

        var refusal = await Assert.ThrowsAsync<ValidationException>(() => Generate(owner.Id, "backup KEY"));

        Assert.Equal(ErrorCodes.AlreadyTaken, Assert.Single(refusal.FieldErrors["name"]).Code);

        var row = Assert.Single(await postgres.AuditRowsAsync(Token), entry => entry.Outcome == AuditOutcome.Failed);

        Assert.Equal(AuditActions.GenerateSshKey, row.Action);
        Assert.Equal(ErrorCodes.ValidationFailed, row.ErrorCode);
        Assert.Equal(owner.Id, row.ActorId);

        await using var scope = postgres.CreateScope();

        Assert.Equal("Backup key", (await Context(scope).SshKeys.SingleAsync(Token)).Name);
        Assert.Equal(1, await Context(scope).Secrets.CountAsync(Token));
    }

    private static User Owner() =>
        User.CreateOwner("bruce.wayne@example.com", "Bruce", "Wayne", "unused by this use case", Now);

    // until invitations exist, a member is made as an owner whose flag is then taken away
    private static User Member()
    {
        var member = User.CreateOwner("clark.kent@example.com", "Clark", "Kent", "unused by this use case", Now);

        member.SetOwner(false);

        return member;
    }

    private async Task<User> Seed(User user)
    {
        await using var scope = postgres.CreateScope();
        var context = Context(scope);

        context.Users.Add(user);

        await context.SaveChangesAsync(Token);

        return user;
    }

    private async Task<SshKeyResult> Generate(Guid callerId, string name)
    {
        await using var scope = postgres.CreateScope();
        var context = Context(scope);
        var generateSshKey = new GenerateSshKey(
            context, new GenerateSshKeyRequestValidator(), new SecretStore(context, new SecretCipher(Key)), new Clock(Now));

        return await generateSshKey.HandleAsync(callerId, new GenerateSshKeyRequest { Name = name }, TestAuditOrigin, Token);
    }

    private static ManagementDbContext Context(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<ManagementDbContext>();
}
