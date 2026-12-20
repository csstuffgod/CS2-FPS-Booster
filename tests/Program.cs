using FramePilot;

var profile = new Plan(2560,1440,240,400,1,8,
    [new(Planner.Video,"setting.mat_vsync","1","0"), new(Planner.Machine,"fps_max","400","1000"),
    new(Planner.Video,"setting.msaa_samples","8","4")]);
foreach (var (fps,expected) in new[]{(500,0),(400,1),(232,1),(100,0)})
{
    var chosen = Planner.Refine(profile, [new(fps,90),new(fps,90),new(fps,90)]);
    if (chosen.Edits.Count!=expected) throw new Exception("Limit heuristics");
}
var csv = "Application,MsBetweenPresents,MsGPUBusy\n"+string.Concat(Enumerable.Repeat("cs2.exe,2,1.9\n",15000));
var sample = Bench.Parse(csv).Single();
if (Planner.Refine(profile,[sample,sample,sample]).Edits.Single().Key!="setting.msaa_samples") throw new Exception("GPU heuristic");
Console.WriteLine("PASS adaptive selection and GPU busy import");
StartupConfigTests.Run();
Console.WriteLine("PASS managed startup suffix and restore");
SafeConfigTests.Run();
Console.WriteLine("PASS backup, conflicts, validation, rollback");
BenchTests.Run();
Console.WriteLine("PASS benchmark import and scoring");
var test=Directory.CreateTempSubdirectory("fp-check-");
try
{
    foreach(var (kind,originalSetting) in new[] { (Experiment.Limit,"1000"),(Experiment.Avatars,"true"),(Experiment.Latency,"false") })
    {
        var pair=CommandPair.Create(kind,originalSetting);
        pair.Export(test.FullName);
        if(File.ReadAllText(Path.Combine(test.FullName,pair.ResetName))!=CommandPair.Query(kind)+" "+originalSetting+"\r\n")
            throw new Exception("Wrong undo command");
        if(File.ReadAllText(Path.Combine(test.FullName,pair.TestName)).Trim()!=pair.Test)throw new Exception("Wrong test command");
        try { pair.Export(test.FullName); throw new Exception("Overwrite allowed"); } catch(IOException) {}
        foreach(var bad in new[]{"", "1;quit", "-1", "true\nquit", "1.2", "999999999999"})
        {
            try { CommandPair.Create(kind,bad); throw new Exception("Invalid input accepted"); } catch(FormatException) {}
        }
    }
    Console.WriteLine("PASS isolated command pairs, rejected invalid input and refused overwrite");
    var cfg = Directory.CreateDirectory(Path.Combine(test.FullName,"730","local","cfg")).FullName;
    var video = Path.Combine(cfg,Planner.Video);
    var machine = Path.Combine(cfg,Planner.Machine);
    var journal = new SafeConfig(cfg,Path.Combine(test.FullName,"journal"));
    void Expect(bool condition) { if (!condition) throw new Exception("Plan mismatch"); }
    void RoundTrip(Preset preset)
    {
        var v=File.ReadAllBytes(video);
        var m=File.ReadAllBytes(machine);
        var action=Planner.Inspect(cfg,preset);
        if (action.Edits.Count==0) return;
        journal.Apply(action.Edits);
        Expect(Planner.Inspect(cfg,preset).Edits.Count==0);
        journal.Restore();
        Expect(File.ReadAllBytes(video).SequenceEqual(v) && File.ReadAllBytes(machine).SequenceEqual(m));
    }
    foreach (int msaa in new[]{0,1,2,4,8})
    foreach (int limit in new[]{0,120,400,1000,1100})
    foreach (int sync in new[]{0,1})
    {
        File.WriteAllText(video,$$"""
            "video.cfg"
            {
                "setting.defaultres" "2560"
                "setting.defaultresheight" "1440"
                "setting.mat_vsync" "{{sync}}"
                "setting.msaa_samples" "{{msaa}}"
            }
            """);
        File.WriteAllText(machine,$$"""
            "config"
            {
                "convars"
                {
                    "fps_max" "{{limit}}"
                }
            }
            """);
        foreach (var preset in Enum.GetValues<Preset>())
        {
            var edits=Planner.Inspect(cfg,preset).Edits;
            int max=preset==Preset.Speed ? 2 : preset==Preset.Balanced ? 4 : 8;
            Expect(edits.Count==sync+(limit>0&&limit<1000?1:0)+(msaa>max?1:0));
            RoundTrip(preset);
        }
    }
    Console.WriteLine("PASS 150 plan combinations, idempotence and byte-accurate undo");
    void AutoRoundTrip(Preset preset, int? expected = null)
    {
        var v=File.ReadAllBytes(video);
        var m=File.ReadAllBytes(machine);
        var plan=AutoBoost.Inspect(cfg,preset);
        if (expected != null) Expect(plan.Edits.Count==expected);
        var result=AutoBoost.Execute(cfg,Path.Combine(test.FullName,"journal"),preset,null,()=>{},_=>{},false,plan.Edits);
        Expect(!result.Restored && result.Changes.SequenceEqual(plan.Edits));
        Expect(AutoBoost.Inspect(cfg,preset).Edits.Count==0);
        Expect(journal.HasBackup==(plan.Edits.Count>0));
        if (journal.HasBackup)
        {
            var reverted=AutoBoost.Execute(cfg,Path.Combine(test.FullName,"journal"),preset,null,()=>{},_=>{},true,result.Changes);
            Expect(reverted.Restored && reverted.Changes.SequenceEqual(result.Changes));
        }
        Expect(File.ReadAllBytes(video).SequenceEqual(v) && File.ReadAllBytes(machine).SequenceEqual(m));
    }
    File.WriteAllText(machine,"\"fps_max\" \"300\"\n\"cl_allow_animated_avatars\" \"true\"");
    AutoRoundTrip(Preset.Speed,4);
    AutoRoundTrip(Preset.Quality,3);
    var stale=AutoBoost.Inspect(cfg,Preset.Speed);
    File.WriteAllText(machine,"\"fps_max\" \"0\"\n\"cl_allow_animated_avatars\" \"true\"\n\"cl_hide_avatar_images\" \"1\"");
    try { AutoBoost.Execute(cfg,Path.Combine(test.FullName,"journal"),Preset.Speed,null,()=>{},_=>{},false,stale.Edits);
        throw new Exception("Stale plan accepted"); } catch(InvalidOperationException){}
    Expect(!journal.HasBackup);
    AutoRoundTrip(Preset.Quality,1);
    File.WriteAllText(video,File.ReadAllText(video).Replace("\"setting.mat_vsync\" \"1\"","\"setting.mat_vsync\" \"0\""));
    AutoRoundTrip(Preset.Quality,0);
    Console.WriteLine("PASS one-click 4/3/1/0 changes, stale plan, restore, hidden avatars");
    void AutoFpsCheck(bool support)
    {
        var v=File.ReadAllBytes(video);
        var m=File.ReadAllBytes(machine);
        var max=PerformancePlan.Inspect(cfg,_=>support,VisualMode.MaxFps,allowResize:true);
        if (max.Edits.Count==0) return;
        journal.Apply(max.Edits);
        Expect(PerformancePlan.Inspect(cfg,_=>support,VisualMode.MaxFps,allowResize:true).Edits.Count==0);
        journal.Restore();
        Expect(v.SequenceEqual(File.ReadAllBytes(video)) && m.SequenceEqual(File.ReadAllBytes(machine)));
    }
    const string high="""
        "video.cfg"
        {
            "Version" "17"
            "setting.defaultres" "2560"
            "setting.defaultresheight" "1440"
            "setting.fullscreen" "1"
            "setting.coop_fullscreen" "0"
            "setting.aspectratiomode" "1"
            "setting.monitor_index" "0"
            "setting.refreshrate_numerator" "239970"
            "setting.refreshrate_denominator" "1000"
            "setting.mat_vsync" "1"
            "setting.msaa_samples" "8"
            "setting.r_csgo_cmaa_enable" "1"
            "setting.shaderquality" "1"
            "setting.r_texturefilteringquality" "5"
            "setting.videocfg_shadow_quality" "3"
            "setting.videocfg_dynamic_shadows" "1"
            "setting.videocfg_texture_detail" "2"
            "setting.videocfg_particle_detail" "3"
            "setting.videocfg_ao_detail" "3"
            "setting.videocfg_parallax_detail" "1"
        }
        """;
    File.WriteAllText(video,high);
    File.WriteAllText(machine,"\"fps_max\" \"1000\"\n\"cl_allow_animated_avatars\" \"true\"");
    Expect(PerformancePlan.Inspect(cfg,hz=>hz==240,VisualMode.MaxFps,allowResize:true).Edits.Count==14);
    Expect(PerformancePlan.Inspect(cfg,_=>false,VisualMode.MaxFps,allowResize:true).Edits.Count==12);
    Expect(!PerformancePlan.Inspect(cfg,_=>true).Edits.Any(PerformancePlan.IsVisual));
    AutoFpsCheck(true);
    AutoFpsCheck(false);
    foreach (var (width,height) in new[] { (2560,1440), (3840,2160), (1280,960) })
    {
        string fixture=high.Replace("2560",width.ToString()).Replace("1440",height.ToString());
        File.WriteAllText(video,fixture);
        var locked=PerformancePlan.Inspect(cfg,_=>throw new Exception("Unexpected mode query"),VisualMode.MaxFps);
        Expect(locked.Edits.Count==12 && !locked.Edits.Any(e=>e.Key.StartsWith("setting.defaultres")));
        var unlocked=PerformancePlan.Inspect(cfg,_=>true,VisualMode.MaxFps,allowResize:true);
        Expect(unlocked.Edits.Where(e=>!e.Key.StartsWith("setting.defaultres")).SequenceEqual(locked.Edits));
        Expect(unlocked.Edits.Count==(width==1280?12:14));
        foreach(var mode in new[]{VisualMode.Detail,VisualMode.Preserve})
            Expect(!PerformancePlan.Inspect(cfg,_=>true,mode,allowResize:true).Edits.Any(e=>e.Key.StartsWith("setting.defaultres")));
        journal.Apply(locked.Edits);
        var actual=Planner.Inspect(cfg,Preset.Quality);
        Expect(actual.Width==width && actual.Height==height && actual.Msaa==0 && actual.Refresh==239.97);
        journal.Restore();
        Expect(File.ReadAllText(video)==fixture);
    }
    Console.WriteLine("PASS preserve CS2 resolution by default at 1440p, 4K and 4:3 with other FPS edits intact");
    var low=high.Replace("quality\" \"3","quality\" \"0").Replace("shadows\" \"1","shadows\" \"0")
        .Replace("detail\" \"3","detail\" \"0").Replace("detail\" \"2","detail\" \"0")
        .Replace("quality\" \"5","quality\" \"0").Replace("quality\" \"1","quality\" \"0");
    File.WriteAllText(video,low);
    var detail=PerformancePlan.Inspect(cfg,_=>true);
    Expect(detail.Edits.Count(PerformancePlan.IsVisual)==6);
    Expect(!PerformancePlan.Inspect(cfg,_=>true,VisualMode.Preserve).Edits.Any(PerformancePlan.IsVisual));
    journal.Apply(detail.Edits);
    Expect(PerformancePlan.Inspect(cfg,_=>true).Edits.Count==0);
    Expect(Planner.Inspect(cfg,Preset.Quality).Width==2560 && Planner.Inspect(cfg,Preset.Quality).Msaa==8);
    Expect(journal.RestoreGraphics(detail.Edits,_=>{}).Length==6);
    Expect(journal.ReadBackupEdits().Count==3);
    journal.Restore();
    Expect(File.ReadAllText(video)==low);
    File.WriteAllText(video,high);
    var old=PerformancePlan.Inspect(cfg,_=>true,VisualMode.MaxFps,allowResize:true);
    journal.Apply(old.Edits);
    File.WriteAllText(video,File.ReadAllText(video).Replace("msaa_samples\" \"0","msaa_samples\" \"4"));
    Expect(journal.RestoreGraphics(old.Edits,_=>{}).Length==10);
    Expect(Planner.Inspect(cfg,Preset.Quality).Msaa==4 && Planner.Inspect(cfg,Preset.Quality).Width==2560);
    journal.Restore();
    Expect(File.ReadAllText(video)==high.Replace("msaa_samples\" \"8","msaa_samples\" \"4"));
    Console.WriteLine("PASS max details, preserve, legacy partial restore and user changes");
    foreach(var text in new[]{high.Replace("2560","1280"),high.Replace("1440","1080"),
        high.Replace("fullscreen\" \"1","fullscreen\" \"0"),high.Replace("monitor_index\" \"0","monitor_index\" \"1")})
    {
        File.WriteAllText(video,text);
        Expect(!PerformancePlan.Inspect(cfg,_=>true,VisualMode.MaxFps,allowResize:true).Edits.Any(e=>e.Key.StartsWith("setting.defaultres")));
    }
    File.WriteAllText(video,high.Replace("\"17\"","\"18\""));
    Expect(PerformancePlan.Inspect(cfg,_=>true,VisualMode.MaxFps,allowResize:true).Edits.Count==3);
    try { journal.Apply([new(Planner.Video,"setting.defaultres","2560","1920")]); throw new Exception("Partial resolution"); }
    catch(InvalidDataException) {}
    Console.WriteLine("PASS Auto FPS, 14 keys, screen eligibility, version fallback and undo");
    if (args is ["--copy",var source])
    {
        foreach(string f in new[]{Planner.Video,Planner.Machine})
            File.Copy(Path.Combine(source,f),Path.Combine(cfg,f),true);
        AutoFpsCheck(true);
        AutoFpsCheck(false);
        Console.WriteLine("PASS copy Auto FPS round-trip with and without 1080p");
        foreach (var preset in Enum.GetValues<Preset>())
        {
            var plan=Planner.Inspect(cfg,preset);
            Console.WriteLine($"{preset}: {plan.Summary} / {string.Join(", ",plan.Edits.Select(e=>e.Key+"->"+e.After))}");
            RoundTrip(preset);
            AutoRoundTrip(preset);
        }
        Console.WriteLine("PASS local copies, auto + manual");
    }
}
finally { test.Delete(true); }
