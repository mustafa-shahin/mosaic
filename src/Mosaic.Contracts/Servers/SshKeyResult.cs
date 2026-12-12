namespace Mosaic.Contracts.Servers;

// a key as the desktop receives it; the private half is never part of it
public sealed record SshKeyResult
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required string Type { get; init; }
    public required string Fingerprint { get; init; }
    public required string PublicKey { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
}
