using System.Globalization;
using System.Text;

namespace FramePilot;

public enum Experiment { Limit, Avatars, Latency }

public sealed class CommandPair
{
    private readonly string suffix;
    public string Test { get; }
    public string Reset { get; }
    public string TestName => $"framepilot_{suffix}_test.cfg";
    public string ResetName => $"framepilot_{suffix}_restore.cfg";

    public static string Query(Experiment kind) => kind switch
    {
        Experiment.Limit => "fps_max",
        Experiment.Avatars => "cl_allow_animated_avatars",
        Experiment.Latency => "engine_low_latency_sleep_after_client_tick",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private CommandPair(Experiment kind,string current,string target)
    {
        suffix = kind.ToString().ToLowerInvariant();
        Test = $"{Query(kind)} {target}";
        Reset = $"{Query(kind)} {current}";
    }

    public static CommandPair Create(Experiment kind,string value)
    {
        var clean = value.Trim().ToLowerInvariant();
        if (kind == Experiment.Limit)
        {
            if (!int.TryParse(clean,NumberStyles.None,CultureInfo.InvariantCulture,out var n))
                throw new FormatException(Lang.T("Введи целое неотрицательное значение fps_max из консоли.", "Enter the non-negative integer value of fps_max from the console."));
            if (n==0) throw new FormatException(Lang.T("В игре уже нет лимита FPS. Снимать его повторно не нужно.", "The in-game FPS cap is already off."));
            return new(kind,n.ToString(CultureInfo.InvariantCulture),"0");
        }
        bool original=clean switch
        {
            "1" or "true" => true,
            "0" or "false" => false,
            _ => throw new FormatException(Lang.T("Введи текущее значение из консоли — 0, 1, false или true.", "Enter the current console value (0, 1, false or true)."))
        };
        if (kind==Experiment.Avatars && !original)
            throw new FormatException(Lang.T("Анимация аватаров уже выключена.", "Animated avatars are already off."));
        return new(kind,original?"true":"false",original?"false":"true");
    }

    public void Export(string directory)
    {
        if (!Directory.Exists(directory)) throw new DirectoryNotFoundException(Lang.T("Выбери существующую папку.", "Choose an existing folder."));
        var undo=Path.Combine(directory,ResetName);
        var test=Path.Combine(directory,TestName);
        if (File.Exists(test) || File.Exists(undo))
            throw new IOException(Lang.T("Файлы с такими именами уже существуют. Выбери другую папку.", "Those files already exist. Choose a different folder."));
        // Fail closed: emit a usable restore file before creating the experiment.
        WriteNew(undo,Reset);
        WriteNew(test,Test);
    }

    private static void WriteNew(string path,string line)
    {
        using var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        stream.Write(Encoding.ASCII.GetBytes(line+"\r\n"));
        stream.Flush(true);
    }
}