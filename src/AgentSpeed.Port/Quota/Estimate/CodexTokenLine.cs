namespace AgentSpeed.Core.Quota.Estimate;

/// <summary>A Codex token count line with rate limits (QUOTAS 3): its file, time, windows and raw <c>plan_type</c>.</summary>
public sealed record CodexTokenLine(string File, long Ts, IReadOnlyList<QuotaWindow> Windows, string? PlanType);
