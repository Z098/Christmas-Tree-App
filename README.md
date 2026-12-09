# Desktop Christmas Tree

A spinning 3D Christmas tree that sits on your desktop (Windows, macOS or Linux), right on the wallpaper and behind your open windows, with a tray or menu-bar icon for its settings.

![Realistic tree](docs/realistic.png)

## Features

- **Two tree styles:** a realistic fir (thousands of needle tufts, drooping branches, glossy ornaments) or the classic low-poly tree.
- **Lives on the desktop:** stays behind program windows and never takes focus when you click it. *Always on top* is available if you prefer.
- **Lights:** Multicolor, Rainbow (a color wave that moves up the tree), Warm white, or White, with a *Light effect* of Steady (no flashing), Gentle glow, or Twinkle.
- **Spin:** Off, Slow, Normal, or Fast.
- **Extras:** falling snow, presents under the tree, a glowing star.
- **Sizes:** Small, Medium, Large, Huge. Drag the tree anywhere, or use *Move to corner* to send it to any corner of the current monitor.
- **Start with Windows / at login.** Your position and settings are remembered.
- **Light on resources:** it adjusts its frame rate to your computer and stops redrawing completely when nothing is animating.

| Styles | macOS |
|---|---|
| ![Styles](docs/styles.png) | ![On a Mac desktop](docs/macos.png) |

## Download and run

Get the installer for your system from [Releases](../../releases). You don't need .NET.

| System | Installer | Notes |
|---|---|---|
| Windows 10 / 11 | `…-windows-x64-setup.exe` | Per-user install, so no admin rights are needed. Adds a Start menu entry, optional desktop shortcut and start at sign-in, and an uninstaller. If SmartScreen warns you (the app isn't code-signed), choose *More info → Run anyway*. |
| macOS 12+ (Apple Silicon / Intel) | `…-macos-apple-silicon.dmg` / `…-macos-intel.dmg` | Drag **Christmas Tree** to Applications. The first time, right-click it and choose **Open**, then **Open** again (the app isn't notarized by Apple). |
| Ubuntu / Debian / Mint (x64 / ARM64) | `christmas-tree_…_amd64.deb` / `…_arm64.deb` | Run `sudo apt install ./christmas-tree_…_amd64.deb`, or open it in your software installer. It appears in the app menu as *Desktop Christmas Tree*; from a terminal, run `christmas-tree`. |

Prefer no installation? Each system also has a **portable zip** (`…-windows-x64.zip`, `…-macos-*.zip`, `…-linux-*.zip`): unzip it and run `ChristmasTree`.

| Action | What it does |
|---|---|
| Drag the tree | Move it |
| Right-click the tree, or click the tray / menu-bar icon | Open the menu |
| Left-click the tray icon (Windows) | Show or hide the tree |
| Launch the app again | Bring the tree back if it's hidden (only one copy ever runs) |

### Platform notes

- **Windows:** the tree is a per-pixel-transparent window owned by the desktop, so clicks pass through everything except the tree itself. It stays visible with *Show desktop* (Win+D).
- **macOS:** the tree sits just above the desktop icons and below every app window, on all Spaces. The app has no Dock icon; its tree icon is in the menu bar.
- **Linux:** the tree asks the window manager to keep it below other windows and on every workspace. Transparency needs a compositing desktop, which modern GNOME, KDE, Cinnamon and Xfce all are. The tray icon needs system-tray support; on GNOME, that's the *AppIndicator* extension (Ubuntu includes it). Under Wayland the app runs through XWayland.

Settings are stored in `settings.json` in `%APPDATA%\DesktopChristmasTree` (Windows), `~/Library/Application Support/DesktopChristmasTree` (macOS), or `~/.config/DesktopChristmasTree` (Linux). On Windows, settings from version 1.x are imported automatically.

## Build

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```bash
dotnet run --project src                      # run it
scripts/package.sh win-x64                    # or linux-x64, linux-arm64, osx-arm64, osx-x64 (macOS builds need a Mac)
```

`scripts/package.sh` writes the portable zip and the installer to `dist/`: a Setup.exe made with [Inno Setup](https://jrsoftware.org/isinfo.php) (`packaging/windows/ChristmasTree.iss`), a .dmg, or a .deb. On Windows, run it from Git Bash.

**Continuous integration:** `.github/workflows/build.yml` builds every platform on each push and pull request. It launches the app on Windows, macOS and Linux runners, prints the app's log and a screenshot, and installs and uninstalls each installer.

**Releases:** on the Actions tab, open *Build release* → *Run workflow* and enter a tag such as `v2.1.0`. Pushing a `v*` tag does the same. The workflow builds the installers and zips for every platform and publishes them as one release, using the notes in `.github/release-notes.md`.

## How it works

The app is built on [Avalonia](https://avaloniaui.net/) (cross-platform .NET UI) and [SkiaSharp](https://github.com/mono/SkiaSharp).

- `src/App.cs`: tray icon, menu (shared by the tray and the right-click menu), and settings.
- `src/TreeWindow.cs`: the borderless, transparent tree window and its frame loop.
- `src/Renderer.cs`: a small software 3D renderer drawn with SkiaSharp: flat-shaded triangles, sprites for ornaments and lights, painter's-algorithm depth sorting, and two directional lights. It also holds the low-poly tree.
- `src/RealTree.cs`: the realistic fir: branch whorls made of about 6,000 needle tufts, with cached needle sprites shaded by light and depth.
- `src/Platform/`: one file per system for the desktop layer.
  - `Win32Layer.cs`: a layered window updated with `UpdateLayeredWindow`, owned by the desktop window, that never activates.
  - `MacLayer.cs`: sets the NSWindow level and Spaces behavior.
  - `X11Layer.cs`: sets the EWMH `_NET_WM_STATE` hints *below* and *sticky*.
- `src/Settings.cs`, `src/Autostart.cs`, `src/Log.cs`: settings, start at login (the Run registry key on Windows, a LaunchAgent on macOS, an XDG autostart entry on Linux), and the diagnostic log.

## License

[GPL-3.0](LICENSE)
