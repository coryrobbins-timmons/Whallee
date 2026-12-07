using System.Globalization;
using Whallee.Core.Playback;

namespace Whallee.Core.Tests;

public class MpvIpcTests
{
    [Fact]
    public void ReadsThePositionOutOfMpvsReply() =>
        Assert.Equal(12.345, MpvIpc.ParseTimePos(
            "{\"data\":12.345,\"request_id\":7,\"error\":\"success\"}"));

    [Fact]
    public void ReadsAWholeNumberPosition() =>
        Assert.Equal(0d, MpvIpc.ParseTimePos(
            "{\"data\":0,\"request_id\":7,\"error\":\"success\"}"));

    /// <summary>
    /// A player that has not begun playing reports its position as JSON null. That is an answer, not
    /// a failure, and it must read as "no position" rather than as zero - reporting it as 0.00 would
    /// make a player that never started look perfectly aligned.
    /// </summary>
    [Fact]
    public void APositionOfJsonNullIsNoAnswer() =>
        Assert.Null(MpvIpc.ParseTimePos(
            "{\"data\":null,\"request_id\":7,\"error\":\"success\"}"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{\"request_id\":7,\"error\":\"property unavailable\"}")]
    [InlineData("{\"event\":\"playback-restart\"}")]
    public void GivesNothingForARepyItCannotRead(string? reply) =>
        Assert.Null(MpvIpc.ParseTimePos(reply));

    /// <summary>
    /// THE SILENT-FAILURE CASE. mpv always emits a '.' decimal separator. Parsing with the current
    /// culture on a machine set to a comma would read every position as unparseable, and this would
    /// report "no answer" for every player while looking like the pipe was at fault.
    /// </summary>
    [Fact]
    public void ReadsThePositionOnACommaDecimalMachine()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal(12.345, MpvIpc.ParseTimePos(
                "{\"data\":12.345,\"request_id\":7,\"error\":\"success\"}"));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void PauseCommandIsTheExactJsonMpvExpects() =>
        Assert.Equal("{\"command\":[\"set_property\",\"pause\",true]}",
                     MpvIpc.PauseCommand(true));

    [Fact]
    public void ResumeCommandIsTheExactJsonMpvExpects() =>
        Assert.Equal("{\"command\":[\"set_property\",\"pause\",false]}",
                     MpvIpc.PauseCommand(false));

    // THE BUG THIS GUARDS: interpolating a bool directly yields .NET's "True"/"False", which is not
    // valid JSON and which mpv rejects outright - and it would fail silently, because the pipe
    // write still succeeds. Assert the casing explicitly.
    [Fact]
    public void TheBooleanIsLowercaseJsonNotDotNetToString()
    {
        Assert.Contains("true", MpvIpc.PauseCommand(true));
        Assert.DoesNotContain("True", MpvIpc.PauseCommand(true));
        Assert.DoesNotContain("False", MpvIpc.PauseCommand(false));
    }

    // mpv reads its IPC as one JSON object per line, so the command itself must not contain a
    // newline - Send appends exactly one.
    [Fact]
    public void TheCommandCarriesNoNewlineOfItsOwn() =>
        Assert.DoesNotContain("\n", MpvIpc.PauseCommand(true));

    [Fact]
    public void SeekToStartIsTheExactJsonMpvExpects() =>
        Assert.Equal("{\"command\":[\"seek\",0,\"absolute\"]}", MpvIpc.SeekToStartCommand);

    // Same reason as the pause command above: mpv reads one JSON object per line and Send appends
    // exactly one newline.
    [Fact]
    public void TheSeekCommandCarriesNoNewlineOfItsOwn() =>
        Assert.DoesNotContain("\n", MpvIpc.SeekToStartCommand);

    [Theory]
    [InlineData("{\"data\":true,\"request_id\":8,\"error\":\"success\"}", true)]
    [InlineData("{\"data\":false,\"request_id\":8,\"error\":\"success\"}", false)]
    [InlineData("{\"request_id\":8,\"error\":\"property unavailable\"}", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void ReadsThePauseStateOutOfMpvsReply(string? reply, bool? expected) =>
        Assert.Equal(expected, MpvIpc.ParsePause(reply));

    /// <summary>The two queries must never answer each other: their replies share one pipe.</summary>
    [Fact]
    public void PauseAndTimePosQueriesUseDifferentRequestIds() =>
        Assert.NotEqual(MpvIpc.PauseRequestId, MpvIpc.TimePosRequestId);

    /// <summary>
    /// The 2026-12-07 fix: a session carries pause, seek and resume as consecutive lines on ONE
    /// connection, in the order sent - which is what keeps a pause from landing after its resume.
    /// Checked against a real named pipe standing in for mpv.
    /// </summary>
    [Fact]
    public async Task ASessionDeliversItsCommandsInOrderOnOneConnection()
    {
        var name = "whallee-test-" + Guid.NewGuid().ToString("N");
        // A real buffer, and the reader started BEFORE the writes: a zero-buffer pipe makes each
        // write wait for a read, which deadlocks a test that only reads at the end.
        await using var server = new System.IO.Pipes.NamedPipeServerStream(
            name, System.IO.Pipes.PipeDirection.In, 1, System.IO.Pipes.PipeTransmissionMode.Byte,
            System.IO.Pipes.PipeOptions.Asynchronous, inBufferSize: 4096, outBufferSize: 4096);

        var accept = server.WaitForConnectionAsync();
        var session = MpvIpc.OpenSession(name);
        Assert.NotNull(session);
        await accept.WaitAsync(TimeSpan.FromSeconds(5));

        using var reader = new StreamReader(server);
        var received = reader.ReadToEndAsync();

        Assert.True(session!.Send(MpvIpc.PauseCommand(true)));
        Assert.True(session.Send(MpvIpc.SeekToStartCommand));
        Assert.True(session.Send(MpvIpc.PauseCommand(false)));
        session.Dispose();

        var lines = (await received.WaitAsync(TimeSpan.FromSeconds(5)))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(new[]
        {
            MpvIpc.PauseCommand(true), MpvIpc.SeekToStartCommand, MpvIpc.PauseCommand(false)
        }, lines);
    }

    [Fact]
    public void ASessionToAPlayerThatIsNotThereIsNull() =>
        Assert.Null(MpvIpc.OpenSession("whallee-test-missing-" + Guid.NewGuid().ToString("N")));
}
