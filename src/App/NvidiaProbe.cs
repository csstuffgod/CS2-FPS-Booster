using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace FramePilot;

internal static class NvidiaProbe
{
    private const int SettingNotFound = -160;
    private const int ExecutableNotFound = -166;
    private const uint FrameCap = 0x10835002;
    private const uint VSync = 0x00A879CF;
    private const uint Power = 0x1057EB71;
    private const uint PreferredRefresh = 0x0064B541;
    private const uint TextureQuality = 0x00CE2691;
    private const uint AppControlledVSync = 0x60925292;
    private const uint ForcedOffVSync = 0x08416747;
    private static readonly object Gate = new();
    private static readonly (uint Id, string Russian, string English, uint SdkDefault)[] Settings =
    [
        (FrameCap, "Лимит FPS", "FPS limit", 0),
        (VSync, "V-Sync", "V-Sync", AppControlledVSync),
        (Power, "Электропитание", "Power management", 5),
        (PreferredRefresh, "Предпочтительная частота", "Preferred refresh rate", 0),
        (TextureQuality, "Фильтрация текстур", "Texture filtering", 0)
    ];

    public static string[] Read(string? gameExe = null)
    {
        try
        {
            return WithDriver(gameExe, driver =>
            {
                var report = new List<string>
                {
                    driver.HasApp ? Lang.T("NVIDIA · профиль cs2.exe", "NVIDIA · cs2.exe profile") : Lang.T("NVIDIA · глобальный профиль для cs2.exe", "NVIDIA · global profile for cs2.exe")
                };
                foreach (var setting in Settings)
                {
                    string label = Lang.T(setting.Russian, setting.English);
                    try
                    {
                        var value = driver.ReadSetting(setting.Id, setting.SdkDefault);
                        report.Add($"{label} · {Format(setting.Id, value.Number)} ({Source(value)})");
                    }
                    catch (DriverException ex) { report.Add(Lang.T($"{label} · чтение недоступно ({ex.Status})", $"{label} · unable to read ({ex.Status})")); }
                }
                return report.ToArray();
            });
        }
        catch (DllNotFoundException) { return [Lang.T("NVIDIA · драйвер NVAPI отсутствует", "NVIDIA · NVAPI driver unavailable")]; }
        catch (DriverException ex) { return [Lang.T($"NVIDIA · чтение профиля недоступно ({ex.Status})", $"NVIDIA · unable to read profile ({ex.Status})")]; }
        catch (Exception ex) when (ex is EntryPointNotFoundException or BadImageFormatException)
        { return [Lang.T("NVIDIA · установленный NVAPI несовместим", "NVIDIA · installed NVAPI is incompatible")]; }
    }

