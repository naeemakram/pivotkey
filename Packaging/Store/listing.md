# PivotKey - Microsoft Store submission

Everything to paste into Partner Center for the first submission (version 1.7.0.0).

## Package

- Upload: `Packaging\out\PivotKey_1.7.0.0_neutral.msix` (built with `Package.bat store`, unsigned; the Store signs it).
- Identity: `NaeemAkramMalik.PivotKey`, publisher `CN=042DE2D3-EB07-4D4E-A688-C8DDDFB93E3E` (from the manifest).
- Device family: Windows 10/11 desktop, 10.0.17763 or later. Architecture: neutral (runs anywhere .NET Framework 4 does).

## Pricing and availability

- Price: **Free**. Markets: all. Visibility: public.

## Properties

- Category: **Utilities & tools** (subcategory none).
- Privacy policy URL: https://github.com/naeemakram/pivotkey/blob/main/PRIVACY.md
- Website: https://github.com/naeemakram/pivotkey
- Support contact: https://github.com/naeemakram/pivotkey/issues
- Product declarations: no data collection; does not need a Microsoft account; not for children specifically.
- System requirements (notes): "A second monitor that can be physically rotated is where PivotKey shines; it also
  works on a single screen."

## Age rating questionnaire

Utility app. Answer **No** to everything (no violence, no user-to-user communication, no purchases, no location,
no personal data sharing). Expected result: 3+ / Everyone.

## Restricted capability: runFullTrust (justification)

> PivotKey is a classic Win32 (.NET Framework WinForms) desktop app packaged with MSIX. It needs full trust to call
> the Win32 display APIs (EnumDisplaySettings / ChangeDisplaySettingsEx) that rotate a monitor, to register global
> hotkeys (RegisterHotKey), and to move top-level windows back after a display change (SetWindowPos). These APIs
> are not available to sandboxed (AppContainer) apps.

## Notes for certification

> PivotKey rotates a monitor between landscape and portrait. To test: start PivotKey, pick a display, click
> Portrait. A confirmation box counts down 15 seconds; if nothing is clicked the screen switches back to landscape
> by itself (this is the safety feature). Click "Keep changes" to keep it. Ctrl+Alt+Up returns to landscape.
> Works with one screen; with two screens choose the external one in the Display list. Closing the window keeps
> the app in the notification area (tray) so the shortcuts keep working; use Settings > Exit or the tray menu to
> quit. Help > How to use (F1) explains every feature. No account or network connection is used.

## Store listing (English)

**Product name:** PivotKey

**Short description** (shown at the top of the listing):

> Rotate your monitor with one key. Your windows stay where you put them.

**Description:**

> PivotKey switches a monitor between landscape and portrait with one click or one keyboard shortcut, and keeps
> your windows where you put them.
>
> Reading code or documents on a monitor you turn sideways? Windows makes you dig through Settings every time, then
> scatters your windows. PivotKey turns it into one key press.
>
> SAFE BY DESIGN
> After every change a countdown appears. Unless you click Keep changes, the screen switches back by itself, so a
> wrong mode can never leave you with an unreadable screen.
>
> YOUR WINDOWS STAY PUT
> PivotKey remembers where your windows are for each monitor setup: which screens are connected and how each is
> turned. After you rotate a screen, plug a monitor in or out, dock or undock, it puts your windows back a moment
> later. Reverting a rotation puts every window back exactly where it was. Press Ctrl+Alt+Home to restore the layout
> any time, and exclude programs you'd rather leave alone.
>
> SHORTCUTS THAT WORK IN ANY APP
> Ctrl+Alt+Up for landscape, Ctrl+Alt+Right for portrait, Ctrl+Alt+Left for flipped portrait, Ctrl+Alt+Down to
> toggle. They work on any graphics card, and you can change them.
>
> Also: runs quietly in the notification area, optional start with Windows, flipped (270 degree) portrait support,
> and a built-in guide (F1). Free, open source (MIT), no ads, no account, no data collection.

**What's new in this version:**

> First Microsoft Store release. New in 1.7: window layouts are remembered for each monitor setup and restored
> automatically after rotating, sleep, or plugging a screen in or out. New Restore window layout shortcut
> (Ctrl+Alt+Home) and a Window layouts dialog to exclude programs.

**Product features** (one per line, up to 20):

- Rotate a monitor to landscape, portrait or flipped portrait with one key
- Safety countdown: every change reverts unless you confirm it
- Restores your windows after rotating, sleep, docking or plugging a screen in or out
- Remembers a window layout for each monitor setup
- Global keyboard shortcuts that work in any app and on any graphics card
- Customizable shortcuts, with a warning if another app already uses one
- Runs in the notification area; optional start with Windows
- Exclude programs from window restore
- Built-in guide (F1)
- Free and open source, no ads, no data collection

**Search terms** (up to 7): rotate screen, portrait mode, monitor rotation, screen orientation, vertical monitor,
window layout, display hotkey

**Screenshots** (1920x1080, in this order, with captions):

1. `store-1-rotate.png` - Rotate your monitor with one key
2. `store-2-safe.png` - Every change switches back unless you confirm
3. `store-3-layouts.png` - Your windows stay where you put them
4. `store-4-hotkeys.png` - Shortcuts that work in any app
5. `store-5-guide.png` - A built-in guide explains every feature

**Store logos:** optional; the package logos are used. Copyright: (c) 2026 Naeem Akram Malik.

The screenshots are generated from the real app windows by a small helper that draws them on a 1920x1080 card
(not checked in; re-take them by hand if the UI changes).
