<#
.SYNOPSIS
    Toggles an external monitor between landscape and portrait, with a
    "keep these settings?" countdown that reverts automatically.

.EXAMPLE
    .\Toggle-Display2Orientation.ps1
        Toggles the first non-primary display (your HDMI screen).

.EXAMPLE
    .\Toggle-Display2Orientation.ps1 -List
        Shows the connected displays and their device names.

.EXAMPLE
    .\Toggle-Display2Orientation.ps1 -DeviceName '\\.\DISPLAY2' -PortraitRotation 270 -Timeout 10
#>
[CmdletBinding()]
param(
    # e.g. '\\.\DISPLAY2'. If omitted, the first non-primary display is used.
    [string]$DeviceName,

    # Which way the monitor is physically turned when in portrait.
    # 90 = rotated clockwise ("Portrait"), 270 = counter-clockwise ("Portrait (flipped)").
    [ValidateSet(90, 270)]
    [int]$PortraitRotation = 90,

    # Seconds to wait for confirmation before reverting.
    [ValidateRange(3, 120)]
    [int]$Timeout = 15,

    # Force a specific mode instead of toggling.
    [ValidateSet('Toggle', 'Portrait', 'Landscape')]
    [string]$Mode = 'Toggle',

    # Just list the displays and exit.
    [switch]$List
)

$ErrorActionPreference = 'Stop'

if (-not ('DisplayRotator' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

public static class DisplayRotator
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion;
        public short dmDriverVersion;
        public short dmSize;
        public short dmDriverExtra;
        public int   dmFields;
        public int   dmPositionX;
        public int   dmPositionY;
        public int   dmDisplayOrientation;
        public int   dmDisplayFixedOutput;
        public short dmColor;
        public short dmDuplex;
        public short dmYResolution;
        public short dmTTOption;
        public short dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int   dmBitsPerPel;
        public int   dmPelsWidth;
        public int   dmPelsHeight;
        public int   dmDisplayFlags;
        public int   dmDisplayFrequency;
        public int   dmICMMethod;
        public int   dmICMIntent;
        public int   dmMediaType;
        public int   dmDitherType;
        public int   dmReserved1;
        public int   dmReserved2;
        public int   dmPanningWidth;
        public int   dmPanningHeight;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]  public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }

    public const int ENUM_CURRENT_SETTINGS = -1;
    public const int CDS_UPDATEREGISTRY    = 0x01;
    public const int DM_DISPLAYORIENTATION = 0x00000080;
    public const int DM_PELSWIDTH          = 0x00080000;
    public const int DM_PELSHEIGHT         = 0x00100000;
    public const int ATTACHED_TO_DESKTOP   = 0x1;
    public const int PRIMARY_DEVICE        = 0x4;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern bool EnumDisplayDevices(string lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern bool EnumDisplaySettings(string deviceName, int modeNum, ref DEVMODE devMode);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int ChangeDisplaySettingsEx(string lpszDeviceName, ref DEVMODE lpDevMode, IntPtr hwnd, int dwflags, IntPtr lParam);

    public static DEVMODE NewDevMode()
    {
        DEVMODE dm = new DEVMODE();
        dm.dmDeviceName = new string('\0', 32);
        dm.dmFormName   = new string('\0', 32);
        dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
        return dm;
    }

    public static DISPLAY_DEVICE NewDisplayDevice()
    {
        DISPLAY_DEVICE d = new DISPLAY_DEVICE();
        d.cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE));
        return d;
    }
}
'@
}

# ---------- helpers ----------

function Get-MonitorConnections {
    # Maps monitor PnP instance path -> connection type (HDMI, Internal, ...)
    $map = @{}
    try {
        $params = Get-CimInstance -Namespace root\wmi -ClassName WmiMonitorConnectionParams -ErrorAction Stop
        foreach ($p in $params) {
            $tech = [uint32]$p.VideoOutputTechnology
            $type = switch ($tech) {
                0          { 'VGA' }
                4          { 'DVI' }
                5          { 'HDMI' }
                10         { 'DisplayPort' }
                6          { 'Internal' }   # LVDS
                11         { 'Internal' }   # embedded DisplayPort
                13         { 'Internal' }   # embedded UDI
                2147483648 { 'Internal' }
                default    { "Other($tech)" }
            }
            $key = ($p.InstanceName -replace '_\d+$', '').ToUpperInvariant()
            $map[$key] = $type
        }
    } catch { }
    $map
}

