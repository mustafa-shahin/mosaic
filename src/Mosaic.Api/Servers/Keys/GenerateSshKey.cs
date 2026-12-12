using System.Security.Cryptography;
using System.Text;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using Mosaic.Api.Authorization;
using Mosaic.Api.Secrets;
using Mosaic.Api.Ssh;
using Mosaic.Api.Validation;
using Mosaic.Contracts;
using Mosaic.Contracts.Auditing;
using Mosaic.Contracts.Servers;
using Mosaic.Domain.Auditing;
using Mosaic.Domain.Errors;
using Mosaic.Domain.Secrets;
using Mosaic.Domain.Servers;
using Mosaic.Persistence;

namespace Mosaic.Api.Servers.Keys;

public sealed class GenerateSshKey(
    ManagementDbContext database,
    GenerateSshKeyRequestValidator validator,
    SecretStore secretStore,
    TimeProvider clock)
{
    public async Task<SshKeyResult> HandleAsync(
        Guid callerId, GenerateSshKeyRequest request, AuditOrigin auditOrigin, CancellationToken cancellationToken)
    {
        var trimmed = Trim(request);
        var now = clock.GetUtcNow();

        // CheckSession loaded this row earlier in the same request, so Find returns it without a query
        var caller = await database.Users.FindAsync([callerId], cancellationToken)
            ?? throw new InvalidOperationException($"User {callerId} passed the session check but was not found.");

        await database.Entry(caller).Collection(user => user.Roles).LoadAsync(cancellationToken);

        var auditActor = new AuditActor(callerId, caller.FullName, caller.Email);

        // each check refuses with a MosaicException, a ValidationException too, so this one catch writes every refusal's row
        try
        {
            if (!caller.ResolvePermissions().Has(CorePermissions.ManageServers))
            {
                throw new NotPermittedException(ErrorCodes.NotPermitted);
            }

            validator.Validate(trimmed).ThrowIfInvalid();

            // the unique index also refuses a taken name, but only at the save, after the key is made;
            // checked here, the normal case gets a clear refusal and its audit row
            var lowerName = trimmed.Name!.ToLowerInvariant();
            if (await database.SshKeys.AnyAsync(key => key.LowerName == lowerName, cancellationToken))
            {
                var taken = new ValidationFailure
                {
                    PropertyName = nameof(trimmed.Name),
                    ErrorCode = ErrorCodes.AlreadyTaken,
                };

                new ValidationResult([taken]).ThrowIfInvalid();
            }
        }
        catch (MosaicException refusal)
        {
            var failedAuditEntry = AuditEntry.Failed(
                AuditActions.GenerateSshKey, refusal.Code, auditActor, target: null, auditOrigin, now);

            await database.SaveChangesAsync(failedAuditEntry, cancellationToken);

            throw;
        }

        var id = Guid.CreateVersion7();
        var pair = SshKeys.GenerateKeyPair(id);

        Secret secret;
        try
        {
            secret = secretStore.Create(pair.PrivateKey, now);
        }
        finally
        {
            // the plain key file is not needed once it is sealed, and it is cleared even when Create throws
            CryptographicOperations.ZeroMemory(pair.PrivateKey);
        }

        var sshKey = SshKey.Create(
            id, trimmed.Name!, SshKeys.SshKeyType, pair.PublicLine, pair.Fingerprint, secret.Id, now);

        database.SshKeys.Add(sshKey);

        var auditTarget = new AuditTarget(AuditTargets.SshKey, sshKey.Id, sshKey.Name);
        var auditEntry = AuditEntry.Succeeded(
            AuditActions.GenerateSshKey, auditActor, auditTarget, auditOrigin, now,
            [new AuditDetail(AuditDetailNames.Fingerprint, sshKey.Fingerprint)]);

        await database.SaveChangesAsync(auditEntry, cancellationToken);

        return new SshKeyResult
        {
            Id = sshKey.Id,
            Name = sshKey.Name,
            Type = sshKey.Algorithm,
            Fingerprint = sshKey.Fingerprint,
            CreatedAt = sshKey.CreatedAt,
            PublicKey = sshKey.PublicKey,
        };
    }

    // in NFC, so é typed as one character or as e plus an accent is the same name
    private static GenerateSshKeyRequest Trim(GenerateSshKeyRequest request) => request with
    {
        Name = request.Name?.Trim().Normalize(NormalizationForm.FormC),
    };
}
