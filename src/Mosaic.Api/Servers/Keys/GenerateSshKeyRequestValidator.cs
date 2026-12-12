using System.Globalization;
using FluentValidation;
using Mosaic.Api.Validation;
using Mosaic.Contracts;
using Mosaic.Contracts.Servers;
using Mosaic.Domain.Servers;

namespace Mosaic.Api.Servers.Keys;

public sealed class GenerateSshKeyRequestValidator : AbstractValidator<GenerateSshKeyRequest>
{
    public GenerateSshKeyRequestValidator()
    {
        // one code per field
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(request => request.Name)
            .NotEmpty().WithErrorCode(ErrorCodes.Required)
            .SetValidator(new CodePointLengthValidator<GenerateSshKeyRequest>(0, SshKey.NameMaxLength))
            .WithErrorCode(ErrorCodes.TooLong)
            .Must(HaveNoControlCharacterOrLineBreak).WithErrorCode(ErrorCodes.InvalidCharacter);
    }

    // a name is shown on one line, a line break or a tab would break it
    private static bool HaveNoControlCharacterOrLineBreak(string? value) =>
        value is null || !value.Any(character => char.GetUnicodeCategory(character)
            is UnicodeCategory.Control or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator);
}
