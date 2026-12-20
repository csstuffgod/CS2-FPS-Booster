using System.Windows.Media;

namespace FramePilot;

public partial class MainWindow
{
    private readonly Func<string?, PcSnapshot> probe;
    private readonly List<TextBlock> deviceFields = [];
    private CancellationTokenSource? waiting;
    private bool busy, committing;
    private int probeVersion;
    private bool requireRefresh;
    private Edit[] preview = [];
    private Automatic? automatic;
    private PcSnapshot? hardware;
    private string? hardwarePath;
    private bool HasAutomatic()
    {
        if (folder==null) return false;
        string directory=Automatic.Storage(folder,storageDir);
        return new SafeConfig(folder,directory).HasBackup || NvidiaProbe.HasBackup(directory) ||
            (hardwarePath==folder && StartupConfig.HasBackup(directory,hardware?.GameExe));
    }
    internal bool IsBoosting => busy;

    private void InitBoost()
    {
        HardwareRows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(65) });
        HardwareRows.ColumnDefinitions.Add(new ColumnDefinition());
        foreach (string key in new[]{"CPU", "GPU", "RAM", "OS", "CS2", Lang.T("Экран", "Display")})
        {
            int i = deviceFields.Count;
            HardwareRows.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto,MinHeight=39});
            var line = new Border {BorderBrush=Brush("Stroke"), BorderThickness=new Thickness(0,1,0,0)};
            Grid.SetRow(line,i);
            Grid.SetColumnSpan(line,2);
            HardwareRows.Children.Add(line);
            var tag = new TextBlock {Text=key,FontFamily=new FontFamily("Consolas"),FontSize=14,Foreground=Brush("Accent")};
            Grid.SetRow(tag,i);
            HardwareRows.Children.Add(tag);
            var value = new TextBlock {Text="…",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,7,2,7)};
            Grid.SetRow(value,i);
            Grid.SetColumn(value,1);
            HardwareRows.Children.Add(value);
            deviceFields.Add(value);
        }
        Closing += (_,e) => { if (committing) e.Cancel=true; else { waiting?.Cancel(); discard?.Cancel(); } };
        Loaded += (_,_) => RefreshHardware();
    }

    private async void RefreshHardware()
    {
        if (busy) return;
        DeviceReport.IsEnabled=false;
        int id=++probeVersion;
        var path=folder;
        try
        {
            var data=await Task.Run(()=>probe(path));
            if (id==probeVersion && !busy && path==folder)
            {
                hardwarePath=path;
                hardware=data;
                DisplayHardware(data);
                if (BoostTab.IsChecked==true && !requireRefresh) PreviewBoost();
            }
        }
        catch
        {
            if (id==probeVersion && !busy && path==folder)
            {
                hardwarePath=folder;
                hardware=new PcSnapshot("—","—","—","—","—",null,false,[]);
                PreviewBoost();
                Log(Lang.T("Часть сведений о системе недоступна.", "Some system information is unavailable."),true);
            }
        }
    }

    private void FitBoost(bool narrow)
    {
        Grid.SetColumn(Terminal,narrow ? 0 : 1);
        Grid.SetRow(Terminal,narrow ? 1 : 0);
        Grid.SetColumnSpan(Machine,narrow ? 2 : 1);
        Grid.SetColumnSpan(Terminal,narrow ? 2 : 1);
        Machine.Margin=narrow ? new Thickness(0,0,0,16) : new Thickness(0,0,24,0);
        Chip.Visibility=ShowIf(!narrow);
        Grid.SetColumnSpan(Hero,narrow ? 2 : 1);
        Hero.Margin=narrow ? new Thickness(20) : new Thickness(26,20,0,22);
    }

    private VisualMode SelectedVisual => FastMode.IsChecked==true ? VisualMode.MaxFps :
        KeepMode.IsChecked==true ? VisualMode.Preserve : VisualMode.Detail;

    private void VisualChanged(object sender,RoutedEventArgs e)
    {
        if (!ready || busy || plan==null) return;
        if (SelectedVisual!=VisualMode.MaxFps && KeepResolution.IsChecked==false)
        {
            KeepResolution.IsChecked=true; // The Checked event refreshes the preview.
            return;
        }
        PreviewBoost();
    }
    private async void UndoGraphics(object sender,RoutedEventArgs e) => await RunBoost(true,true);

    private void ShowProfile(object sender, RoutedEventArgs e) => ProfilesTab.IsChecked=true;
    private void CancelBoost(object sender, RoutedEventArgs e) => waiting?.Cancel();
    private async void StartBoost(object sender, RoutedEventArgs e) => await RunBoost(false);
    private async void AutoRestore(object sender, RoutedEventArgs e) => await RunBoost(true);

    private void ShowHardware(object sender, RoutedEventArgs e) => Report(PcDetails.Visibility!=Visibility.Visible);

    private void Report(bool visible)
    {
        PcDetails.Visibility=ShowIf(visible);
        EventLog.Visibility=ShowIf(!visible);
        DeviceReport.Content=visible?Lang.T("К журналу", "Back to log"):Lang.T("Отчёт ПК", "PC report");
        if (visible) LogScroll.ScrollToTop();
        else LogScroll.ScrollToBottom();
    }

    private void DisplayHardware(PcSnapshot data)
    {
        var signal=data.Signal;
        var screen=deviceFields[5];
        screen.Text=signal?.Summary ?? Lang.T("Нет данных", "No data");
        screen.ToolTip=signal?.Details;
        screen.Foreground=Brush(signal?.BelowMaximum==true ? "Warning" : "Ink");
        var report=new List<string>();
        if (signal!=null)
        {
            report.Add(Lang.T("Активный сигнал Windows", "Active Windows display signal"));
            report.Add(signal.Details);
            if (signal.BelowMaximum)
            {
                screen.Text+=Lang.T($"  ·  до {signal.MaxHertz} Гц", $"  ·  up to {signal.MaxHertz} Hz");
                report.Add(Lang.T("В Windows доступна более высокая частота при том же разрешении. Проверь дополнительные параметры дисплея.", "Windows supports a higher refresh rate at this resolution. Check Advanced display settings."));
            }
            if (plan is { Refresh: > 0 } && plan.Refresh>signal.Hertz+1)
                report.Add(Lang.T("В конфиге CS2 частота выше, чем на рабочем столе. Проверь режим экрана в самой игре.", "CS2 is configured for a higher refresh rate than the desktop. Check the display mode in the game."));
        }
        PcDetails.Text=string.Join("\n", report.Append(Lang.T("Драйвер дисплея   ", "Display driver   ")+data.Driver).Concat(data.Notes));
        DeviceReport.IsEnabled=!busy;
        deviceFields[0].Text=System.Text.RegularExpressions.Regex.Replace(data.Cpu,@"\s+\d+-Core Processor$","").Trim();
        deviceFields[1].Text=data.Gpu;
        deviceFields[1].ToolTip=Lang.T("Драйвер ", "Driver ")+data.Driver;
        deviceFields[2].Text=data.Memory;
        deviceFields[3].Text=data.Windows;
    }

    private void Log(string line,bool warning=false)
    {
        var row = new DockPanel{Margin=new Thickness(0,1,0,5)};
        row.Children.Add(new TextBlock{Text=warning?"!":"›",FontFamily=new FontFamily("Consolas"),Width=18,
            VerticalAlignment=VerticalAlignment.Top,Foreground=Brush(warning?"Warning":"Accent")});
        row.Children.Add(new TextBlock{Text=line,Foreground=Brush(warning?"Warning":"Ink"),
            FontFamily=new FontFamily("Consolas"),FontSize=14,LineHeight=19});
        EventLog.Children.Add(row);
        LogScroll.ScrollToBottom();
    }

    private static string Describe(Edit change, bool undo=false)
    {
        string display(string raw)=>change.Key switch
        {
            "setting.mat_vsync" or AutoBoost.Avatars => raw is "1" or "true" ? Lang.T("вкл.", "on") : Lang.T("выкл.", "off"),
            "setting.msaa_samples"=>raw=="0" ? Lang.T("выкл.", "off") : raw+"×",
            "setting.videocfg_dynamic_shadows"=>raw=="1" ? Lang.T("все", "all") : Lang.T("только солнце", "sun only"),
            "setting.shaderquality"=>raw=="1" ? Lang.T("высокая", "high") : Lang.T("низкая", "low"),
            "setting.videocfg_texture_detail"=>raw switch {"2"=>Lang.T("высокая", "high"),"1"=>Lang.T("средняя", "medium"),_=>Lang.T("низкая", "low")},
            "setting.videocfg_shadow_quality" or "setting.videocfg_particle_detail" =>
                raw switch {"3"=>Lang.T("очень высокое", "very high"),"2"=>Lang.T("высокое", "high"),"1"=>Lang.T("среднее", "medium"),_=>Lang.T("низкое", "low")},
            "setting.r_texturefilteringquality"=>raw switch {"5"=>"16×","4"=>"8×","3"=>"4×","2"=>"2×","1"=>Lang.T("трилинейная", "trilinear"),_=>Lang.T("билинейная", "bilinear")},
            "fps_max" when raw=="0"=>Lang.T("без лимита", "unlimited"),
            _=>raw
        };
        string label=PerformancePlan.Label(change.Key);
        var (a,b)=undo ? (change.After,change.Before) : (change.Before,change.After);
        return $"{label}   {display(a)} → {display(b)}";
    }

    private void ShowAutomatic(bool saved, bool locked)
    {
        if (hardware==null || hardwarePath!=folder)
        {
            BoostStatus.Text=Lang.T("Проверяю экран и драйвер…", "Checking display and driver…");
            return;
        }
        automatic=Automatic.Inspect(folder!,storageDir,manual ? hardware with {GameExe=null} : hardware,SelectedVisual,
            allowResize: SelectedVisual==VisualMode.MaxFps && KeepResolution.IsChecked==false);
        var bundle=automatic;
        bool undo=bundle.Saved || saved;
        bool hasGraphics=bundle.Saved && bundle.Edits.Any(PerformancePlan.IsVisual);
        GraphicsUndo.Visibility=ShowIf(hasGraphics);
        GraphicsUndo.IsEnabled=hasGraphics;
        VisualChoices.Visibility=ShowIf(!bundle.Saved);
        VisualChoices.IsEnabled=!bundle.Saved;
        KeepResolution.Visibility=ShowIf(!bundle.Saved && bundle.Mode==VisualMode.MaxFps);
        AutoUndo.Content=bundle.Saved ? Lang.T("Откатить всё", "Undo all") : Lang.T("Откатить", "Undo");
        AutoUndo.Visibility=ShowIf(undo);
        AutoUndo.IsEnabled=undo;
        AutoFps.IsEnabled=!bundle.Saved;
        BoostButton.Visibility=ShowIf(!bundle.Saved && (!saved || bundle.Count!=0));
        BoostButton.IsEnabled=!bundle.Saved;
        BoostLabel.Text=bundle.Count==0 ? Lang.T("Проверить ещё раз", "Check again") : Lang.T("Применить Авто FPS", "Apply Auto FPS");
        BoostStatus.Text=bundle.Saved ? Lang.T("Авто FPS · есть копия", "Auto FPS · Backup available") : Lang.T($"Авто FPS · изменений в плане — {bundle.Count}", $"Auto FPS · {bundle.Count} planned changes");
        if (saved && !bundle.Saved) preview=[..store!.ReadBackupEdits()];
        bool resize=bundle.Edits.Any(e=>e.Key=="setting.defaultres");
        AutoDescription.Text=hasGraphics ? Lang.T("Верни графику отдельно. Ручные правки, лимит FPS, команды и профиль драйвера сохранятся.", "Restore graphics separately to keep manual edits, the FPS cap, commands, and driver settings.") :
            bundle.Saved ? Lang.T("Откат вернёт настройки до последнего применения Авто FPS.", "Undo restores the settings from before Auto FPS was last applied.") :
            bundle.Mode==VisualMode.Detail ? Lang.T("Тени и детализация на максимум. Разрешение и MSAA сохранятся. FPS может снизиться.", "Max shadows and detail. Keeps resolution and MSAA. FPS may decrease.") :
            bundle.Mode==VisualMode.Preserve ? Lang.T("Разрешение, сглаживание, тени и детализация останутся как в игре.", "Keeps in-game resolution, antialiasing, shadows, and detail.") :
            (resize ? Lang.T("CS2 перейдёт на 1920 × 1080. ", "CS2 will switch to 1920 × 1080. ") :
                plan is { Width: > 0, Height: > 0 } ? Lang.T($"В CS2 останется {plan.Width} × {plan.Height}. ", $"CS2 will stay at {plan.Width} × {plan.Height}. ") : Lang.T("Разрешение сохранится. ", "Resolution will stay the same. ")) +
            Lang.T("Качество графики и сглаживание могут снизиться.", "Graphics quality and antialiasing may decrease.");
        AutoHint.Text=locked ? Lang.T("CS2 открыта. Дождусь выхода из игры.", "Waiting for CS2 to close.") :
            bundle.StartupSaved || bundle.Commands.Length!=0 ? Lang.T("autoexec.cfg общий для всех игроков этой установки CS2.", "All accounts using this CS2 installation share autoexec.cfg.") :
            Lang.T("Рабочий стол и глобальный профиль драйвера сохранятся.", "The desktop and global driver profile will remain unchanged.");
        if (bundle.Commands.Length!=0 && locked) Log(Lang.T("autoexec.cfg общий для всех аккаунтов этой установки.", "All accounts using this installation share autoexec.cfg."));
        if (KeepResolution.Visibility==Visibility.Visible && KeepResolution.IsChecked==false && !resize)
            Log(Lang.T("Переход на 1080p не подходит для текущего режима CS2 или экрана.", "1080p is unavailable for the current CS2 mode or display."));
        if (saved) Log(Lang.T("Предыдущая копия сохранена отдельно.", "The previous backup is stored separately."));
        if (bundle.StartupSaved) Log(Lang.T("Есть копия autoexec.cfg.", "An autoexec.cfg backup is available."));
        if (bundle.DriverSaved) Log(Lang.T("Есть копия профиля NVIDIA.", "An NVIDIA profile backup is available."));
        if (bundle.Saved) Log(Lang.T("Ниже — изменения по копии. Правки в самой игре могут отличаться.", "The backup shows the changes listed below. In-game settings may differ."));
        foreach (var edit in bundle.Edits.OrderByDescending(PerformancePlan.IsVisual)) Log(Describe(edit));
        foreach (var line in bundle.Commands.Concat(bundle.Driver)) Log(line);
        if (bundle.Note!=null) Log(bundle.Note,true);
        if (!bundle.Saved && bundle.Mode!=VisualMode.Preserve && !bundle.Edits.Any(PerformancePlan.IsVisual))
            Log(Lang.T("Нет доступных изменений графики. Поддерживается формат 17.", "No graphics changes available. Video format 17 is supported."));
        if (!bundle.Saved && (bundle.Edits.Any(e=>e.Key is "fps_max" or "setting.mat_vsync") || bundle.Driver.Length>0))
            Log(Lang.T("Возможны нагрев и разрывы изображения.", "Heat and screen tearing may increase."),true);
        if (bundle.Count==0 && !bundle.Saved) Log(Lang.T("Правки не требуются или недоступны.", "No changes are needed or available."));
        LogScroll.ScrollToTop();
    }

    private void PreviewBoost()
    {
        requireRefresh=false;
        Report(false);
        preview=[];
        automatic=null;
        AutoFps.IsEnabled=measured==null;
        VisualChoices.Visibility=GraphicsUndo.Visibility=Visibility.Collapsed;
        AutoUndo.Content=Lang.T("Откатить", "Undo");
        AutoUndo.Visibility=CancelWait.Visibility=Visibility.Collapsed;
        BoostButton.Visibility=Visibility.Visible;
        BoostButton.IsEnabled=false;
        BoostLabel.Text=Lang.T("Сканировать и применить", "Scan and apply");
        deviceFields[4].Text=plan?.Summary ?? Lang.T("Нет данных", "No data");
        AutoDescription.Text=Lang.T("Найду профиль Steam и проверю настройки игры. Перед изменениями сохраню копию.", "Finds your Steam profile and checks your game settings. A backup is saved before changes are applied.");
        AutoHint.Text=Lang.T("Изменения можно отменить здесь же.", "You can undo changes here.");
        BoostStatus.Foreground=Brush("Ink");
        try
        {
            bool saved=store?.HasBackup==true;
            bool locked=running();
            EventLog.Children.Clear();
            if (folder!=null && (HasAutomatic() || (plan!=null && AutoFps.IsChecked==true && measured==null)))
            {
                ShowAutomatic(saved,locked);
                return;
            }
            if (saved)
            {
                BoostButton.Visibility=Visibility.Collapsed;
                AutoUndo.Visibility=Visibility.Visible;
                AutoUndo.IsEnabled=true;
                AutoDescription.Text=Lang.T("Есть резервная копия. Верни исходные значения или проверь эффект на вкладке «Замеры».", "A backup is available. Restore original settings or measure the effect under Benchmarks.");
                AutoHint.Text=locked ? Lang.T("Дождусь закрытия CS2 перед возвратом.", "Waiting for CS2 to close before restoring settings.") : Lang.T("Другие настройки игры останутся прежними.", "Other game settings stay the same.");
                var edits=store!.ReadBackupEdits();
                preview=[..edits];
                BoostStatus.Text=Lang.T("Резервная копия найдена", "Backup found");
                Log(Lang.T("Исходные значения и цели профиля", "Current values and profile targets"));
                foreach (var change in edits) Log(Describe(change));
                Log(Lang.T("Прирост FPS ещё не измерен.", "FPS gains have yet to be measured."));
                return;
            }
            if (plan==null || folder==null)
            {
                BoostStatus.Text=Lang.T("Проверка профиля", "Checking profile");
                Log(folder==null ? Lang.T("Войди в Steam или выбери папку cfg вверху.", "Sign in to Steam or select a cfg folder at the top.") : Status.Text,true);
                BoostLabel.Text=Lang.T("Найти профиль", "Find profile");
                BoostButton.IsEnabled=true;
                AutoHint.Text=Lang.T("При отсутствии профиля запись исключена.", "A profile is required before settings can be written.");
                return;
            }
            var editsPending=AutoBoost.Inspect(folder,Mode,measured).Edits;
            preview=[..editsPending];
            var selected=Mode switch { Preset.Speed=>Lang.T("Скорость", "Speed"),Preset.Balanced=>Lang.T("Баланс", "Balanced"),_=>Lang.T("Качество", "Quality") };
            AutoDescription.Text=editsPending.Count==0 ? Lang.T("В этом профиле все подходящие настройки уже выставлены. Можно повторить проверку.", "This profile already uses the applicable settings. You can check again.") :
                Lang.T("Проверю ПК, сохраню копию и применю настройки из списка. ", "Scans your PC, saves a backup, and applies the listed changes. ") +
                (editsPending.Any(x=>x.Key=="setting.msaa_samples") ? Lang.T("Сглаживание будет снижено.", "Antialiasing will be reduced.") : Lang.T("Разрешение и сглаживание сохранятся.", "Keeps resolution and antialiasing."));
            AutoHint.Text=locked ? Lang.T("CS2 открыта. После нажатия дождусь выхода из игры.", "After you click Apply, FramePilot will wait for CS2 to close.") :
                Lang.T($"Профиль «{selected}»   /   ", $"{selected} profile   /   ")+(measured!=null?Lang.T("По замерам A", "Based on benchmark A"):Lang.T("Локально, без прав администратора", "Runs locally without administrator rights"));
            if (editsPending.Count==0) BoostLabel.Text=Lang.T("Проверить ещё раз", "Check again");
            BoostButton.IsEnabled=true;
            BoostStatus.Text=editsPending.Count>0 ? Lang.T("План изменений", "Planned changes") : Lang.T("Изменений нет", "No changes");
            Log(manual?Lang.T("Выбрана папка вручную.", "Using a manually selected folder."):Lang.T("Профиль Steam найден.", "Steam profile found."));
            foreach (var change in editsPending) Log(Describe(change));
            if (editsPending.Any(x=>x.Key=="setting.mat_vsync")) Log(Lang.T("Возможны разрывы изображения.", "Screen tearing may occur."),true);
            if (editsPending.Any(x=>x.Key=="fps_max")) Log(Lang.T("Выше лимит — больше нагрузка и нагрев.", "A higher FPS cap may increase load and heat."),true);
            if (editsPending.Count==0) Log(Lang.T("Подходящих правок нет.", "No changes apply."));
        }
        catch(Exception ex)
        {
            EventLog.Children.Clear();
            BoostStatus.Text=Lang.T("Нужна проверка профиля", "Check the profile");
            Log(ex.Message,true);
            GraphicsUndo.IsEnabled=AutoUndo.IsEnabled=BoostButton.IsEnabled=false;
        }
    }

    internal async Task RunBoost(bool restore,bool graphicsOnly=false)
    {
        if (busy) return;
        if (!restore && (plan==null || requireRefresh || automatic is {Count:0})) { Scan(); RefreshHardware(); return; }
        if (folder==null || store==null) return;
        busy=true;
        ++probeVersion;
        waiting=new CancellationTokenSource();
        var token=waiting.Token;
        var path=folder;
        bool picked=manual;
        var mode=Mode;
        var baseline=measured;
        var approved=preview;
        var bundle=restore && automatic?.Saved!=true ? null : automatic;
        VisualChoices.IsEnabled=GraphicsUndo.IsEnabled=AutoFps.IsEnabled=false;
        string result=Lang.T("Проверка прервана", "Check interrupted");
        bool failed=false;
        Header.IsEnabled=ProfileLink.IsEnabled=DeviceReport.IsEnabled=false;
        Report(false);
        BoostButton.IsEnabled=AutoUndo.IsEnabled=false;
        EventLog.Children.Clear();
        BoostStatus.Text=Lang.T("Сканирую систему…", "Scanning your system…");
        Chip.Sweep();
        void EnsureProfile()
        {
            if (!Steam.IsConfig(path) || (!picked && !string.Equals(locate(),path,StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException(Lang.T("Профиль Steam изменился. Обнови данные.", "Your Steam profile changed. Refresh and try again."));
        }
        void Protect()
        {
            EnsureProfile();
            if (running()) throw new InvalidOperationException(Lang.T("Игра запущена. Запись остановлена.", "CS2 is running. Changes were stopped."));
        }
        try
        {
            EnsureProfile();
            Log(Lang.T("Проверяю оборудование и Steam…", "Checking hardware and Steam…"));
            try
            {
                var data=await Task.Run(()=>probe(path),token);
                token.ThrowIfCancellationRequested();
                DisplayHardware(data);
                if (data.Signal is { } signal)
                    Log(Lang.T("Экран   ", "Display   ")+signal.Summary+(signal.BelowMaximum ? Lang.T($" · доступно {signal.MaxHertz} Гц", $" · {signal.MaxHertz} Hz available") : ""), signal.BelowMaximum);
                Log(Lang.T("Драйвер дисплея   ", "Display driver   ")+data.Driver);
                foreach (string note in data.Notes) Log(note);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                // Hardware labels never authorize an edit or block recovery of a backup.
                PcDetails.Text="";
                Log(Lang.T("Отчёт ПК недоступен. Проверю сами файлы игры.", "The PC report is unavailable. Checking the game files directly."),true);
            }
            if (running())
            {
                BoostStatus.Text=Lang.T("Ожидаю выхода из CS2", "Waiting for CS2 to close");
                AutoDescription.Text=Lang.T("Выйди из CS2 через меню. Когда игра закроется, я ещё раз сверю план и продолжу.", "Exit CS2 through its menu. FramePilot will check the plan again and continue once the game closes.");
                AutoHint.Text=Lang.T("Ожидание до 10 минут. Закрытие окна отменяет задачу.", "Waits up to 10 minutes. Closing this window cancels the task.");
                Log(Lang.T("Закрой CS2 через игровое меню. Продолжу автоматически.", "Exit CS2 through its menu to continue automatically."));
                BoostButton.Visibility=GraphicsUndo.Visibility=AutoUndo.Visibility=Visibility.Collapsed;
                CancelWait.Visibility=Visibility.Visible;
                for(int i=0;running();i++)
                {
                    if (i>=600) throw new InvalidOperationException(Lang.T("Время ожидания истекло. Повтори после выхода из CS2.", "Timed out. Try again after exiting CS2."));
                    await Task.Delay(1000,token);
                    EnsureProfile();
                }
                await Task.Delay(2500,token);
            }
            token.ThrowIfCancellationRequested();
            CancelWait.Visibility=Visibility.Collapsed;
            committing=true;
            BoostStatus.Text=restore?Lang.T("Восстанавливаю…", "Restoring…"):Lang.T("Проверяю настройки…", "Checking settings…");
            void Progress(string line)=>Dispatcher.Invoke(()=>Log(line));
            int count;
            IReadOnlyList<Edit> changes;
            if (graphicsOnly)
            {
                if (bundle?.Saved!=true || !restore) throw new InvalidOperationException(Lang.T("Обнови план.", "Refresh the plan."));
                var layer=new SafeConfig(path,Automatic.Storage(path,storageDir)) { BeforeConfigWrite=Protect };
                Protect();
                changes=await Task.Run(()=>layer.RestoreGraphics(bundle.Edits,Progress));
                count=changes.Count;
            }
            else if (bundle!=null)
            {
                if (restore!=bundle.Saved) throw new InvalidOperationException(Lang.T("Обнови план.", "Refresh the plan."));
                PcSnapshot fresh;
                try { fresh=await Task.Run(()=>probe(path),token); }
                catch when (restore && bundle.Game==null && hardware!=null) { fresh=hardware; }
                hardwarePath=path;
                hardware=fresh;
                if (picked) fresh=fresh with {GameExe=null};
                count=await Task.Run(()=>bundle.Execute(path,storageDir,fresh,Protect,Progress));
                changes=restore ? bundle.Edits.Where(e=>!PerformancePlan.IsVisual(e)).ToArray() : bundle.Edits;
            }
            else
            {
                if (HasAutomatic()) throw new InvalidOperationException(Lang.T("Сначала откати Авто FPS.", "Undo Auto FPS first."));
                var update=await Task.Run(()=>AutoBoost.Execute(path,storageDir,mode,baseline,Protect,Progress,restore,approved));
                changes=update.Changes;
                count=changes.Count;
            }
            measured=null;
            foreach (var edit in changes) Log(Describe(edit,restore));
            result=graphicsOnly?Lang.T($"Графика · возвращено настроек — {count}", $"Graphics · {count} settings restored"):restore?Lang.T("Настройки восстановлены", "Settings restored"):count==0?Lang.T("Изменений нет", "No changes"):Lang.T($"Готово · применено настроек — {count}", $"Done · {count} settings applied");
            Log(graphicsOnly?Lang.T("Остальные параметры сохранены.", "Other settings were kept."):restore?Lang.T("Откат завершён.", "Restore complete."):count==0 ?
                Lang.T("Все подходящие настройки уже выставлены.", "All applicable settings are already in place.") : Lang.T("Копия сохранена. При следующем запуске проверь FPS.", "Backup saved. Check your FPS the next time you launch CS2."));
        }
        catch (OperationCanceledException) { result=Lang.T("Ожидание отменено", "Waiting canceled"); Log(Lang.T("Настройки не менялись.", "Settings were unchanged.")); }
        catch (Exception ex) { failed=true; Log(ex.Message,true); }
        finally
        {
            committing=false;
            waiting.Dispose();
            waiting=null;
            Header.IsEnabled=ProfileLink.IsEnabled=true;
            DeviceReport.IsEnabled=PcDetails.Text.Length>0;
            busy=false;
            var rows=EventLog.Children.Cast<UIElement>().ToArray();
            EventLog.Children.Clear();
            Scan();
            if (folder==path)
            {
                EventLog.Children.Clear();
                foreach (var row in rows) EventLog.Children.Add(row);
                BoostStatus.Text=result;
                BoostStatus.Foreground=Brush(failed?"Warning":"Accent");
                if (failed && AutoUndo.Visibility==Visibility.Visible) Log(Lang.T("Сохранена копия. Проверь профиль перед возвратом.", "A backup was saved. Review the profile before restoring."),true);
                LogScroll.ScrollToBottom();
            }
            else Log(Lang.T("Активный профиль сменился. Проверь выбранную папку.", "The active profile changed. Check the selected folder."),true);
            if (BoostButton.IsVisible && (preview.Length > 0 || automatic?.Count>0))
            {
                requireRefresh=true;
                BoostLabel.Text=Lang.T("Посмотреть новый план", "Review new plan");
                AutoDescription.Text=Lang.T("Перед повторным применением проверь актуальный список настроек.", "Review the current list of settings before applying again.");
            }
        }
    }
}
