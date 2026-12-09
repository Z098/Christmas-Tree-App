A spinning 3D Christmas tree that sits on your desktop, right on the wallpaper and behind your open windows, with a tray / menu-bar icon for its settings. Now for **Windows, macOS and Linux**.

### Downloads
**Installers (recommended)**

| System | File | |
|---|---|---|
| Windows 10 / 11 | `ChristmasTree-…-windows-x64-setup.exe` | Run it. No admin rights needed. Adds a Start menu entry, optional desktop shortcut and start at sign-in, and an uninstaller in *Settings → Apps*. |
| macOS 12+ on Apple Silicon (M1–M4) | `ChristmasTree-…-macos-apple-silicon.dmg` | Open it and drag **Christmas Tree** to Applications. |
| macOS 12+ on Intel | `ChristmasTree-…-macos-intel.dmg` | Same as above. |
| Ubuntu, Debian, Mint (64-bit PC) | `christmas-tree_…_amd64.deb` | Open it with your software installer, or run `sudo apt install ./christmas-tree_…_amd64.deb`. |
| Ubuntu, Debian, Raspberry Pi OS (ARM64) | `christmas-tree_…_arm64.deb` | Same as above. |

**Portable zips** (no installation; unzip and run): `…-windows-x64.zip`, `…-macos-apple-silicon.zip`, `…-macos-intel.zip`, `…-linux-x64.zip`, `…-linux-arm64.zip`.

Nothing else to install, and no .NET needed.

- **Windows:** SmartScreen may warn you because the app isn't code-signed: choose *More info → Run anyway*.
- **macOS:** the app isn't notarized by Apple, so the first time you open it:
  - **macOS 15 (Sequoia) and later:** double-click it and click **Done** at the warning. Then open **System Settings → Privacy & Security**, scroll down, and click **Open Anyway**.
  - **macOS 12–14:** right-click it in Applications and choose **Open**, then **Open** again.
  - Or, in Terminal: `xattr -dr com.apple.quarantine "/Applications/Christmas Tree.app"`

  The tree icon appears in the menu bar.
- **Linux:** the tray icon needs a desktop with system-tray support. On GNOME, that means the *AppIndicator* extension (Ubuntu includes it).

### Features
- Realistic fir or classic low-poly tree
- Lights: Multicolor, Rainbow, Warm white, White, each with a Steady (no flashing), Gentle glow or Twinkle effect
- Spin: Off, Slow, Normal, Fast
- Falling snow, presents, glowing star
- Optional sound (off by default): music-box Christmas carols or sleigh bells, with five volume levels from Very low to Very high
- Sizes based on your screen's height (Huge fills it); drag anywhere or move to any corner
- Stays on the desktop behind your windows. *Always on top* is optional
- Start with Windows / at login; remembers your settings
- Adjusts its frame rate to your computer and stops redrawing when nothing is animating
- Diagnostic log (*Open diagnostics log* in the menu)

Built automatically by GitHub Actions from the source in this repository.
