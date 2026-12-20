namespace FramePilot;

// Count interval endpoints in (0, 1s], (1s, 2s], ... . Omit the incomplete final second.
public sealed record FramePacing(IReadOnlyList<int> Seconds, double FastMs, double SlowMs)
{
    public bool Equals(FramePacing? other) => other != null && FastMs == other.FastMs &&
        SlowMs == other.SlowMs && Seconds.SequenceEqual(other.Seconds);

    public override int GetHashCode() => HashCode.Combine(FastMs, SlowMs, Seconds.Count);

    public int AtLeast(int target) => Seconds.Count(value => value >= target);

    // An average near a cap can also result from mixing fast and slow scenes.
    public bool NearCap(double fps)
    {
        if (fps <= 0 || !double.IsFinite(fps)) return false;
        double expected = 1000 / fps;
        return FastMs >= expected * .95 && SlowMs <= expected * 1.05;
    }

    internal static int[] CountSeconds(List<double> intervals, double totalMs)
    {
        // Bound allocations even for an untrusted CSV with extreme intervals.
        const double epsilon = 1e-7;
        if (totalMs < 1000 - epsilon || totalMs > 3600000 || !double.IsFinite(totalMs)) return [];
        int[] counts = new int[(int)Math.Floor((totalMs + epsilon) / 1000)];
        double elapsed = 0;
        foreach (double interval in intervals)
        {
            elapsed += interval;
            int bin = Math.Max(0, (int)Math.Ceiling((elapsed - epsilon) / 1000) - 1);
            if (bin >= counts.Length) break;
            counts[bin]++;
        }
        return counts;
    }
}

public enum ConstraintHint { Unknown, FrameLimit, Sync, Gpu, Mixed }

public static class RunAnalysis
{
    public static ConstraintHint Diagnose(Sample sample, Plan? plan)
    {
        if (sample.Source != SampleSource.PresentMon || sample.Pacing is not { } pacing) return ConstraintHint.Unknown;
        bool cap = plan is { Limit: > 0 } && pacing.NearCap(plan.Limit);
        bool sync = plan is { Vsync: 1 } && pacing.NearCap(plan.Refresh);
        bool gpu = sample.GpuBusyRatio is >= .95 and <= 1;
        if ((cap && sync) || ((cap || sync) && gpu)) return ConstraintHint.Mixed;
        if (cap) return ConstraintHint.FrameLimit;
        if (sync) return ConstraintHint.Sync;
        return gpu ? ConstraintHint.Gpu : ConstraintHint.Unknown;
    }
}
