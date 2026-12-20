using Microsoft.Win32;

namespace FramePilot;

public partial class MainWindow
{
    private readonly bool[] valid = new bool[2];
    private readonly Sample[]?[] samples = new Sample[2][];
    private readonly HashSet<string>[] fileSets = [new(StringComparer.OrdinalIgnoreCase), new(StringComparer.OrdinalIgnoreCase)];
    private TextBox Box(int index) => index==0 ? InputA : InputB;
    private Sample[] Read(int index) => samples[index] ?? Bench.Parse(Box(index).Text);
    private static int Slot(object sender) => ((Button)sender).Tag as string=="A" ? 0 : 1;

    private void Edited(object sender, TextChangedEventArgs e)
    {
        if (!ready) return;
        if (sender == InputA && measured != null) { measured=null; Scan(); }
        UpdateInputs();
    }

    private void UpdateInputs()
    {
        Array.Clear(valid);
        string? invalid = null;
        for (int i=0;i<2;i++)
        {
            var label = i==0 ? CountA : CountB;
            var box = Box(i);
            var empty = string.IsNullOrWhiteSpace(box.Text);
            (i==0?HintA:HintB).Visibility = ShowIf(empty);
            (i==0?ClearA:ClearB).Visibility = ShowIf(box.Text.Length>0);
            try
            {
                int count = empty ? 0 : Read(i).Length;
                valid[i] = count>=3;
                label.Text = count>3 ? Lang.T($"Замеров — {count}", $"Runs · {count}") : count+" / 3";
                label.Foreground = Brush(valid[i] ? "Accent" : "Muted");
                label.ToolTip = Lang.T("Нужно минимум три прогона", "At least three runs are required");
            }
            catch (Exception ex)
            {
                invalid ??= i==0 ? "A" : "B";
                label.Text = Lang.T("Проверь ввод", "Check input");
                label.ToolTip = ex.Message;
                label.Foreground = Brush("Warning");
            }
        }
        Compare.IsEnabled = valid[0] && valid[1];
        Suggest.IsEnabled = valid[0];
        ShowPacing(null);
        Revert.Visibility = Stats.Visibility = Visibility.Collapsed;
        if(invalid!=null)
        {
            Verdict.Foreground=Brush("Warning");
            Verdict.Text=Lang.T($"Проверь серию {invalid}", $"Check series {invalid}");
            Details.Text=Lang.T("Введи по два числа в строке, например 500 260. Либо вставь строки VProf со значениями Avg и P1.", "Enter two numbers per line, such as 500 260. You can also paste VProf lines with Avg and P1 values.");
            return;
        }
        Verdict.Foreground = Brush("Ink");
        Verdict.Text = valid[0] && valid[1] ? Lang.T("Серии готовы к сравнению", "Ready to compare") : valid[0] ? Lang.T("Серия A готова", "Series A is ready") : Lang.T("Сначала заполни серию A", "Add series A first");
        Details.Text = valid[0] && valid[1] ? Lang.T("Проверим прирост FPS с учётом разброса и просадок.", "The comparison accounts for run-to-run variation and slow frames.") : valid[0] ? Lang.T("Для сравнения добавь серию B с той же картой и методикой.", "For series B, use the same map and test method.") :
            Lang.T("Можно подобрать настройки по исходным замерам. Для проверки результата понадобится серия B.", "Use the baseline to refine the tuning plan. Add series B to check the result.");
    }

    private FramePacing? currentTrace;
    private void TargetChanged(object sender, TextChangedEventArgs args)
    {
        if (ready && currentTrace!=null) ShowPacing(currentTrace);
    }

    private void ShowPacing(FramePacing? pacing)
    {
        currentTrace=pacing;
        PacingPanel.Visibility=ShowIf(pacing?.Seconds.Count>0);
        if (pacing==null || pacing.Seconds.Count==0) return;
        RangeSummary.Text=Lang.T($"По секундам   ·   {pacing.Seconds.Min()}–{pacing.Seconds.Max()} FPS", $"Per second   ·   {pacing.Seconds.Min()}–{pacing.Seconds.Max()} FPS");
        bool validTarget=int.TryParse(TargetFps.Text,out int target) && target is >=1 and <=9999;
        GoalSummary.Text=validTarget ? Lang.T($"≥ {target} FPS   {pacing.AtLeast(target)} / {pacing.Seconds.Count} с", $"≥ {target} FPS   {pacing.AtLeast(target)} / {pacing.Seconds.Count} s") : Lang.T("Цель от 1 до 9999", "Enter a target from 1 to 9999");
        Timeline.Visibility=ShowIf(validTarget);
        if (validTarget) Timeline.Set(pacing.Seconds,target);
    }

