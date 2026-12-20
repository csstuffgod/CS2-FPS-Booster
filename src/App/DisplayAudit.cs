using System.Globalization;
using System.Text.RegularExpressions;

namespace FramePilot;

internal static class DisplayAudit
{
    private const string VideoConfig = "cs2_video.txt";
    private const int MaxConfigBytes = 2 * 1024 * 1024;

    public static bool Supports1080(DisplaySignal? signal, int hertz) =>
        signal is { MultipleDisplays: false, Desktop: not null } && hertz > 1 &&
        signal.SupportedModes.Any(m => m.Width == 1920 && m.Height == 1080 && Math.Abs(m.Hertz - hertz) <= 1);

    public static string[] Read(DisplaySignal? signal, string? configPath)
    {
        var report = new List<string>();
        if (signal is null)
            report.Add(Lang.T("Не удалось подтвердить сигнал основного экрана Windows.", "Unable to verify the Windows primary display signal."));
        else
        {
            report.Add(Lang.T($"Сигнал основного экрана · {signal.Details}", $"Primary display signal · {signal.Details}"));
            if (signal.Desktop is { } desk && (desk.Width != signal.Width || desk.Height != signal.Height))
                report.Add(Lang.T($"Рабочий стол Windows · {desk.Width} × {desk.Height}. Разрешение сигнала отличается.", $"Windows desktop · {desk.Width} × {desk.Height}. The signal uses a different resolution."));
            if (signal.BelowMaximum)
                report.Add(Lang.T($"В Windows доступно до {signal.MaxHertz} Гц при текущем разрешении.", $"Windows offers up to {signal.MaxHertz} Hz at the current resolution."));
        }

        if (!TryReadGame(configPath, out var game))
        {
            report.Add(Lang.T("Режим экрана из файла CS2 не подтверждён.", "Unable to verify the display mode in the CS2 configuration file."));
            return [..report];
        }

        string format = game.Fullscreen switch
        {
            1 => Lang.T("полноэкранный", "fullscreen"),
            0 when game.NoBorder == 1 => Lang.T("оконный без рамки", "borderless window"),
            0 when game.NoBorder == 0 => Lang.T("оконный", "windowed"),
            _ => Lang.T("тип окна неизвестен", "unknown window mode")
        };
        string rate = game.Hertz is double hz ? Lang.T($"{hz:0.###} Гц", $"{hz:0.###} Hz") : Lang.T("частота по умолчанию", "default refresh rate");
        report.Add(Lang.T($"CS2 по конфигу · {game.Width} × {game.Height} · {rate} · {format}", $"CS2 configuration · {game.Width} × {game.Height} · {rate} · {format}"));
        if (signal is null) return [..report];
        if (signal.MultipleDisplays || game.MonitorIndex is > 0)
        {
            report.Add(Lang.T("Экран игры не сопоставлен с основным экраном Windows. Проверка частот для CS2 пропущена.", "Could not match the game display to the Windows primary display. Skipped the CS2 refresh rate check."));
            return [..report];
        }

        int desktopWidth = signal.Desktop?.Width ?? signal.Width;
        int desktopHeight = signal.Desktop?.Height ?? signal.Height;
        if (game.Width != desktopWidth || game.Height != desktopHeight)
        {
            string aspect = (long)game.Width * desktopHeight == (long)game.Height * desktopWidth
                ? Lang.T("пропорции экрана совпадают", "same aspect ratio")
                : Lang.T("пропорции экрана отличаются", "different aspect ratio");
            report.Add(Lang.T($"Разрешение CS2 отличается от рабочего стола · {aspect}.", $"CS2 uses a different resolution than the desktop · {aspect}."));
        }

        var matching = signal.SupportedModes.Where(m => m.Width == game.Width && m.Height == game.Height).ToArray();
        if (game.Fullscreen == 0)
            report.Add(Lang.T("В оконном режиме частота из конфига не подтверждает частоту вывода.", "The configured refresh rate cannot verify the output refresh rate in windowed mode."));
        else if (game.Fullscreen == 1 && matching.Length != 0)
        {
            int max = matching.Max(m => m.Hertz);
            report.Add(Lang.T($"Основной экран для {game.Width} × {game.Height} · до {max} Гц по данным драйвера.", $"Primary display at {game.Width} × {game.Height} · up to {max} Hz according to the driver."));
            if (game.Hertz is double gameHz && max > gameHz + 1)
                report.Add(Lang.T("Для этого разрешения в полноэкранном режиме доступна более высокая частота.", "A higher refresh rate is available for this resolution in fullscreen mode."));
            if (game.Hertz is double savedHz && matching.All(m => Math.Abs(m.Hertz - savedHz) > 1))
                report.Add(Lang.T("Сохранённая частота CS2 отсутствует в списке текущих режимов драйвера.", "The saved CS2 refresh rate is missing from the current driver modes."));
        }
        else if (game.Fullscreen == 1 && signal.SupportedModes.Count != 0)
            report.Add(Lang.T("Игровое разрешение отсутствует в списке режимов основного экрана.", "The game resolution is missing from the primary display modes."));

        double targetHz = game.Fullscreen == 1 ? game.Hertz ?? signal.Hertz : signal.Hertz;
        string[] alternatives = signal.SupportedModes
            .Where(m => (m.Width, m.Height) is (2560, 1440) or (1920, 1080) or (1280, 720) &&
                m.Width < game.Width && m.Height < game.Height && Math.Abs(m.Hertz - targetHz) <= 1)
            .GroupBy(m => (m.Width, m.Height)).Select(group => group.MaxBy(m => m.Hertz)!)
            .OrderByDescending(m => m.Width)
            .Select(m => Lang.T($"{m.Width} × {m.Height} @ {m.Hertz} Гц", $"{m.Width} × {m.Height} @ {m.Hertz} Hz"))
            .ToArray();
        if (alternatives.Length != 0)
            report.Add(Lang.T("Более низкие режимы 16:9 при той же частоте · ", "Lower 16:9 modes at the same refresh rate · ") + string.Join(" / ", alternatives));
        return [..report];
    }

    private static bool TryReadGame(string? folder, out GameDisplay game)
    {
        game = default;
        if (folder is null) return false;
        try
        {
            using var input = new FileStream(Path.Combine(folder, VideoConfig), FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            if (input.Length is <= 0 or > MaxConfigBytes) return false;
            var bytes = new byte[(int)input.Length];
            input.ReadExactly(bytes);
            if (input.ReadByte() != -1) return false;
            string contents = System.Text.Encoding.UTF8.GetString(bytes);
            int? Number(string name)
            {
                var matches = Regex.Matches(contents,
                    "(?im)^[ \\t]*\"" + Regex.Escape("setting." + name) +
                    "\"[ \\t]+\"([0-9]{1,10})\"[ \\t]*\\r?$");
                return matches.Count == 1 && int.TryParse(matches[0].Groups[1].Value,
                    NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value : null;
            }
            if (Number("defaultres") is not int width || width <= 0 ||
                Number("defaultresheight") is not int height || height <= 0) return false;
            int? numerator = Number("refreshrate_numerator");
            int? denominator = Number("refreshrate_denominator");
            double? hz = numerator is > 0 && denominator is > 0 ? (double)numerator.Value / denominator.Value : null;
            game = new(width, height, hz, Number("fullscreen"), Number("nowindowborder"), Number("monitor_index"));
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    private readonly record struct GameDisplay(int Width, int Height, double? Hertz, int? Fullscreen, int? NoBorder,
        int? MonitorIndex);
}
