[English home](README.md) · [Русское руководство](GUIDE.ru.md)

# FramePilot 0.9 · User guide

## Before you apply a profile

Extract the entire ZIP into a writable folder. Run `FramePilot.exe` without elevation. For the first launch, a Russian Windows UI selects Russian. Other systems start in English. Use **EN** or **RU** in the header to switch in place. The app saves your choice in `%LOCALAPPDATA%\FramePilot\CS2\language.txt` and refreshes the plan. Switching languages also re-enables **Keep resolution**.

Sign in to Steam and let cloud sync finish. Launch CS2 once if the game has never saved a configuration. Exit from the game menu. Check the profile name and review every proposed change in **Booster**. Press **F5** to rescan if the profile changed. If no Steam profile appears, select your own `730/local/cfg` folder. A manual folder selection limits automatic changes to the local profile.

## How the presets work

**Max detail** sets global shadows to Very High, dynamic shadows to All, and selects the highest model, texture, shader and particle detail with 16× filtering. This may cost FPS. **As in game** preserves graphical quality. **Max FPS** may turn off MSAA, CMAA, ambient occlusion and parallax and lower static shadows, shader, texture and particle detail. Advanced changes require video configuration format 17. Custom or unknown values may be skipped.

FramePilot only offers 1920 × 1080 when you clear **Keep resolution** in **Max FPS** and the supported modes match. It checks for a single display, 16:9 fullscreen, 2560 × 1440 or 3840 × 2160 and a matching nominal refresh rate. **PC report** lists the desktop, active Windows signal and the game's saved mode separately. It never switches Windows display settings.

Clear **Auto FPS** to use the manual profile. **Quality** preserves MSAA. **Balanced** caps supported MSAA at 4×. **Speed** caps it at 2×. The manual profiles can raise an existing positive FPS cap below 1000 to 1000 and turn off V-Sync. Review individual changes on the **Profile** tab.

## Shared settings and rollback

Auto FPS can remove an in-game FPS limit, disable V-Sync and turn off animated avatars. It may append `fps_max 0` and `cl_allow_animated_avatars 0` in a marked block at the end of `game/csgo/cfg/autoexec.cfg`. Existing lines remain intact. Later commands can override earlier values. The startup file and the NVIDIA game profile may affect other accounts on this installation. Avoid editing FramePilot’s marked block.

A dedicated NVIDIA CS2 profile can receive a maximum performance power policy, removal of a driver frame cap and removal of forced V-Sync. Live driver writes and rollback are experimental. The global driver profile is left alone. Watch for tearing or extra heat.

Exit CS2, select the same Steam profile, then choose **Restore graphics** for visual settings or **Undo all** for the last automatic layer. If you also used a manual profile, undo it separately. Restore before starting a new experiment. If a setting differs from the applied value, graphics rollback preserves the manual change. Review the log if a partial restore occurs. Backups are stored under `%LOCALAPPDATA%\FramePilot\CS2`.

## Benchmark a change

1. Warm up the game. Replay a fixed camera sequence for at least three runs per set with the same version, map, resolution and driver. Change one variable at a time.
2. In **Benchmarks**, import matching PresentMon CSV files, paste VProf summaries, or enter one average FPS and 1% low pair per line. Use the same metric and method for A and B.
3. For live recording, the ZIP includes [Intel PresentMon 2.6.1](https://github.com/GameTechDev/PresentMon/releases/tag/v2.6.1) and its license. Only PresentMon may need elevation. If switching windows causes issues, use a windowed game or import a finished capture. Return to CS2 during the 12-second countdown and stay on the scene for 60 seconds. Menus and pauses inside CS2 are not detected.
4. Compare the two sets. The recommendation uses median average FPS, the slow-frame metric and run variation. PresentMon uses 1000 divided by P99 frame time in milliseconds. That differs from the average of the slowest 1% of frames. VProf reports P1. Frame timing does not measure input latency.

Captures stay in `%LOCALAPPDATA%\FramePilot\Captures`. Files in `Unverified` are excluded from comparisons. Closing FramePilot clears the in-memory series.

## Optional console tests

In **Console**, query the current value before copying a test command. Save the restore command. Exported CFG pairs are separate manual experiments. They do not install themselves into the startup file.

## Build and verification

Run `.\build.ps1 -Target win-x64-0.9` in PowerShell with the .NET 10 SDK on Windows x64. Core tests use temporary profiles. WPF tests exercise both languages on synthetic data. The script publishes the standalone app, runs its hidden check and writes `SHA256.txt`. The source build omits the optional recorder. To verify the EXE, compare `(Get-FileHash .\FramePilot.exe -Algorithm SHA256).Hash` with the included file.
