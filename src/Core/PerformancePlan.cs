using System.Text;
using System.Text.RegularExpressions;

namespace FramePilot;

public enum VisualMode { Detail, Preserve, MaxFps }

public static class PerformancePlan
{
    // Checked against Valve's cfg/video_defaults_0..3.txt and video_version.txt.
    private static readonly Dictionary<string,(string RussianLabel,string EnglishLabel,string[] Values)> Graphics = new()
    {
        ["setting.msaa_samples"] = ("MSAA", "MSAA", ["2","4","8"]),
        ["setting.r_csgo_cmaa_enable"] = ("CMAA", "CMAA", ["1"]),
        ["setting.shaderquality"] = ("Шейдеры", "Shaders", ["1"]),
        ["setting.r_texturefilteringquality"] = ("Фильтрация текстур", "Texture filtering", ["1","2","3","4","5"]),
        ["setting.videocfg_shadow_quality"] = ("Качество теней", "Shadow quality", ["1","2","3"]),
        ["setting.videocfg_texture_detail"] = ("Детализация текстур", "Texture detail", ["1","2"]),
        ["setting.videocfg_particle_detail"] = ("Частицы", "Particles", ["1","2","3"]),
        ["setting.videocfg_ao_detail"] = ("Затенение AO", "Ambient occlusion", ["2","3"]),
        ["setting.videocfg_parallax_detail"] = ("Параллакс", "Parallax", ["1"])
    };

    // Maximum values from video_defaults_3.txt. Dynamic shadows control which lights cast them.
    private static readonly Dictionary<string,string> Maximum = new()
    {
        ["setting.videocfg_shadow_quality"]="3",
        ["setting.videocfg_dynamic_shadows"]="1",
        ["setting.videocfg_texture_detail"]="2",
        ["setting.shaderquality"]="1",
        ["setting.videocfg_particle_detail"]="3",
        ["setting.r_texturefilteringquality"]="5"
    };

    public static bool IsVisual(Edit edit) => edit.FileName==Planner.Video && edit.Key!="setting.mat_vsync";
    private static bool CanMaximize(string key,string old,string target) =>
        Maximum.TryGetValue(key,out var maximum) && target==maximum && old!=maximum &&
        (old=="0" || (Graphics.TryGetValue(key,out var info) && info.Values.Contains(old)));

    public static string Label(string key) => Graphics.TryGetValue(key, out var entry) ? Lang.T(entry.RussianLabel, entry.EnglishLabel) : key switch
    {
        "setting.videocfg_dynamic_shadows" => Lang.T("Динамические тени", "Dynamic shadows"),
        "setting.defaultres" => Lang.T("Ширина CS2", "CS2 width"),
        "setting.defaultresheight" => Lang.T("Высота CS2", "CS2 height"),
        "setting.mat_vsync" => "V-Sync",
        AutoBoost.Avatars => Lang.T("Анимация аватаров", "Animated avatars"),
        "fps_max" => Lang.T("Лимит FPS", "FPS cap"),
        _ => key
    };

    internal static bool Allows(Edit edit) => edit.FileName == Planner.Video && (edit.Key switch
    {
        "setting.defaultres" => edit.After=="1920" && edit.Before is "2560" or "3840",
        "setting.defaultresheight" => edit.After=="1080" && edit.Before is "1440" or "2160",
        _ => CanMaximize(edit.Key,edit.Before,edit.After) ||
            (edit.After=="0" && Graphics.TryGetValue(edit.Key, out var info) && info.Values.Contains(edit.Before))
    });

    // Missing or custom settings stay untouched. Reject duplicate keys before showing a preview.
    private static string? Value(string text, string key)
    {
        var rows=Regex.Matches(text, @"(?im)^[ \t]*""" + Regex.Escape(key) + @"""[ \t]+([^\r\n]+)");
        if (rows.Count>1) throw new InvalidDataException(Lang.T($"Дублируется настройка {key}.", $"Duplicate setting {key}."));
        if (rows.Count==0) return null;
        var raw=rows[0].Groups[1].Value.Trim();
        return raw.Length>=3 && raw[0]=='"' && raw[^1]=='"' ? raw[1..^1] : null;
    }

    public static Plan Inspect(string folder, Func<int,bool> supports1080, VisualMode mode=VisualMode.Detail, bool allowResize=false)
    {
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        var plan=AutoBoost.Inspect(folder,Preset.Quality);
        var edits=plan.Edits.Where(e=>e.Key!="fps_max").ToList();
        if (plan.Limit>0) edits.Add(new(Planner.Machine,"fps_max",plan.Limit.ToString(System.Globalization.CultureInfo.InvariantCulture),"0"));
        if (mode==VisualMode.Preserve) return plan with { Edits=edits };
        var path=Path.Combine(folder,Planner.Video);
        if (new FileInfo(path).Length>2_097_152) throw new InvalidDataException(Lang.T("Файл настроек слишком большой.", "The settings file is too large."));
        string text=File.ReadAllText(path,new UTF8Encoding(false,true));
        if (Value(text,"Version")=="17")
        {
            if (mode==VisualMode.Detail)
            {
                foreach (var (key,target) in Maximum)
                    if (Value(text,key) is string old && CanMaximize(key,old,target))
                        edits.Add(new(Planner.Video,key,old,target));
                return plan with { Edits=edits };
            }
            foreach (var (key,info) in Graphics)
                if (Value(text,key) is string old && info.Values.Contains(old))
                    edits.Add(new(Planner.Video,key,old,"0"));
            if (allowResize && (plan.Width,plan.Height) is (2560,1440) or (3840,2160) &&
                Value(text,"setting.fullscreen")=="1" && Value(text,"setting.monitor_index")=="0" &&
                Value(text,"setting.coop_fullscreen")=="0" && Value(text,"setting.aspectratiomode")=="1" &&
                plan.Refresh is >= 24 and <= 1500 && supports1080((int)Math.Round(plan.Refresh)))
            {
                edits.Add(new(Planner.Video,"setting.defaultres",plan.Width.ToString(),"1920"));
                edits.Add(new(Planner.Video,"setting.defaultresheight",plan.Height.ToString(),"1080"));
            }
        }
        return plan with { Edits=edits };
    }
}
