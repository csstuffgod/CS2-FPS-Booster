using System.Text;
using FramePilot;

public static class StartupConfigTests
{
    public static void Run()
    {
        using var temp = new Scratch();
        var startup = temp.Startup;
        var approved = temp.Plan();
        Check(approved.Length == 2, "missing autoexec plan");
        temp.Apply(approved);
        Check(File.ReadAllText(startup).Contains("fps_max 0") && temp.Plan().Length == 0 && temp.HasBackup(),
            "missing autoexec apply and idempotence");
        temp.Restore();
        Check(!File.Exists(startup) && !temp.HasBackup(), "undo new autoexec");

        byte[] original = [0xef, 0xbb, 0xbf, ..Encoding.UTF8.GetBytes("// комментарий\r\nbind \"z\" \"slot1;slot2\"")];
        File.WriteAllBytes(startup, original);
        temp.Apply(temp.Plan());
        Check(File.ReadAllBytes(startup).AsSpan().StartsWith(original), "BOM and no final newline retained");
        Check(File.ReadAllText(startup).Contains("slot2\"\r\n// BEGIN FRAMEPILOT CS2\r\n"),
            "separate appended block and preserve CRLF");
        temp.Restore();
        Check(File.ReadAllBytes(startup).SequenceEqual(original), "restore byte exact");

        temp.Apply(temp.Plan());
        File.AppendAllText(startup, "sensitivity 2\r\n");
        temp.Restore();
        Check(File.ReadAllBytes(startup).SequenceEqual(
            original.Concat(Encoding.UTF8.GetBytes("\r\nsensitivity 2\r\n"))), "restore preserves new subsequent lines");

        byte[] legacy=[47,47,32,0xcf,0xf0,0xee,0xe1,0xe0];
        File.WriteAllBytes(startup,legacy);
        temp.Apply(temp.Plan());
        Check(File.ReadAllBytes(startup).AsSpan().StartsWith(legacy),"legacy bytes preserved");
        temp.Restore();
        Check(File.ReadAllBytes(startup).SequenceEqual(legacy),"legacy byte exact undo");
        const string existing = "// fps_max 30 ignored\nFPS_MAX 900\n";
        File.WriteAllText(startup, existing);
        Check(temp.Plan().Length == 2 && temp.Explain()!.Contains("fps_max"), "show precedence over earlier values");
        temp.Apply(temp.Plan());
        Check(File.ReadAllText(startup).StartsWith(existing) && File.ReadAllText(startup).Contains("fps_max 0"),
            "user command preserved with later value appended");
        temp.Restore();
        Check(File.ReadAllText(startup) == existing, "restore on existing command");
        File.WriteAllText(startup, "fps_max \"0\"\ncl_allow_animated_avatars false\n");
        Check(temp.Plan().Length == 0 && temp.Explain()!.Contains("уже заданы"), "identical settings are skipped");

        File.WriteAllText(startup, "exec custom\nalias x \"fps_max 10\"; x; fps_max 0 // trailing comment");
        Check(temp.Plan().Single().Contains("avatars"), "allow exec, alias and separators with final value deduplicated");
        foreach (string malformed in new[] { "bind \"missing", "fps_max 0\u0000" })
        {
            File.WriteAllText(startup, malformed);
            Check(temp.Plan().Length == 0 && temp.Explain() is not null, "skip ambiguous cfg");
        }
        File.WriteAllText(startup, "// original");
        approved = temp.Plan();
        File.WriteAllText(startup, "fps_max 0");
        RequireFailure(() => temp.Apply(approved), "stale approval");
        Check(!temp.HasBackup() && File.ReadAllText(startup) == "fps_max 0", "no stale write");

        File.WriteAllText(startup, "");
        temp.Apply(temp.Plan());
        File.WriteAllText(startup, File.ReadAllText(startup).Replace("fps_max 0", "fps_max 800"));
        RequireFailure(temp.Restore, "edited managed block");
        Check(temp.HasBackup() && File.ReadAllText(startup).Contains("fps_max 800"), "edited content and backup preserved");
        File.WriteAllText(startup, File.ReadAllText(startup).Replace("fps_max 800", "fps_max 0"));
        temp.Restore();
        Check(File.Exists(startup) && File.ReadAllBytes(startup).Length == 0 && !temp.HasBackup(), "empty original preserved");

        RequireFailure(() => temp.Apply(temp.Plan(), () => throw new InvalidOperationException("guard")), "apply guard");
        Check(!temp.HasBackup() && File.ReadAllBytes(startup).Length == 0, "guard blocks file changes");
        Check(StartupConfig.Plan(null).Length == 0, "missing game path");
        Console.WriteLine("PASS autoexec plan, append, conflict detection, idempotence, byte-accurate restore and guard");
    }

    private static void Check(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException("FAILED autoexec " + name);
    }

    private static void RequireFailure(Action action, string name)
    {
        try { action(); }
        catch (InvalidOperationException) { return; }
        throw new InvalidOperationException("FAILED autoexec " + name);
    }

    private sealed class Scratch : IDisposable
    {
        private readonly string root = Directory.CreateTempSubdirectory("FramePilot-Startup-").FullName;
        private string Storage => Path.Combine(root, "storage");
        public string Startup => Path.Combine(root, "game", "csgo", "cfg", "autoexec.cfg");
        private string Exe => Path.Combine(root, "game", "bin", "win64", "cs2.exe");

        public Scratch()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Exe)!);
            Directory.CreateDirectory(Path.GetDirectoryName(Startup)!);
            File.WriteAllBytes(Exe, []);
        }

        public string[] Plan() => StartupConfig.Plan(Exe);
        public string? Explain() => StartupConfig.Explain(Exe);
        public void Apply(string[] changes, Action? guard = null) => StartupConfig.Apply(Storage, changes, guard ?? (() => { }), Exe);
        public void Restore() => StartupConfig.Restore(Storage, () => { }, Exe);
        public bool HasBackup() => StartupConfig.HasBackup(Storage, Exe);
        public void Dispose() => Directory.Delete(root, recursive: true);
    }
}
