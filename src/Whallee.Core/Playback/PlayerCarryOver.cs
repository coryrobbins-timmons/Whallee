namespace Whallee.Core.Playback;

/// <summary>
/// Decides which displays can keep their running player through a config-change swap instead of
/// being relaunched.
/// </summary>
/// <remarks>
/// WHY THIS EXISTS. Every swap used to relaunch every display's player, even one whose clip had not
/// changed - so shuffling Display 1 made Display 3 visibly stop and restart. Owner-reported
/// 2026-11-23. A display keeps its player when nothing about what it should show has changed.
///
/// THE RULES, each for a reason:
/// - Same display, same clip (case-insensitive path), and the old player is still running.
/// - Scaling unchanged: scaling is a launch argument, so a scaling change has to relaunch.
/// - NO NEWLY LAUNCHED PLAYER IN THIS PASS SHOWS THE SAME CLIP. Freshly launched players are aligned
///   to one another; a kept one cannot be without a visible pause and seek. If another display is
///   starting the very same clip, the lockstep between them is worth the relaunch, so it is not
///   kept. With different clips there is nothing to keep in step.
///
/// Pure: the engine passes names and flags, so every rule is tested without a monitor or mpv.
/// </remarks>
public static class PlayerCarryOver
{
    public sealed record Incoming(string DeviceName, string Clip);

    public sealed record Outgoing(string DeviceName, string Clip, bool IsRunning);

    /// <returns>Device names whose outgoing player should be kept as it is.</returns>
    public static IReadOnlySet<string> Decide(
        IReadOnlyList<Incoming> incoming, IReadOnlyList<Outgoing> outgoing, bool scalingUnchanged)
    {
        var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!scalingUnchanged) return keep;

        // First pass: who COULD keep their player.
        foreach (var wanted in incoming)
        {
            var current = outgoing.FirstOrDefault(o =>
                string.Equals(o.DeviceName, wanted.DeviceName, StringComparison.OrdinalIgnoreCase));

            if (current is { IsRunning: true } &&
                string.Equals(current.Clip, wanted.Clip, StringComparison.OrdinalIgnoreCase))
                keep.Add(wanted.DeviceName);
        }

        // Second pass: drop any whose clip a relaunched display is about to start, so those two
        // come up aligned. Repeated until stable, because dropping one makes it relaunch too.
        bool changed;
        do
        {
            changed = false;
            var relaunchedClips = incoming
                .Where(i => !keep.Contains(i.DeviceName))
                .Select(i => i.Clip)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var device in keep.ToList())
            {
                var clip = incoming.First(i =>
                    string.Equals(i.DeviceName, device, StringComparison.OrdinalIgnoreCase)).Clip;

                if (relaunchedClips.Contains(clip))
                {
                    keep.Remove(device);
                    changed = true;
                }
            }
        }
        while (changed);

        return keep;
    }
}
