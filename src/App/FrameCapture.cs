using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;

namespace FramePilot;

internal sealed record RecordedRun(Sample Sample, string File);

internal static class FrameCapture
{
    internal const string ToolName = "PresentMon-2.6.1-x64.exe";
    internal const int Delay = 12, Duration = 60;
    private const string Digest = "809C339627136CB618B1C702A330045614D90BED42A9A4C74F0D817D8142845A";

    internal static string CaptureDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FramePilot", "Captures");

    private static string PendingDirectory => Path.Combine(CaptureDirectory,"Unverified");

    internal static bool IsUnverified(string path) =>
        Path.GetFullPath(path).StartsWith(PendingDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    internal static bool NeedsConsent()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var user = new WindowsPrincipal(identity);
        return !user.IsInRole(WindowsBuiltInRole.Administrator)
            && !user.IsInRole(new SecurityIdentifier("S-1-5-32-559"));
    }

    internal static FileStream Verify(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException(Lang.T($"Рядом с FramePilot нужен {ToolName}. Ссылка есть в RUNBOOK.md. Можно также загрузить готовый CSV.", $"Place {ToolName} next to FramePilot. See RUNBOOK.md for the download link. You can also import an existing CSV."));
        var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            if (file.Length != 980320 || Convert.ToHexString(SHA256.HashData(file)) != Digest)
                throw new InvalidDataException(Lang.T("Контрольная сумма PresentMon не совпала. Запуск заблокирован.", "The PresentMon checksum did not match. Launch blocked."));
            return file;
        }
        catch { file.Dispose(); throw; }
    }

    internal static ProcessStartInfo Command(string tool, int pid, string output, bool elevate)
    {
        var start = new ProcessStartInfo(tool)
        {
            UseShellExecute = elevate,
            WorkingDirectory = Environment.SystemDirectory,
            WindowStyle = ProcessWindowStyle.Hidden,
            CreateNoWindow = !elevate
        };
        if (elevate) start.Verb = "runas";
        foreach (string arg in new[] {
            "--process_id", pid.ToString(), "--session_name", $"FramePilot-{Guid.NewGuid():N}",
            "--delay", Delay.ToString(), "--timed", Duration.ToString(), "--terminate_after_timed",
            "--no_track_input", "--no_console_stats", "--output_file", output })
            start.ArgumentList.Add(arg);
        return start;
    }

    internal static Process SingleGame()
    {
        var games = Process.GetProcessesByName("cs2");
        if (games.Length == 1) return games[0];
        foreach (var game in games) game.Dispose();
        throw new InvalidOperationException(games.Length == 0
            ? Lang.T("Запусти CS2, открой нужный момент повтора и нажми «Запись 60 с» ещё раз.", "Start CS2, cue the replay, and select “Record 60 s” again.")
            : Lang.T("Найдено несколько процессов CS2. Оставь только один.", "Multiple CS2 processes detected. Close the extra instances."));
    }

    internal static async Task<RecordedRun> Measure(Process game, bool elevate, Action<string> report,
        CancellationToken discard)
    {
        string tool = Path.Combine(AppContext.BaseDirectory, ToolName);
        using var locked = Verify(tool);
        string directory = CaptureDirectory;
        string pending=PendingDirectory;
        Directory.CreateDirectory(pending);
        string name=$"{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.csv";
        string path=Path.Combine(pending,name);
        if (game.HasExited) throw new InvalidOperationException(Lang.T("CS2 закрыта.", "CS2 is closed."));
        GetWindowThreadProcessId(GetForegroundWindow(), out uint active);
        if (elevate && active==game.Id)
            throw new InvalidOperationException(Lang.T("Запрос Windows может свернуть CS2. Перед началом записи перейди в FramePilot.", "The Windows permission prompt may minimize CS2. Switch to FramePilot before starting capture."));
        if (!game.Responding)
            throw new InvalidOperationException(Lang.T("CS2 не отвечает. Запись не запущена.", "CS2 is unresponsive. Capture did not start."));
        var start = Command(tool, game.Id, path, elevate);
        using var recorder = Start(start);
        var clock = Stopwatch.StartNew();
        bool lostFocus = false;
        // A timed PresentMon session stops itself. Never terminate other ETW sessions.
        while (!recorder.HasExited)
        {
            double elapsed = clock.Elapsed.TotalSeconds;
            if (elapsed > Delay + Duration + 15)
                throw new TimeoutException(Lang.T("PresentMon не завершил запись вовремя. Результат не засчитан.", "PresentMon did not finish in time. The run was excluded."));
            if (elapsed >= Delay && elapsed <= Delay + Duration)
            {
                GetWindowThreadProcessId(GetForegroundWindow(), out uint foreground);
                if (foreground != game.Id || game.HasExited) lostFocus = true;
            }
            report(Progress(elapsed, lostFocus, discard.IsCancellationRequested));
            await Task.Delay(200);
        }
        discard.ThrowIfCancellationRequested();
        if (recorder.ExitCode != 0)
            throw new InvalidOperationException(recorder.ExitCode == 6
                ? Lang.T("Windows отказала PresentMon в трассировке. Можно импортировать готовый CSV.", "Windows denied PresentMon permission to capture. You can import an existing CSV.")
                : Lang.T($"PresentMon завершился с кодом {recorder.ExitCode}. Замер не добавлен.", $"PresentMon exited with code {recorder.ExitCode}. The run was excluded."));
        if (game.HasExited)
            throw new InvalidOperationException(Lang.T("Процесс CS2 завершился. После запуска игры начни новый замер.", "CS2 exited. Restart the game and start a new capture."));
        if (lostFocus)
            throw new InvalidOperationException(Lang.T("CS2 потеряла фокус. Повтори замер, оставаясь в игре.", "CS2 lost focus. Repeat the capture and keep the game in focus."));
        report(Lang.T("Проверяю кадры и длительность…", "Checking frames and capture duration…"));
        var result = await Task.Run(() =>
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length is 0 or > 128 * 1024 * 1024)
                throw new InvalidDataException(Lang.T("Нет пригодного CSV. Проверь, что CS2 отрисовывает сцену.", "No usable CSV was recorded. Make sure CS2 is rendering a scene."));
            return Bench.ParseCapture(File.ReadAllText(path), game.Id, Duration);
        });
        discard.ThrowIfCancellationRequested();
        string accepted=Path.Combine(directory,name);
        File.Move(path,accepted);
        return new(result,accepted);
    }

    private static Process Start(ProcessStartInfo start)
    {
        try { return Process.Start(start) ?? throw new InvalidOperationException(Lang.T("Не удалось запустить PresentMon.", "Unable to start PresentMon.")); }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        { throw new OperationCanceledException(Lang.T("Запуск отменён.", "Launch canceled."), ex); }
    }

    internal static string Progress(double elapsed, bool interrupted, bool discard)
    {
        int left = Math.Max(0, (int)Math.Ceiling(Delay + Duration - elapsed));
        if (discard || interrupted)
            return (discard ? Lang.T("Замер исключён", "Run excluded") : Lang.T("Фокус CS2 потерян", "CS2 lost focus")) + Lang.T($" · до остановки записи {left} с", $" · capture stops in {left} s");
        if (elapsed < Delay) return Lang.T($"Переключись в CS2 · до старта {Math.Ceiling(Delay-elapsed)} с", $"Switch to CS2 · starts in {Math.Ceiling(Delay-elapsed)} s");
        return left > 0 ? Lang.T($"Идёт запись · осталось {left} с", $"Capturing · {left} s left") : Lang.T("Завершаю запись…", "Finishing capture…");
    }

    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint pid);
}
