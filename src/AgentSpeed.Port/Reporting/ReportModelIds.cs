namespace AgentSpeed.Core.Reporting;

/// <summary>The reserved model ids of REPORTING 6.6.4.</summary>
public static class ReportModelIds
{
    public const string Local = "local";
    public const string Unknown = "unknown";
    public const string Other = "other";

    /// <summary><c>$defs/modelId</c>: <c>^[a-z0-9][a-z0-9._:-]{0,63}$</c>.</summary>
    public static bool IsValid(string id) =>
        id.Length is >= 1 and <= 64 && LowerAlnum(id[0]) && id.All(c => LowerAlnum(c) || c is '.' or '_' or ':' or '-');

    private static bool LowerAlnum(char c) => c is (>= 'a' and <= 'z') or (>= '0' and <= '9');
}
