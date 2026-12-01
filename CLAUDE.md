# PivotKey

Formerly "Display Rotator" (renamed in 1.6.0). `Prefs.MigrateFromDisplayRotator()` runs at startup: it copies
`HKCU\Software\DisplayRotator` to `HKCU\Software\PivotKey` (if the new key doesn't exist yet), moves the old Run entry and
`%LOCALAPPDATA%\DisplayRotator\layouts.txt`, then deletes the old registry entries. The PowerShell script's internal
`DisplayRotator` type name was left as is.

Tools to switch the HDMI monitor between landscape and portrait on this Windows laptop,
with a countdown that reverts the change unless it is confirmed.

## Hardware setup
- `\\.\DISPLAY1` - laptop panel, Internal, 1920x1080.
- `\\.\DISPLAY2` - HDMI monitor, 1920x1200, **the primary (main) display**. Physically rotated for portrait reading.
- Windows' `\\.\DISPLAYn` names don't always match the numbers in Settings > Display. Always identify the screen by connection type, never by "non-primary".

## Files
- `Toggle-Display2Orientation.ps1` - PowerShell version (works). Options: `-List`, `-Mode Toggle|Portrait|Landscape`,
  `-PortraitRotation 90|270`, `-Timeout <3-120>`, `-DeviceName '\\.\DISPLAY2'`. Asks "type y + Enter" with a countdown.
  Run from a PowerShell console, not ISE (needs `[Console]::KeyAvailable`).
- `PivotKey.cs` - single-file WinForms app (works). Stored as ASCII (see `.gitattributes`).
- `README.md` - user-facing description, screenshot in `Assets\screenshot.png`.
- `PivotKey.ico` - app icon. `Build.bat` embeds it twice: `/win32icon` (Explorer/taskbar) and
  `/resource:PivotKey.ico,PivotKey.ico` (loaded by `AppInfo.Icon` for the window icons).
- `Assets\` - icon source (Gemini JPG), transparent `icon.png`, `make_icon.py` (Pillow) that removes the fake
  checkerboard and rebuilds the `.ico`, and `icon-prompt.md` with the Gemini prompt.
- `Build.bat` - builds `PivotKey.exe` with Windows' built-in
  `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`. No Visual Studio or .NET SDK needed.
  It ends with `pause`; for automated builds, run the same csc command directly. The exe is git-ignored.
  If the app is running (tray), the exe is locked. Exit it first or build to another `/out:` path.
  `Build.bat nopause` skips the final pause.
- `Package.bat`, `Packaging\` and `Assets\make_store_icons.py` - the Microsoft Store (MSIX) build; see below.
- `docs\pivotkey-flow.spec.json` -> `docs\pivotkey-flow.html` - interactive flow charts of how PivotKey works, made
  with the flow-chart skill (https://github.com/naeemakram/flow-chart-skill). The spec is the source: edit it and
  re-render with `python ~/.claude/skills/flow-chart/scripts/render.py docs/pivotkey-flow.spec.json --check-sources .`
  (every `source` quotes code text, so the check fails when the code drifts). Never hand-edit the HTML, never reuse IDs.

## PivotKey.exe
- UI: display dropdown (defaults to the HDMI screen), "Portrait is flipped (270)" checkbox
  (saved in `HKCU\Software\PivotKey\PortraitFlipped`), Toggle / Landscape / Portrait buttons. The button icons are
  drawn in code by `ButtonIcons` (sized from the font height, no image files).
  Changing the checkbox (or its Settings menu twin) while the selected screen is in portrait rotates it to the other
  portrait (`MainForm.ApplyFlippedNow`), but only after a Yes/No question (default No = only save the setting).
  Yes goes through the confirm dialog; on revert the checkbox goes back.
- Menu: **Settings** (portrait flipped, synced with the checkbox; confirmation timeout 10/15/30/60 s, saved in
  `HKCU\Software\PivotKey\TimeoutSeconds`, default 15, `--timeout` overrides it) and **Help** (How to use... F1, About).
- Settings also has **Keyboard shortcuts...**, **Start with Windows** (`HKCU\...\CurrentVersion\Run\PivotKey`
  = `"<exe>" --tray`) and **Keep running in the tray when closed** (`KeepInTray`, default on), plus Exit.
- Tray icon (always shown while running): Toggle / Landscape / Portrait / Restore window layout / How to use / Open / Exit;
  double-click opens the window.
- Taskbar jump list (`JumpListTasks`, COM `ICustomDestinationList`, rebuilt at each start): **Minimize to tray** (`--hide`)
  and **Exit** (`--exit`). The new process signals the running copy through the `Local\PivotKey.Hide` / `.Exit` events.
  `--hide` with nothing running starts in the tray; `--exit` with nothing running does nothing. Exit is ignored while a
  confirm countdown is open.
- Global hotkeys via `RegisterHotKey` on the main window handle (ids 1-5), stored as `Keys` ints in
  `HotkeyToggle`, `HotkeyLandscape`, `HotkeyPortrait`, `HotkeyPortraitFlipped`, `HotkeyRestore` (0 = none). Defaults:
  Ctrl+Alt+Down toggle, Up landscape, Right portrait 90, Left portrait 270, Home restore window layout. They must include
  Ctrl or Alt; the shortcut dialog rejects duplicates.
  Hotkeys are unregistered while the shortcut dialog is open. Hotkeys that another app already holds are reported in a tray balloon
  and in the status line. Hotkey and tray actions also use the confirm/auto-revert dialog.
- Single instance (`Local\PivotKey.SingleInstance` mutex). A second launch signals the
  `Local\PivotKey.Show` event, so the running copy shows its window. `--toggle` runs as a separate process and isn't affected.
  `--tray` starts hidden (`SetVisibleCore` creates the handle so hotkeys still register).
- **Window layout memory** (`WindowLayout`), keyed per **monitor setup**: `Displays.SetupKey()` = sorted
  `<monitor instance id>@x,y,WxH,orientation` of every attached display, joined by `|` (no WMI, cheap). Layouts are whole-desktop
  captures in `%LOCALAPPDATA%\PivotKey\layouts.txt` (tab-separated: setupKey, device, hwnd, pid, maximized, l, t, r, b;
  pre-1.7 8-field lines are dropped). Programs in `IgnoreApps` (`a.exe;b.exe`, Settings > Window layouts...) are never
  captured or moved.
  - Rotation (setting `RestoreWindows`, default on): `Displays.ChangeWithConfirm` (the single path for the window, tray,
    hotkeys and `--toggle`) saves the current capture under the current setup key, rotates, and on revert restores that
    capture; on keep it restores the saved layout for the new setup key. It calls `LayoutKeeper.Suspend/Resume` around this.
    Restores run on timers at 600 and 1500 ms, because Windows rearranges windows asynchronously after a mode change.
    `--toggle` calls `WindowLayout.WaitForPending()` before exiting.
  - Automatic (`LayoutKeeper`, setting `AutoRestore`, default on, tray app only): polls every 5 s and saves a layout once it
    has been unchanged for 3 polls with no display/power event in the last 10 s (never saves a scrambled layout; writes
    only on change). `MainForm.WndProc` forwards `WM_DISPLAYCHANGE` and `WM_POWERBROADCAST` (suspend/resume); 2 s after the
    last event it restores the saved layout for the current setup, again 1.5 s later, and shows a tray balloon if windows moved.
  - **Restore window layout**: hotkey action 5 (`HotkeyRestore`, default Ctrl+Alt+Home; `Hotkeys.RestoreAction`), tray
    item, and the Window layouts dialog. Only windows that are still open are matched (HWND + pid); reopened apps aren't.
  Gotchas: enumerate/move inside `SetThreadDpiAwarenessContext(PER_MONITOR_AWARE_V2)` so rects aren't
  DPI-virtualized. Skip minimized, owned, tool, cloaked and untitled windows and our own windows. Check the pid so a
  reused HWND isn't moved. Elevated windows can't be moved (UIPI), which is ignored. Maximized windows are only moved back if they
  landed on another monitor.
- **How to use guide** (`GuideForm`): Help > How to use... (F1; About no longer has a shortcut) and the tray menu.
  It's a non-modal RichTextBox built in code (headings and bullets), and it lists the current hotkeys. It opens once automatically
  the first time the window is shown (`GuideShown` = 1), and every time the window is first shown if its
  **Always open on start** checkbox is ticked (`GuideOnStart`, default off; `--tray` starts don't show it until the window opens).
  A second launch while the app sits in the tray also counts as a start (`MainForm.ShowFromLaunch`). **Keep it in sync when features or settings change.**
  Note that `DrawToBitmap` doesn't render RichTextBox content. To screenshot it, show it on screen and use `CopyFromScreen`.
- Version: `AppInfo.Version` in `PivotKey.cs` is the single source. It feeds the assembly/file version
  and the About box. Bump it for each release. Author: Naeem Akram Malik (LinkedIn URL in `AppInfo.LinkedIn`, linked from the About box). License: MIT (`LICENSE`).
- After every change a TopMost confirm dialog counts down. Only **Keep changes** (click or Alt+K) keeps the change.
  Enter, Esc, closing the dialog or the timeout all revert.
- CLI: `PivotKey.exe --toggle [--flipped] [--timeout N] [--display \\.\DISPLAY2]`
  toggles without the main window (used by the desktop hotkey shortcut).

## How it works
- P/Invoke into user32: `EnumDisplayDevices`, `EnumDisplaySettings(ENUM_CURRENT_SETTINGS)`,
  `ChangeDisplaySettingsEx(..., CDS_UPDATEREGISTRY)`.
- `dmDisplayOrientation`: 0 = landscape, 1 = 90 (portrait), 2 = 180, 3 = 270 (portrait flipped).
  When switching between landscape and portrait, swap `dmPelsWidth` and `dmPelsHeight`, and set
  `dmFields = DM_DISPLAYORIENTATION | DM_PELSWIDTH | DM_PELSHEIGHT`.
- HDMI detection: WMI `root\wmi` `WmiMonitorConnectionParams.VideoOutputTechnology`
  (5 = HDMI, 10 = DisplayPort, 6/11/13/0x80000000 = Internal). Match it to a display by taking the monitor's
  `DeviceID` from `EnumDisplayDevices(adapterName, 0, ..., EDD_GET_DEVICE_INTERFACE_NAME)`, which looks like
  `\\?\DISPLAY#ABC123#4&xxxx&0&UIDn#{guid}`, converting it to `DISPLAY\ABC123\4&xxxx&0&UIDn`, and comparing it with
  the WMI `InstanceName` minus its trailing `_0`.
- Screen selection order: HDMI, then another external screen, then a non-primary screen, then the first screen.

## Constraints / gotchas
- **C# 5 only.** The built-in csc.exe doesn't support `$"..."`, `?.`, `nameof`, `=>` members or
  auto-property initializers.
- **Keep `.cs` files pure ASCII.** csc reads BOM-less files in the system code page. Use escapes like `\u00B0`.
- **PowerShell turns `$null` into `""`** when passing it to a .NET `string` parameter. Use `[NullString]::Value`
  for the `lpDevice` argument of `EnumDisplayDevices`, otherwise no displays are found.
- Rotating a single screen requires the "Extend" display mode (Win+P). In "Duplicate" mode Windows reports only
  one display.
- Always keep the auto-revert. A wrong mode can leave a screen unreadable.

## Microsoft Store (MSIX) build
- `Packaging\AppxManifest.xml` - identity must match Partner Center (`NaeemAkramMalik.PivotKey`,
  `CN=042DE2D3-EB07-4D4E-A688-C8DDDFB93E3E`). Its `Version` is a placeholder; `Package.ps1` writes `AppInfo.Version` + `.0`.
  Declares `desktop:StartupTask` (`PivotKeyStartup`, disabled by default), an execution alias `PivotKey.exe`, `runFullTrust`.
- `Packaging\Store\` - `listing.md` (everything to paste into Partner Center: description, features, search terms,
  runFullTrust justification, certification notes) and the five 1920x1080 listing screenshots. `PRIVACY.md` (root) is
  the privacy policy the listing links to on GitHub, so it must stay true (no network, no telemetry).
- `Packaging\Images\` - logos generated by `python Assets\make_store_icons.py Assets\icon.png Packaging\Images`
  (scale-* and targetsize-*/unplated variants; `makepri` builds `resources.pri` so they resolve).
- `Package.bat` (-> `Packaging\Package.ps1`): build exe, stage, makepri, makeappx, test-sign.
  `Package.bat store` = unsigned package for upload (the Store signs it). `Package.bat trust` (admin, once) imports
  `Packaging\out\PivotKey-Test.cer` into LocalMachine\TrustedPeople. Output in `Packaging\out\` (git-ignored).
  Tools come from the Windows SDK or the `Microsoft.Windows.SDK.BuildTools` NuGet package in `C:\Tools\WinSdkBuildTools`.
- In code, `Package.IsPackaged` (GetCurrentPackageFullName) switches **Start with Windows** to `StartupTaskHelper`
  (WinRT `StartupTask`), and a startup-task activation counts as `--tray`. The GitHub exe keeps the HKCU Run key.
  WinRT is referenced from `System32\WinMetadata\*.winmd` (Build.bat); no `AsTask()` (needs the union Windows.winmd),
  so async ops are awaited with `StartupTaskHelper.Wait`.

## Build / test
Everything lives in the project root.
```bat
Build.bat
PivotKey.exe
```
```powershell
.\Toggle-Display2Orientation.ps1 -List
```