    private void ShowRecorded(int index, Sample sample)
    {
        Verdict.Text=Lang.T($"Прогон {(index==0?"A":"B")}   ·   {sample.Fps:F1} FPS   ·   {sample.FrameCount} кадров за {sample.DurationSeconds:F1} с", $"Run {(index==0?"A":"B")}   ·   {sample.Fps:F1} FPS   ·   {sample.FrameCount} frames in {sample.DurationSeconds:F1} s");
        Verdict.Foreground=Brush("Accent");
        string timing=Lang.T($"Средний кадр {1000/sample.Fps:F2} мс   ·   P99 {1000/sample.Low:F2} мс", $"Mean frame time {1000/sample.Fps:F2} ms   ·   P99 {1000/sample.Low:F2} ms");
        if (sample.GpuBusyRatio is >0 and <=1) timing+=$"   ·   GPU Busy {sample.GpuBusyRatio:P1}";
        string advice=RunAnalysis.Diagnose(sample,plan) switch
        {
            ConstraintHint.FrameLimit => Lang.T("Кадры идут в такт текущему fps_max. Проверь ограничение отдельным тестом.", "Frame timing matches the current fps_max. Test the cap separately."),
            ConstraintHint.Sync => Lang.T("Частота совпадает с настройкой V-Sync. Проверь синхронизацию отдельным тестом.", "Frame rate matches the V-Sync setting. Test V-Sync separately."),
            ConstraintHint.Gpu => Lang.T("GPU занят почти весь кадр. Вероятно, частоту ограничивает видеокарта.", "The GPU is busy for almost the entire frame. It is likely limiting FPS."),
            ConstraintHint.Mixed => Lang.T("Несколько возможных ограничений. Проверяй настройки по одной.", "Several limits may apply. Test one setting at a time."),
            _ => Lang.T("Причина неясна. Сравни две серии на одной сцене.", "The limiting factor is unclear. Compare two series from the same scene.")
        };
        Details.Text=timing+"\n"+advice;
        ShowPacing(sample.Pacing);
    }

    private CancellationTokenSource? discard;
    private void DiscardRecording(object sender, RoutedEventArgs e)
    {
        discard?.Cancel();
        DiscardRun.IsEnabled=false;
    }

    private async void RecordRun(object sender, RoutedEventArgs e)
    {
        int index=Slot(sender);
        if (!CanRecord(index)) return;
        try
        {
            using var game=FrameCapture.SingleGame();
            bool elevate=FrameCapture.NeedsConsent();
            string consent=elevate ? Lang.T("Windows запросит права только для PresentMon. При проблемах с переключением полноэкранной CS2 отмени запись и используй оконный режим. ", "Windows will request elevated rights for PresentMon. If fullscreen CS2 is slow to switch to, cancel and use windowed mode. ") : "";
            if (MessageBox.Show(this,consent+Lang.T("После запуска будет 12 секунд на переход в CS2. Оставайся в одной сцене 60 секунд. ", "You have 12 seconds to return to CS2. Stay in the same scene for 60 seconds. ")+
                Lang.T("Запись сохранится локально в CSV, даже если исключить замер из серии. Начать?", "The CSV is saved locally even if you leave the run out of the comparison. Start recording?"),
                Lang.T("Запись через Intel PresentMon", "Record with Intel PresentMon"),MessageBoxButton.OKCancel,MessageBoxImage.Information,MessageBoxResult.Cancel)!=MessageBoxResult.OK) return;
            await CollectRun(index,(report,token)=>FrameCapture.Measure(game,elevate,report,token));
        }
        catch (Exception ex) { Alert(ex); }
    }

