using Whallee.Core.Playback;
using static Whallee.Core.Playback.PlayerCarryOver;

namespace Whallee.Core.Tests;

public class PlayerCarryOverTests
{
    private const string D1 = @"\\.\DISPLAY1", D2 = @"\\.\DISPLAY5", D3 = @"\\.\DISPLAY6";

    /// <summary>The 2026-11-23 report: shuffle Display 1, and Displays 2 and 3 must not restart.</summary>
    [Fact]
    public void OnlyTheChangedDisplayRelaunches()
    {
        var keep = Decide(
            new[] { new Incoming(D1, "new.mp4"), new Incoming(D2, "b.mp4"), new Incoming(D3, "c.mp4") },
            new[] { new Outgoing(D1, "a.mp4", true), new Outgoing(D2, "b.mp4", true), new Outgoing(D3, "c.mp4", true) },
            scalingUnchanged: true);

        Assert.Equal(new[] { D2, D3 }, keep.OrderBy(d => d));
    }

    [Fact]
    public void AScalingChangeRelaunchesEverything()
    {
        var keep = Decide(
            new[] { new Incoming(D1, "a.mp4") },
            new[] { new Outgoing(D1, "a.mp4", true) },
            scalingUnchanged: false);

        Assert.Empty(keep);
    }

    [Fact]
    public void ADeadPlayerIsRelaunched()
    {
        var keep = Decide(
            new[] { new Incoming(D1, "a.mp4") },
            new[] { new Outgoing(D1, "a.mp4", IsRunning: false) },
            scalingUnchanged: true);

        Assert.Empty(keep);
    }

    [Fact]
    public void ComparesClipPathsIgnoringCase()
    {
        var keep = Decide(
            new[] { new Incoming(D1, @"C:\Lib\Forest.mp4") },
            new[] { new Outgoing(D1, @"c:\lib\forest.MP4", true) },
            scalingUnchanged: true);

        Assert.Contains(D1, keep);
    }

    /// <summary>
    /// "Apply to all" with the clip Display 3 already shows: all three must come up in lockstep,
    /// so Display 3 relaunches with the others rather than being left out of the alignment.
    /// </summary>
    [Fact]
    public void ADisplayIsNotKeptWhenARelaunchedDisplayStartsTheSameClip()
    {
        var keep = Decide(
            new[] { new Incoming(D1, "c.mp4"), new Incoming(D2, "c.mp4"), new Incoming(D3, "c.mp4") },
            new[] { new Outgoing(D1, "a.mp4", true), new Outgoing(D2, "b.mp4", true), new Outgoing(D3, "c.mp4", true) },
            scalingUnchanged: true);

        Assert.Empty(keep);
    }

    [Fact]
    public void ANewDisplayWithNoPlayerYetIsLaunched()
    {
        var keep = Decide(
            new[] { new Incoming(D1, "a.mp4"), new Incoming(D2, "b.mp4") },
            new[] { new Outgoing(D1, "a.mp4", true) },
            scalingUnchanged: true);

        Assert.Equal(new[] { D1 }, keep);
    }
}
