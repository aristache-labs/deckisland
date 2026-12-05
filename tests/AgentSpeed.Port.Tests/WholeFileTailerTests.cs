using System.Text;
using AgentSpeed.Core.IO;
using AgentSpeed.Core.Monitoring;
using AgentSpeed.Core.Parsing;
using static AgentSpeed.Core.Tests.ZstdFrames;

namespace AgentSpeed.Core.Tests;

public sealed class WholeFileTailerTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void ZstSingleFrameIsDecodedWhole()
    {
        var path = Zst("rollout.jsonl.zst", Frame("one\ntwo\n"u8, contentSize: true));
        var tailer = new ZstStreamTailer(path);
        var lines = new LineCollector();

        var result = tailer.ReadAppended(lines);

        Assert.Equal(["one", "two"], lines.Take());
        Assert.Equal(0, lines.Malformed);
        Assert.False(result.WasReset);
        Assert.Equal(new FileInfo(path).Length, result.Length);
        Assert.Equal(result.Length, result.BytesRead);
        Assert.Equal(result.Length, tailer.Offset);
        Assert.Equal(result.Length, tailer.TotalBytesRead);
    }

    [Fact]
    public void ZstLinesMayCrossFrameBoundaries()
    {
        var path = Zst("rollout.jsonl.zst", Text("one\ntw"), Text("o\nthr"), Text("ee\nfour\n"));
        var lines = new LineCollector();

        new ZstStreamTailer(path).ReadAppended(lines);

        Assert.Equal(["one", "two", "three", "four"], lines.Take());
        Assert.Equal(0, lines.Malformed);
    }

    [Fact]
    public void ZstLinesLongerThanOneReadChunkStayWhole()
    {
        var big = new string('x', 1_500_000);
        var path = Zst("rollout.jsonl.zst", Frame(Encoding.UTF8.GetBytes("s\n" + big + "\nt\r\n"), contentSize: true));
        var lines = new LineCollector();

        new ZstStreamTailer(path).ReadAppended(lines);

        Assert.Equal(["s", big, "t"], lines.Take());
    }

    [Fact]
    public void ZstSkippableFramesAreSkipped()
    {
        var path = Zst("rollout.jsonl.zst", Skippable(12), Lines("a"), Skippable(16, variant: 7), Lines("b"));
        var lines = new LineCollector();

        new ZstStreamTailer(path).ReadAppended(lines);

        Assert.Equal(["a", "b"], lines.Take());
        Assert.Equal(0, lines.Malformed);
    }

    [Fact]
    public void ZstIncompleteTrailingLineIsNotEmitted()
    {
        var path = Zst("rollout.jsonl.zst", Text("a\nb"));
        var tailer = new ZstStreamTailer(path);
        var lines = new LineCollector();

        tailer.ReadAppended(lines);
        Assert.Equal(["a"], lines.Take());

        Write(path, Text("a\nb\n"));
        var reread = tailer.ReadAppended(lines);

        Assert.True(reread.WasReset);
        Assert.Equal(["a", "b"], lines.Take());
    }

    [Fact]
    public void ZstGarbageAfterAFrameCountsOneMalformedLineAndKeepsEarlierLines()
    {
        var path = Zst("rollout.jsonl.zst", Lines("a", "b"), Enumerable.Repeat((byte)0xAB, 32).ToArray(), Lines("c"));
        var lines = new LineCollector();

        var result = new ZstStreamTailer(path).ReadAppended(lines);

        Assert.Equal(["a", "b"], lines.Take());
        Assert.Equal(1, lines.Malformed);
        Assert.Equal(new FileInfo(path).Length, result.BytesRead);
    }

    [Fact]
    public void ZstTruncatedStreamCountsOneMalformedLine()
    {
        var whole = Lines("c", "d", "e");
        var path = Zst("rollout.jsonl.zst", Lines("a", "b"), whole[..^5]);
        var lines = new LineCollector();

        new ZstStreamTailer(path).ReadAppended(lines);

        // Streamed blocks of the cut frame may still be decoded; its incomplete last line never is.
        Assert.Equal(["a", "b"], lines.Lines.Take(2));
        Assert.DoesNotContain("e", lines.Lines);
        Assert.Equal(1, lines.Malformed);
    }

    [Fact]
    public void ZstBadChecksumCountsOneMalformedLine()
    {
        var broken = Lines("x", "y");
        broken[^1] ^= 0xFF;
        var path = Zst("rollout.jsonl.zst", Lines("a"), broken);
        var lines = new LineCollector();

        new ZstStreamTailer(path).ReadAppended(lines);

        Assert.Equal("a", lines.Lines[0]);
        Assert.Equal(1, lines.Malformed);
    }

    [Fact]
    public void UnchangedZstIsNotReadAgain()
    {
        var path = Zst("rollout.jsonl.zst", Lines("a", "b"));
        var tailer = new ZstStreamTailer(path);
        var lines = new LineCollector();
        tailer.ReadAppended(lines);
        lines.Take();

        var again = tailer.ReadAppended(lines);

        Assert.Equal(0, again.BytesRead);
        Assert.False(again.WasReset);
        Assert.Empty(lines.Lines);
        Assert.Equal(new FileInfo(path).Length, tailer.TotalBytesRead);
    }

    [Fact]
    public void RewrittenZstIsReadAgainFromTheStartAndAsksForAReset()
    {
        var path = Zst("rollout.jsonl.zst", Lines("a", "b"));
        var tailer = new ZstStreamTailer(path);
        var lines = new LineCollector();
        tailer.ReadAppended(lines);
        lines.Take();

        Write(path, Lines("a", "b", "c"));
        var reread = tailer.ReadAppended(lines);

        Assert.True(reread.WasReset);
        Assert.Equal(["a", "b", "c"], lines.Take());
        Assert.Equal(new FileInfo(path).Length, reread.BytesRead);
    }

    [Fact]
    public void ZstWithTheSameLengthButANewModificationTimeIsReadAgain()
    {
        var path = Zst("rollout.jsonl.zst", Lines("a"));
        var stamp = new DateTime(2026, 10, 20, 10, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(path, stamp);
        var tailer = new ZstStreamTailer(path);
        var lines = new LineCollector();
        tailer.ReadAppended(lines);
        lines.Take();

        Write(path, Lines("b"));
        File.SetLastWriteTimeUtc(path, stamp.AddMinutes(1));
        var reread = tailer.ReadAppended(lines);

        Assert.True(reread.WasReset);
        Assert.Equal(["b"], lines.Take());
    }

    [Fact]
    public void ZstStartedAtItsLengthIsNotReadUntilItChanges()
    {
        var path = Zst("rollout.jsonl.zst", Lines("old"));
        var tailer = new ZstStreamTailer(path);
        var lines = new LineCollector();

        tailer.StartAt(new FileInfo(path).Length);
        var first = tailer.ReadAppended(lines);
        Assert.Equal(0, first.BytesRead);
        Assert.Empty(lines.Lines);

        Write(path, Lines("old", "new"));
        var changed = tailer.ReadAppended(lines);

        Assert.Equal(["old", "new"], lines.Take());
        Assert.True(changed.WasReset);
    }

    [Fact]
    public void ZstStartedAtZeroIsReadAndPrimingAtTheLengthIsNot()
    {
        var path = Zst("rollout.jsonl.zst", Lines("a"));
        var lines = new LineCollector();

        var started = new ZstStreamTailer(path);
        started.StartAt(0);
        started.ReadAppended(lines);
        Assert.Equal(["a"], lines.Take());

        var primed = new ZstStreamTailer(path);
        primed.Prime(long.MaxValue);
        Assert.Equal(0, primed.ReadAppended(lines).BytesRead);
        Assert.Empty(lines.Lines);
    }

    [Fact]
    public void ZstReadHonoursCancellation()
    {
        var path = Zst("rollout.jsonl.zst", Lines("a"));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() => new ZstStreamTailer(path).ReadAppended(new LineCollector(), cancelled.Token));
    }

    [Fact]
    public void DocumentIsHandedOverAsOneLine()
    {
        const string Json = "{\n  \"sessionId\": \"s\",\n  \"messages\": []\n}\n";
        var path = _temp.WriteFile("chats/session.json", Json);
        var tailer = new DocumentTailer(path);
        var lines = new LineCollector();

        var result = tailer.ReadAppended(lines);

        Assert.Equal([Json], lines.Take());
        Assert.False(tailer.Oversized);
        Assert.False(result.WasReset);
        Assert.Equal(Json.Length, result.BytesRead);
        Assert.Equal(Json.Length, tailer.Offset);
    }

    [Fact]
    public void DocumentIsReadAgainOnlyWhenItChangesAndNeverAsksForAReset()
    {
        var path = _temp.WriteFile("chats/session.json", "{\"sessionId\":\"a\"}");
        var tailer = new DocumentTailer(path);
        var lines = new LineCollector();
        tailer.ReadAppended(lines);
        lines.Take();

        Assert.Equal(0, tailer.ReadAppended(lines).BytesRead);
        Assert.Empty(lines.Lines);

        File.WriteAllText(path, "{\"sessionId\":\"b\",\"messages\":[]}");
        var reread = tailer.ReadAppended(lines);

        Assert.False(reread.WasReset);
        Assert.Equal(["{\"sessionId\":\"b\",\"messages\":[]}"], lines.Take());
    }

    [Fact]
    public void EmptyDocumentIsHandedOverAsAnEmptyLine()
    {
        var path = _temp.WriteFile("chats/session.json", string.Empty);
        var lines = new LineCollector();

        new DocumentTailer(path).ReadAppended(lines);

        Assert.Equal([string.Empty], lines.Take());
    }

    [Fact]
    public void OversizedDocumentIsNotRead()
    {
        var path = _temp.WriteFile("chats/session.json", "{}");
        SetLength(path, DocumentTailer.MaxBytes + 1L);
        var tailer = new DocumentTailer(path);
        var lines = new LineCollector();

        var result = tailer.ReadAppended(lines);

        Assert.True(tailer.Oversized);
        Assert.Equal(0, result.BytesRead);
        Assert.Empty(lines.Lines);
        Assert.Equal(DocumentTailer.MaxBytes + 1L, tailer.Offset);

        File.WriteAllText(path, "{\"sessionId\":\"s\"}");
        tailer.ReadAppended(lines);

        Assert.False(tailer.Oversized);
        Assert.Equal(["{\"sessionId\":\"s\"}"], lines.Take());
    }

    [Theory]
    [InlineData("rollout.jsonl.zst", typeof(ZstStreamTailer))]
    [InlineData("ROLLOUT.JSONL.ZST", typeof(ZstStreamTailer))]
    [InlineData("session.json", typeof(DocumentTailer))]
    [InlineData("session.JSON", typeof(DocumentTailer))]
    [InlineData("session.v4.jsonl.zstd", typeof(ZstdFrameTailer))]
    [InlineData("rollout.jsonl", typeof(FileTailer))]
    [InlineData("session.jsonl", typeof(FileTailer))]
    public void TailerIsChosenByFileName(string name, Type expected) =>
        Assert.IsType(expected, TranscriptTailer.For(Path.Combine(_temp.Path, name)));

    internal static void SetLength(string path, long length)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        stream.SetLength(length);
    }

    private string Zst(string name, params byte[][] frames) => ZstdFrames.Write(_temp.Combine(name), frames);
}

