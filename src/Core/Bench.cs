using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.VisualBasic.FileIO;

namespace FramePilot;

public enum SampleSource { Manual, VProf, PresentMon }

public sealed record Sample(double Fps, double Low)
{
    public FramePacing? Pacing { get; init; }
    public double? DurationSeconds { get; init; }
    public int? FrameCount { get; init; }
    public double? GpuBusyRatio { get; init; }
    public SampleSource Source { get; init; }
}

public sealed record Comparison(double FpsGain, double LowGain, double Noise, bool Keep, string Reason);

public static class Bench
{
    private const double MinimumDuration = 30;
    private const double DurationTolerance = 0.05;
    private const double RoundingTolerance = 1e-9;
    private const string Number = @"[0-9]+(?:[.,][0-9]+)?";
    private static readonly Regex VProfMarker = new(@"\bFPS\s*:\s*Avg\s*=", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex VProfPair = new(
        $@"\bFPS\s*:\s*Avg\s*=\s*(?<avg>{Number})\s*,\s*P1\s*=\s*(?<low>{Number})(?=\s|[,\]]|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ManualPair = new($@"^(?<avg>{Number})[ \t]+(?<low>{Number})$");

    public static Sample[] Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        text = text.Trim().TrimStart('\uFEFF').TrimStart();
        if (text.Length == 0)
            throw new FormatException(Lang.T("Добавь хотя бы один замер.", "Add at least one measurement."));
        using var reader = new StringReader(text);
        var firstLine = reader.ReadLine()!;
        if (firstLine.Split(',').Any(field => field.Trim().Trim('"').Equals("MsBetweenPresents", StringComparison.OrdinalIgnoreCase)))
            return [ParseCsv(text)];

        var format = VProfMarker.IsMatch(text) ? SampleSource.VProf : SampleSource.Manual;
        var entries = new List<Sample>();
        using var lines = new StringReader(text);
        while (lines.ReadLine() is { } line)
        {
            line = line.Trim();
            if (line.Length == 0)
                continue;
            if (format == SampleSource.VProf && !VProfMarker.IsMatch(line))
            {
                if (ManualPair.IsMatch(line))
                    throw new FormatException(Lang.T("Ручные пары и результаты VProf нужно вводить отдельно.", "Enter manual FPS pairs and VProf results separately."));
                continue;
            }
            var match = format == SampleSource.VProf ? VProfPair.Match(line) : ManualPair.Match(line);
            if (!match.Success || (format == SampleSource.VProf && VProfMarker.Count(line) != 1))
                throw new FormatException(Lang.T("Не удалось прочитать замер. Введи средний FPS и 1% low через пробел или вставь сводку VProf.", "Could not read the measurement. Enter average FPS and 1% low separated by a space, or paste a VProf summary."));
            var sample = new Sample(ReadPositive(match.Groups["avg"].Value), ReadPositive(match.Groups["low"].Value)) { Source = format };
            entries.Add(sample);
        }

        if (entries.Count == 0)
            throw new FormatException(Lang.T("Замеры не найдены.", "No measurements found."));
        return [.. entries];
    }

    public static Comparison Compare(IReadOnlyList<Sample> baseline, IReadOnlyList<Sample> candidate)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(candidate);
        if (baseline.Count < 3 || candidate.Count < 3)
            throw new ArgumentException(Lang.T("Нужны хотя бы три замера в каждом режиме.", "Add at least three runs per profile."));

        var method = baseline[0]?.Source;
        double shortest = double.PositiveInfinity;
        double longest = 0;
        foreach (var sample in baseline.Concat(candidate))
        {
            if (sample is null || !Valid(sample.Fps) || !Valid(sample.Low))
                throw new ArgumentException(Lang.T("Средний FPS и 1% low должны быть конечными числами больше нуля.", "Average FPS and 1% low must be finite values greater than zero."));
            if (sample.Source != method)
                throw new ArgumentException(Lang.T("Используй один способ замера для обоих режимов.", "Use the same measurement method for both profiles."));
            if (method == SampleSource.PresentMon)
            {
                if (sample.DurationSeconds is not double duration || !HasMinimumDuration(duration))
                    throw new ArgumentException(Lang.T("Каждый прогон PresentMon должен длиться не меньше 30 секунд.", "Each PresentMon run must last at least 30 seconds."));
                shortest = Math.Min(shortest, duration);
                longest = Math.Max(longest, duration);
            }
        }

        if (method == SampleSource.PresentMon && longest > shortest * (1 + DurationTolerance) + RoundingTolerance)
            throw new ArgumentException(Lang.T("Длительность самого длинного и самого короткого прогона PresentMon отличается более чем на 5%.", "The longest PresentMon run differs from the shortest by more than 5%."));

        var original = Measure(baseline);
        var tuned = Measure(candidate);
        var fpsGain = 100 * (tuned.Fps / original.Fps - 1);
        var lowGain = 100 * (tuned.Low / original.Low - 1);
        var noise = Math.Max(original.Noise, tuned.Noise);
        if (!double.IsFinite(fpsGain) || !double.IsFinite(lowGain) || !double.IsFinite(noise))
            throw new ArgumentException(Lang.T("Значения замеров выходят за диапазон сравнения.", "The measurements are outside the comparison range."));

        // Small tolerances preserve exact percentage boundaries despite floating-point representation.
        const double tolerance = 1e-9;
        if (lowGain < -2 - tolerance)
            return new(fpsGain, lowGain, noise, false, Lang.T("1% low упал более чем на 2%.", "1% low fell by more than 2%."));
        if (fpsGain < 3 - tolerance)
            return new(fpsGain, lowGain, noise, false, Lang.T("Прирост среднего FPS меньше 3%.", "Average FPS increased by less than 3%."));
        if (fpsGain <= noise + tolerance)
            return new(fpsGain, lowGain, noise, false, Lang.T("Прирост среднего FPS укладывается в разброс замеров.", "The gain in average FPS falls within run-to-run variation."));
        return new(fpsGain, lowGain, noise, true, Lang.T("Прирост среднего FPS выше разброса. Снижение 1% low не превышает 2%.", "The gain in average FPS exceeds run-to-run variation. The 1% low drop is at most 2%."));
    }

