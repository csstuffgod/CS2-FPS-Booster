<p align="center"><strong>English</strong> &nbsp; / &nbsp; <a href="README.ru.md">Русский</a></p>

![FramePilot • Counter-Strike 2 • Windows x64](docs/framepilot.svg)

<h1 align="center">CS2 FPS Booster</h1>
<p align="center"><strong>Does your FPS drop in firefights?</strong><br>
FramePilot checks your PC and helps you get more FPS in CS2 at your current resolution. Pick a mode and apply it in one click.</p>

<p align="center">
  <a href="https://github.com/csstuffgod/CS2-FPS-Booster/releases/download/v0.9.0/FramePilot-CS2-0.9.0-win-x64.zip"><strong>Download FramePilot 0.9 for Windows</strong></a>
  <br>No installation needed &nbsp; · &nbsp; EN / RU
</p>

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
