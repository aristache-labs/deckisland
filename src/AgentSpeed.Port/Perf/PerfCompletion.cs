using AgentSpeed.Core.Parsing;
using AgentSpeed.Core.Work;

namespace AgentSpeed.Core.Perf;

/// <summary>
/// One completion of an agent (METRICS 6.11 <i>Completion order</i>): a response when it first became measured, or a tool
/// call when its first result was read.
/// </summary>
internal readonly record struct PerfCompletion(ParsedResponse? Response, WorkAction Action)
{
    public static PerfCompletion Of(ParsedResponse response) => new(response, default);

    public static PerfCompletion Of(in WorkAction action) => new(null, action);
}
