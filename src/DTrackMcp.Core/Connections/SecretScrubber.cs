using System.Text.RegularExpressions;

namespace DTrackMcp.Core.Connections;

/// <summary>Removes API keys and X-Api-Key / Authorization values from text that may reach the AI, logs or the UI.</summary>
public static partial class SecretScrubber
{
    public const string Mask = "***";

    public static string Scrub(string text, string? apiKey)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        if (!string.IsNullOrEmpty(apiKey))
        {
            text = text.Replace(apiKey, Mask, StringComparison.Ordinal);
        }

        text = DTrackKey().Replace(text, Mask);
        return AuthHeader().Replace(text, "${1}" + Mask);
    }

    [GeneratedRegex(@"((?:X-Api-Key|Authorization|Basic|Bearer)\s*[:=]?\s*)[A-Za-z0-9+/=._\-]{8,}", RegexOptions.IgnoreCase)]
    private static partial Regex AuthHeader();

    /// <summary>Dependency-Track API keys: odt_ followed by the key (team and service-account keys).</summary>
    [GeneratedRegex(@"\bodt_[A-Za-z0-9_\-]{8,}")]
    private static partial Regex DTrackKey();
}
