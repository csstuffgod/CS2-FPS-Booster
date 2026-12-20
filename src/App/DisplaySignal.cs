using System.Runtime.InteropServices;

namespace FramePilot;

internal sealed record DisplayMode(int Width, int Height, int Hertz);

internal sealed record DisplaySignal(int Width, int Height, double Hertz, int MaxHertz, string? Color, int? Bits, bool? Hdr)
{
    public DisplayMode? Desktop { get; init; }
    public IReadOnlyList<DisplayMode> SupportedModes { get; init; } = [];
    public bool MultipleDisplays { get; init; }
    public string Summary => Lang.T($"{Width} × {Height} · {Math.Round(Hertz):0} Гц", $"{Width} × {Height} · {Math.Round(Hertz):0} Hz");
    public bool BelowMaximum => MaxHertz > 0 && Hertz + 1 < MaxHertz;

    public string Details
    {
        get
        {
            var values = new List<string> { Lang.T($"{Width} × {Height} · {Hertz:0.###} Гц", $"{Width} × {Height} · {Hertz:0.###} Hz") };
            if (MaxHertz > 0) values.Add(Lang.T($"до {MaxHertz} Гц при этом разрешении", $"up to {MaxHertz} Hz at this resolution"));
            if (Color is not null) values.Add(Color);
            if (Bits is int bits) values.Add(Lang.T($"{bits} бит", $"{bits}-bit"));
            if (Hdr is bool hdr) values.Add(hdr ? Lang.T("HDR вкл.", "HDR on") : Lang.T("HDR выкл.", "HDR off"));
            return string.Join(" · ", values);
        }
    }

