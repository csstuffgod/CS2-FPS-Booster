using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

internal static class Program
{
    private static volatile int power = -1;
    private static readonly Callback Notify = (mode, _) => power = mode;
    private delegate void Callback(int mode, nint context);

    [DllImport("powrprof.dll")]
    private static extern uint PowerRegisterForEffectivePowerModeNotifications(uint version, Callback callback, nint context, out nint handle);
    [DllImport("powrprof.dll")]
    private static extern uint PowerUnregisterFromEffectivePowerModeNotifications(nint handle);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetLogicalProcessorInformationEx(int relation, [Out] byte[]? buffer, ref uint length);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemCpuSetInformation([Out] byte[]? buffer, uint length, out uint used, nint process, uint flags);
    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint process);

    private record Cache(ushort Group, ulong Mask, uint Bytes)
    {
        public int[] Indices => Enumerable.Range(0, 64).Where(i => ((Mask >> i) & 1) != 0).ToArray();
    }

    // Both Windows APIs return variable-size records. Offsets below follow winnt.h for x64.
    private static IEnumerable<int> Offsets(byte[] data, uint used, int sizeOffset)
    {
        if (used > data.Length) throw new InvalidDataException();
        for (int start = 0; start < used;)
        {
            if (used - start < 8) throw new InvalidDataException();
            int size = BitConverter.ToInt32(data, start + sizeOffset);
            if (size < 8 || size > used - start) throw new InvalidDataException();
            yield return start;
            start += size;
        }
    }

    private static IEnumerable<Cache> Caches()
    {
        uint length = 0;
        GetLogicalProcessorInformationEx(2, null, ref length);
        byte[] data = new byte[length];
        if (!GetLogicalProcessorInformationEx(2, data, ref length)) throw new Win32Exception();
        foreach (int i in Offsets(data, length, 4))
        {
            if (BitConverter.ToInt32(data, i) != 2) continue;
            int size = BitConverter.ToInt32(data, i + 4);
            if (size < 56) throw new InvalidDataException();
            if (data[i + 8] != 3) continue;
            int groups = Math.Max(1, (int)BitConverter.ToUInt16(data, i + 38));
            if (groups > (size - 40) / 16) throw new InvalidDataException();
            for (int g = 0; g < groups; g++)
            {
                int at = i + 40 + g * 16;
                yield return new(BitConverter.ToUInt16(data, at + 8), BitConverter.ToUInt64(data, at), BitConverter.ToUInt32(data, i + 12));
            }
        }
    }

    private static int[] Parked(Cache[] caches)
    {
        GetSystemCpuSetInformation(null, 0, out uint length, 0, 0);
        byte[] data = new byte[length];
        if (!GetSystemCpuSetInformation(data, length, out uint used, 0, 0)) throw new Win32Exception();
        Dictionary<(ushort, int), bool> states = new();
        foreach (int i in Offsets(data, used, 0))
        {
            if (BitConverter.ToInt32(data, i + 4) != 0) continue;
            if (BitConverter.ToInt32(data, i) < 20) throw new InvalidDataException();
            states.Add((BitConverter.ToUInt16(data, i + 12), data[i + 14]), (data[i + 19] & 1) != 0);
        }
        return caches.Select(cache => cache.Indices.Count(n => states[(cache.Group, n)])).ToArray();
    }

    private static bool GameFocused()
    {
        if (GetWindowThreadProcessId(GetForegroundWindow(), out uint pid) == 0) return false;
        var games = Process.GetProcessesByName("cs2");
        try { return games.Any(p => p.Id == pid); }
        finally { foreach (var p in games) p.Dispose(); }
    }

    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args.Length > 1 || (args.Length == 1 && args[0] is not ("--snapshot" or "--short"))) return 2;
        int count = args.Length == 0 ? 90 : args[0] == "--short" ? 3 : 1;
        try
        {
            Console.WriteLine("FramePilot · Парковка логических процессоров · Только чтение");
            var caches = Caches().ToArray();
            if (caches.Length == 0) throw new InvalidDataException("Для этого процессора нет данных о L3.");
            foreach (var cache in caches)
                Console.WriteLine($"Группа {cache.Group} · L3 {cache.Bytes / 1048576.0:0.##} МиБ · CPU {string.Join(", ", cache.Indices)}");
            if (count > 1) Console.WriteLine($"Переключись в CS2. Наблюдение около {count} с. Для остановки нажми Ctrl+C.");
            nint handle = 0;
            try
            {
                if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 18362) &&
                    PowerRegisterForEffectivePowerModeNotifications(2, Notify, 0, out handle) != 0) handle = 0;
                Thread.Sleep(200);
                int focused = 0, gameMode = 0;
                List<int[]> frames = new();
                for (int i = 0; i < count; i++)
                {
                    if (i != 0) Thread.Sleep(1000);
                    bool active = GameFocused();
                    var sample = Parked(caches);
                    int current = power;
                    string mode = current switch { 0=>"BatterySaver", 1=>"BetterBattery", 2=>"Balanced", 3=>"HighPerformance",
                        4=>"MaxPerformance", 5=>"GameMode", 6=>"MixedReality", _=>"н/д" };
                    if (active) { focused++; if (current == 5) gameMode++; frames.Add(sample); }
                    string parked = string.Join(" · ", caches.Select((c,k) => $"{sample[k]}/{c.Indices.Length}"));
                    Console.WriteLine($"{i+1,2}  {(active ? "CS2 в фокусе" : "вне CS2")}  {mode}  припарковано  {parked}");
                }
                Console.WriteLine($"CS2 в фокусе — {focused}/{count} отсчётов. Из них с сигналом GameMode — {gameMode}.");
                if (focused > 0)
                    for (int k = 0; k < caches.Length; k++)
                        Console.WriteLine($"L3 #{k+1} · при фокусе CS2 припарковано от {frames.Min(f => f[k])} до {frames.Max(f => f[k])} из {caches[k].Indices.Length}.");
                Console.WriteLine("Парковка не показывает размещение потоков игры. Счётчик FPS здесь отсутствует.");
            }
            finally { if (handle != 0) PowerUnregisterFromEffectivePowerModeNotifications(handle); }
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("Не удалось собрать данные. " + error.Message);
            return 1;
        }
        finally
        {
            if (args.Length == 0 && !Console.IsInputRedirected && !Console.IsOutputRedirected)
            {
                Console.WriteLine("Enter — закрыть окно.");
                Console.ReadLine();
            }
        }
    }
}