    private bool CanRecord(int index)
    {
        if (busy || !Inputs.IsEnabled) return false;
        if (Box(index).Text.Length==0 || samples[index] is [{Source: SampleSource.PresentMon}, ..]) return true;
        Alert(new InvalidDataException(Lang.T("В серии уже есть данные другого формата. Выбери пустую серию или очисти эту.", "This series already uses a different format. Clear it or choose an empty series.")));
        return false;
    }

    internal async Task CollectRun(int index, Func<Action<string>,CancellationToken,Task<RecordedRun>> record)
    {
        if (!CanRecord(index)) return;
        busy=true;
        Header.IsEnabled=Inputs.IsEnabled=Suggest.IsEnabled=Compare.IsEnabled=false;
        ShowPacing(null);
        Stats.Visibility=Revert.Visibility=Visibility.Collapsed;
        LiveBar.Visibility=Visibility.Visible;
        LiveText.Text=Lang.T("Запускаю PresentMon…", "Starting PresentMon…");
        DiscardRun.IsEnabled=true;
        Verdict.Foreground=Brush("Ink");
        Verdict.Text=Lang.T("Подготовка замера", "Preparing capture");
        Details.Text=Lang.T("Для сопоставимых результатов повторяй один и тот же отрезок без меню и пауз.", "Repeat the same segment without menus or pauses for comparable results.");
        discard=new CancellationTokenSource();
        try
        {
            var run=await record(text=>LiveText.Text=text,discard.Token);
            discard.Token.ThrowIfCancellationRequested();
            if (fileSets.Any(set=>set.Contains(run.File))) throw new InvalidDataException(Lang.T("Этот файл уже учтён.", "This file is already included."));
            fileSets[index].Add(run.File);
            ShowSamples(index,[.. samples[index] ?? [],run.Sample]);
            if (valid[0] && valid[1]) Evaluate(Compare,new RoutedEventArgs());
            else ShowRecorded(index,run.Sample);
        }
        catch(OperationCanceledException)
        {
            UpdateInputs();
            Verdict.Text=Lang.T("Замер не добавлен", "Run was not added");
            Details.Text=Lang.T("Состав серий сохранён.", "Both series were kept.");
        }
        catch(Exception ex) { Alert(ex); }
        finally
        {
            discard.Dispose();
            discard=null;
            busy=false;
            LiveBar.Visibility=Visibility.Collapsed;
            Header.IsEnabled=Inputs.IsEnabled=true;
            Compare.IsEnabled=valid[0] && valid[1];
            Suggest.IsEnabled=valid[0];
        }
    }

    private void ShowSamples(int index, Sample[] data)
    {
        samples[index]=data;
        Box(index).IsReadOnly=true;
        RenderSamples(index,data);
        if (index==0 && measured!=null) { measured=null; Scan(); }
        UpdateInputs();
    }

    private void RenderSamples(int index, Sample[] data)
    {
        Box(index).Text=(data[0].Source==SampleSource.PresentMon ? Lang.T("FPS      1000/P99   Время", "FPS      1000/P99   Time") : Lang.T($"{data[0].Source} · замеров {data.Length}", $"{data[0].Source} · {data.Length} runs"))+"\n"+
            string.Join("\n",data.Select(s=>$"{s.Fps,-8:F1} {s.Low,-8:F1}"+
                (s.DurationSeconds is double seconds ? Lang.T($"   {seconds:F1} с", $"   {seconds:F1} s") : "")));
        Box(index).ScrollToEnd();
    }

    private void Clear(object sender, RoutedEventArgs e)
    {
        var index=Slot(sender);
        fileSets[index].Clear();
        samples[index]=null;
        Box(index).IsReadOnly=false;
        Box(index).Clear();
        Box(index).Focus();
    }

    private void Alert(Exception ex)
    {
        ShowPacing(null);
        Revert.Visibility = Stats.Visibility = Visibility.Collapsed;
        Verdict.Text = Lang.T("Проверь данные", "Check the data");
        Verdict.Foreground = Brush("Warning");
        Details.Text = ex.Message;
        Output.BringIntoView();
    }

