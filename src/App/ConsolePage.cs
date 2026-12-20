using Microsoft.Win32;

namespace FramePilot;

public partial class MainWindow
{
    private readonly string[] originalValues=["","",""];
    private int? lastLimit;
    private Experiment experiment;
    private CommandPair? pair;

    private void InitExperiment()
    {
        lastLimit=plan?.Limit;
        originalValues[0]=lastLimit?.ToString()??"";
        LoadExperiment();
    }

    private void SelectExperiment(object sender, RoutedEventArgs e)
    {
        if (ready) LoadExperiment();
    }

    private void LoadExperiment()
    {
        experiment=AvatarTest.IsChecked==true ? Experiment.Avatars :
            SleepTest.IsChecked==true ? Experiment.Latency : Experiment.Limit;
        QueryLine.Text=CommandPair.Query(experiment);
        ExperimentDescription.Text=experiment switch
        {
            Experiment.Limit => Lang.T("Снимает только лимит игры. Если FPS ниже лимита, прирост маловероятен. Изменяй fps_max до подключения к серверу.", "Removes the in-game FPS cap. If your FPS is already below the cap, gains are unlikely. Change fps_max before joining a server."),
            Experiment.Avatars => Lang.T("Отключает анимацию аватаров в интерфейсе. Ускорение в матче не доказано.", "Disables animated avatars in the interface. The effect on in-match FPS is unverified."),
            _ => Lang.T("Меняет момент ожидания при активном режиме низкой задержки. Влияние на FPS и отклик нужно проверять отдельно.", "Changes when the engine waits in low-latency mode. Test FPS and responsiveness separately.")
        };
        OriginalHint.Text=experiment==Experiment.Limit ?
            (lastLimit.HasValue ? Lang.T($"В файле профиля — {lastLimit}. Сверь с ответом консоли и поправь поле, если нужно.", $"The profile contains {lastLimit}. Compare it with the console output and update this field if needed.") :
                Lang.T("Выполни запрос в консоли и введи полученное число.", "Run the query in the console and enter the returned number.")) :
            Lang.T("Выполни запрос в консоли. Введи ответ сюда — true, false, 1 или 0.", "Run the query in the console and enter the result here. Use true, false, 1, or 0.");
        OriginalValue.Text=originalValues[(int)experiment];
        RenderCommands();
    }

    private void RefreshCommands(object sender, TextChangedEventArgs e)
    {
        if(!ready) return;
        originalValues[(int)experiment]=OriginalValue.Text;
        RenderCommands();
    }

    private void RenderCommands()
    {
        pair=null;
        CommandNote.Foreground=Brush("Muted");
        try
        {
            pair=CommandPair.Create(experiment,OriginalValue.Text);
            CommandNote.Text=Lang.T("Скопируй строку для теста или сохрани пару файлов. Возврат выполняется вручную. Автозапуск не меняется.", "Copy the test command or save the pair of CFG files. Restore the previous value manually. Startup settings stay the same.");
        }
        catch (FormatException ex)
        {
            CommandNote.Text=ex.Message;
            if (OriginalValue.Text.Length>0) CommandNote.Foreground=Brush("Warning");
        }
        CopyTest.IsEnabled=CopyReset.IsEnabled=Export.IsEnabled=pair!=null;
        TestLine.Text=pair?.Test??"—";
        ResetLine.Text=pair?.Reset??"—";
    }

    private void CopyCommand(object sender,RoutedEventArgs e)
    {
        string? line=(((Button)sender).Tag as string) switch
        {
            "Test"=>pair?.Test,
            "Reset"=>pair?.Reset,
            _=>CommandPair.Query(experiment)
        };
        if (line==null) return;
        try
        {
            Clipboard.SetText(line);
            CommandNote.Foreground=Brush("Accent");
            CommandNote.Text=Lang.T("Скопировано. Вставь в консоль CS2 в главном меню и нажми Enter.", "Copied. Paste into the CS2 console from the main menu and press Enter.");
        }
        catch (Exception ex) { Error(ex.Message); }
    }

    private void ExportPair(object sender,RoutedEventArgs e)
    {
        if(pair==null)return;
        var picker=new OpenFolderDialog { Title=Lang.T("Папка для тестового CFG и возврата", "Select a folder for the test and restore CFG files") };
        if (picker.ShowDialog(this)!=true) return;
        try
        {
            pair.Export(picker.FolderName);
            CommandNote.Foreground=Brush("Accent");
            CommandNote.Text=Lang.T($"Сохранено в {picker.FolderName}. Из папки game\\csgo\\cfg запусти в консоли «exec {pair.TestName}», затем «exec {pair.ResetName}».", $"Saved to {picker.FolderName}. Place both files in game\\csgo\\cfg, then run «exec {pair.TestName}» and «exec {pair.ResetName}» in the console.");
            CommandNote.BringIntoView();
        }
        catch(Exception ex) { Error(ex.Message); }
    }

    private void GoCompare(object sender,RoutedEventArgs e) => BenchTab.IsChecked=true;
}