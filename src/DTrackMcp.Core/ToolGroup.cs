namespace DTrackMcp.Core;

/// <summary>Tool groups as shown on the "Tools &amp; permissions" page.</summary>
public enum ToolGroup
{
    System,
    Search,
    Findings,
    Policies,
    TriageRead,
    TriageWrite,
}

public static class ToolGroupNames
{
    public static string Display(this ToolGroup group) => group switch
    {
        ToolGroup.TriageRead => "Triage read",
        ToolGroup.TriageWrite => "Triage write",
        _ => group.ToString(),
    };

    /// <summary>The only write group: default mode Blocked, switched on per product with Ask (or Allowed).</summary>
    public static bool IsWrite(this ToolGroup group) => group is ToolGroup.TriageWrite;

    /// <summary>Parses "Triage write", "TriageWrite" or "triage-write".</summary>
    public static ToolGroup? Parse(string? text)
    {
        var t = (text ?? "").Replace(" ", "").Replace("-", "").Replace("_", "");
        return Enum.TryParse<ToolGroup>(t, ignoreCase: true, out var g) ? g : null;
    }
}