/// <summary>Compressed Codex rollouts (METRICS 5.3) through the monitor.</summary>
public sealed class CompressedCodexMonitorTests : IDisposable
{
    private const string ThreadId = "thread-z";

    private readonly TempDirectory _temp = new();
    private readonly long _now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    private readonly long _todayStart;

    public CompressedCodexMonitorTests()
    {
        _todayStart = _now - 3_600_000;
        Directory.CreateDirectory(CodexRoot);
    }

    private string CodexRoot => _temp.Combine("codex", "sessions");

    public void Dispose() => _temp.Dispose();

    // A turn of thread-z: input 6000 (5000 cached), output as given, 40 reasoning; usage 4 s after the turn starts.
    private static string[] Turn(long t, string responseId, long output) =>
    [
        CodexLines.SessionMeta(t, ThreadId, "/home/me/comet"),
        CodexLines.TurnContext(t + 10, "gpt-6.1-sol-mini"),
        CodexLines.TaskStarted(t + 1000),
        CodexLines.UsageRecord(t + 4000, responseId, CodexLines.Usage(6000, 5000, output, 40), ThreadId),
        CodexLines.TaskComplete(t + 4100),
    ];

    private static string[] SecondTurn(long t, string responseId, long output) =>
    [
        CodexLines.TaskStarted(t + 1000),
        CodexLines.UsageRecord(t + 4000, responseId, CodexLines.Usage(6300, 6000, output, 0), ThreadId),
        CodexLines.TaskComplete(t + 4100),
    ];


    private static void SetModified(string path, long unixMs) =>
        File.SetLastWriteTimeUtc(path, DateTime.UnixEpoch.AddMilliseconds(unixMs));


    private string WriteZst(string name, string[] lines) => ZstdFrames.Write(
        Path.Combine(CodexRoot, "2026", "10", "20", name),
        Frame(Encoding.UTF8.GetBytes(string.Concat(lines.Select(l => l + "\n"))), contentSize: true));

}
