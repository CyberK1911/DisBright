# DisBright

A lightweight, zero-dependency Windows 11 taskbar tray applet for controlling both **external displays (DDC/CI)** and **built-in laptop/handheld displays (WMI)** from a single native-feeling acrylic flyout.

Built as a single C# file compiled directly with the built-in .NET Framework compiler (`csc.exe`). No installers, no runtimes, no bloat.

## Screenshots

| Dark Mode | Light Mode |
| :---: | :---: |
| ![DisBright Dark Mode](assets/dark-mode.png) | ![DisBright Light Mode](assets/light-mode.png) |

## Features

- **Per-display targeting** — Automatically controls whichever display the popup is launched on:
  - External monitors via DDC/CI (`dxva2.dll` `GetMonitorBrightness` / `SetMonitorBrightness`)
  - Built-in panels via WMI (`WmiMonitorBrightness` / `WmiSetBrightness`)
  - Displays the monitor's friendly name (from `WmiMonitorID`) and reads its live hardware brightness on open
- **Real Windows 11 Acrylic** — Uses `SetWindowCompositionAttribute` (`ACCENT_ENABLE_ACRYLICBLURBEHIND`) with a 40% theme-matched tint (black in Dark mode, white in Light mode), DWM rounded corners, and anti-aliased `GraphicsPath` text rendering so glyphs stay sharp on glass
- **Adaptive tray icon & accent color** — Switches the sun icon between crisp white and dark charcoal live when Windows toggles between Dark and Light mode, and picks up your system accent color automatically
- **Expand/shrink flyout animation** — Expands upward from the taskbar on open (`175 ms`, ease-out cubic) and shrinks back on close (`125 ms`, ease-in cubic) with no fade or layout jitter
- **Smooth debounced writes** — Coalesces rapid slider drags (~35 ms throttle) so external monitor I2C buses aren't flooded
- **Zero external dependencies** — Only uses standard Windows `.NET Framework 4.x` assemblies (`System`, `System.Drawing`, `System.Management`, `System.Windows.Forms`)

## Build

Requires only Windows with .NET Framework 4.x (preinstalled on Windows 10/11):

```powershell
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe `
  /target:winexe /optimize+ `
  /out:BrightnessApplet.exe `
  /r:System.Management.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll `
  BrightnessApplet.cs
```

## Usage

Run `BrightnessApplet.exe` (optionally pin the sun icon next to Quick Settings in **Settings → Personalization → Taskbar → Other system tray icons**).

- **Left-click** the tray icon to open or close the brightness popup.
- **Adjust brightness** by clicking anywhere on the bar, dragging, scrolling the mouse wheel (`±5%`), or using arrow keys (`±1%`, hold `Shift` for `±5%`).
- **Dismiss** by clicking outside, clicking the tray icon again, or pressing `Esc`.
- **Right-click** the tray icon to **Adjust Brightness**, toggle **Run at Sign-in** (`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`), or **Exit**.

### CLI Helpers

```powershell
.\BrightnessApplet.exe --status     # List active displays, backend (Ddc/Wmi), and current brightness
.\BrightnessApplet.exe --set 75     # Set active displays to 75%
```

## Requirements

- Windows 11 (works on Windows 10 too; rounded corners and DWM border color attributes are Windows 11 features)
- DDC/CI enabled on your external monitor (enabled by default on most modern displays)

## License

Licensed under the [GNU General Public License v3.0](LICENSE).
