using System.Security.Cryptography;
using System.Text;

namespace FramePilot;

internal sealed record Automatic(string? Game, Edit[] Edits, string[] Commands, string[] Driver,
    bool Saved, bool StartupSaved, bool DriverSaved, string? Note)
{
    public VisualMode Mode { get; init; }
    private bool AllowResize { get; init; }
    public int Count => Edits.Length+Commands.Length+Driver.Length;

    // Independent layer over a legacy/manual profile. Undo peels this layer off first.
    internal static string Storage(string path, string root) => Path.Combine(root,"Automatic",
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(path).TrimEnd('\\','/').ToUpperInvariant()))));

    public static Automatic Inspect(string path,string root,PcSnapshot pc,VisualMode mode=VisualMode.Detail,bool allowResize=false)
    {
        string storage=Storage(path,root);
        var store=new SafeConfig(path,storage);
        string? game=pc.GameExe;
        bool startup=StartupConfig.HasBackup(storage,game), driver=NvidiaProbe.HasBackup(storage);
        if (store.HasBackup || startup || driver)
            return new(game,store.HasBackup ? [..store.ReadBackupEdits()] : [],[],[],true,startup,driver,null);

        var plan=PerformancePlan.Inspect(path,hz=>DisplayAudit.Supports1080(pc.Signal,hz),mode,allowResize);
        var commands=game==null ? [] : StartupConfig.Plan(game);
        var graphics=game==null ? [] : pc.NvidiaChanges;
        return new(game,[..plan.Edits],commands,graphics,false,false,false,
            game==null ? Lang.T("Путь к CS2 не подтверждён. Доступны только файлы профиля.", "The CS2 installation path could not be verified. Only profile files are available.") : StartupConfig.Explain(game)) { Mode=mode, AllowResize=allowResize };
    }

    private bool Matches(Automatic other) =>
        string.Equals(Game,other.Game,StringComparison.OrdinalIgnoreCase) && Saved==other.Saved &&
        StartupSaved==other.StartupSaved && DriverSaved==other.DriverSaved &&
        Edits.SequenceEqual(other.Edits) && Commands.SequenceEqual(other.Commands) && Driver.SequenceEqual(other.Driver);

    public int Execute(string path,string root,PcSnapshot fresh,Action guard,Action<string> log)
    {
        guard();
        if (!Matches(Inspect(path,root,fresh,Mode,AllowResize)))
            throw new InvalidOperationException(Lang.T("План или профиль изменился. Обнови данные и проверь список.", "The plan or profile changed. Refresh and review the changes."));
        string storage=Storage(path,root);
        var store=new SafeConfig(path,storage) { BeforeConfigWrite=guard };
        if (Saved)
        {
            var failures=new List<string>();
            void Undo(Action action,string message)
            {
                try { guard(); action(); log(message); }
                catch (Exception ex) { failures.Add(ex.Message); }
            }
            if (DriverSaved) Undo(()=>NvidiaProbe.Restore(storage,guard,Game),Lang.T("Профиль NVIDIA восстановлен.", "NVIDIA profile restored."));
            if (StartupSaved) Undo(()=>StartupConfig.Restore(storage,guard,Game),Lang.T("Блок FramePilot удалён из autoexec.cfg.", "Removed the FramePilot block from autoexec.cfg."));
            if (store.HasBackup) Undo(()=>
            {
                if (Edits.Any(PerformancePlan.IsVisual)) store.RestoreGraphics(Edits,log);
                if (store.HasBackup) store.Restore();
            },Lang.T("Настройки CS2 восстановлены с сохранением ручных правок графики.", "Restored CS2 settings and kept manual graphics edits."));
            if (failures.Count!=0)
                throw new InvalidOperationException(Lang.T("Откат выполнен не полностью. ", "Some changes could not be reverted. ")+string.Join(" ",failures));
            return Count;
        }
        if (Edits.Length!=0) store.Apply(Edits);
        int count=Edits.Length;
        try
        {
            if (Commands.Length!=0)
            {
                StartupConfig.Apply(storage,Commands,guard,Game);
                count+=Commands.Length;
                foreach (var line in Commands) log(line);
            }
            if (Driver.Length!=0)
            {
                NvidiaProbe.Apply(storage,Driver,guard,Game);
                count+=Driver.Length;
                foreach (var line in Driver) log(line);
            }
        }
        catch (Exception ex)
        {
            // A driver may reject a write. Leave journals available even if CS2 opened mid-operation.
            throw new InvalidOperationException(Lang.T($"Выполнено до остановки — {count}. {ex.Message} Проверь журнал и откат.", $"Applied {count} changes before stopping. {ex.Message} Review the log and use rollback."),ex);
        }
        return count;
    }
}
