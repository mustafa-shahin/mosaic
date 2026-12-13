using System.Net;

namespace Mosaic.Domain.Auditing;

public sealed class AuditEntry
{
    public const int ActionMaxLength = 100;
    public const int ErrorCodeMaxLength = 100;
    public const int TargetTypeMaxLength = 50;
    public const int CorrelationIdMaxLength = 64;

    private AuditEntry()
    {
    }

    public Guid Id { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public string Action { get; private set; } = null!;

    public AuditOutcome Outcome { get; private set; }

    public string? ErrorCode { get; private set; }

    public Guid? ActorId { get; private set; }

    public string? ActorName { get; private set; }

    public string? ActorEmail { get; private set; }

    public string? TargetType { get; private set; }

    public Guid? TargetId { get; private set; }

    public string? TargetName { get; private set; }

    public List<AuditDetail>? Details { get; private set; }

    public IPAddress? IPAddress { get; private set; }

    public string CorrelationId { get; private set; } = null!;

    public static AuditEntry Succeeded(
        string action,
        AuditActor? actor,
        AuditTarget? target,
        AuditOrigin origin,
        DateTimeOffset now,
        IReadOnlyList<AuditDetail>? details = null)
        => Create(action, AuditOutcome.Succeeded, null, actor, target, origin, now, details);

    public static AuditEntry Failed(
        string action,
        string errorCode,
        AuditActor? actor,
        AuditTarget? target,
        AuditOrigin origin,
        DateTimeOffset now,
        IReadOnlyList<AuditDetail>? details = null)
        => Create(action, AuditOutcome.Failed, errorCode, actor, target, origin, now, details);

    private static AuditEntry Create(
        string action,
        AuditOutcome outcome,
        string? errorCode,
        AuditActor? actor,
        AuditTarget? target,
        AuditOrigin origin,
        DateTimeOffset now,
        IReadOnlyList<AuditDetail>? details)
        => new()
        {
            Id = Guid.CreateVersion7(),
            OccurredAt = now,
            Action = action,
            Outcome = outcome,
            ErrorCode = errorCode,
            ActorId = actor?.Id,
            ActorName = actor?.Name,
            ActorEmail = actor?.Email,
            TargetType = target?.Type,
            TargetId = target?.Id,
            TargetName = target?.Name,
            IPAddress = origin.IPAddress,
            CorrelationId = origin.CorrelationId,
            Details = DetailsToStore(details),
        };

    private static List<AuditDetail>? DetailsToStore(IReadOnlyList<AuditDetail>? details)
    {
        // an empty list is stored as NULL too, so details IS NOT NULL finds every row with facts
        if (details is null || details.Count == 0)
        {
            return null;
        }

        // the database checks nothing inside jsonb, so each fact is checked here
        foreach (var detail in details)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(detail.Name);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(detail.Name.Length, AuditDetail.NameMaxLength);
            ArgumentException.ThrowIfNullOrWhiteSpace(detail.Value);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(detail.Value.Length, AuditDetail.ValueMaxLength);
        }

        // a copy, so a later change to the caller's list cannot change the row
        return [.. details];
    }
}

public enum AuditOutcome
{
    Succeeded,
    Failed,
}

public sealed record AuditActor(Guid Id, string Name, string Email);

public sealed record AuditTarget(string Type, Guid Id, string Name);

public sealed record AuditOrigin(IPAddress? IPAddress, string CorrelationId);

public sealed record AuditDetail(string Name, string Value)
{
    public const int NameMaxLength = 100;
    public const int ValueMaxLength = 500;
}
