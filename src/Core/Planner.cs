using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace FramePilot;

public enum Preset { Quality, Balanced, Speed }

public sealed record Plan(int Width, int Height, double Refresh, int Limit, int Vsync,
    int Msaa, IReadOnlyList<Edit> Edits)
{
    public string Summary => $"{Width} × {Height}   ·   {(Refresh > 0 ? Lang.T($"{Refresh:0.#} Гц", $"{Refresh:0.#} Hz") : Lang.T("частота по умолчанию", "default refresh rate"))}";
}

public static class Planner
{
    public const string Video = "cs2_video.txt";
    public const string Machine = "cs2_machine_convars.vcfg";

    // Conservative screening heuristics, not hardware limits. Recheck with a second series.
    public static Plan Refine(Plan plan, IReadOnlyList<Sample> baseline)
    {
        _ = Bench.Compare(baseline, baseline);
        var observed = baseline.Select(s=>s.Fps).Order().ToArray();
        double median = (observed[(observed.Length-1)/2] + observed[observed.Length/2]) / 2;
        bool MatchingCadence(double frequency) => baseline.All(s => s.Source != SampleSource.PresentMon ||
            s.Pacing?.NearCap(frequency) == true);
        bool gpuBusy = baseline.All(s=>s.GpuBusyRatio.HasValue) && baseline.Average(s=>s.GpuBusyRatio!.Value) >= .85;
        return plan with { Edits = plan.Edits.Where(edit => edit.Key switch
        {
            "fps_max" => median >= .95 * plan.Limit && median <= 1.05 * plan.Limit && MatchingCadence(plan.Limit),
            "setting.mat_vsync" => plan.Refresh > 0 && median >= .85 * plan.Refresh && median <= 1.05 * plan.Refresh && MatchingCadence(plan.Refresh),
            "setting.msaa_samples" => gpuBusy,
            _ => false
        }).ToArray() };
    }

    public static Plan Inspect(string directory, Preset preset)
    {
        if (!Enum.IsDefined(preset)) throw new ArgumentOutOfRangeException(nameof(preset));
        string Read(string name)
        {
            var file = new FileInfo(Path.Combine(directory, name));
            if (!file.Exists || file.Length is <= 0 or > 2_097_152)
                throw new InvalidDataException(Lang.T($"Проверьте {name}. Запустите CS2 один раз и закройте её через меню.", $"Check {name}. Start CS2 once, then exit from its menu."));
            return File.ReadAllText(file.FullName, new UTF8Encoding(false, true));
        }

        string video = Read(Video), machine = Read(Machine);
        int Number(string key, bool optional = false)
        {
            var content = key == "fps_max" ? machine : video;
            var rows = Regex.Matches(content, @"(?im)^[ \t]*""" + Regex.Escape(key) + @"""[ \t]+([^\r\n]+)");
            if (rows.Count == 0 && optional) return 0;
            if (rows.Count == 1)
            {
                var raw = rows[0].Groups[1].Value.Trim();
                if (raw.Length >= 3 && raw[0] == '"' && raw[^1] == '"' &&
                    int.TryParse(raw[1..^1], NumberStyles.None, CultureInfo.InvariantCulture, out var n) &&
                    raw[1..^1] == n.ToString(CultureInfo.InvariantCulture)) return n;
            }
            throw new InvalidDataException(Lang.T($"Не удалось однозначно прочитать {key}. Конфигурация не поддерживается.", $"Could not reliably read {key}. This configuration is unsupported."));
        }
        int w = Number("setting.defaultres"), h = Number("setting.defaultresheight"),
            numerator = Number("setting.refreshrate_numerator", true),
            denominator = Number("setting.refreshrate_denominator", true),
            limit = Number("fps_max"), sync = Number("setting.mat_vsync"), samples = Number("setting.msaa_samples");
        if (w == 0 || h == 0 || sync > 1 || samples is not (0 or 1 or 2 or 4 or 8))
            throw new InvalidDataException(Lang.T("Неизвестные значения разрешения, V-Sync или MSAA.", "Unknown resolution, V-Sync or MSAA values."));
        var edits = new List<Edit>();
        if (sync == 1) edits.Add(new(Video, "setting.mat_vsync", "1", "0"));
        if (limit is > 0 and < 1000) edits.Add(new(Machine, "fps_max", limit.ToString(CultureInfo.InvariantCulture), "1000"));
        int target = preset switch { Preset.Speed => 2, Preset.Balanced => 4, _ => 8 };
        if (samples > target && Number("setting.r_csgo_cmaa_enable", true) == 0)
            edits.Add(new(Video, "setting.msaa_samples", samples.ToString(), target.ToString()));
        return new(w, h, denominator > 0 ? numerator / (double)denominator : 0, limit, sync, samples, edits);
    }
}
