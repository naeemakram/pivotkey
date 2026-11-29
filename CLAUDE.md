# Display Rotator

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
- `DisplayRotator\DisplayRotator.cs` - single-file WinForms app (works).
- `DisplayRotator.ico` - app icon. `build.bat` embeds it twice: `/win32icon` (Explorer/taskbar) and
  `/resource:DisplayRotator.ico,DisplayRotator.ico` (loaded by `AppInfo.Icon` for the window icons).
- `Assets\` - icon source (Gemini JPG), transparent `icon.png`, `make_icon.py` (Pillow) that removes the fake
  checkerboard and rebuilds the `.ico`, and `icon-prompt.md` with the Gemini prompt.
- `DisplayRotator\build.bat` - builds `DisplayRotator.exe` with Windows' built-in
  `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`. No Visual Studio or .NET SDK needed.

## DisplayRotator.exe
- UI: display dropdown (defaults to the HDMI screen), "Portrait is flipped (270)" checkbox
  (saved in `HKCU\Software\DisplayRotator\PortraitFlipped`), Toggle / Landscape / Portrait buttons.
- Menu: **Settings** (portrait flipped, synced with the checkbox; confirmation timeout 10/15/30/60 s, saved in
  `HKCU\Software\DisplayRotator\TimeoutSeconds`, default 15, `--timeout` overrides it) and **Help > About** (F1).
- Version: `AppInfo.Version` in `DisplayRotator.cs` is the single source. It feeds the assembly/file version
  and the About box. Bump it for each release. Author: Naeem Akram Malik. License: MIT (`LICENSE`).
- After every change a TopMost confirm dialog counts down. Only **Keep changes** (click or Alt+K) keeps the change.
  Enter, Esc, closing the dialog or the timeout all revert.
- CLI: `DisplayRotator.exe --toggle [--flipped] [--timeout N] [--display \\.\DISPLAY2]`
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

## Build / test
```bat
cd C:\Scripts\DisplayRotator
build.bat
DisplayRotator.exe
```
```powershell
C:\Scripts\Toggle-Display2Orientation.ps1 -List
```
