using System.Globalization;

namespace ClaimsDesk.Api.Infrastructure;

/// <summary>Carries a claim's row version in ETag and If-Match headers.</summary>
public static class EntityTag
{
    public static string Format(uint version) => $"\"{version.ToString(CultureInfo.InvariantCulture)}\"";

    /// <summary>
    /// Reads If-Match. A missing header is refused with 428. A value this API never issued can't
    /// match any version, so it is treated as an old one.
    /// </summary>
    public static bool TryRead(string? ifMatch, out uint? version)
    {
        version = null;
        var header = ifMatch?.Trim() ?? "";
        if (header.Length == 0)
        {
            return false;
        }

        if (header.Length > 2 && header[0] == '"' && header[^1] == '"'
            && uint.TryParse(header[1..^1], NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
        {
            version = parsed;
        }

        return true;
    }

    public static IResult Missing() =>
        Problems.Create(428, "if_match_required", "Send the claim's ETag in an If-Match header.");
}