    internal static string[] Plan(string? gameExe = null)
    {
        try { return WithDriver(gameExe, driver => Describe(driver.MakePlan())); }
        catch (Exception ex) when (ex is DriverException or DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        { return []; }
    }

    private static string[] Describe(Change[] changes) => changes.Select(change =>
    {
        var setting = Settings.Single(setting => setting.Id == change.Id);
        string label = Lang.T(setting.Russian, setting.English);
        return Lang.T($"NVIDIA · {label} · {Format(change.Id, change.Before.Number)} ({Source(change.Before)}) → {Format(change.Id, change.After)} (профиль игры)", $"NVIDIA · {label} · {Format(change.Id, change.Before.Number)} ({Source(change.Before)}) → {Format(change.Id, change.After)} (game profile)");
    }).ToArray();

    internal static bool HasBackup(string storageDir) => File.Exists(BackupPath(storageDir));

    internal static void Apply(string storageDir, string[] approved, Action guard, string? gameExe = null)
    {
        lock (Gate)
        {
            string path = BackupPath(storageDir);
            if (File.Exists(path))
                throw new InvalidOperationException(Lang.T("У NVIDIA уже есть резервная копия FramePilot.", "A FramePilot backup already exists for the NVIDIA profile."));
            guard();
            var changes = WithDriver(gameExe, driver =>
            {
                var plan = driver.MakePlan();
                if (!Describe(plan).SequenceEqual(approved))
                    throw new InvalidOperationException(Lang.T("План NVIDIA изменился. Обнови отчёт.", "The NVIDIA plan changed. Refresh the report."));
                if (plan.Length == 0) return plan;

                guard();
                WriteBackup(path, plan);
                foreach (var change in plan) driver.Set(change.Id, change.After);
                guard();
                driver.Save();
                return plan;
            });

            if (changes.Length != 0 && !WithDriver(gameExe, driver =>
                    driver.IsDedicated() && changes.All(driver.IsApplied)))
                throw new InvalidOperationException(Lang.T("Драйвер NVIDIA не подтвердил изменения. Резервная копия сохранена.", "The NVIDIA driver could not verify the changes. The backup is available."));
        }
    }

    internal static void Restore(string storageDir, Action guard, string? gameExe = null)
    {
        lock (Gate)
        {
            string path = BackupPath(storageDir);
            guard();
            var payload = ReadBackup(path);
            var changes = JsonSerializer.Deserialize<Change[]>(payload);
            if (changes is null || changes.Length is < 1 or > 3 || changes.Any(change =>
                    change is null || change.Before.Location is < 0 or > 4 ||
                    Target(change.Id, change.Before.Number) != change.After) ||
                changes.Select(change => change.Id).Distinct().Count() != changes.Length)
                throw new InvalidDataException(Lang.T("Резервная копия NVIDIA некорректна.", "The NVIDIA backup is invalid."));
            WithDriver(gameExe, driver =>
            {
                if (!driver.IsDedicated() || changes.Any(change => !driver.IsRestored(change) && !driver.IsApplied(change)))
                    throw new InvalidOperationException(Lang.T("Профиль NVIDIA изменился. Проверь его перед восстановлением.", "The NVIDIA profile changed. Review it before restoring."));
                var pending = changes.Where(change => !driver.IsRestored(change)).ToArray();
                if (pending.Length == 0) return true;
                foreach (var change in pending)
                {
                    if (change.Before.UserOverride) driver.Set(change.Id, change.Before.Number);
                    else driver.Reset(change.Id);
                }
                guard();
                driver.Save();
                return true;
            });
            if (!WithDriver(gameExe, driver => driver.IsDedicated() && changes.All(driver.IsRestored)))
                throw new InvalidOperationException(Lang.T("Драйвер NVIDIA не подтвердил возврат. Резервная копия сохранена.", "The NVIDIA driver could not verify the restore. The backup is available."));
            if (!ReadBackup(path).AsSpan().SequenceEqual(payload))
                throw new InvalidOperationException(Lang.T("Резервная копия NVIDIA изменилась в процессе возврата.", "The NVIDIA backup changed during restore."));
            File.Delete(path);
        }
    }

    private static string BackupPath(string storageDir) => Path.Combine(storageDir, "nvidia-cs2-backup.json");

    private static byte[] ReadBackup(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length is <= 0 or > 4096)
            throw new InvalidDataException(Lang.T("Размер резервной копии NVIDIA некорректен.", "The NVIDIA backup has an invalid size."));
        var payload = new byte[(int)stream.Length];
        stream.ReadExactly(payload);
        return payload;
    }

