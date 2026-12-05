namespace AgentSpeed.Core.Remote;

/// <summary>Remote hosts are not used here: every row belongs to this computer.</summary>
internal static class RemoteHost
{
    public const string LocalId = "local";
}

internal sealed record RemoteHistoryLimits;

/// <summary>The range of times a value read from another program's files may take (2000–2100).</summary>
internal static class RemoteFields
{
    public const long EarliestMs = 946_684_800_000;
    public const long LatestMs = 4_133_980_799_999;
}
