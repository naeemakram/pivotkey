# PivotKey

**Rotate your monitor with one key. Your windows stay where you put them.**

<img src="Assets/icon.png" alt="PivotKey icon" width="96" align="right">

A small Windows utility that switches a monitor between **landscape and portrait** with one click or one key press.
After every change, a confirmation countdown appears. If you don't click **Keep changes**, the screen switches back,
so a wrong mode can never leave you with an unreadable screen.

![PivotKey main window](Assets/screenshot.png)

## Download

Get `PivotKey.exe` from the [Releases](../../releases) page and run it. There is nothing to install.

The exe isn't code-signed, so the first time you run it Windows may show **"Windows protected your PC"**.
Click **More info > Run anyway**. You can also build it yourself from source in a few seconds (see [Build](#build)).

## Features

- **One-click rotation**: Toggle, Landscape or Portrait for the selected display. It picks your HDMI or external screen by default.
- **System-wide keyboard shortcuts** that work in any app, on any graphics card (unlike the old driver-based Ctrl+Alt+Arrow keys).
- **Remembers your window layout for each monitor setup.** Windows shuffles your windows when a screen rotates,
  after sleep, and when you dock, undock or plug a screen in or out, and never puts them back. PivotKey saves where
  your windows are for each setup (which screens, and how they are turned) and restores them automatically a moment
  after the change. Reverting a rotation puts every window back exactly where it was. There's a **Restore window
  layout** shortcut and tray item, and you can exclude programs or turn it off in Settings.
- **Tray icon**: rotate from the tray menu, and keep the app running in the background so the shortcuts keep working.
  Right-click the taskbar button for **Minimize to tray** or **Exit**.
- **Safe by design**: every change has to be confirmed, otherwise it reverts automatically (10-60 s, configurable).
- **Start with Windows** (optional), starting hidden in the tray.
- **Flipped portrait** support (rotate 270 instead of 90) for monitors that pivot the other way.
- **Built-in guide**: Help > How to use (F1) explains every feature. It opens automatically on first start,
  and every start if you tick **Always open on start**.
- **No install, no dependencies**: a single small exe that uses the .NET Framework already built into Windows.

## Keyboard shortcuts

| Shortcut | Action |
|---|---|
| Ctrl+Alt+Up | Landscape |
| Ctrl+Alt+Right | Portrait (90°) |
| Ctrl+Alt+Left | Portrait flipped (270°) |
| Ctrl+Alt+Down | Toggle |
| Ctrl+Alt+Home | Restore window layout |

Change them in **Settings > Keyboard shortcuts...**. PivotKey tells you if another program already uses a shortcut.

## Command line

```bat
PivotKey.exe                         open the window (or show the running copy)
PivotKey.exe --tray                  start hidden in the tray
PivotKey.exe --hide                  send the running copy to the tray
PivotKey.exe --exit                  quit the running copy
PivotKey.exe --toggle                toggle the external screen, confirm, exit
PivotKey.exe --toggle --flipped      same, but portrait = 270 degrees
PivotKey.exe --toggle --display \\.\DISPLAY2 --timeout 10
```

## How it works

[docs/pivotkey-flow.html](docs/pivotkey-flow.html) has interactive flow charts of how PivotKey works: who talks to
whom, a rotation with its safety countdown, the loop that saves and restores window layouts, an unplug/replug example,
and what differs between the GitHub exe and the Store build. Download the file and open it in a browser
(GitHub shows HTML as source). Hover any box or line for an explanation.

The charts were made with my [flow-chart skill](https://github.com/naeemakram/flow-chart-skill) for Claude, from
[docs/pivotkey-flow.spec.json](docs/pivotkey-flow.spec.json). Every claim in them points at the code it comes from,
and the check fails when the code changes.

## Requirements

- Windows 10 or 11 with .NET Framework 4.x (included with Windows).
- To rotate a single screen, the displays must be in **Extend** mode (Win+P).

## Build

No Visual Studio or .NET SDK needed. Run:

```bat
Build.bat
```

It compiles `PivotKey.cs` with the C# compiler that ships with Windows
(`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`) and embeds `PivotKey.ico`.

`Package.bat` builds the Microsoft Store (MSIX) package from the same exe (see `Packaging\Package.ps1` for the
options and the Windows SDK tools it needs).

A simpler PowerShell script, `Toggle-Display2Orientation.ps1`, is also included for scripting. It targets
`\\.\DISPLAY2` by default: run it with `-List` to see your screens, and pick one with `-DeviceName`. Other options are
`-Mode Toggle|Portrait|Landscape`, `-PortraitRotation 90|270` and `-Timeout <seconds>`.

## Author

Created by **Naeem Akram Malik**. Connect on [LinkedIn](https://www.linkedin.com/in/naeemakrammalik/).

- [testautomationtv.com](https://testautomationtv.com) - Test Automation TV
- [demo.testautomationtv.com](https://demo.testautomationtv.com) - free QA automation practice site
- [findwhatismyip.com](https://findwhatismyip.com) - tools site

## License

[MIT](LICENSE) - Copyright (c) 2026 Naeem Akram Malik
