<p align="center"><strong>English</strong> &nbsp; / &nbsp; <a href="README.ru.md">Русский</a></p>

![FramePilot • Counter-Strike 2 • Windows x64](docs/framepilot.svg)

<h1 align="center">CS2 FPS Booster</h1>
<p align="center"><strong>Does your FPS drop in firefights?</strong><br>
FramePilot checks your PC and helps you get more FPS in CS2 at your current resolution. Pick a mode and apply it in one click.</p>

<p align="center">
  <a href="https://github.com/csstuffgod/CS2-FPS-Booster/releases/download/v0.9.0/FramePilot-CS2-0.9.0-win-x64.zip"><strong>Download FramePilot 0.9 for Windows</strong></a>
  <br>No installation needed &nbsp; · &nbsp; EN / RU
</p>

**Scan first, then decide.** Open FramePilot, pick a mode and check **Activity** to see exactly what it suggests for your PC. Your settings stay as they are until you click **Apply Auto FPS**.

## What’s getting in the way?

**Fast PC, but the counter never goes past 300 FPS?** FramePilot checks for frame caps in CS2 and in the NVIDIA settings for the game. If it finds a cap it can remove, you’ll see it before applying changes.

**Your monitor supports 240 Hz, but Windows is running at 100 Hz.** Open **PC report** to see your current refresh rate and the highest available at the same resolution. You choose whether to change it in Windows.

**You want more FPS without blurry textures or missing shadows.** Start with **As in game** to keep your graphics intact. You won’t need to type any console commands.

![FramePilot previews each change. In this example the display is running at 100 Hz with 240 Hz available.](docs/boost-en.png)

## Set up CS2

Extract the [FramePilot ZIP](https://github.com/csstuffgod/CS2-FPS-Booster/releases/download/v0.9.0/FramePilot-CS2-0.9.0-win-x64.zip). Sign in to Steam and close CS2. Open **FramePilot.exe**. If the menus are in Russian, click **EN** at the top of the window.

| I want to… | Choose |
| --- | --- |
| Keep the game looking the way it does now | **As in game** keeps your graphics quality unchanged. |
| See all shadows and fine detail | **Max detail** is the default. It may lower FPS on slower graphics cards. |
| Get as many frames as possible | **Max FPS** can reduce shadows and effects. Leave **Keep resolution** checked to keep playing at your usual resolution. |

Check **Activity** first. Any startup commands listed there may also affect other Steam accounts on this PC. Click **Apply Auto FPS**. FramePilot saves a backup before making changes. Start CS2 and play a familiar map to see how it feels.

> **Want to go back?** Close CS2. Choose **Restore graphics** to get your old visuals back, or **Undo all** to reverse the last Auto FPS changes.

<details>
<summary><strong>What does Auto FPS actually change? See all settings</strong></summary>

**First, a scan.** When you open FramePilot, it looks for your active Steam profile, reads your CS2 settings and checks your primary display and graphics card. Pick a mode and review **Activity** to see the changes for your PC. For example, you might see “FPS cap 400 → unlimited.” Opening the app leaves your game settings alone.

**Clicking Apply Auto FPS** starts the process without a second prompt. FramePilot waits for CS2 to close, checks the plan again and makes backups before writing. If your Steam profile or the proposed changes have shifted, you’ll need to review a fresh plan.

### What all three modes can change

| Setting | What FramePilot does |
| --- | --- |
| CS2 frame cap | Removes an existing FPS limit. If you’re already below the cap, removing it alone won’t improve FPS. |
| Vertical sync (V-Sync) | Turns it off if enabled. FPS can go above your refresh rate, but you may notice tearing during fast turns. |
| Animated avatars | Turns off avatar animations in the game UI. A noticeable FPS gain from this change hasn’t been confirmed. |
| Startup commands | Can append `fps_max 0` and `cl_allow_animated_avatars 0` to `autoexec.cfg`. Existing lines stay intact, but later commands may override earlier values. Steam accounts using the same CS2 installation share this file. |

### How each mode affects graphics

| In-game setting | Max detail | As in game | Max FPS |
| --- | --- | --- | --- |
| Global shadow quality | Very high | Unchanged | Low |
| Dynamic shadows | All | Unchanged | Unchanged |
| Models, textures, shaders and particles | Highest | Unchanged | Lowest |
| Texture filtering | 16× | Unchanged | Lowest |
| Anti-aliasing (MSAA and CMAA) | Unchanged | Unchanged | Off |
| Ambient occlusion and surface depth (parallax) | Unchanged | Unchanged | Off |

**All modes keep your resolution by default.** Only Max FPS lets you clear **Keep resolution**. FramePilot may then offer 1920 × 1080 instead of 2560 × 1440 or 3840 × 2160. You need a single monitor, 16:9 fullscreen and support for the same refresh rate at 1080p. Your desktop stays unchanged.

### Graphics drivers and Windows

- **NVIDIA.** With a dedicated CS2 profile, FramePilot can remove the driver FPS cap, turn off forced V-Sync and select “Prefer maximum performance.” This may increase heat and power use. Global settings and other games stay untouched.
- **AMD and Intel.** Only in-game settings change. The driver control panel stays as you set it.
- **Read-only checks.** The report shows your refresh rate, HDR status, driver version, selected Steam launch options and CS2 process priority when available. FramePilot leaves your refresh rate, driver installation, BIOS, Reflex and FSR alone.

These are the available changes. Advanced graphics settings require CS2 video configuration format 17. If an option is already set or unavailable, your list can be shorter. Review **Activity** for your actual changes.

</details>

## How much FPS will I gain?

It depends on what’s holding you back. If your cap is 300 FPS and fights drop you to 180, removing the cap alone won’t fix those drops. To find out, record the same demo scene three times before and three times after tuning. Open **Benchmarks** to compare average FPS and see how far it drops.

![A second-by-second view of when FPS fell below the target](docs/pacing-en.png)

*Screenshots use test data. We haven’t measured FPS gains in a live match for version 0.9 yet.*

<details>
<summary><strong>See more screenshots</strong></summary>

![Manual profiles](docs/profile-en.png)
![Max FPS with resolution lock](docs/boost-fast-en.png)
![Console test and restore commands](docs/console-en.png)
![Two series compared](docs/comparison-en.png)

</details>

<details>
<summary><strong>Before you play</strong></summary>

- You’ll need 64-bit Windows. Version 0.9 is an unsigned test build. Testing on Windows 10 and AMD and Intel graphics cards is still pending.
- FramePilot can add commands to the end of `autoexec.cfg`. These can affect other Steam accounts using the same CS2 installation.
- On NVIDIA, driver changes are limited to the CS2 profile. Applying and undoing those changes on a live driver still needs testing.
- Uncapped FPS can increase heat. Turning off V-Sync may cause screen tearing.

[Full guide and rollback instructions](GUIDE.md) · [12 pro players’ settings in Russian](docs/PRO-SETTINGS.md)

</details>

<p align="center"><strong>English</strong> &nbsp; / &nbsp; <a href="README.ru.md">Русский</a></p>
