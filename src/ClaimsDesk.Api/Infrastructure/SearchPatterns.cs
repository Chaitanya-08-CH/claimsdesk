namespace ClaimsDesk.Api.Infrastructure;

/// <summary>LIKE patterns with the person's own wildcards escaped. A name matches at the start of any word.</summary>
public sealed class SearchPatterns
{
    /// <summary>Must be passed to ILike. Without it, EF Core turns escaping off.</summary>
    public const string Escape = @"\";

    public SearchPatterns(string text)
    {
        var escaped = text.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
        Anywhere = $"%{escaped}%";
        NameStart = $"{escaped}%";
        LaterWord = $"% {escaped}%";
    }

    public string Anywhere { get; }
    public string NameStart { get; }
    public string LaterWord { get; }
}
