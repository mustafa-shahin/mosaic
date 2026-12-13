using System.Security.Cryptography;
using System.Text;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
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

        var caller = await database.Users.FindCallerAsync(callerId, cancellationToken);

        var auditActor = new AuditActor(callerId, caller.FullName, caller.Email);

        // each check refuses with a MosaicException, a ValidationException too, so this one catch writes every refusal's row
        try
        {
            validator.Validate(trimmed).ThrowIfInvalid();

            // the unique index also refuses a taken name, but only at the save, after the key is made;
            // checked here, the normal case gets a clear refusal and its audit row
            var lowerName = trimmed.Name!.ToLowerInvariant();
            if (await database.SshKeys.AnyAsync(key => key.LowerName == lowerName, cancellationToken))
            {
                ThrowNameTaken();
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

        try
        {
            await database.SaveChangesAsync(auditEntry, cancellationToken);
        }
        // another request saved the same name after the check above, so the unique index refused this save
        catch (DbUpdateException refused) when (ManagementDbContext.IsUniqueViolation(refused))
        {
            // the key, its secret and the success row were not saved and still wait in the context;
            // cleared, so the next save writes the refused row only and does not try them again
            database.ChangeTracker.Clear();

            var failedAuditEntry = AuditEntry.Failed(
                AuditActions.GenerateSshKey, ErrorCodes.ValidationFailed, auditActor, target: null, auditOrigin, now);

            await database.SaveChangesAsync(failedAuditEntry, cancellationToken);

            ThrowNameTaken();
        }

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

    // one refusal for a name that the check finds taken and for one that the unique index refuses at the save
    private static void ThrowNameTaken()
    {
        var taken = new ValidationFailure
        {
            PropertyName = nameof(GenerateSshKeyRequest.Name),
            ErrorCode = ErrorCodes.AlreadyTaken,
        };

        new ValidationResult([taken]).ThrowIfInvalid();
    }

    // in NFC, so é typed as one character or as e plus an accent is the same name
    private static GenerateSshKeyRequest Trim(GenerateSshKeyRequest request) => request with
    {
        Name = request.Name?.Trim().Normalize(NormalizationForm.FormC),
    };
}
