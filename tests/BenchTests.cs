using System.Text;
using System.Text.Json;
using FramePilot;

public static class BenchTests
{
    public static void Run()
    {
        string streams="Application,ProcessID,SwapChainAddress,MsBetweenPresents\n"+
            string.Concat(Enumerable.Repeat("cs2.exe,1,0xA,2\n",1100));
        Reject<FormatException>(()=>Bench.Parse(streams+"cs2.exe,1,0xB,2"),"Mixed swap chains");
        Reject<FormatException>(()=>Bench.Parse(streams+"cs2.exe,2,0xA,2"),"Mixed processes");
        Reject<FormatException>(() => Bench.Parse(streams + "steam.exe,1,0xA,2"), "Conflicting application after CS2");
        var firstLineEnd = streams.IndexOf('\n') + 1;
        Reject<FormatException>(() => Bench.Parse(streams.Insert(firstLineEnd, "steam.exe,1,0xA,2\n")), "Conflicting application before CS2");
        Check(Bench.Parse(streams + "steam.exe,2,0xA,2").Single().FrameCount == 1100, "Separate Steam process excluded");
        Reject<FormatException>(() => Bench.Parse(streams + ",1,0xA,2"), "Empty application field");
        var manual = Bench.Parse("534.2 231.2\r\n\r\n500,1\t220,5");
        Check(manual.Length == 2 && manual[0].Fps == 534.2 && manual[1].Low == 220.5, "Manual pairs");
        var vprof = Bench.Parse(
            "another log entry\n[VProf] FPS: Avg=534.2, P1=231.2\n" +
            "[VProf] FPS : Avg = 532,5,P1 = 230,5\nfooter");
        Check(vprof.Length == 2 && vprof[1].Source == SampleSource.VProf && vprof[1].Fps == 532.5, "VProf pairs");
        Reject<FormatException>(() => Bench.Parse("FPS: Avg=534.2, P1=231.2\nFPS: Avg=531, P0=8"), "Malformed VProf");
        Reject<FormatException>(() => Bench.Parse("[VProf] FPS: Avg=534.2, P1=231.2x"), "VProf suffix");
        Reject<FormatException>(() => Bench.Parse("534.2 231.2\n[VProf] FPS: Avg=534.2, P1=231.2"), "Ambiguous text");
        Reject<FormatException>(() => Bench.Parse("0 231.2"), "Zero FPS");
        Reject<FormatException>(() => Bench.Parse("NaN 231.2"), "Non-finite FPS");
        Reject<FormatException>(() => Bench.Parse("534.2 231.2 extra"), "Malformed manual");

        var csv = new StringBuilder("\"Application\",\"MsBetweenPresents\",Comment\r\n")
            .AppendLine("cs2.exe,0,first")
            .AppendLine("steam.exe,1000,ignored")
            .AppendLine("\"C:\\Game,Apps\\CS2.EXE\",2,\"quoted, comment\"");
        for (var index = 1; index < 989; index++)
            csv.AppendLine("cs2.exe,2,");
        for (var index = 0; index < 11; index++)
            csv.AppendLine("cs2.exe,5,");
        var result = Bench.Parse(csv.ToString()).Single();
        Check(result.Source == SampleSource.PresentMon, "CSV source");
        Check(Close(result.Fps, 1_000_000d / (989 * 2 + 11 * 5)) && result.Low == 200, "CSV FPS and P99");
        Check(result.FrameCount == 1000 && result.DurationSeconds is double duration && Close(duration, 2.033),
            "PresentMon duration and frame count exclude leading zero and Steam");
        Check(JsonSerializer.Deserialize<Sample>(JsonSerializer.Serialize(result)) == result, "CSV source serialization");
        Reject<FormatException>(() => Bench.Parse("MsBetweenPresents\n2\n2"), "Incomplete frame capture");
        Reject<FormatException>(() => Bench.Parse("MsBetweenPresents,MsBetweenPresents\n2,3"), "Duplicate columns");
        Reject<FormatException>(() => Bench.Parse("MsBetweenPresents\n0\n0"), "Repeated zero time");
        var unlabelled = "MsBetweenPresents\n" + string.Concat(Enumerable.Repeat("2\n", 1000));
        Check(Bench.Parse(unlabelled).Single().Fps == 500, "Single application capture");

        string captureHeader = "Application,ProcessID,SwapChainAddress,MsBetweenPresents\n";
        string capture = captureHeader + string.Concat(Enumerable.Repeat("cs2.exe,16,0x000000000000000A,30\n", 1000));
        var thirty = Bench.ParseCapture("\uFEFF" + capture, 16, 30);
        Check(thirty.Pacing?.Seconds.Count==30 && thirty.Pacing.Seconds.Sum()==1000, "Frame count across windows");
        var steady = Bench.Parse("MsBetweenPresents\n"+string.Concat(Enumerable.Repeat("2\n",15000))).Single();
        Check(steady.Pacing?.AtLeast(500)==30 && steady.Pacing.AtLeast(501)==0,"Exact frame budget");
        Check(steady.Pacing?.NearCap(500)==true && !steady.Pacing.NearCap(240),"Stable cadence");
        var config = new Plan(2560,1440,240,500,0,4,[new(Planner.Machine,"fps_max","500","1000")]);
        Check(RunAnalysis.Diagnose(steady,config)==ConstraintHint.FrameLimit,"Frame limit hint");
        Check(RunAnalysis.Diagnose(steady,config with { Limit=0,Refresh=500,Vsync=1 })==ConstraintHint.Sync,"VSync hint");
        Check(RunAnalysis.Diagnose(steady with {GpuBusyRatio=.98},config)==ConstraintHint.Mixed,"Multiple possible constraints");
        Check(RunAnalysis.Diagnose(steady with {GpuBusyRatio=.98},null)==ConstraintHint.Gpu,"GPU hint");
        Check(RunAnalysis.Diagnose(steady,null)==ConstraintHint.Unknown,"No evidence");
        var varying=Bench.Parse("MsBetweenPresents\n"+string.Concat(Enumerable.Repeat("1\n3\n",7500))).Single();
        Check(varying.Fps==500 && !varying.Pacing!.NearCap(500),"Variable scene coincides with cap");
        Check(Planner.Refine(config,[varying,varying,varying]).Edits.Count==0,"Skip misleading limiter");
        Check(Planner.Refine(config,[steady,steady,steady]).Edits.Count==1,"Retain plausible limiter");
        var gap=Bench.Parse("MsBetweenPresents\n"+string.Concat(Enumerable.Repeat("1\n",1000))+"2000\n1\n").Single();
        Check(gap.Pacing?.Seconds is [1000,0,1],"Gap and incomplete second");
        Check(thirty.DurationSeconds == 30 && thirty.FrameCount == 1000, "Capture minimum boundary");
        Check(Bench.ParseCapture(capture.Replace("0x000000000000000A", "0xa"), 16, 30) == thirty, "Valid hexadecimal chain");
        var thirtyOneHalf = Bench.ParseCapture(capture.Replace(",30\n", ",31.5\n"), 16, 30);
        Check(thirtyOneHalf.DurationSeconds == 31.5, "Capture upper duration boundary");
        var fiftySeven = Bench.ParseCapture(capture.Replace(",30\n", ",57\n"), 16, 60);
        Check(fiftySeven.DurationSeconds == 57, "Capture lower duration boundary");
        Reject<FormatException>(() => Bench.ParseCapture(capture.Replace(",30\n", ",29.99\n"), 16, 30), "Capture below minimum duration");
        Reject<FormatException>(() => Bench.ParseCapture(capture.Replace(",30\n", ",31.51\n"), 16, 30), "Capture above tolerance");
        Reject<FormatException>(() => Bench.ParseCapture(capture.Replace(",30\n", ",56.99\n"), 16, 60), "Capture below tolerance");
        Reject<FormatException>(() => Bench.ParseCapture(captureHeader, 16, 30), "Capture without data");
        Reject<FormatException>(() => Bench.ParseCapture("", 16, 30), "Capture without headers");
        Reject<FormatException>(() => Bench.ParseCapture(unlabelled, 16, 30), "Capture without identifiers");
        Reject<FormatException>(() => Bench.ParseCapture(capture, 17, 30), "Capture wrong process ID");
        Reject<FormatException>(() => Bench.ParseCapture(capture + "steam.exe,17,0xA,30", 16, 30), "Capture foreign process");
        Reject<FormatException>(() => Bench.ParseCapture(capture + "cs2.exe,16,,30", 16, 30), "Capture empty chain address");
        Reject<FormatException>(() => Bench.ParseCapture(capture + "cs2.exe,16,0xxyz,30", 16, 30), "Capture invalid chain address");
        Reject<FormatException>(() => Bench.ParseCapture(capture + "cs2.exe,16,0x0,30", 16, 30), "Capture zero chain address");
        Reject<FormatException>(() => Bench.ParseCapture(capture + "cs2.exe,16,0xB,30", 16, 30), "Capture chain changed");
        _ = Bench.Compare([thirty, thirty, thirty], [thirtyOneHalf, thirty, thirty]);
        Reject<ArgumentException>(() => Bench.Compare([thirty, thirty, thirty], [fiftySeven, fiftySeven, fiftySeven]), "Different series durations");
        Reject<ArgumentException>(() => Bench.Compare([thirty, fiftySeven, thirty], [thirty, thirty, thirty]), "Different durations within series");
        Reject<ArgumentException>(() => Bench.Compare([result, result, result], [result, result, result]), "Short PresentMon runs");
        var missingDuration = thirty with { DurationSeconds = null };
        Reject<ArgumentException>(() => Bench.Compare([missingDuration, thirty, thirty], [thirty, thirty, thirty]), "Missing PresentMon duration");

        var round = Bench.Compare([new(500, 200), new(501, 201), new(499, 199)], [new(520, 201), new(522, 202), new(518, 200)]);
        Check(round.Keep && Close(round.FpsGain, 4) && Close(round.LowGain, 0.5), "Clear gain");
        Check(Bench.Compare(Repeat(100, 100), Repeat(103, 98)).Keep, "Exact acceptance bounds");
        Check(!Bench.Compare(Repeat(100, 100), Repeat(102.99, 100)).Keep, "Gain threshold");
        Check(!Bench.Compare(Repeat(100, 100), Repeat(110, 97.99)).Keep, "Low threshold");
        Check(!Bench.Compare([new(95, 100), new(100, 100), new(105, 100)], Repeat(110, 100)).Keep, "Noise boundary");
        Check(!Bench.Compare(Repeat(100, 100), [new(94, 100), new(106, 100), new(118, 100)]).Keep, "Candidate noise");
        Reject<ArgumentException>(() => Bench.Compare([new(5, 4)], Repeat(100, 100)), "Minimum runs");
        Reject<ArgumentException>(() => Bench.Compare(Repeat(100, 100), Repeat(double.PositiveInfinity, 100)), "Direct invalid sample");
        Reject<ArgumentException>(() => Bench.Compare(Repeat(500, 200), [result, result, result]), "Mixed measurement sources");
    }

    private static Sample[] Repeat(double fps, double low) => [new(fps, low), new(fps, low), new(fps, low)];

    private static bool Close(double actual, double expected) => Math.Abs(actual - expected) < 0.00001;

    private static void Check(bool condition, string test)
    {
        if (!condition)
            throw new InvalidOperationException($"Bench check failed: {test}");
    }

    private static void Reject<T>(Action action, string test) where T : Exception
    {
        try
        {
            action();
        }
        catch (T)
        {
            return;
        }
        throw new InvalidOperationException($"Bench check accepted invalid input: {test}");
    }
}
