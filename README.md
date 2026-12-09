# Desktop Christmas Tree

A spinning 3D Christmas tree that sits on your Windows 10/11 desktop, right on the wallpaper and behind your open windows, with a system-tray icon for its settings.

![Realistic tree](docs/realistic.png)

## Features

- **Two tree styles:** a realistic fir (thousands of needle tufts, drooping branches, glossy ornaments) or the classic low-poly tree.
- **Lives on the desktop:** stays behind program windows and remains visible with *Show desktop* (Win+D). It never takes focus, so clicking it won't bring it in front of your programs. *Always on top* is available if you prefer.
- **Lights:** Multicolor, Rainbow (a color wave that moves up the tree), Warm white, or White, with a *Light effect* of Steady (no flashing), Gentle glow, or Twinkle.
- **Spin:** Off, Slow, Normal, or Fast.
- **Extras:** falling snow, presents under the tree, a glowing star.
- **Sizes:** Small, Medium, Large, Huge. Drag the tree anywhere, or use *Move to corner* to send it to any corner of the current monitor.
- **Start with Windows** option. Your position and settings are remembered.
- **Lightweight:** one small .exe and no installer. It uses the .NET Framework already built into Windows, adjusts its frame rate to your PC, and stops redrawing completely when nothing is animating.

| Styles | Light colors |
|---|---|
| ![Styles](docs/styles.png) | ![Rainbow and white lights](docs/lights.png) |

## Install and use

1. Download `ChristmasTree-<version>.zip` from [Releases](../../releases), or build the exe yourself (see below).
2. Unzip it somewhere permanent and double-click `ChristmasTree.exe`. Windows SmartScreen may warn you because the exe isn't code-signed: choose *More info → Run anyway*.
3. The tree appears in the bottom-right corner and a tree icon appears in the system tray.

| Action | What it does |
|---|---|
| Drag the tree | Move it |
| Right-click the tree or the tray icon | Open the menu |
| Left-click the tray icon | Show or hide the tree |
| Launch the exe again | Bring the tree back if it's hidden (only one copy ever runs) |

Settings are stored in `HKCU\Software\DesktopChristmasTree`. *Start with Windows* adds an entry under `HKCU\...\CurrentVersion\Run`, which you can remove from the same menu.

## Build

**On Windows**, no tools needed: run `build.bat`. It uses the `csc.exe` that comes with the .NET Framework 4.x and writes `ChristmasTree.exe` next to the script.

**On Linux/macOS**, with Mono (`mono-devel`): run `./build.sh`.

The code is plain C# 5 with WinForms and GDI+. There's no WPF, DirectX, or NuGet dependency.

**Releases are built by GitHub Actions** (`.github/workflows/release.yml`): on the Actions tab, open *Build release* → *Run workflow* and enter a tag such as `v1.5.0`. Pushing a `v*` tag does the same. The workflow builds the exe on Windows with `build.bat` zips it with the license, and publishes the zip as a release, using the notes in `.github/release-notes.md`.

## How it works

- `src/Program.cs`: tray icon, menu, settings, and the tree window. The window is a borderless *layered* window with per-pixel alpha (`UpdateLayeredWindow`), so only the tree is drawn and clicks pass through the transparent parts. It is owned by the shell's desktop window, which keeps it directly above the wallpaper and below normal windows.
- `src/Renderer.cs`: a small software 3D renderer: flat-shaded triangles, billboarded sprites for ornaments and lights, painter's-algorithm depth sorting, and two directional lights. It also holds the low-poly tree.
- `src/RealTree.cs`: the realistic fir: branch whorls built from about 6,000 needle tufts, with pre-rendered and cached needle sprites shaded by light and depth.
- `src/Diag.cs`: diagnostics. The app writes `ChristmasTree.log` next to the exe (or to `%LOCALAPPDATA%\DesktopChristmasTree` if that folder isn't writable). The log covers show/hide events, menu activity, window messages, a periodic check of what is on screen at the tree's position, and frame timing. Open it with *Open diagnostics log* in the menu.

## License

[GPL-3.0](LICENSE)