    private async void Import(object sender, RoutedEventArgs e)
    {
        var index=Slot(sender);
        var open=new OpenFileDialog { Multiselect=true, Filter=Lang.T("Замеры|*.csv;*.txt;*.log|Все файлы|*.*", "Benchmarks|*.csv;*.txt;*.log|All files|*.*") };
        if (Directory.Exists(FrameCapture.CaptureDirectory)) open.InitialDirectory=FrameCapture.CaptureDirectory;
        if (open.ShowDialog(this)!=true) return;
        try
        {
            if (open.FileNames.Any(FrameCapture.IsUnverified))
                throw new InvalidDataException(Lang.T("Запись из папки Unverified не прошла проверку. Выбери завершённый замер.", "The recording in Unverified did not pass validation. Choose a completed capture."));
            if (open.FileNames.Any(fileSets[1-index].Contains))
                throw new InvalidDataException(Lang.T("Этот файл уже есть во второй группе.", "This file is already in the other series."));
            var paths=open.FileNames;
            Inputs.IsEnabled=false;
            Compare.IsEnabled=Suggest.IsEnabled=false;
            Verdict.Text=Lang.T("Читаем файлы…", "Reading files…");
            Details.Text=Lang.T("Данные обрабатываются на этом компьютере.", "Files are processed on this PC.");
            ShowPacing(null);
            Stats.Visibility=Revert.Visibility=Visibility.Collapsed;
            var data=await Task.Run(() =>
            {
                if (paths.Sum(p=>new FileInfo(p).Length)>128*1024*1024)
                    throw new InvalidDataException(Lang.T("Для одного импорта выбери файлы общим объёмом до 128 МБ.", "Choose files totaling up to 128 MB per import."));
                var items=paths.SelectMany(path=>Bench.Parse(File.ReadAllText(path))).ToArray();
                if (items.Select(s=>s.Source).Distinct().Count()!=1)
                    throw new InvalidDataException(Lang.T("Используй один формат измерений.", "Use a single benchmark format."));
                return items;
            });
            fileSets[index]=new(paths,StringComparer.OrdinalIgnoreCase);
            ShowSamples(index,data);
            if (data is [{Source: SampleSource.PresentMon} single]) ShowRecorded(index,single);
        }
        catch (Exception ex) { Alert(ex); }
        finally
        {
            Inputs.IsEnabled=true;
            Compare.IsEnabled = valid[0] && valid[1];
            Suggest.IsEnabled = valid[0];
        }
    }

    private void SuggestPlan(object sender, RoutedEventArgs e)
    {
        try
        {
            if (folder==null || store==null || HasAutomatic() || store.HasBackup)
                throw new InvalidOperationException(Lang.T("На вкладке «Профиль» выбери исходный профиль без активной резервной копии.", "In the Profile tab, select the original profile without an active backup."));
            var baseline=Read(0);
            _=Bench.Compare(baseline,baseline);
            measured=baseline;
            Scan();
            ProfilesTab.IsChecked=true;
            Actions.BringIntoView();
        }
        catch(Exception ex) { Alert(ex); }
    }

    private void Evaluate(object sender, RoutedEventArgs e)
    {
        try
        {
            var before=Read(0);
            var result=Bench.Compare(before,Read(1));
            Metric1.Text=before[0].Source switch { SampleSource.PresentMon=>"1000/P99", SampleSource.VProf=>"P1", _=>"1% low" };
            Value0.Text=$"{result.FpsGain:+0.0;-0.0;0.0}%";
            Value1.Text=$"{result.LowGain:+0.0;-0.0;0.0}%";
            Value2.Text=$"{result.Noise:F1}%";
            Verdict.Text=result.Keep?Lang.T("Профиль можно оставить", "Keep this profile"):Lang.T("Выигрыш не подтверждён", "Gain unconfirmed");
            Verdict.Foreground=Brush(result.Keep?"Accent":"Warning");
            Details.Text=result.Reason.Replace("1% low",Metric1.Text);
            ShowPacing(null);
            Stats.Visibility=Visibility.Visible;
            Revert.Visibility=ShowIf(!result.Keep && store?.HasBackup==true && !HasAutomatic() && !running());
            Output.BringIntoView();
        }
        catch (Exception ex) { Alert(ex); }
    }
}