function Get-Displays {
    $connections = Get-MonitorConnections
    $result = @()
    $i = 0
    while ($true) {
        $d = [DisplayRotator]::NewDisplayDevice()
        if (-not [DisplayRotator]::EnumDisplayDevices([NullString]::Value, [uint32]$i, [ref]$d, 0)) { break }
        if ($d.StateFlags -band [DisplayRotator]::ATTACHED_TO_DESKTOP) {
            $dm = [DisplayRotator]::NewDevMode()
            [void][DisplayRotator]::EnumDisplaySettings($d.DeviceName, [DisplayRotator]::ENUM_CURRENT_SETTINGS, [ref]$dm)

            # Find the monitor on this output and its connection type.
            $monitorName = ''
            $connection  = 'Unknown'
            $m = [DisplayRotator]::NewDisplayDevice()
            if ([DisplayRotator]::EnumDisplayDevices($d.DeviceName, 0, [ref]$m, 1)) {   # 1 = EDD_GET_DEVICE_INTERFACE_NAME
                $monitorName = $m.DeviceString
                # "\\?\DISPLAY#BOE0812#4&1234&0&UID1#{guid}" -> "DISPLAY\BOE0812\4&1234&0&UID1"
                $parts = $m.DeviceID -replace '^\\\\\?\\', '' -split '#'
                if ($parts.Count -ge 3) {
                    $key = ($parts[0..2] -join '\').ToUpperInvariant()
                    if ($connections.ContainsKey($key)) { $connection = $connections[$key] }
                }
            }

            $result += [pscustomobject]@{
                DeviceName  = $d.DeviceName
                Monitor     = $monitorName
                Connection  = $connection
                Primary     = [bool]($d.StateFlags -band [DisplayRotator]::PRIMARY_DEVICE)
                Resolution  = "$($dm.dmPelsWidth) x $($dm.dmPelsHeight)"
                Orientation = @('Landscape (0)', 'Portrait (90)', 'Landscape flipped (180)', 'Portrait flipped (270)')[$dm.dmDisplayOrientation]
            }
        }
        $i++
    }
    $result
}

function Get-CurrentMode([string]$Name) {
    $dm = [DisplayRotator]::NewDevMode()
    if (-not [DisplayRotator]::EnumDisplaySettings($Name, [DisplayRotator]::ENUM_CURRENT_SETTINGS, [ref]$dm)) {
        throw "Could not read current settings for $Name."
    }
    $dm
}

# orientation: 0 = 0deg, 1 = 90deg, 2 = 180deg, 3 = 270deg
function Set-Orientation([string]$Name, [int]$Orientation) {
    $dm = Get-CurrentMode $Name
    $wasPortrait = ($dm.dmDisplayOrientation % 2) -eq 1
    $toPortrait  = ($Orientation % 2) -eq 1

    if ($wasPortrait -ne $toPortrait) {
        $w = $dm.dmPelsWidth
        $dm.dmPelsWidth  = $dm.dmPelsHeight
        $dm.dmPelsHeight = $w
    }
    $dm.dmDisplayOrientation = $Orientation
    $dm.dmFields = [DisplayRotator]::DM_DISPLAYORIENTATION -bor [DisplayRotator]::DM_PELSWIDTH -bor [DisplayRotator]::DM_PELSHEIGHT

    $rc = [DisplayRotator]::ChangeDisplaySettingsEx($Name, [ref]$dm, [IntPtr]::Zero, [DisplayRotator]::CDS_UPDATEREGISTRY, [IntPtr]::Zero)
    switch ($rc) {
        0  { return }
        1  { Write-Warning 'Windows says a restart is required for this change.' }
        -1 { throw 'Display driver failed the requested mode.' }
        -2 { throw 'Graphics mode not supported (bad mode).' }
        -3 { throw 'Unable to write settings to the registry.' }
        -5 { throw 'Invalid parameter.' }
        default { throw "ChangeDisplaySettingsEx failed with code $rc." }
    }
}

function Confirm-WithCountdown([int]$Seconds) {
    # Returns $true only if the user types 'y' and presses Enter before time runs out.
    $deadline = (Get-Date).AddSeconds($Seconds)
    $buffer = ''
    while ([Console]::KeyAvailable) { [void][Console]::ReadKey($true) }   # flush stray keys

    while ((Get-Date) -lt $deadline) {
        $left = [math]::Ceiling(($deadline - (Get-Date)).TotalSeconds)
        Write-Host ("`rKeep this orientation? Type y + Enter (reverting in {0,3}s): {1}   " -f $left, $buffer) -NoNewline -ForegroundColor Yellow

        while ([Console]::KeyAvailable) {
            $key = [Console]::ReadKey($true)
            switch ($key.Key) {
                'Enter'     { Write-Host ''; return ($buffer.Trim() -ieq 'y') }
                'Escape'    { Write-Host ''; return $false }
                'Backspace' { if ($buffer.Length) { $buffer = $buffer.Substring(0, $buffer.Length - 1) } }
                default     { if ($key.KeyChar -and -not [char]::IsControl($key.KeyChar)) { $buffer += $key.KeyChar } }
            }
        }
        Start-Sleep -Milliseconds 100
    }
    Write-Host ''
    $false
}

# ---------- main ----------

$displays = @(Get-Displays)

if ($List) {
    $displays | Format-Table -AutoSize
    return
}

if (-not $DeviceName) {
    # Prefer the HDMI screen, then any external screen, then any non-primary screen.
    $target = $displays | Where-Object { $_.Connection -eq 'HDMI' } | Select-Object -First 1
    if (-not $target) { $target = $displays | Where-Object { $_.Connection -notin 'Internal', 'Unknown' } | Select-Object -First 1 }
    if (-not $target) { $target = $displays | Where-Object { -not $_.Primary } | Select-Object -First 1 }

    if (-not $target) {
        Write-Host 'Could not find the HDMI screen. Windows reports these active displays:' -ForegroundColor Red
        $displays | Format-Table -AutoSize | Out-Host
        if ($displays.Count -le 1) {
            Write-Host 'Only one active display. If both screens are on, they are probably set to' -ForegroundColor Yellow
            Write-Host '"Duplicate". Press Win+P and choose "Extend", then run this script again.' -ForegroundColor Yellow
        } else {
            Write-Host 'Run again with -DeviceName, e.g.  -DeviceName ''\\.\DISPLAY2''' -ForegroundColor Yellow
        }
        return
    }
    Write-Host "Using $($target.DeviceName) ($($target.Monitor), $($target.Connection))" -ForegroundColor DarkGray
    $DeviceName = $target.DeviceName
} elseif (-not ($displays.DeviceName -contains $DeviceName)) {
    throw "Display '$DeviceName' not found. Run with -List to see available displays."
}

$original    = (Get-CurrentMode $DeviceName).dmDisplayOrientation
$isPortrait  = ($original % 2) -eq 1
$portraitVal = if ($PortraitRotation -eq 90) { 1 } else { 3 }

$newOrientation = switch ($Mode) {
    'Portrait'  { $portraitVal }
    'Landscape' { 0 }
    default     { if ($isPortrait) { 0 } else { $portraitVal } }
}

if ($newOrientation -eq $original) {
    Write-Host "$DeviceName is already in the requested orientation." -ForegroundColor Green
    return
}

$label = if ($newOrientation % 2) { 'PORTRAIT' } else { 'LANDSCAPE' }
Write-Host "Switching $DeviceName to $label..." -ForegroundColor Cyan
Set-Orientation $DeviceName $newOrientation

if (Confirm-WithCountdown $Timeout) {
    Write-Host "Kept $label." -ForegroundColor Green
} else {
    Write-Host 'Not confirmed - reverting.' -ForegroundColor Red
    Set-Orientation $DeviceName $original
    Write-Host 'Reverted to previous orientation.' -ForegroundColor Green
}

