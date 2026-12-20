using System.Globalization;
using System.Windows.Automation;
using System.Windows.Markup;

namespace FramePilot;

public partial class MainWindow
{
    internal static bool ReadEnglish(string root, CultureInfo fallback)
    {
        try
        {
            return File.ReadAllText(Path.Combine(root, "language.txt")).Trim() switch
            {
                "en" => true,
                "ru" => false,
                _ => fallback.TwoLetterISOLanguageName != "ru"
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return fallback.TwoLetterISOLanguageName != "ru";
        }
    }

    private void ChangeLanguage(object sender, RoutedEventArgs args)
    {
        if (busy || !Inputs.IsEnabled || !Header.IsEnabled) return;
        try
        {
            Directory.CreateDirectory(storageDir);
            File.WriteAllText(Path.Combine(storageDir, "language.txt"), Lang.English ? "ru" : "en");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Error(Lang.T("Не удалось сохранить язык. ", "Could not save language. ") + ex.Message);
            return;
        }

        Lang.English = !Lang.English;
        ApplyLanguage();
        var trace = currentTrace;
        bool showStats = Stats.Visibility == Visibility.Visible;
        hardware = null;
        foreach (var field in deviceFields) field.Text = "…";
        PcDetails.Text = "";
        hardwarePath = null;
        Scan();
        LoadExperiment();
        ready = false;
        try
        {
            for (int i=0; i<samples.Length; i++)
                if (samples[i] is { Length: > 0 } data) RenderSamples(i, data);
        }
        finally { ready = true; }
        UpdateInputs();
        if (showStats && valid.All(x => x)) Evaluate(sender, args);
        else if (trace != null) ShowPacing(trace);
        RefreshHardware();
    }

    private void ApplyLanguage()
    {
        var culture = CultureInfo.GetCultureInfo(Lang.T("ru-RU", "en-US"));
        CultureInfo.CurrentUICulture = CultureInfo.CurrentCulture = culture;
        Language = XmlLanguage.GetLanguage(culture.Name);
        LanguageButton.Content = Lang.T("EN", "RU");
        LanguageButton.ToolTip = Lang.T("Switch to English", "Переключить на русский");
        AutomationProperties.SetName(LanguageButton, (string)LanguageButton.ToolTip);
        Resources["Ui.Booster"] = Lang.T("Бустер", "Booster");
        Resources["Ui.Profile"] = Lang.T("Профиль", "Profile");
        Resources["Ui.Benchmarks"] = Lang.T("Замеры", "Benchmarks");
        Resources["Ui.Console"] = Lang.T("Консоль", "Console");
        Resources["Ui.ChooseCfgFolder"] = Lang.T("Выбрать папку cfg", "Choose cfg folder");
        Resources["Ui.ChooseCfg"] = Lang.T("Выбрать cfg", "Choose cfg");
        Resources["Ui.RefreshProfileF5"] = Lang.T("Обновить данные профиля (F5)", "Refresh profile (F5)");
        Resources["Ui.Refresh"] = Lang.T("Обновить", "Refresh");
        Resources["Ui.BoostCS2"] = Lang.T("Ускорить CS2", "Boost CS2");
        Resources["Ui.AutoFPS"] = Lang.T("Авто FPS", "Auto FPS");
        Resources["Ui.ClearToUseTheSelectedManual"] = Lang.T("Снять отметку, чтобы использовать выбранный ручной профиль", "Clear to use the selected manual profile");
        Resources["Ui.MaxDetail"] = Lang.T("Макс. детали", "Max detail");
        Resources["Ui.AsInGame"] = Lang.T("Как в игре", "As in game");
        Resources["Ui.MaxFPS"] = Lang.T("Макс. FPS", "Max FPS");
        Resources["Ui.KeepResolution"] = Lang.T("Сохранить разрешение", "Keep resolution");
        Resources["Ui.ClearToAllow19201080In"] = Lang.T("Сними галочку, чтобы разрешить переход на 1920 × 1080 в CS2 при поддержке той же частоты. Рабочий стол не изменится.", "Clear to allow 1920 × 1080 in CS2 at the same refresh rate. Your desktop stays unchanged.");
        Resources["Ui.ScanAndApply"] = Lang.T("Сканировать и применить", "Scan and apply");
        Resources["Ui.RestoreGraphics"] = Lang.T("Вернуть графику", "Restore graphics");
        Resources["Ui.Undo"] = Lang.T("Откатить", "Undo");
        Resources["Ui.CancelWait"] = Lang.T("Отменить ожидание", "Cancel wait");
        Resources["Ui.System"] = Lang.T("Система", "System");
        Resources["Ui.ProfileLink"] = Lang.T("К профилю  →", "Profile  →");
        Resources["Ui.PCReport"] = Lang.T("Отчёт ПК", "PC report");
        Resources["Ui.Activity"] = Lang.T("Журнал", "Activity");
        Resources["Ui.SystemReady"] = Lang.T("Система готова", "System ready");
        Resources["Ui.CS2Settings"] = Lang.T("Настройки CS2", "CS2 settings");
        Resources["Ui.Quality"] = Lang.T("Качество", "Quality");
        Resources["Ui.KeepGraphics"] = Lang.T("Сохранить графику", "Keep graphics");
        Resources["Ui.Balanced"] = Lang.T("Баланс", "Balanced");
        Resources["Ui.UpTo4MSAA"] = Lang.T("Не выше 4× MSAA", "Up to 4× MSAA");
        Resources["Ui.Speed"] = Lang.T("Скорость", "Speed");
        Resources["Ui.UpTo2MSAA"] = Lang.T("Не выше 2× MSAA", "Up to 2× MSAA");
        Resources["Ui.Setting"] = Lang.T("Параметр", "Setting");
        Resources["Ui.Current"] = Lang.T("Сейчас", "Current");
        Resources["Ui.AfterApplying"] = Lang.T("После применения", "After applying");
        Resources["Ui.VerticalSync"] = Lang.T("Вертикальная синхронизация", "Vertical sync");
        Resources["Ui.FPSLimit"] = Lang.T("Лимит FPS", "FPS limit");
        Resources["Ui.MSAA"] = Lang.T("Сглаживание MSAA", "MSAA");
        Resources["Ui.Restore"] = Lang.T("Восстановить", "Restore");
        Resources["Ui.ApplyProfile"] = Lang.T("Применить профиль", "Apply profile");
        Resources["Ui.UseSteamProfile"] = Lang.T("Вернуться к профилю Steam", "Use Steam profile");
        Resources["Ui.ClearARecommendations"] = Lang.T("Сбросить подбор по A", "Clear A recommendations");
        Resources["Ui.CS2Console"] = Lang.T("Консоль CS2", "CS2 console");
        Resources["Ui.EnableTheDeveloperConsoleInCS2"] = Lang.T("Включи консоль разработчика в настройках CS2. В главном меню нажми «~».", "Enable the developer console in CS2 settings. Press ~ in the main menu.");
        Resources["Ui.Avatars"] = Lang.T("Аватары", "Avatars");
        Resources["Ui.Latency"] = Lang.T("Задержка", "Latency");
        Resources["Ui.CheckTheCurrentValue"] = Lang.T("Проверь текущее значение", "Check the current value");
        Resources["Ui.Copy"] = Lang.T("Копировать", "Copy");
        Resources["Ui.OriginalValue"] = Lang.T("Исходное значение", "Original value");
        Resources["Ui.CopyTest"] = Lang.T("Копировать тест", "Copy test");
        Resources["Ui.CopyTheTestCommand"] = Lang.T("Скопировать команду для теста", "Copy the test command");
        Resources["Ui.Test"] = Lang.T("Тест", "Test");
        Resources["Ui.CopyReset"] = Lang.T("Копировать возврат", "Copy reset");
        Resources["Ui.CopyTheRestoreCommand"] = Lang.T("Скопировать команду возврата", "Copy the restore command");
        Resources["Ui.RestoreLink"] = Lang.T("Возврат", "Restore");
        Resources["Ui.SaveBothCFGs"] = Lang.T("Сохранить два CFG", "Save both CFGs");
        Resources["Ui.CompareFPS"] = Lang.T("К сравнению FPS", "Compare FPS");
        Resources["Ui.FPSTarget"] = Lang.T("Цель, FPS", "FPS target");
        Resources["Ui.TargetFPS"] = Lang.T("Целевой FPS", "Target FPS");
        Resources["Ui.RepeatTheSameSceneThreeTimes"] = Lang.T("Повтори одну сцену трижды для каждой серии. Запись начнётся через 12 с после запуска PresentMon. Переключись в CS2.", "Repeat the same scene three times per set. Recording starts 12 s after PresentMon launches. Switch to CS2.");
        Resources["Ui.Discard"] = Lang.T("Не учитывать", "Discard");
        Resources["Ui.ABaseline"] = Lang.T("A   До изменений", "A   Baseline");
        Resources["Ui.SetABeforeChanges"] = Lang.T("Серия A. До изменений", "Set A. Before changes");
        Resources["Ui.AverageFPSAnd1LowSeparated"] = Lang.T("Средний FPS и 1% low через пробел\nОдин прогон на строку", "Average FPS and 1% low separated by a space\nOne run per line");
        Resources["Ui.AddA60SecondRunTo"] = Lang.T("Записать 60 секунд в серию A", "Add a 60-second run to A");
        Resources["Ui.RecordCS2WithPresentMonWindowsMay"] = Lang.T("Запись CS2 через PresentMon. Windows может запросить права администратора.", "Record CS2 with PresentMon. Windows may ask for administrator privileges.");
        Resources["Ui.Record60S"] = Lang.T("Запись 60 с", "Record 60 s");
        Resources["Ui.LoadFilesForA"] = Lang.T("Загрузить файлы A", "Load files for A");
        Resources["Ui.Files"] = Lang.T("Файлы", "Files");
        Resources["Ui.Clear"] = Lang.T("Очистить", "Clear");
        Resources["Ui.ClearSetA"] = Lang.T("Очистить серию A", "Clear set A");
        Resources["Ui.BWithProfile"] = Lang.T("B   С профилем", "B   With profile");
        Resources["Ui.SetBWithProfile"] = Lang.T("Серия B. С профилем", "Set B. With profile");
        Resources["Ui.AddA60SecondRunToB"] = Lang.T("Записать 60 секунд в серию B", "Add a 60-second run to B");
        Resources["Ui.LoadFilesForB"] = Lang.T("Загрузить файлы B", "Load files for B");
        Resources["Ui.ClearSetB"] = Lang.T("Очистить серию B", "Clear set B");
        Resources["Ui.Compare"] = Lang.T("Сравнить", "Compare");
        Resources["Ui.SuggestFromA"] = Lang.T("Подобрать по замерам A", "Suggest from A");
        Resources["Ui.FPSBySecond"] = Lang.T("Частота кадров по секундам", "FPS by second");
        Resources["Ui.AverageFPS"] = Lang.T("Средний FPS", "Average FPS");
        Resources["Ui.RunVariation"] = Lang.T("Разброс", "Run variation");
    }
}
