using AgentSpeed.Core.IO.Sqlite;
namespace AgentSpeed.Core.History;

internal sealed partial class HistoryStore
{
    // agent-speed keeps remote hosts' rows in tables of their own; there are no remote hosts here.
    private static void CreateRemoteTables(SqliteConnection connection)
    {
    }
}
