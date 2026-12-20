using Microsoft.Win32;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace FramePilot;

internal sealed record PcSnapshot(string Cpu, string Gpu, string Memory, string Windows, string Driver,
    string? GameExe, bool MultiGpu, string[] Notes, DisplaySignal? Signal = null)
{
    public string[] NvidiaChanges { get; init; } = [];
}

internal static class PcProbe
{
    private const string SteamKey = @"HKEY_CURRENT_USER\Software\Valve\Steam";
    private static string Unknown => Lang.T("Нет данных", "Unavailable");
    private const uint Primary = 4;
    private static readonly Regex VdfToken = new("""//[^\r\n]*|"(?<value>(?:[^"\\]|\\.)*)"|(?<open>{)|(?<close>})""",
        RegexOptions.NonBacktracking | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(500));

    public static PcSnapshot Read(string? configPath)
    {
        string cpu = Reg(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString") ?? Unknown;
        var display = FindDisplay();
        string memory = GetPhysicallyInstalledSystemMemory(out ulong kib) && kib > 0
            ? Lang.T($"{kib / 1048576.0:0.#} ГиБ", $"{kib / 1048576.0:0.#} GiB")
            : Unknown;
        const string currentVersion = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
        var version = Environment.OSVersion.Version;
        string edition = version.Build >= 22000 ? "Windows 11" : "Windows 10";
        string release = Reg(currentVersion, "DisplayVersion") ?? "";
        var notes = new List<string>();
        string? game = FindGame(configPath);
        bool multiGpu = PresentPciDisplays() > 1;
        if (multiGpu) notes.Add(Lang.T("Обнаружено несколько аппаратных GPU.", "Multiple physical GPUs detected."));
        else if (display is { } d && (d.Flags & Primary) != 0) notes.Add(Lang.T("Определён адаптер основного дисплея.", "Detected the primary display adapter."));
        if (Reg(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\amd3dvcache", "ImagePath") is not null)
            notes.Add(Lang.T("Обнаружен драйвер AMD 3D V-Cache.", "Detected the AMD 3D V-Cache driver."));
        if (game != null)
        {
            var apps = new DirectoryInfo(Path.GetDirectoryName(game)!).Parent?.Parent?.Parent?.Parent?.Parent;
            var build = apps == null ? null : ReadBuildId(apps.FullName);
            notes.Add(build==null ? Lang.T("Установка CS2 найдена по данным Steam.", "Found the CS2 installation using Steam records.") : $"CS2   /   Steam Build {build}");
        }
        else notes.Add(Lang.T("Путь к cs2.exe не подтверждён.", "The path to cs2.exe could not be verified."));
        var runtime = Reg(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64", "Version");
        if (runtime != null && Regex.IsMatch(runtime, @"^v?[\d.]{4,24}$")) notes.Add("Visual C++ x64   " + runtime.TrimStart('v'));
        try
        {
            if (Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\GameDVR","AllowGameDVR",null) is 0)
                notes.Add(Lang.T("Запись Game DVR отключена политикой Windows.", "Game DVR recording is disabled by Windows policy."));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        if (LaunchFlags(configPath) is { Length: > 0 } flags) notes.Add(Lang.T($"В параметрах Steam указано {flags}.", $"Steam launch options include {flags}."));
        var games=System.Diagnostics.Process.GetProcessesByName("cs2");
        try
        {
            if (games.Length==1)
                notes.Add(Lang.T($"Текущий приоритет CS2 в Windows   /   {games[0].PriorityClass}", $"Current Windows process priority for CS2   /   {games[0].PriorityClass}"));
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
        finally { foreach (var process in games) process.Dispose(); }
        var signal=DisplaySignal.Read();
        notes.AddRange(DisplayAudit.Read(signal,configPath));
        notes.AddRange(NvidiaProbe.Read(game));
        return new(cpu, display?.Description ?? Unknown, memory, $"{edition} {release}".Trim() + $" · {version.Build}",
            GetDisplayDriver(display) ?? Unknown, game, multiGpu, [.. notes], signal)
            { NvidiaChanges = game==null ? [] : NvidiaProbe.Plan(game) };
    }

    private static string? Reg(string key, string name)
    {
        try { return (Registry.GetValue(key, name, null) as string)?.Trim() is { Length: > 0 } value ? value : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return null; }
    }

    private static DisplayDevice? FindDisplay()
    {
        DisplayDevice? first = null;
        for (uint index = 0; index < 64; index++)
        {
            DisplayDevice device = new() { Size = (uint)Marshal.SizeOf<DisplayDevice>() };
            if (!EnumDisplayDevicesW(null, index, ref device, 0)) break;
            if (device.Id?.StartsWith(@"PCI\VEN_", StringComparison.OrdinalIgnoreCase) != true) continue;
            if ((device.Flags & Primary) != 0) return device;
            first ??= device;
        }
        return first;
    }

    private static string? GetDisplayDriver(DisplayDevice? adapter)
    {
        const string hardwarePrefix = @"\Registry\Machine\";
        if (adapter?.Key is not { } key || !key.StartsWith(hardwarePrefix, StringComparison.OrdinalIgnoreCase))
            return null;
        return Reg(@"HKEY_LOCAL_MACHINE\" + key[hardwarePrefix.Length..], "DriverVersion");
    }

    private static int PresentPciDisplays()
    {
        Guid displayClass = new("4d36e968-e325-11ce-bfc1-08002be10318");
        const uint present = 2;
        nint list = SetupDiGetClassDevsW(ref displayClass, 0, 0, present);
        if (list == new nint(-1)) return 0;
        try
        {
            var physical = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (uint index = 0; index < 128; index++)
            {
                DeviceInfo info = new() { Size = (uint)Marshal.SizeOf<DeviceInfo>() };
                if (!SetupDiEnumDeviceInfo(list, index, ref info)) break;
                StringBuilder id = new(256);
                if (!SetupDiGetDeviceInstanceIdW(list, ref info, id, id.Capacity, out _)) continue;
                string value = id.ToString();
                if (IsKnownHardwareVendor(value))
                    physical.Add(value);
            }
            return physical.Count;
        }
        finally { SetupDiDestroyDeviceInfoList(list); }
    }

    private static bool IsKnownHardwareVendor(string id) =>
        id.StartsWith(@"PCI\VEN_10DE&", StringComparison.OrdinalIgnoreCase) ||
        id.StartsWith(@"PCI\VEN_1002&", StringComparison.OrdinalIgnoreCase) ||
        id.StartsWith(@"PCI\VEN_8086&", StringComparison.OrdinalIgnoreCase);

    private static string? SteamRoot(string? configPath)
    {
        if (configPath is not null)
        {
            var userData = new DirectoryInfo(configPath).Parent?.Parent?.Parent?.Parent;
            if (userData?.Name.Equals("userdata", StringComparison.OrdinalIgnoreCase) == true)
                return userData.Parent?.FullName;
        }
        return Reg(SteamKey, "SteamPath");
    }

    private static bool LocalDisk(string path) =>
        Path.IsPathFullyQualified(path) && path.Length >= 3 && char.IsAsciiLetter(path[0]) &&
        path[1] == ':' && new DriveInfo(path[..3]).DriveType is DriveType.Fixed or DriveType.Removable;

    private static string? FindGame(string? configPath)
    {
        try
        {
            string? root = SteamRoot(configPath);
            if (root == null || !LocalDisk(root)) return null;
            var libraries = ReadVdf(Path.Combine(root, "steamapps", "libraryfolders.vdf"))
                .Where(row => row.Path.Length == 3 && KeyIs(row.Path[0], "libraryfolders") &&
                    uint.TryParse(row.Path[1], NumberStyles.None, CultureInfo.InvariantCulture, out _) &&
                    KeyIs(row.Path[2], "path"))
                .Select(row => row.Value);
            foreach (var library in libraries.Prepend(root).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!LocalDisk(library)) continue;
                var apps = Path.Combine(library, "steamapps");
                var manifest = ReadVdf(Path.Combine(apps, "appmanifest_730.acf")).ToArray();
                if (!manifest.Any(row => At(row, "AppState", "appid") && row.Value == "730")) continue;
                string? installDir = manifest.FirstOrDefault(row => At(row, "AppState", "installdir")).Value;
                if (string.IsNullOrWhiteSpace(installDir) || installDir is "." or ".." ||
                    installDir.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) continue;
                string exe = Path.GetFullPath(Path.Combine(apps, "common", installDir, "game", "bin", "win64", "cs2.exe"));
                if (File.Exists(exe)) return exe;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or RegexMatchTimeoutException) { }
        return null;
    }

    private static string? ReadBuildId(string apps)
    {
        try
        {
            string? build = ReadVdf(Path.Combine(apps, "appmanifest_730.acf"))
                .FirstOrDefault(row => At(row,"AppState","buildid")).Value;
            return build != null && Regex.IsMatch(build, "^[0-9]{1,15}$") ? build : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or RegexMatchTimeoutException)
        {
            return null;
        }
    }

    private static string LaunchFlags(string? configPath)
    {
        if (configPath is null) return "";
        try
        {
            var account = new DirectoryInfo(configPath).Parent?.Parent?.Parent;
            if (account?.Parent?.Name.Equals("userdata", StringComparison.OrdinalIgnoreCase) != true || !LocalDisk(account.FullName)) return "";
            string? options = ReadVdf(Path.Combine(account.FullName, "config", "localconfig.vdf"))
                .LastOrDefault(row => At(row, "UserLocalConfigStore", "Software", "Valve", "Steam", "apps", "730", "LaunchOptions")).Value;
            if (options == null) return "";
            var labels = new List<string>();
            if (Regex.IsMatch(options, @"(?:^|\s)-high(?=\s|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                labels.Add("-high");
            var threads = Regex.Match(options, @"(?:^|\s)-threads[ \t]+([0-9]{1,3})(?=\s|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (threads.Success) labels.Add($"-threads {threads.Groups[1].Value}");
            return string.Join(Lang.T(" и ", " and "), labels);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or RegexMatchTimeoutException)
        {
            return "";
        }
    }

    private static bool KeyIs(string first, string second) => first.Equals(second, StringComparison.OrdinalIgnoreCase);

    private static bool At((string[] Path, string Value) row, params string[] path) =>
        row.Path.SequenceEqual(path, StringComparer.OrdinalIgnoreCase);

    private static IEnumerable<(string[] Path, string Value)> ReadVdf(string path)
    {
        const int limit = 8 * 1024 * 1024;
        if (!File.Exists(path)) yield break;
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (stream.Length > limit) yield break;
        byte[] bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        var names = new List<string>();
        string? key = null;
        foreach (Match match in VdfToken.Matches(Encoding.UTF8.GetString(bytes)))
        {
            if (match.Groups["open"].Success)
            {
                if (key == null || names.Count >= 32) yield break;
                names.Add(key);
                key = null;
            }
            else if (match.Groups["close"].Success)
            {
                if (key != null || names.Count == 0) yield break;
                names.RemoveAt(names.Count - 1);
            }
            else if (match.Groups["value"] is { Success: true } value)
            {
                string unescaped = value.Value.Replace("\\\"", "\"", StringComparison.Ordinal).Replace(@"\\", @"\", StringComparison.Ordinal);
                if (key == null) key = unescaped;
                else
                {
                    yield return ([.. names, key], unescaped);
                    key = null;
                }
            }
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayDevice
    {
        public uint Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceInfo
    {
        public uint Size;
        public Guid Class;
        public uint Instance;
        public nint Reserved;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern bool EnumDisplayDevicesW(string? device, uint ordinal, ref DisplayDevice output, uint flags);

    [DllImport("kernel32.dll")]
    private static extern bool GetPhysicallyInstalledSystemMemory(out ulong totalKilobytes);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint SetupDiGetClassDevsW(ref Guid classGuid, nint enumerator, nint window, uint flags);

    [DllImport("setupapi.dll")]
    private static extern bool SetupDiEnumDeviceInfo(nint list, uint index, ref DeviceInfo device);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern bool SetupDiGetDeviceInstanceIdW(nint list, ref DeviceInfo device, StringBuilder instanceId, int capacity, out int required);

    [DllImport("setupapi.dll")]
    private static extern bool SetupDiDestroyDeviceInfoList(nint list);
}
