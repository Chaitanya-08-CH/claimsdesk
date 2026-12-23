using ClaimsDesk.Api.Infrastructure;

namespace ClaimsDesk.Api.Features.Auth;

public static class PasswordRules
{
    public const int MinLength = 12;

    /// <summary>Hashing cost grows with length, so very long input is refused before hashing.</summary>
    public const int MaxLength = 128;

    public static string Check(Validator validator, string field, string? password)
    {
        var value = password ?? "";
        if (value.Length is < MinLength or > MaxLength)
        {
            validator.Add(field, $"Use {MinLength} to {MaxLength} characters.");
        }

        return value;
    }
}
