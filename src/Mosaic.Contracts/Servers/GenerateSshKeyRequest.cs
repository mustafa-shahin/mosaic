namespace Mosaic.Contracts.Servers;

// a missing field has to reach the validator, required would make the JSON reader reject it first
public sealed record GenerateSshKeyRequest
{
    public string? Name { get; init; }
}
