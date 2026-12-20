using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using FramePilot;

internal static class Smoke
{
    private static void Check(bool ok, string name)
    {
        if (!ok) throw new InvalidOperationException("FAILED " + name);
    }

    private static void Click(Button button)
    {
        Check(button.IsEnabled, button.Name + " enabled");
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    [STAThread]
    static void Main(string[] args)
    {
        if (args is ["--audit"])
        {
            var active=Steam.Locate() ?? throw new Exception("No Steam profile");
            var pc=PcProbe.Read(active);
            var bundle=Automatic.Inspect(active,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FramePilot","CS2"),pc);
            Console.WriteLine($"Read-only: {pc.Signal?.Summary}, edits={bundle.Edits.Length}, commands={bundle.Commands.Length}, driver={bundle.Driver.Length}");
            foreach (var edit in bundle.Edits) Console.WriteLine($"{edit.Key}: {edit.Before} -> {edit.After}");
            foreach (var line in bundle.Commands.Concat(bundle.Driver)) Console.WriteLine(line);
            return;
        }
        RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        var app = new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(app.Dispatcher));
        foreach(bool english in new[] { false, true })
        {
            Lang.English=english;
            RunChecks(args,app);
        }
    }

    private static void RunChecks(string[] args,Application app)
    {
        var tmp=Directory.CreateTempSubdirectory("FramePilot-UI-");
        try
        {
            var folder=Directory.CreateDirectory(Path.Combine(tmp.FullName,"730","local","cfg")).FullName;
            var storage=Path.Combine(tmp.FullName,"storage");
            var video=Path.Combine(folder,Planner.Video);
            File.WriteAllText(video,"""
                "video.cfg"
                {
                    "Version" "17"
                    "setting.fullscreen" "1"
                    "setting.monitor_index" "0"
                    "setting.coop_fullscreen" "0"
                    "setting.aspectratiomode" "1"
                    "setting.shaderquality" "0"
                    "setting.videocfg_shadow_quality" "3"
                    "setting.defaultres" "2560"
                    "setting.defaultresheight" "1440"
                    "setting.refreshrate_numerator" "239970"
                    "setting.refreshrate_denominator" "1000"
                    "setting.mat_vsync" "1"
                    "setting.msaa_samples" "8"
                }
                """);
            File.WriteAllText(Path.Combine(folder,Planner.Machine),"""
                "config"
                {
                    "convars"
                    {
                        "fps_max" "400"
                        "cl_allow_animated_avatars" "true"
                    }
                }
                """);
            var game=Directory.CreateDirectory(Path.Combine(tmp.FullName,"game")).FullName;
            var exe=Path.Combine(Directory.CreateDirectory(Path.Combine(game,"bin","win64")).FullName,"cs2.exe");
            File.WriteAllText(exe,"test fixture");
            var startup=Path.Combine(Directory.CreateDirectory(Path.Combine(game,"csgo","cfg")).FullName,"autoexec.cfg");
            const string binds="bind x slot2\n// custom";
            File.WriteAllText(startup,binds);
            bool running=false, active=true;
            var w=new MainWindow(()=>active?folder:null,()=>running,storage,_=>new PcSnapshot("AMD Ryzen 9 9950X3D","NVIDIA GeForce RTX 5090",Lang.T("96 ГиБ", "96 GiB"),
                "Windows 11 26H2 · 26300","32.0.16.2140",exe,true,[Lang.T("Обнаружено несколько аппаратных GPU.", "Multiple hardware GPUs detected."),Lang.T("В параметрах Steam указано -high и -threads 32.", "Steam launch options include -high and -threads 32.")],
                    new DisplaySignal(3840,2160,100,240,"RGB",10,false)
                    { Desktop=new(3840,2160,100), SupportedModes=[new(1920,1080,240)] }))
            { Opacity=0, ShowInTaskbar=false, ShowActivated=false, WindowStartupLocation=WindowStartupLocation.Manual, Left=-6000, Top=0 };
            w.Show();
            void Flush()
            {
                w.UpdateLayout();
                app.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
                w.UpdateLayout();
            }
            void CheckEnglish(DependencyObject parent, string page)
            {
                if (parent is FrameworkElement ui && !ui.IsVisible) return;
                if (parent is TextBlock label && label.Text.Any(c=>c is >= '\u0400' and <= '\u04FF'))
                    throw new InvalidOperationException($"Untranslated label on {page}: {label.Text}");
                for (int i=0; i<VisualTreeHelper.GetChildrenCount(parent); i++)
                    CheckEnglish(VisualTreeHelper.GetChild(parent,i),page);
            }
            void Render(string page,int width=960,int height=680,double scale=1)
            {
                w.Width=width+16;
                w.Height=height+39;
                Flush();
                var root=w.Surface;
                if (Lang.English) CheckEnglish(root,page);
                Check(w.Scroller.ScrollableWidth==0,page+" horizontal overflow");
                if (width>=900 && height>=680) Check(w.Scroller.ScrollableHeight==0,page+" vertical overflow at default size: "+w.Scroller.ScrollableHeight);
                if (args.Length!=1) return;
                Directory.CreateDirectory(args[0]);
                var image=new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth*scale),(int)Math.Ceiling(root.ActualHeight*scale),96*scale,96*scale,PixelFormats.Pbgra32);
                image.Render(root);
                var png=new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(image));
                using var output=File.Create(Path.Combine(args[0],page+(Lang.English ? "-en" : "")+".png"));
                png.Save(output);
            }
            void FinishBoost()
            {
                var limit = DateTime.UtcNow.AddSeconds(8);
                while(w.IsBoosting && DateTime.UtcNow<limit) { Flush(); System.Threading.Thread.Sleep(10); }
                Check(!w.IsBoosting, "boost timeout");
                Flush();
            }
            Flush();
            bool initialLanguage=Lang.English;
            Check(MainWindow.ReadEnglish(storage,new System.Globalization.CultureInfo("ru-RU"))==false &&
                MainWindow.ReadEnglish(storage,new System.Globalization.CultureInfo("pl-PL")),"language fallback");
            Check((string)w.FastMode.Content==Lang.T("Макс. FPS","Max FPS"),"localized preset");
            Click(w.LanguageButton);
            Flush();
            Check(Lang.English!=initialLanguage && MainWindow.ReadEnglish(storage,System.Globalization.CultureInfo.InvariantCulture)==Lang.English
                && (string)w.FastMode.Content==Lang.T("Макс. FPS","Max FPS"),"switch language and persist");
            Click(w.LanguageButton);
            Flush();
            Check(Lang.English==initialLanguage && MainWindow.ReadEnglish(storage,System.Globalization.CultureInfo.InvariantCulture)==initialLanguage,
                "language round trip");
            Render("boost");
            Click(w.DeviceReport);
            Check(w.PcDetails.IsVisible && w.PcDetails.Text.Contains("-threads"),"read hardware summary");
            Check(w.PcDetails.Text.Contains(Lang.T("HDR выкл.", "HDR off")) && w.PcDetails.Text.Contains(Lang.T("частота выше", "higher refresh rate"))
                && w.PcDetails.Text.Contains(Lang.T("до 240 Гц", "up to 240 Hz")), "display mismatch hint");
            Check(!new DisplaySignal(2560,1440,239.97,240,null,null,null).BelowMaximum,"fractional refresh");
            Render("boost-report");
            Click(w.DeviceReport);
            Render("boost-small",586,580,1.25);
            Render("boost-hd",1000,690,1.5);
            var original=File.ReadAllBytes(video);
            var machine=Path.Combine(folder,Planner.Machine);
            var originalMachine=File.ReadAllBytes(machine);
            Check(w.AutoFps.IsChecked==true && w.DetailMode.IsChecked==true,"max details by default");
            Click(w.BoostButton);
            FinishBoost();
            Check(Planner.Inspect(folder,Preset.Quality).Width==2560 && Planner.Inspect(folder,Preset.Quality).Msaa==8
                && File.ReadAllText(video).Contains("shaderquality\" \"1") && w.GraphicsUndo.IsVisible,"quality first");
            Click(w.LanguageButton);
            Flush();
            Check(w.GraphicsUndo.IsVisible && w.AutoUndo.IsVisible,"switching language retains rollback");
            Click(w.GraphicsUndo);
            FinishBoost();
            Check(Planner.Inspect(folder,Preset.Quality).Limit==0 && File.ReadAllText(startup).Contains("fps_max 0")
                && File.ReadAllText(video).Contains("shaderquality\" \"0") && !w.GraphicsUndo.IsVisible,"graphics-only undo");
            Click(w.AutoUndo);
            FinishBoost();
            Check(File.ReadAllBytes(video).SequenceEqual(original) && File.ReadAllBytes(machine).SequenceEqual(originalMachine),"layered undo");
            Click(w.LanguageButton);
            Flush();
            w.KeepMode.IsChecked=true;
            Flush();
            Click(w.BoostButton);
            FinishBoost();
            Check(!w.GraphicsUndo.IsVisible && File.ReadAllText(video).Contains("shaderquality\" \"0"), "preserve preset");
            Click(w.AutoUndo);
            FinishBoost();
            w.FastMode.IsChecked=true;
            Flush();
            Check(w.KeepResolution.IsVisible && w.KeepResolution.IsChecked==true &&
                w.AutoDescription.Text.Contains("2560 × 1440"), "max fps keeps resolution by default");
            Render("boost-fast");
            Render("boost-fast-small",586,580,1.25);
            w.KeepResolution.IsChecked=false;
            Flush();
            Check(w.AutoDescription.Text.Contains("1920 × 1080"), "resize preview");
            w.KeepResolution.IsChecked=true;
            Flush();
            Check(w.AutoDescription.Text.Contains("2560 × 1440"), "cancel resize preview");
            Click(w.BoostButton);
            FinishBoost();
            var fast=Planner.Inspect(folder,Preset.Quality);
            Check(fast.Width==2560 && fast.Height==1440 && fast.Msaa==0 && fast.Limit==0 &&
                !w.KeepResolution.IsVisible,"max fps with locked resolution");
            Click(w.AutoUndo);
            FinishBoost();
            Check(File.ReadAllBytes(video).SequenceEqual(original),"locked resolution rollback");
            w.KeepResolution.IsChecked=false;
            w.DetailMode.IsChecked=true;
            Flush();
            Check(!w.KeepResolution.IsVisible && w.KeepResolution.IsChecked==true, "reset on preset change");
            w.FastMode.IsChecked=true;
            w.KeepResolution.IsChecked=false;
            Flush();
            Click(w.RefreshButton);
            Flush();
            Check(w.KeepResolution.IsChecked==true && w.AutoDescription.Text.Contains("2560 × 1440"),
                "rescan resets resize permission");
            w.KeepResolution.IsChecked=false;
            Flush();
            Render("boost-resize");
            Click(w.BoostButton);
            FinishBoost();
            Check(w.AutoUndo.IsVisible && Planner.Inspect(folder,Preset.Quality).Limit==0 &&
                Planner.Inspect(folder,Preset.Quality).Msaa==0 && File.ReadAllText(video).Contains("shaderquality\" \"0"),"explicit max fps");
            Check(Planner.Inspect(folder,Preset.Quality).Width==1920 && File.ReadAllText(startup).StartsWith(binds)
                && File.ReadAllText(startup).Contains("fps_max 0"), "paired resolution and startup suffix");
            Render("automatic-applied");
            File.WriteAllText(video, File.ReadAllText(video).Replace("msaa_samples\" \"0","msaa_samples\" \"4"));
            Click(w.AutoUndo);
            FinishBoost();
            Check(Planner.Inspect(folder,Preset.Quality).Msaa==4 && Planner.Inspect(folder,Preset.Quality).Width==2560 &&
                File.ReadAllBytes(machine).SequenceEqual(originalMachine) && !w.AutoUndo.IsVisible, "full undo preserves manual MSAA");
            File.WriteAllBytes(video,original);
            Check(File.ReadAllText(startup)==binds,"revert only appended commands");
            w.AutoFps.IsChecked=false;
            Click(w.BoostButton);
            FinishBoost();
            Check(w.AutoUndo.IsVisible && w.BoostStatus.Text.Contains("3") && Planner.Inspect(folder,Preset.Quality).Limit==1000
                && Planner.Inspect(folder,Preset.Quality).Msaa==8 && File.ReadAllText(machine).Contains("false"), "one click boost");
            Render("boost-applied");
            w.AutoFps.IsChecked=true;
            Flush();
            Click(w.BoostButton);
            FinishBoost();
            Check(Planner.Inspect(folder,Preset.Quality).Limit==0 && w.AutoUndo.IsVisible, "upgrade manual backup");
            Click(w.AutoUndo);
            FinishBoost();
            Check(Planner.Inspect(folder,Preset.Quality).Limit==1000 && w.AutoUndo.IsVisible, "preserve manual backup");
            w.AutoFps.IsChecked=false;
            Click(w.AutoUndo);
            FinishBoost();
            Check(File.ReadAllBytes(video).SequenceEqual(original) && File.ReadAllBytes(machine).SequenceEqual(originalMachine),"one click restore");
            Click(w.BoostButton);
            Check(!w.IsBoosting && w.BoostLabel.Text==Lang.T("Сканировать и применить", "Scan and apply"), "show updated plan before next boost");
            running=true;
            Click(w.BoostButton);
            for (int j=0;j<100 && !w.CancelWait.IsVisible;j++){Flush(); System.Threading.Thread.Sleep(10);}
            Check(w.CancelWait.IsVisible && w.IsBoosting && !w.LanguageButton.IsEnabled,"wait for CS2 locks language");
            Render("boost-wait");
            Click(w.CancelWait);
            FinishBoost();
            Check(File.ReadAllBytes(video).SequenceEqual(original) && File.ReadAllBytes(machine).SequenceEqual(originalMachine),"cancel while game open");
            Click(w.RefreshButton);
            Click(w.BoostButton);
            for(int j=0;j<100 && !w.CancelWait.IsVisible;j++){Flush(); System.Threading.Thread.Sleep(10);}
            Check(w.CancelWait.IsVisible,"second wait started");
            running=false;
            FinishBoost();
            Check(w.AutoUndo.IsVisible && File.ReadAllText(machine).Contains("false"),"auto-resume after game exits");
            Click(w.AutoUndo);
            FinishBoost();
            Check(File.ReadAllBytes(machine).SequenceEqual(originalMachine),"undo after waiting");
            Click(w.RefreshButton);
            active=false;
            Click(w.BoostButton);
            FinishBoost();
            Check(File.ReadAllBytes(video).SequenceEqual(original) && File.ReadAllBytes(machine).SequenceEqual(originalMachine), "profile switch aborts write");
            active=true;
            File.WriteAllText(machine,File.ReadAllText(machine).Replace("400","1000"));
            Click(w.RefreshButton);
            w.ProfilesTab.IsChecked=true;
            Render("profiles");
            w.ConsoleTab.IsChecked=true;
            Check(w.TestLine.Text=="fps_max 0" && w.ResetLine.Text=="fps_max 1000","console fps");
            Render("console");
            w.AvatarTest.IsChecked=true;
            Check(!w.Export.IsEnabled,"require avatar value");
            w.OriginalValue.Text="true";
            Check(w.Export.IsEnabled && w.ResetLine.Text=="cl_allow_animated_avatars true","avatar restore");
            w.SleepTest.IsChecked=true;
            w.OriginalValue.Text="0";
            Check(w.TestLine.Text.EndsWith(" true"), "latency");
            Render("latency",622,688,1.25);
            Render("commands-min",586,630,1.25);
            w.OriginalValue.Text="1;quit";
            Check(!w.Export.IsEnabled,"reject invalid input");
            w.LimitTest.IsChecked=true;
            Check(w.ResetLine.Text=="fps_max 1000","keep per-command values");
            w.ProfilesTab.IsChecked=true;
            Render("wide",1250,790);
            Render("minimum",586,425,1.5);
            w.Scroller.ScrollToBottom();
            Flush();
            Check(w.Scroller.VerticalOffset>0,"vertical scrolling");
            w.Scroller.ScrollToTop();
            Render("threshold",805,680);
            Check(w.Apply.IsEnabled && w.Next0.Text==Lang.T("Выключена", "Disabled"),"initial plan");
            w.Speed.IsChecked=true;
            Check(w.Next2.Text=="2×","speed");
            Render("compact",630,690,1.25);
            w.Balanced.IsChecked=true;
            Check(w.Next2.Text=="4×","balanced");
            Render("medium",825,680,1.5);
            w.Quality.IsChecked=true;
            w.BenchTab.IsChecked=true;
            Render("empty");
            Check(FrameCapture.Progress(0,false,false).Contains("12") && FrameCapture.Progress(12,false,false).Contains("60")
                && FrameCapture.Progress(32,true,false).Contains(Lang.T("потерян", "lost focus")),"timer transitions");
            var command=FrameCapture.Command("tool",42,"out.csv",true);
            Check(command.Verb=="runas" && command.ArgumentList.Contains("--no_track_input")
                && command.ArgumentList.Contains("42") && command.ArgumentList.Contains("--terminate_after_timed"),"scoped capture flags");
            try { using var ignored=FrameCapture.Verify(video); throw new Exception("untrusted recorder accepted"); }
            catch (InvalidDataException) { }
            Check(FrameCapture.IsUnverified(Path.Combine(FrameCapture.CaptureDirectory,"Unverified","run.csv"))
                && !FrameCapture.IsUnverified(Path.Combine(FrameCapture.CaptureDirectory,"run.csv")), "separate incomplete recordings");
            int fileNumber=0;
            Task<RecordedRun> Simulate(Action<string> report, CancellationToken token)
            {
                report(Lang.T("Идёт запись", "Recording"));
                Check(!w.Inputs.IsEnabled && !w.Header.IsEnabled && w.LiveBar.IsVisible,"capture locks controls");
                return Task.FromResult(new RecordedRun(new Sample(fileNumber<3 ? 500:530,270)
                    {Source=SampleSource.PresentMon,DurationSeconds=60,FrameCount=30000,GpuBusyRatio=.98,
                        Pacing=new FramePacing(Enumerable.Range(0,60).Select(i=>i<30 ? 550:450).ToArray(),1.8,2.2)},$"test-{fileNumber++}.csv"));
            }
            w.CollectRun(0,Simulate).GetAwaiter().GetResult();
            Check(w.Details.Text.Contains("GPU Busy") && w.Details.Text.Contains("P99"),"single capture details");
            Check(w.GoalSummary.Text.Contains("0 / 60") && w.Timeline.IsVisible,"goal not reached");
            w.TargetFps.Text="500";
            Check(w.GoalSummary.Text.Contains("30 / 60"),"goal recalculation");
            Click(w.LanguageButton);
            Flush();
            Check(w.Timeline.IsVisible && w.GoalSummary.Text.Contains("30 / 60"),"trace survives language switch");
            Click(w.LanguageButton);
            Flush();
            Render("first-capture");
            w.TargetFps.Text="0";
            Check(!w.Timeline.IsVisible,"invalid target");
            w.TargetFps.Text="600";
            var firstResult=w.InputA.Text;
            w.CollectRun(0,(report,token)=>{
                Click(w.DiscardRun);
                return Task.FromCanceled<RecordedRun>(token);
            }).GetAwaiter().GetResult();
            Check(w.InputA.Text==firstResult && !w.IsBoosting && w.Header.IsEnabled,"discard preserves previous results");
            w.CollectRun(0,(_,_)=>throw new InvalidOperationException("focus lost")).GetAwaiter().GetResult();
            Check(w.InputA.Text==firstResult && w.Details.Text=="focus lost" && w.Inputs.IsEnabled,"failure preserves results");
            for (int i=1;i<6;i++) w.CollectRun(i<3?0:1,Simulate).GetAwaiter().GetResult();
            Check(!w.Timeline.IsVisible && w.Stats.IsVisible && w.Metric1.Text=="1000/P99" && w.Value0.Text.Replace(',','.')=="+6.0%","captured comparison");
            Click(w.LanguageButton);
            Flush();
            Check(w.Stats.IsVisible && w.InputA.Text.Contains(Lang.T("Время","Time")) &&
                w.Value0.Text.Replace(',','.')=="+6.0%","capture data survives language switch");
            Click(w.LanguageButton);
            Flush();
            Render("capture");
            Click(w.ClearA);
            Click(w.ClearB);
            w.InputA.Text="500 260\n503 261\n501 260";
            Click(w.Suggest);
            Check(w.ProfilesTab.IsChecked==true && w.Apply.Visibility==Visibility.Collapsed,"measured selection");
            Render("nochange");
            Check(w.Apply.Visibility==Visibility.Collapsed && w.ResetFilter.IsVisible,"no edits");
            w.BenchTab.IsChecked=true;
            w.InputB.Text="530 270\n531 273\n533 271";
            Click(w.Compare);
            Check(w.Value0.Text.Replace(',','.')=="+6.0%","result");
            Render("bench");
            Render("narrow-bench",632,550,1.5);
            w.ProfilesTab.IsChecked=true;
            Check(w.Apply.Visibility==Visibility.Collapsed,"B preserves measured A");
            w.BenchTab.IsChecked=true;
            w.InputB.Text="1x";
            Check(!w.Compare.IsEnabled, "reject invalid input");
            w.InputB.Text="[VProf] FPS: Avg=500, P1=200\n[VProf] FPS: Avg=501, P1=200\n[VProf] FPS: Avg=502, P1=200";
            Click(w.Compare);
            Check(w.Stats.Visibility==Visibility.Collapsed,"invalid input");
            Render("error");
            Click(w.ClearB);
            Check(w.InputB.Text.Length==0 && w.CountB.Text=="0 / 3","clear B");
            w.ProfilesTab.IsChecked=true;
            running=true;
            Click(w.RefreshButton);
            Check(!w.Apply.IsEnabled,"running");
            Render("locked");
            running=false;
            var backup=new SafeConfig(folder,storage);
            backup.Apply(Planner.Inspect(folder,Preset.Quality).Edits);
            Click(w.RefreshButton);
            Check(w.Undo.IsEnabled && !w.Apply.IsEnabled,"saved");
            Render("saved");
            backup.Restore();
            active=false;
            Click(w.RefreshButton);
            Check(!w.Apply.IsEnabled && !w.Undo.IsEnabled,"missing profile");
            Render("missing");
            w.BoostTab.IsChecked=true;
            Render("boost-missing");
            w.ProfilesTab.IsChecked=true;
            File.WriteAllText(video,"malformed");
            active=true;
            Click(w.RefreshButton);
            Check(!w.Apply.IsEnabled && w.StatusTitle.Text.Contains(Lang.T("Не удалось", "Could not")),"bad config");
            w.Status.Text=string.Concat(Enumerable.Repeat(Lang.T("Длинное сообщение об ошибке. ", "Long error message. "),12));
            Render("long-message",598,530);
            w.Close();
            Console.WriteLine(Lang.T("RU ", "EN ")+"PASS language, display, capture/discard/auto-compare, one-click, auto-wait, cancellation, account switch, restore, WPF desktop, compact, 100/125/150% renders, tabs, A/B, errors, restore and locked states");
        }
        finally { tmp.Delete(true); }
    }
}