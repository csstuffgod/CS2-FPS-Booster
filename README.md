<p align="center"><strong>English</strong> &nbsp; / &nbsp; <a href="README.ru.md">Русский</a></p>

![FramePilot • Counter-Strike 2 • Windows x64](docs/framepilot.svg)

<h1 align="center">CS2 FPS Booster</h1>
<p align="center">Preview a graphics profile, measure frame times and roll back in one click.</p>
<p align="center">
  <a href="https://github.com/csstuffgod/CS2-FPS-Booster/releases/download/v0.9.0/FramePilot-CS2-0.9.0-win-x64.zip"><strong>Download FramePilot 0.9 · Windows x64</strong></a>
  &nbsp; · &nbsp; <a href="https://github.com/csstuffgod/CS2-FPS-Booster/releases/tag/v0.9.0">Release notes</a>
  &nbsp; · &nbsp; <a href="GUIDE.md">User guide</a>
</p>

![FramePilot previews the exact changes before applying a profile](docs/boost-en.png)

## First run

1. Extract the ZIP. Sign in to Steam and exit CS2 through its menu. On a fresh installation, run the game once so it creates a profile.
2. Launch `FramePilot.exe` as a regular user. The **RU** or **EN** button switches languages immediately and saves your choice.
3. Pick a mode and review **Activity**. **Apply Auto FPS** backs up your settings and applies the plan without a second prompt. If CS2 is running, FramePilot waits up to ten minutes for you to exit.
4. Replay the same demo segment before and after tuning. **Restore graphics** reverts visual changes alone. **Undo all** removes the last Auto FPS profile.

## Pick your profile

| Auto FPS | What changes | What stays |
| --- | --- | --- |
| **Max detail** · default | All dynamic shadows, highest shadow, model, texture, shader and particle detail, 16× filtering | Resolution and anti-aliasing |
| **As in game** | Eligible FPS caps, V-Sync and animated avatars | Current graphics quality |
| **Max FPS** | May lower shadows and detail, disable anti-aliasing and reduce effects | Resolution while **Keep resolution** is checked |

Every mode keeps your resolution by default. Only Max FPS offers an optional switch to 1080p at a matching refresh rate. Your Windows desktop stays unchanged.

> [!IMPORTANT]
> Auto FPS can append commands to the shared `autoexec.cfg` and change the dedicated NVIDIA profile for CS2. Commands may affect other Steam accounts using this installation. Disabling V-Sync can cause tearing. Removing a frame cap may increase heat and power use.

## Measure the difference

Record three baseline runs and three with the profile. **Benchmarks** compares average FPS, slow frames and run-to-run variation. FramePilot recommends keeping a change when average FPS improves by at least 3%, the gain exceeds the variation and the slow-frame metric falls by no more than 2%.

![A one-minute trace showing seconds above the selected FPS target](docs/pacing-en.png)

*Screenshots use test data. Performance in a match depends on your hardware and the scene.*

<details>
<summary><strong>Gallery · profiles, resolution lock, console and A/B results</strong></summary>

![Manual profiles](docs/profile-en.png)
![Max FPS with resolution lock](docs/boost-fast-en.png)
![Console test and restore commands](docs/console-en.png)
![Two series compared](docs/comparison-en.png)

</details>

## Compatibility and testing

FramePilot 0.9 is an experimental, unsigned Windows x64 build. The packaged EXE includes the .NET runtime. The same game settings apply to NVIDIA, AMD and Intel hardware. Driver changes are available only on a dedicated NVIDIA game profile. Windows 10, AMD and Intel hardware tests and live NVIDIA profile writes are pending.

Backups stay on your PC. FramePilot does not read game memory, inject an overlay or send your settings anywhere. Live FPS gains for this version have yet to be measured.

## Build from source

Run this from the project root in PowerShell on Windows with the .NET 10 SDK.

```powershell
.\build.ps1 -Target win-x64-0.9
```

The build tests core logic and both WPF languages, publishes a standalone EXE and writes a SHA-256 checksum. Add [PresentMon 2.6.1](https://github.com/GameTechDev/PresentMon/releases/tag/v2.6.1) for live recording. The release ZIP already includes it.

[English guide](GUIDE.md) · [Core logic](src/Core) · [Windows UI](src/App) · [Benchmark research in Russian](docs/FPS-RESEARCH.md) · [Sources](docs/SOURCES.md)

<p align="center"><strong>English</strong> &nbsp; / &nbsp; <a href="README.ru.md">Русский</a></p>
