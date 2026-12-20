using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace FramePilot;

public partial class MainWindow : Window
{
    internal static readonly string Storage = Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "FramePilot", "CS2");
    private string? folder;
    private bool manual;
    private Plan? plan;
    private SafeConfig? store;
    private Sample[]? measured;
    private double settingsOffset, comparisonOffset, commandsOffset;
    private readonly Func<string?> locate;
    private readonly Func<bool> running;
    private readonly string storageDir;
    private readonly TextBlock[] readings, proposals;
    private bool ready;

    public MainWindow() : this(Steam.Locate, Steam.Running, Storage, PcProbe.Read) { }

    internal MainWindow(Func<string?> locate, Func<bool> running, string storageDir, Func<string?, PcSnapshot>? readPc = null)
    {
        this.locate = locate;
        this.running = running;
        this.storageDir = storageDir;
        probe = readPc ?? PcProbe.Read;
        InitializeComponent();
        ApplyLanguage();
        readings = [Now0, Now1, Now2];
        proposals = [Next0, Next1, Next2];
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        InitBoost();
        ready = true;
        Scan();
        UpdateInputs();
        InitExperiment();
    }

    private Brush Brush(string key) => (Brush)FindResource(key);
    private static Visibility ShowIf(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
    private Preset Mode => Speed.IsChecked == true ? Preset.Speed :
        Balanced.IsChecked == true ? Preset.Balanced : Preset.Quality;

    private void Reflow(object sender, SizeChangedEventArgs args)
    {
        if (!ready) return;
        bool narrow = args.NewSize.Width < 805;
        double gap = narrow ? 20 : 34;
        Header.Margin = new Thickness(gap,12,gap,12);
        Body.Margin = new Thickness(gap,narrow?14:22,gap,narrow?12:22);
        Actions.Margin = new Thickness(0,narrow?15:25,0,0);
        FitBoost(narrow);
        bool splitNav = args.NewSize.Width < 945;
        Grid.SetColumn(Nav,splitNav ? 0 : 1);
        Grid.SetRow(Nav,splitNav ? 1 : 0);
        Grid.SetColumnSpan(Nav,splitNav ? 3 : 1);
        Nav.Margin = new Thickness(0,splitNav ? 10 : 0,0,0);
        bool stackCommands=args.NewSize.Width<740;
        foreach (var caption in new[]{TestCaption,ResetCaption})
        {
            DockPanel.SetDock(caption,stackCommands?Dock.Top:Dock.Left);
            caption.Width=stackCommands?double.NaN:88;
        }
        QueryLine.FontSize=stackCommands?14:16;
        ResetLine.FontSize=TestLine.FontSize=stackCommands?14:15;
        Inputs.Columns = narrow ? 1 : 2;
        GroupA.Margin = narrow ? new Thickness(0,0,0,7) : new Thickness(0,0,9,0);
        GroupB.Margin = narrow ? new Thickness(0,7,0,0) : new Thickness(9,0,0,0);
        Grid.SetColumn(ActionButtons,narrow ? 0 : 1);
        Grid.SetRow(ActionButtons,narrow ? 1 : 0);
        ActionButtons.Margin = new Thickness(0,narrow ? 11 : 0,0,0);
    }

    private void Shortcut(object sender, KeyEventArgs e)
    {
        if (busy) return;
        if (e.Key == Key.F5 && (Settings.IsVisible || Booster.IsVisible)) Refresh(this,e);
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key is Key.D0 or Key.D1 or Key.D2 or Key.D3)
        {
            var tab = e.Key == Key.D0 ? BoostTab : e.Key == Key.D1 ? ProfilesTab : e.Key == Key.D2 ? BenchTab : ConsoleTab;
            tab.IsChecked = true;
            tab.Focus();
        }
        else return;
        e.Handled = true;
    }

    private void ChangeView(object sender, RoutedEventArgs e)
    {
        if (!ready) return;
        bool compare = BenchTab.IsChecked == true;
        bool console = ConsoleTab.IsChecked == true;
        if (Settings.Visibility==Visibility.Visible) settingsOffset = Scroller.VerticalOffset;
        else if (Comparison.Visibility==Visibility.Visible) comparisonOffset = Scroller.VerticalOffset;
        else if (Commands.Visibility==Visibility.Visible) commandsOffset = Scroller.VerticalOffset;
        bool boost = BoostTab.IsChecked == true;
        Booster.Visibility = ShowIf(boost);
        Settings.Visibility = ShowIf(!compare && !console && !boost);
        if (boost) { Scan(); RefreshHardware(); Scroller.ScrollToTop(); }
        Comparison.Visibility = ShowIf(compare);
        Commands.Visibility = ShowIf(console);
        if (console && lastLimit != plan?.Limit) InitExperiment();
        Scroller.ScrollToVerticalOffset(boost ? 0 : compare ? comparisonOffset : console ? commandsOffset : settingsOffset);
    }

    private void ModeChanged(object sender, RoutedEventArgs e)
    {
        if (ready)
        {
            if (sender!=AutoFps && AutoFps.IsChecked==true) AutoFps.IsChecked=false;
            Scan();
        }
    }

    private void Refresh(object sender, RoutedEventArgs e)
    {
        measured = null;
        Scan();
        RefreshHardware();
    }

    private void DiscoverSteam(object sender, RoutedEventArgs e)
    {
        manual = false;
        Refresh(sender,e);
    }

    private void ChooseFolder(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFolderDialog { Title = Lang.T(@"Выбери папку Steam\userdata\…\730\local\cfg", @"Select the Steam\userdata\…\730\local\cfg folder") };
        if (picker.ShowDialog(this) != true) return;
        if (!Steam.IsConfig(picker.FolderName))
        {
            Error(Lang.T("Нужна папка 730\\local\\cfg из профиля Steam.", "Select the 730\\local\\cfg folder from your Steam profile."));
            return;
        }
        manual = true;
        folder = picker.FolderName;
        Refresh(sender,e);
    }

    private void Error(string message) =>
        MessageBox.Show(this,message,"FramePilot",MessageBoxButton.OK,MessageBoxImage.Warning);

    private Plan SelectedPlan(string path)
    {
        var current = Planner.Inspect(path,Mode);
        return measured == null ? current : Planner.Refine(current,measured);
    }

    private void Notice(string title, string text, string tone = "Ink")
    {
        StatusTitle.Text = title;
        StatusTitle.Foreground = Brush(tone);
        Status.Text = text;
        Status.ToolTip = text.Length>200 ? text : null;
    }

    private void Scan()
    {
        plan = null;
        KeepResolution.IsChecked = true;
        store = null;
        Resolution.Text = Lang.T("Нет данных", "No data");
        Discover.Visibility = ShowIf(manual);
        ResetFilter.Visibility = ShowIf(measured != null);
        Alternatives.Visibility = ShowIf(manual || measured!=null);
        Presets.Visibility = ModeText.Visibility = NoConfig.Visibility = Visibility.Collapsed;
        Actions.Visibility = Visibility.Visible;
        Table.Visibility = Impact.Visibility = Apply.Visibility = Undo.Visibility = Visibility.Collapsed;
        Apply.IsEnabled = Undo.IsEnabled = false;
        Quality.IsEnabled = Balanced.IsEnabled = Speed.IsEnabled = false;
        FolderLabel.Text = Lang.T("Выбрать cfg", "Select cfg folder");
        FolderButton.ToolTip = Lang.T("Выбрать папку конфигурации CS2", "Select the CS2 configuration folder");
        ModeText.Text = Lang.T("Выбери папку профиля, чтобы посмотреть доступные настройки.", "Select your profile folder to see available settings.");
        try
        {
            if (!manual)
            {
                var active = locate();
                if (!string.Equals(active,folder,StringComparison.OrdinalIgnoreCase))
                {
                    measured = null;
                    ResetFilter.Visibility = Alternatives.Visibility = Visibility.Collapsed;
                }
                folder = active;
            }
            if (folder == null)
            {
                NoConfig.Visibility = Visibility.Visible;
                Actions.Visibility = Visibility.Collapsed;
                EmptyTitle.Text = Lang.T("Профиль Steam не найден", "Steam profile unavailable");
                EmptyInfo.Text = Lang.T(@"Войди в Steam и нажми «Обновить». Если профиль не появится, выбери папку 730\local\cfg вручную.", @"Sign in to Steam and click Refresh. If your profile still does not appear, select the 730\local\cfg folder manually.");
                return;
            }
            FolderLabel.Text = manual ? Lang.T("Своя папка", "Custom folder") : Lang.T("Профиль Steam", "Steam profile");
            FolderButton.ToolTip = Lang.T("Выбрать другую папку\n", "Choose another folder\n") + folder;
            store = new SafeConfig(folder,storageDir) { BeforeConfigWrite = Guard };
            bool autoSaved=HasAutomatic();
            bool saved = store.HasBackup || autoSaved, locked = running();
            Undo.Visibility = ShowIf(saved);
            Undo.IsEnabled = saved && !locked && !autoSaved;
            plan = SelectedPlan(folder);
            Resolution.Text = plan.Summary;
            Table.Visibility = ModeText.Visibility = Visibility.Visible;
            Presets.Visibility = ShowIf(!saved);
            Quality.IsEnabled = Balanced.IsEnabled = Speed.IsEnabled = !saved;
            ModeText.Margin = new Thickness(2,saved ? 0 : 10,0,20);
            ModeText.Text = autoSaved ? Lang.T("Откат Авто FPS доступен на вкладке «Бустер».", "You can undo Auto FPS from the Booster tab.") : saved ? Lang.T("Чтобы выбрать другой режим, сначала восстанови исходные настройки.", "Restore the original settings before choosing a different preset.") :
                Mode switch
                {
                    Preset.Quality => Lang.T("Сохраняет разрешение, детализацию и сглаживание.", "Keeps resolution, detail, and antialiasing."),
                    Preset.Balanced => Lang.T("Снижает MSAA до 4×, если оно выше. Разрешение и детализация сохраняются.", "Caps MSAA at 4×. Keeps resolution and detail."),
                    _ => Lang.T("Снижает MSAA до 2×, если оно выше. Края объектов могут выглядеть ступенчатыми.", "Caps MSAA at 2×. Object edges may look more jagged.")
                };
            AfterTitle.Visibility = ShowIf(!saved);
            string[] keys = ["setting.mat_vsync","fps_max","setting.msaa_samples"];
            Now0.Text = plan.Vsync == 1 ? Lang.T("Включена", "Enabled") : Lang.T("Выключена", "Disabled");
            Now1.Text = plan.Limit == 0 ? Lang.T("Без лимита", "Unlimited") : plan.Limit.ToString();
            Now2.Text = plan.Msaa <= 1 ? Lang.T("Выкл.", "Off") : plan.Msaa + "×";
            for (int i=0;i<keys.Length;i++)
            {
                var edit = saved ? null : plan.Edits.FirstOrDefault(x=>x.Key==keys[i]);
                proposals[i].Visibility = ShowIf(!saved);
                proposals[i].Text = edit == null ? Lang.T("Без изменений", "Unchanged") :
                    i==0 ? Lang.T("Выключена", "Disabled") : edit.After+(i==2?"×":"");
                proposals[i].Foreground = Brush(edit == null ? "Muted" : "Accent");
                proposals[i].FontWeight = edit == null ? FontWeights.Normal : FontWeights.SemiBold;
            }
            var risks = new List<string>();
            if (!saved && plan.Edits.Any(x=>x.Key==keys[0])) risks.Add(Lang.T("Без V-Sync возможны разрывы изображения.", "Disabling V-Sync may cause screen tearing."));
            if (!saved && plan.Edits.Any(x=>x.Key==keys[1])) risks.Add(Lang.T("Более высокий лимит может увеличить нагрев.", "A higher FPS cap may increase heat."));
            Impact.Text = string.Join(" ",risks);
            Impact.Visibility = ShowIf(risks.Count>0);
            Apply.Visibility = ShowIf(!saved && plan.Edits.Count>0);
            Apply.IsEnabled = !saved && !locked && plan.Edits.Count>0;
            var source = measured==null ? "" : Lang.T("По замерам A · ", "Benchmark A · ");
            if (locked) Notice(Lang.T("CS2 запущена", "CS2 is running"),Lang.T("Закрой игру и нажми «Обновить», чтобы разрешить запись.", "Close CS2 and click Refresh to enable changes."),"Warning");
            else if (saved) Notice(Lang.T("Есть резервная копия", "Backup available"),Lang.T("Сравни результаты до и после на вкладке «Замеры».", "Compare before and after in the Benchmarks tab."),"Accent");
            else if (plan.Edits.Count==0) Notice(source+Lang.T("Изменений нет", "No changes"),Lang.T("Для выбранного режима подходящих правок нет.", "No changes apply to this preset."));
            else Notice(source+(plan.Edits.Count==1?Lang.T("Одно изменение", "1 planned change"):Lang.T($"Изменений в плане — {plan.Edits.Count}", $"{plan.Edits.Count} planned changes")),
                Lang.T("Перед записью сохраним резервную копию.", "A backup will be saved before changes are applied."));
        }
        catch (Exception ex) { Notice(Lang.T("Не удалось открыть настройки", "Could not open settings"),ex.Message,"Warning"); }
        finally { if (ConsoleTab.IsChecked==true && lastLimit!=plan?.Limit) InitExperiment(); if (!busy) PreviewBoost(); }
    }

    private void Guard()
    {
        if (store==null || folder==null || !Steam.IsConfig(folder))
            throw new InvalidOperationException(Lang.T("Проверь папку конфигурации.", "Check the configuration folder."));
        if (!manual && !string.Equals(locate(),folder,StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(Lang.T("Профиль Steam изменился. Обнови данные.", "Your Steam profile changed. Refresh and try again."));
        if (running()) throw new InvalidOperationException(Lang.T("Сначала закрой CS2.", "Close CS2 first."));
    }

    private bool Confirm(string question) => MessageBox.Show(this,question,"FramePilot CS2",
        MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No) == MessageBoxResult.Yes;

    private void ApplyProfile(object sender, RoutedEventArgs e)
    {
        if (plan==null || folder==null || store==null || plan.Edits.Count==0) return;
        var changes = string.Join("\n",plan.Edits.Select(x=>$"{x.Key}    {x.Before} → {x.After}"));
        if (!Confirm(Lang.T($"{folder}\n\n{changes}\n\nЗаписать изменения с резервной копией?", $"{folder}\n\n{changes}\n\nApply these changes and save a backup?"))) return;
        try
        {
            Guard();
            if (HasAutomatic()) throw new InvalidOperationException(Lang.T("Сначала откати Авто FPS.", "Undo Auto FPS first."));
            var current = SelectedPlan(folder);
            if (!plan.Edits.SequenceEqual(current.Edits)) throw new InvalidOperationException(Lang.T("План устарел. Проверь настройки ещё раз.", "The plan is out of date. Check your settings again."));
            store.Apply(plan.Edits);
            measured = null;
        }
        catch (Exception ex) { Error(ex.Message); }
        finally { Scan(); }
    }

    private void Restore(object sender, RoutedEventArgs e)
    {
        if (store == null || !Confirm(Lang.T($"Вернуть исходные значения в папке\n{folder}?", $"Restore the original settings in this folder?\n{folder}"))) return;
        try { Guard(); if (HasAutomatic()) throw new InvalidOperationException(Lang.T("Откати Авто FPS на вкладке «Бустер».", "Undo Auto FPS in the Booster tab.")); store.Restore(); }
        catch (Exception ex) { Error(ex.Message); return; }
        finally { Scan(); }
        Revert.Visibility = Visibility.Collapsed;
        ProfilesTab.IsChecked = true;
        Notice(Lang.T("Настройки восстановлены", "Settings restored"),Lang.T("Возвращены исходные значения профиля.", "The original profile settings were restored."),"Accent");
    }
}