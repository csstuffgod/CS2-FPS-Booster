using System.Text;
using System.Text.RegularExpressions;

namespace FramePilot;

public sealed record BoostResult(IReadOnlyList<Edit> Changes, bool Restored);

public static class AutoBoost
{
    public const string Avatars = "cl_allow_animated_avatars";
    public static Plan Inspect(string folder, Preset mode, Sample[]? baseline = null)
    {
        Plan plan = Planner.Inspect(folder, mode);
        // Respect a measured selection. No avatar experiment can be inferred from frame times.
        if (baseline != null) return Planner.Refine(plan, baseline);
        var file = new FileInfo(Path.Combine(folder, Planner.Machine));
        if (file.Length > 2_097_152) throw new InvalidDataException(Lang.T("Файл настроек слишком большой.", "The settings file is too large."));
        var text = File.ReadAllText(file.FullName, new UTF8Encoding(false, true));
        var match = Regex.Matches(text, @"(?im)^[ \t]*""cl_allow_animated_avatars""[ \t]+""(true|1)""[ \t]*\r?$");
        if (match.Count != 1 || Regex.IsMatch(text, @"(?im)^[ \t]*""cl_hide_avatar_images""[ \t]+""[1-9]"))
            return plan;
        var value = match[0].Groups[1].Value;
        return plan with { Edits = [..plan.Edits, new(Planner.Machine, Avatars, value, value == "1" ? "0" : "false")] };
    }

    public static BoostResult Execute(string folder, string storage, Preset mode, Sample[]? baseline,
        Action guard, Action<string> log, bool restore, IReadOnlyList<Edit> preview)
    {
        var store = new SafeConfig(folder, storage) { BeforeConfigWrite = guard };
        guard();
        void VerifyPreview(IReadOnlyList<Edit> edits)
        {
            if (!edits.SequenceEqual(preview))
                throw new InvalidOperationException(Lang.T("Состав изменений поменялся. Нажми F5 и проверь новый план.", "The planned changes have changed. Press F5 to review the new plan."));
        }
        if (restore)
        {
            var saved = store.ReadBackupEdits();
            VerifyPreview(saved);
            log(Lang.T("Резервная копия проверена.", "Backup verified."));
            store.Restore();
            // Restore remains available even when unrelated display settings are unreadable.
            return new(saved, true);
        }
        if (store.HasBackup) throw new InvalidOperationException(Lang.T("Уже есть копия. Сначала верни настройки.", "A backup already exists. Restore your settings before applying a new profile."));
        var plan = Inspect(folder, mode, baseline);
        VerifyPreview(plan.Edits);
        log(plan.Summary + "  /  MSAA " + (plan.Msaa > 1 ? plan.Msaa + "×" : Lang.T("выкл.", "off")));
        if (plan.Edits.Count == 0) return new([], false);
        guard();
        log(Lang.T("Сохраняю оригиналы и применяю профиль…", "Backing up settings and applying the profile…"));
        store.Apply(plan.Edits);
        log(Lang.T("Значения в файлах проверены.", "File changes verified."));
        return new(plan.Edits, false);
    }
}