    private static void WriteBackup(string path, Change[] changes)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(directory);
        var temp = Path.Combine(directory, $".nvidia-{Guid.NewGuid():N}.tmp");
        bool created = false;
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                JsonSerializer.Serialize(file, changes);
                file.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: false);
            created = false;
        }
        finally { if (created) File.Delete(temp); }
    }

    private static uint? Target(uint id, uint before) => (id, before) switch
    {
        (FrameCap, > 0 and <= 1023) => 0,
        (VSync, 0x47814940 or 0x32610244 or 0x71271021 or 0x13245256) => ForcedOffVSync,
        (Power, 0 or 2 or 3 or 4 or 5) => 1,
        _ => null
    };

    private sealed record Change(uint Id, DriverValue Before, uint After);

    private static string Format(uint id, uint value) => (id, value) switch
    {
        (FrameCap, 0) => Lang.T("выкл.", "off"),
        (FrameCap, <= 1023) => value + " FPS",
        (VSync, AppControlledVSync) => Lang.T("управляет игра", "application-controlled"),
        (VSync, ForcedOffVSync) => Lang.T("принудительно выкл.", "forced off"),
        (VSync, 0x47814940) => Lang.T("принудительно вкл.", "forced on"),
        (VSync, 0x32610244) => Lang.T("интервал 2", "interval 2"),
        (VSync, 0x71271021) => Lang.T("интервал 3", "interval 3"),
        (VSync, 0x13245256) => Lang.T("интервал 4", "interval 4"),
        (Power, 0) => Lang.T("адаптивный", "adaptive"),
        (Power, 1) => Lang.T("максимальная производительность", "prefer maximum performance"),
        (Power, 2) => Lang.T("управляет драйвер", "driver-controlled"),
        (Power, 3) => Lang.T("постоянная производительность", "consistent performance"),
        (Power, 4) => Lang.T("минимальная мощность", "minimum power"),
        (Power, 5) => Lang.T("оптимальная мощность", "optimal power"),
        (PreferredRefresh, 0) => Lang.T("управляет игра", "application-controlled"),
        (PreferredRefresh, 1) => Lang.T("максимально доступная", "highest available"),
        (TextureQuality, 0xfffffff6) => Lang.T("высокое качество", "high quality"),
        (TextureQuality, 0) => Lang.T("качество", "quality"),
        (TextureQuality, 10) => Lang.T("производительность", "performance"),
        (TextureQuality, 20) => Lang.T("высокая производительность", "high performance"),
        _ => Lang.T($"код 0x{value:X8}", $"code 0x{value:X8}")
    };

    private static string Source(DriverValue value) => value.Location switch
    {
        0 => value.Predefined ? Lang.T("заводской профиль игры", "built-in game profile") : Lang.T("профиль игры", "game profile"),
        1 => Lang.T("глобальный профиль", "global profile"),
        2 => Lang.T("базовый профиль", "base profile"),
        3 => Lang.T("по умолчанию", "default"),
        _ => Lang.T("по умолчанию NVAPI", "NVAPI default")
    };

    private static T WithDriver<T>(string? gameExe, Func<DriverSession, T> read)
    {
        lock (Gate)
        {
            var initialize = Import<SimpleCall>(0x0150e828);
            var unload = Import<SimpleCall>(0xd22bdd7e);
            var create = Import<CreateSession>(0x0694d52e);
            var destroy = Import<SessionCall>(0xdad9cff8);
            Check(initialize());
            try
            {
                Check(create(out nint session));
                try
                {
                    Check(Import<SessionCall>(0x375dbd6b)(session)); // LoadSettings
                    return read(new DriverSession(session, gameExe));
                }
                finally { destroy(session); }
            }
            finally { unload(); }
        }
    }

    private sealed class DriverSession
    {
        private readonly nint session;
        private readonly nint appProfile;
        private readonly nint globalProfile;
        private readonly nint baseProfile;
        public bool HasApp => appProfile != 0 && appProfile != globalProfile && appProfile != baseProfile;

        public DriverSession(nint session, string? gameExe)
        {
            this.session = session;
            Check(Import<GetProfile>(0x617bff9f)(session, out globalProfile));
            Check(Import<GetProfile>(0xda8466a0)(session, out baseProfile));
            var app = new ApplicationData { Version = ApplicationSize | (4u << 16) };
            var lookup = Import<FindApplication>(0xeee566b2);
            string name = gameExe is { Length: > 0 and < UnicodeLength } ? gameExe : "cs2.exe";
            int status = lookup(session, name, out nint found, ref app);
            if (status != ExecutableNotFound) Check(status);
            appProfile = status == 0 ? found : 0;
        }

        public DriverValue ReadSetting(uint id, uint defaultValue)
        {
            var get = Import<SettingCall>(0x73bf8338);
            DriverValue? ReadFrom(nint profile, int? scope)
            {
                var data = new SettingData { Version = SettingSize | (1u << 16) };
                var result = get(session, profile, id, ref data);
                if (result == SettingNotFound) return null;
                Check(result);
                if (data.Id != id || data.Type != 0 || data.Location > 3)
                    throw new DriverException(-1);
                int location = (int)data.Location;
                return new(data.Number, location == 0 ? scope ?? 0 : location, data.Predefined != 0);
            }
            return (HasApp ? ReadFrom(appProfile, null) : null) ??
                ReadFrom(globalProfile, 1) ??
                (baseProfile != globalProfile ? ReadFrom(baseProfile, 2) : null) ??
                new DriverValue(defaultValue, 4, true);
        }

        public bool IsDedicated()
        {
            if (!HasApp) return false;
            var profile = new ProfileData { Version = (uint)Marshal.SizeOf<ProfileData>() | (1u << 16) };
            Check(Import<ProfileInfo>(0x61cd6fd6)(session, appProfile, ref profile));
            if (!string.Equals(profile.Name, "Counter-strike 2", StringComparison.OrdinalIgnoreCase) ||
                profile.ApplicationCount is < 1 or > 2)
                return false;
            var applications = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var enumerate = Import<EnumApplications>(0x7fa2173a);
            for (uint index = 0; index < profile.ApplicationCount; index++)
            {
                var app = new ApplicationV1 { Version = (uint)Marshal.SizeOf<ApplicationV1>() | (1u << 16) };
                uint count = 1;
                Check(enumerate(session, appProfile, index, ref count, ref app));
                if (count != 1 || app.Name is null ||
                    !string.Equals(app.Name, "cs2.exe", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(app.Name, "csgos2.exe", StringComparison.OrdinalIgnoreCase))
                    return false;
                applications.Add(app.Name);
            }
            return applications.Count == profile.ApplicationCount && applications.Contains("cs2.exe");
        }

        public Change[] MakePlan()
        {
            if (!IsDedicated()) return [];
            var plan = new List<Change>();
            foreach (var setting in Settings.Take(3))
            {
                var current = ReadSetting(setting.Id, setting.SdkDefault);
                if (Target(setting.Id, current.Number) is { } target)
                    plan.Add(new(setting.Id, current, target));
            }
            return plan.ToArray();
        }

        private DriverValue ReadCurrent(uint id) => ReadSetting(id, Settings.Single(setting => setting.Id == id).SdkDefault);

        public bool IsApplied(Change change)
        {
            var value = ReadCurrent(change.Id);
            return value.UserOverride && value.Number == change.After;
        }

        public bool IsRestored(Change change)
        {
            var value = ReadCurrent(change.Id);
            return change.Before.UserOverride ? value.UserOverride && value.Number == change.Before.Number : !value.UserOverride;
        }

        public void Set(uint id, uint number)
        {
            var data = new SettingData { Version = SettingSize | (1u << 16), Id = id, Number = number };
            Check(Import<SetSetting>(0x577dd202)(session, appProfile, ref data));
        }

        public void Reset(uint id) => Check(Import<DeleteSetting>(0xe4a26362)(session, appProfile, id));
        public void Save() => Check(Import<SessionCall>(0xfcbc7e14)(session));
    }

    private readonly record struct DriverValue(uint Number, int Location, bool Predefined)
    {
        public bool UserOverride => Location == 0 && !Predefined;
    }

    private sealed class DriverException(int status) : InvalidOperationException(Lang.T($"Ошибка NVIDIA NVAPI ({status}).", $"NVIDIA NVAPI error ({status})."))
    {
        public int Status { get; } = status;
    }

    private static void Check(int status)
    {
        if (status != 0) throw new DriverException(status);
    }

    private static T Import<T>(uint id) where T : Delegate
    {
        nint address = QueryInterface(id);
        if (address == 0) throw new EntryPointNotFoundException();
        return Marshal.GetDelegateForFunctionPointer<T>(address);
    }

    [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint QueryInterface(uint id);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int SimpleCall();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int CreateSession(out nint session);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int SessionCall(nint session);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int GetProfile(nint session, out nint profile);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
    private delegate int FindApplication(nint session, string name, out nint profile, ref ApplicationData application);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int SettingCall(nint session, nint profile, uint id, ref SettingData setting);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int ProfileInfo(nint session, nint profile, ref ProfileData data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int EnumApplications(nint session, nint profile, uint index, ref uint count, ref ApplicationV1 app);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int SetSetting(nint session, nint profile, ref SettingData setting);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DeleteSetting(nint session, nint profile, uint id);

    // NVDRS_SETTING_V1 and NVDRS_APPLICATION_V4 from NVIDIA's nvapi.h.
    // Blittable layouts keep unused fields available for native writes without marshaling private strings.
    private const int UnicodeLength = 2048;
    private const int UnicodeBytes = UnicodeLength * 2;
    private const int ApplicationSize = 12 + 5 * UnicodeBytes;
    private const int SettingOffset = 4 + UnicodeBytes;
    private const int SettingUnionSize = 4 + 4096;
    private const int SettingValue = SettingOffset + 20 + SettingUnionSize;
    private const int SettingSize = SettingValue + SettingUnionSize;

    [StructLayout(LayoutKind.Explicit, Size = ApplicationSize)]
    private struct ApplicationData
    {
        [FieldOffset(0)] public uint Version;
    }

    [StructLayout(LayoutKind.Explicit, Size = SettingSize)]
    private struct SettingData
    {
        [FieldOffset(0)] public uint Version;
        [FieldOffset(SettingOffset)] public uint Id;
        [FieldOffset(SettingOffset + 4)] public uint Type;
        [FieldOffset(SettingOffset + 8)] public uint Location;
        [FieldOffset(SettingOffset + 12)] public uint Predefined;
        [FieldOffset(SettingValue)] public uint Number;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProfileData
    {
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = UnicodeLength)] public string? Name;
        public uint GpuSupport;
        public uint Predefined;
        public uint ApplicationCount;
        public uint SettingCount;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ApplicationV1
    {
        public uint Version;
        public uint Predefined;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = UnicodeLength)] public string? Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = UnicodeLength)] public string? FriendlyName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = UnicodeLength)] public string? Launcher;
    }
}