    public static Sample ParseCapture(string text, int processId, int seconds)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(processId);
        ArgumentOutOfRangeException.ThrowIfLessThan(seconds, (int)MinimumDuration);
        var sample = ParseCsv(text.Trim().TrimStart('\uFEFF').TrimStart(), processId);
        var duration = sample.DurationSeconds!.Value;
        if (!HasMinimumDuration(duration) || Math.Abs(duration - seconds) > seconds * DurationTolerance + RoundingTolerance)
            throw new FormatException(Lang.T($"PresentMon записал {duration:F1} с из {seconds} с. Нужны минимум 30 с и отклонение до 5%.", $"PresentMon recorded {duration:F1} of {seconds} seconds. The recording must be at least 30 seconds and within 5% of the target."));
        return sample;
    }

    private static bool HasMinimumDuration(double seconds) =>
        double.IsFinite(seconds) && seconds >= MinimumDuration - RoundingTolerance;

    private static Sample ParseCsv(string text, int? captureProcessId = null)
    {
        using var csv = new TextFieldParser(new StringReader(text));
        csv.SetDelimiters(",");
        csv.HasFieldsEnclosedInQuotes = true;
        try
        {
            var headers = csv.ReadFields() ?? throw new FormatException(Lang.T("PresentMon не записал данные прогона.", "PresentMon did not record any data."));
            var time = FindColumn(headers, "MsBetweenPresents");
            if (time < 0)
                throw new FormatException(Lang.T("В CSV нет MsBetweenPresents. Используй стандартный формат PresentMon 2.6.1.", "The CSV is missing MsBetweenPresents. Use the standard PresentMon 2.6.1 format."));
            var app = FindColumn(headers, "Application");
            var busyIndex = FindColumn(headers, "MsGPUBusy");
            double busyTotal = 0;
            bool usableBusy = busyIndex >= 0;
            var pid = FindColumn(headers, "ProcessID");
            var chain = FindColumn(headers, "SwapChainAddress");
            if (captureProcessId.HasValue && (app < 0 || pid < 0 || chain < 0))
                throw new FormatException(Lang.T("Для автоматического прогона нужны столбцы Application, ProcessID и SwapChainAddress.", "Automatic capture requires the Application, ProcessID and SwapChainAddress columns."));

            HashSet<int> foreignProcessIds = [];
            (int? Process, ulong? Chain)? stream = null;
            var frames = new List<double>();
            var firstFrame = true;
            while (csv.ReadFields() is { } row)
            {
                if (row.Length != headers.Length)
                    throw new FormatException(Lang.T("В строке PresentMon другое число столбцов.", "A PresentMon row has an unexpected number of columns."));
                if (app >= 0 && string.IsNullOrWhiteSpace(row[app]))
                    throw new FormatException(Lang.T("В строке PresentMon отсутствует имя приложения.", "A PresentMon row is missing the application name."));
                var rowProcess = pid < 0 ? null : ReadProcessId(row[pid]);
                if (app >= 0 && !ExecutableIsCs2(row[app].Trim()))
                {
                    if (captureProcessId.HasValue)
                        throw new FormatException(Lang.T("В автоматический замер попали кадры другого приложения.", "The capture contains frames from another application."));
                    if (rowProcess.HasValue && rowProcess == stream?.Process)
                        throw new FormatException(Lang.T("CSV содержит кадры разных приложений с тем же идентификатором процесса CS2.", "The CSV contains frames from multiple applications with the same CS2 process ID."));
                    if (rowProcess is int otherProcess)
                        foreignProcessIds.Add(otherProcess);
                    continue;
                }
                if ((pid >= 0 && !rowProcess.HasValue) || (captureProcessId.HasValue && rowProcess != captureProcessId))
                    throw new FormatException(Lang.T("В CSV недействительный идентификатор процесса CS2 или идентификатор изменился.", "The CS2 process ID in the CSV is invalid or has changed."));
                if (rowProcess is int cs2Process && foreignProcessIds.Contains(cs2Process))
                    throw new FormatException(Lang.T("CSV содержит кадры разных приложений с тем же идентификатором процесса CS2.", "The CSV contains frames from multiple applications with the same CS2 process ID."));
                var rowChain = chain < 0 ? null : ReadSwapChain(row[chain]);
                if (chain >= 0 && !rowChain.HasValue)
                    throw new FormatException(Lang.T("В CSV PresentMon указан недействительный адрес цепочки вывода CS2.", "The PresentMon CSV contains an invalid CS2 swap chain address."));
                var current = (rowProcess, rowChain);
                if (stream.HasValue && stream.Value != current)
                    throw new FormatException(Lang.T("В CSV несколько процессов или цепочек вывода. Нужен один непрерывный прогон CS2 с одной цепочкой.", "The CSV contains multiple processes or swap chains. Use one continuous CS2 run with a single swap chain."));
                stream = current;
                var value = ReadNonnegative(row[time], acceptDecimalComma: false);
                // PresentMon can emit zero for the first present without a prior timestamp.
                // Skip only the initial zero and reject invalid or zero-length subsequent frames.
                var allowZero = firstFrame;
                firstFrame = false;
                if (value == 0 && allowZero)
                    continue;
                if (!Valid(value))
                    throw new FormatException(Lang.T("В PresentMon встретился кадр с нулевым временем.", "PresentMon reported a frame with a zero duration."));
                frames.Add(value);
                if (usableBusy)
                {
                    if (double.TryParse(row[busyIndex], NumberStyles.Float, CultureInfo.InvariantCulture, out double busy)
                        && double.IsFinite(busy) && busy >= 0) busyTotal += busy;
                    else usableBusy = false;
                }
            }
            if (frames.Count == 0)
                throw new FormatException(Lang.T("PresentMon не записал кадры CS2. Запусти замер на активной игровой сцене.", "PresentMon did not record any CS2 frames. Start a capture during active gameplay."));
            if (frames.Count < 1000)
                throw new FormatException(Lang.T("Для одного прогона PresentMon нужны хотя бы 1000 кадров CS2 с положительным временем.", "Each PresentMon run needs at least 1,000 CS2 frames with a positive duration."));

            // Nearest-rank P99 in milliseconds. Its reciprocal is a percentile-based FPS metric,
            // distinct from VProf P1 and the arithmetic mean of per-frame FPS.
            var totalMs = frames.Sum();
            var seconds = FramePacing.CountSeconds(frames, totalMs);
            frames.Sort();
            var pacing = new FramePacing(seconds, frames[(int)Math.Ceiling(frames.Count * .10) - 1],
                frames[(int)Math.Ceiling(frames.Count * .90) - 1]);
            var p99 = frames[(int)Math.Ceiling(frames.Count * 0.99) - 1];
            var fps = 1000 / (totalMs / frames.Count);
            var low = 1000 / p99;
            if (!Valid(fps) || !Valid(low))
                throw new FormatException(Lang.T("Время кадров выходит за диапазон сравнения.", "Frame times are outside the comparison range."));
            double ratio = busyTotal / totalMs;
            return new(fps, low)
            {
                Source = SampleSource.PresentMon,
                DurationSeconds = totalMs / 1000,
                FrameCount = frames.Count,
                Pacing = pacing,
                GpuBusyRatio = usableBusy && ratio is > 0 and <= 1.05 ? ratio : null
            };
        }
        catch (MalformedLineException exception)
        {
            throw new FormatException(Lang.T("Нарушен формат CSV PresentMon.", "Invalid PresentMon CSV format."), exception);
        }
    }

    private static int? ReadProcessId(string value) =>
        int.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) && parsed > 0
            ? parsed
            : null;

    private static ulong? ReadSwapChain(string value)
    {
        var address = value.AsSpan().Trim();
        bool parsed = address.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? ulong.TryParse(address[2..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var chain)
            : ulong.TryParse(address, NumberStyles.None, CultureInfo.InvariantCulture, out chain);
        return parsed && chain > 0 ? chain : null;
    }

    private static bool ExecutableIsCs2(string application)
    {
        var slash = Math.Max(application.LastIndexOf('\\'), application.LastIndexOf('/'));
        return application.AsSpan(slash + 1).Equals("cs2.exe", StringComparison.OrdinalIgnoreCase);
    }

    private static int FindColumn(string[] headers, string name)
    {
        var index = -1;
        for (var column = 0; column < headers.Length; column++)
        {
            if (!headers[column].Equals(name, StringComparison.OrdinalIgnoreCase))
                continue;
            if (index >= 0)
                throw new FormatException(Lang.T($"Столбец {name} встречается более одного раза.", $"Column {name} appears more than once."));
            index = column;
        }
        return index;
    }

    private static double ReadPositive(string value)
    {
        var number = ReadNonnegative(value, acceptDecimalComma: true);
        if (!Valid(number))
            throw new FormatException(Lang.T("Средний FPS и 1% low должны быть больше нуля.", "Average FPS and 1% low must be greater than zero."));
        return number;
    }

    private static double ReadNonnegative(string value, bool acceptDecimalComma)
    {
        if (acceptDecimalComma)
            value = value.Replace(',', '.');
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || !double.IsFinite(number) || number < 0)
            throw new FormatException(Lang.T("Значение замера имеет неверный числовой формат.", "A measurement value has an invalid number format."));
        return number;
    }

    private static bool Valid(double number) => double.IsFinite(number) && number > 0;

    private static (double Fps, double Low, double Noise) Measure(IReadOnlyList<Sample> samples)
    {
        var fps = samples.Select(sample => sample.Fps).Order().ToArray();
        var low = samples.Select(sample => sample.Low).Order().ToArray();
        var median = Median(fps);
        // Use the full span divided by the median. Gains must exceed both samples' relative spans.
        var noise = 100 * ((fps[^1] - fps[0]) / median);
        return (median, Median(low), noise);
    }

    private static double Median(double[] sorted)
    {
        var middle = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[middle] : sorted[middle - 1] + (sorted[middle] - sorted[middle - 1]) / 2;
    }
}
