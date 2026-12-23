using System.ComponentModel.DataAnnotations;

namespace ClaimsDesk.Api.Infrastructure;

public sealed class CookieSettings
{
    public const string Section = "Cookies";

    /// <summary>Only for running on local HTTP. Never set this on a public server.</summary>
    public bool AllowInsecure { get; init; }
}

public sealed class RateLimitSettings
{
    public const string Section = "RateLimits";

    [Range(1, int.MaxValue)]
    public int SignInPerMinute { get; init; } = 10;

    [Range(1, int.MaxValue)]
    public int RequestsPerMinute { get; init; } = 300;
}
