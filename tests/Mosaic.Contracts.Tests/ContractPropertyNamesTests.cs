namespace Mosaic.Contracts.Tests;

public sealed class ContractPropertyNamesTests
{
    // the API and the desktop both send these types, so a private key or a passphrase in one would cross the wire
    [Fact]
    public void NoPropertyIsNamedLikeAPrivateKeyOrAPassphrase()
    {
        string[] secretWords = ["PrivateKey", "Passphrase"];

        var found = new List<string>();

        foreach (var type in typeof(ApiResponse).Assembly.GetExportedTypes())
        {
            foreach (var property in type.GetProperties())
            {
                if (secretWords.Any(word => property.Name.Contains(word, StringComparison.OrdinalIgnoreCase)))
                {
                    found.Add($"{type.Name}.{property.Name}");
                }
            }
        }

        Assert.True(found.Count == 0, $"Named like a private key or a passphrase: {string.Join(", ", found)}");
    }
}