    public static DisplaySignal? Read()
    {
        // The primary monitor contains the origin of the Windows desktop.
        var monitor = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromPoint(default, 1), ref monitor) || string.IsNullOrEmpty(monitor.Device))
            return null;

        const uint activePaths = 2;
        const int insufficientBuffer = 122;
        // A display can connect or disconnect while we are reading the topology.
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (GetDisplayConfigBufferSizes(activePaths, out uint pathCount, out uint modeCount) != 0 ||
                pathCount is 0 or > 1024 || modeCount is 0 or > 4096)
                return null;
            var paths = new PathInfo[pathCount];
            var modes = new ModeInfo[modeCount];
            int status = QueryDisplayConfig(activePaths, ref pathCount, paths, ref modeCount, modes, 0);
            if (status == insufficientBuffer) continue;
            if (status != 0) return null;
            return ReadPrimary(monitor.Device, paths, pathCount, modes, modeCount);
        }
        return null;
    }

    private static DisplaySignal? ReadPrimary(string device, PathInfo[] paths, uint pathCount, ModeInfo[] modes, uint modeCount)
    {
        PathInfo? primary = null;
        for (int i = 0; i < pathCount; i++)
        {
            var path = paths[i];
            var name = new SourceName { Header = Header(1, Marshal.SizeOf<SourceName>(), path.SourceAdapter, path.SourceId) };
            if (ReadSourceName(ref name) != 0) return null;
            if (!string.Equals(device, name.Device, StringComparison.OrdinalIgnoreCase)) continue;
            // A cloned desktop may have a different physical signal on each monitor.
            if (primary.HasValue) return null;
            primary = path;
        }

        if (primary is not { } output || output.TargetModeIndex >= modeCount) return null;
        var mode = modes[output.TargetModeIndex];
        if (mode.Type != 2 || mode.Id != output.TargetId || mode.Adapter != output.TargetAdapter ||
            mode.Width is 0 or > int.MaxValue || mode.Height is 0 or > int.MaxValue ||
            mode.VSyncNumerator == 0 || mode.VSyncDenominator == 0)
            return null;

        var color = new ColorInfo { Header = Header(15, Marshal.SizeOf<ColorInfo>(), output.TargetAdapter, output.TargetId) };
        bool? hdr = null;
        if (ReadColor(ref color) == 0)
            hdr = color.Mode switch { 2 => true, 0 or 1 => false, _ => null };
        else
        {
            // The older query reports advanced color without distinguishing HDR from WCG.
            color = new ColorInfo { Header = Header(9, Marshal.SizeOf<ColorInfo>() - sizeof(uint), output.TargetAdapter, output.TargetId) };
            if (ReadColor(ref color) != 0) color.Bits = 0;
        }

        var encoding = color.Bits == 0 ? null : color.Encoding switch
        {
            0 => "RGB",
            1 => "YCbCr 4:4:4",
            2 => "YCbCr 4:2:2",
            3 => "YCbCr 4:2:0",
            _ => null
        };
        var current = NewDevMode();
        DisplayMode? desktop = null;
        IReadOnlyList<DisplayMode> supported = [];
        if (EnumDisplaySettings(device, -1, ref current) &&
            current.Width is > 0 and <= int.MaxValue && current.Height is > 0 and <= int.MaxValue &&
            current.Frequency <= int.MaxValue)
        {
            desktop = new((int)current.Width, (int)current.Height, (int)current.Frequency);
            supported = ReadModes(device, current);
        }
        int width = (int)(output.Rotation is 2 or 4 ? mode.Height : mode.Width);
        int height = (int)(output.Rotation is 2 or 4 ? mode.Width : mode.Height);
        int maximum = desktop?.Width == width && desktop.Height == height
            ? supported.Where(candidate => candidate.Width == width && candidate.Height == height)
                .Select(candidate => candidate.Hertz).DefaultIfEmpty().Max()
            : 0;

        return new(width, height, (double)mode.VSyncNumerator / mode.VSyncDenominator,
            maximum, encoding, color.Bits is > 0 and <= 32 ? (int)color.Bits : null, hdr)
        {
            Desktop = desktop,
            SupportedModes = supported,
            MultipleDisplays = pathCount != 1 || GetSystemMetrics(80) != 1 // SM_CMONITORS
        };
    }

    private static IReadOnlyList<DisplayMode> ReadModes(string device, DevMode desktop)
    {
        var modes = new HashSet<DisplayMode>();
        for (int i = 0; i < 4096; i++)
        {
            var candidate = NewDevMode();
            if (!EnumDisplaySettings(device, i, ref candidate)) break;
            const uint interlaced = 2;
            if (candidate.Width is > 0 and <= int.MaxValue && candidate.Height is > 0 and <= int.MaxValue &&
                candidate.BitsPerPixel == desktop.BitsPerPixel &&
                (candidate.Flags & interlaced) == 0 &&
                candidate.Frequency is > 1 and <= int.MaxValue)
                modes.Add(new((int)candidate.Width, (int)candidate.Height, (int)candidate.Frequency));
        }
        return modes.ToArray();
    }

    private static DeviceHeader Header(uint type, int size, long adapter, uint id) =>
        new() { Type = type, Size = (uint)size, AdapterLow = (uint)adapter, AdapterHigh = (int)(adapter >> 32), Id = id };
    private static DevMode NewDevMode() => new() { Size = (ushort)Marshal.SizeOf<DevMode>() };

    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        public uint Size;
        public int Left, Top, Right, Bottom, WorkLeft, WorkTop, WorkRight, WorkBottom;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }

    // Explicit layouts map the native unions and keep DISPLAYCONFIG's array stride.
    [StructLayout(LayoutKind.Explicit, Size = 72)]
    private struct PathInfo
    {
        [FieldOffset(0)] public long SourceAdapter;
        [FieldOffset(8)] public uint SourceId;
        [FieldOffset(20)] public long TargetAdapter;
        [FieldOffset(28)] public uint TargetId;
        [FieldOffset(32)] public uint TargetModeIndex;
        [FieldOffset(40)] public uint Rotation;
    }

    [StructLayout(LayoutKind.Explicit, Size = 64)]
    private struct ModeInfo
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(4)] public uint Id;
        [FieldOffset(8)] public long Adapter;
        [FieldOffset(32)] public uint VSyncNumerator;
        [FieldOffset(36)] public uint VSyncDenominator;
        [FieldOffset(40)] public uint Width;
        [FieldOffset(44)] public uint Height;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceHeader
    {
        public uint Type, Size, AdapterLow;
        public int AdapterHigh;
        public uint Id;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SourceName
    {
        public DeviceHeader Header;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ColorInfo
    {
        public DeviceHeader Header;
        public uint Flags, Encoding, Bits, Mode;
    }

    [StructLayout(LayoutKind.Explicit, Size = 220)]
    private struct DevMode
    {
        [FieldOffset(68)] public ushort Size;
        [FieldOffset(84)] public uint Orientation;
        [FieldOffset(168)] public uint BitsPerPixel;
        [FieldOffset(172)] public uint Width;
        [FieldOffset(176)] public uint Height;
        [FieldOffset(180)] public uint Flags;
        [FieldOffset(184)] public uint Frequency;
    }

    [DllImport("user32.dll")]
    private static extern nint MonitorFromPoint(Point point, uint flags);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);

    [DllImport("user32.dll")]
    private static extern int QueryDisplayConfig(uint flags, ref uint pathCount, [Out] PathInfo[] paths,
        ref uint modeCount, [Out] ModeInfo[] modes, nint topology);

    [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")]
    private static extern int ReadSourceName(ref SourceName info);

    [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")]
    private static extern int ReadColor(ref ColorInfo info);

    [DllImport("user32.dll", EntryPoint = "EnumDisplaySettingsW", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettings(string device, int mode, ref DevMode info);
}
