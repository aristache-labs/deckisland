namespace AgentSpeed.Core.Remote;

/// <summary>Remote hosts are not used here: every row belongs to this computer.</summary>
internal static class RemoteHost
{
    public const string LocalId = "local";
}

internal sealed record RemoteHistoryLimits;
