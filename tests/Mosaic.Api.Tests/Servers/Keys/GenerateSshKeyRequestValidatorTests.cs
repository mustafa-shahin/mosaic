using FluentValidation.Results;
using Mosaic.Api.Servers.Keys;
using Mosaic.Contracts;
using Mosaic.Contracts.Servers;
using Mosaic.Domain.Servers;

namespace Mosaic.Api.Tests.Servers.Keys;

public sealed class GenerateSshKeyRequestValidatorTests
{
    private static ValidationResult Validate(string? name) =>
        new GenerateSshKeyRequestValidator().Validate(new GenerateSshKeyRequest { Name = name });

    [Theory]
    [InlineData("Deploy")]
    [InlineData("Deploy key")]
    public void AName_IsValid(string name)
    {
        Assert.True(Validate(name).IsValid);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NoName_IsRequired(string? name)
    {
        var failure = Assert.Single(Validate(name).Errors);

        Assert.Equal(nameof(GenerateSshKeyRequest.Name), failure.PropertyName);
        Assert.Equal(ErrorCodes.Required, failure.ErrorCode);
    }

    // a key emoji is two UTF-16 units and one code point
    [Theory]
    [InlineData("a", SshKey.NameMaxLength, null)]
    [InlineData("a", SshKey.NameMaxLength + 1, ErrorCodes.TooLong)]
    [InlineData("\U0001F511", SshKey.NameMaxLength, null)]
    [InlineData("\U0001F511", SshKey.NameMaxLength + 1, ErrorCodes.TooLong)]
    public void AName_IsMeasuredInCodePoints(string unit, int count, string? code)
    {
        var errors = Validate(string.Concat(Enumerable.Repeat(unit, count))).Errors;

        Assert.Equal(code, errors.SingleOrDefault()?.ErrorCode);
    }

    [Theory]
    [InlineData("Deploy\nkey")]
    [InlineData("Deploy\tkey")]
    [InlineData("Deploy\0key")]
    [InlineData("Deploy\u2028key")]
    [InlineData("Deploy\u2029key")]
    public void AControlCharacterOrLineBreak_IsAnInvalidCharacter(string name)
    {
        var failure = Assert.Single(Validate(name).Errors);

        Assert.Equal(ErrorCodes.InvalidCharacter, failure.ErrorCode);
    }

    // too long and with a line break, but only the first failure is reported
    [Fact]
    public void ANamePastTheLimitWithALineBreak_IsTooLongOnly()
    {
        var failure = Assert.Single(Validate(new string('a', SshKey.NameMaxLength) + "\n").Errors);

        Assert.Equal(ErrorCodes.TooLong, failure.ErrorCode);
    }
}
