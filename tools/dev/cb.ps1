# Dev test instance of Chained Beasts: windowed on a side monitor, never focused, muted, save and Steam achievements untouched.
#   .\cb.ps1 start [-Monitor 2] [-Sandbox] [-ResetSandbox] [-AllowSave] [-Fps 30]
#                                                boot and wait for the dev harness. -Sandbox lets the game load and save
#                                                a copy of the save in tools\dev\state\sandbox instead of the real one.
#                                                -Fps caps the frame rate (0 = no cap).
#                                                -Stamp starts every line of the log copy with the ms since process start.
#   .\cb.ps1 cmd "<verb> <args>"                 ping | scenes | tree <path>|<depth> | call <Type.Method> [arg] | shot <file> | quit
#   .\cb.ps1 shot [name] [-ShotWidth 0]         screenshot into tools\dev\state\shots (downscaled; 0 = full size)
#   .\cb.ps1 log [-Tail 40] [-Pattern x]         BepInEx log
#   .\cb.ps1 stop                                quit, restore display registry values and save files
#   -Id 2 on any action addresses a second instance beside the first (own command folder, window, log and sandbox).
param(
    [Parameter(Position = 0)][ValidateSet('start', 'stop', 'cmd', 'shot', 'log', 'status')][string]$Action = 'status',
    [Parameter(Position = 1)][string]$Arg = '',
    [int]$Monitor = -1,
    [int]$Width = 1280,
    [int]$Height = 720,
    [int]$Fps = 30,
    [switch]$Stamp,
    [switch]$AllowSave,
    [switch]$Sandbox,
    [switch]$ResetSandbox,
    [int]$Tail = 40,
    [string]$Pattern = '',
    [int]$TimeoutSec = 20,
    [int]$ShotWidth = 1100,
    [int]$Id = 1
)
$ErrorActionPreference = 'Stop'
$Game = 'C:\Program Files (x86)\Steam\steamapps\common\Chained Beasts'
$Exe = Join-Path $Game 'ChainedBeasts.exe'
$AppId = '3569420'
$Tag = if ($Id -gt 1) { "$Id" } else { '' }
$CmdDir = Join-Path $Game "BepInEx\cbdev$Tag"
$State = Join-Path $PSScriptRoot 'state'
$RunFile = Join-Path $State "run$Tag.json"
# The harness copies every BepInEx log line here (CB_DEV_LOG); BepInEx itself keeps five files named by start order.
$BepLog = Join-Path $State "bep$Tag.log"
$SaveDir = Join-Path $env:USERPROFILE 'AppData\LocalLow\Featherweight Games\ChainedBeasts'
$SaveFiles = 'SaveData', 'SaveData.moreplayers', 'SaveDataPrivate', 'Settings', 'bindings.json'
$RegKey = 'HKCU:\Software\Featherweight Games\ChainedBeasts'
New-Item -ItemType Directory -Force $State | Out-Null

Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices; using System.Text;
namespace CbRig {
public static class Native {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct STARTUPINFO {
        public int cb; public string r, desktop, title; public int x, y, xs, ys, xc, yc, fill, flags; public short show, r2; public IntPtr r3, i, o, e; }
    [StructLayout(LayoutKind.Sequential)] struct PROCESS_INFORMATION { public IntPtr hp, ht; public int pid, tid; }
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CreateProcess(string app, StringBuilder cmd, IntPtr pa, IntPtr ta, bool inherit, uint flags, IntPtr env, string dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(int a, int b, bool attach);
    [DllImport("kernel32.dll")] static extern int GetCurrentThreadId();

    // Starts the exe with SW_SHOWNOACTIVATE so its first window does not take focus.
    public static int Start(string exe, string args, string dir) {
        var si = new STARTUPINFO(); si.cb = Marshal.SizeOf(typeof(STARTUPINFO)); si.flags = 1; si.show = 4;
        PROCESS_INFORMATION pi;
        var cmd = new StringBuilder("\"" + exe + "\" " + args);
        if (!CreateProcess(exe, cmd, IntPtr.Zero, IntPtr.Zero, false, 0, IntPtr.Zero, dir, ref si, out pi))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        CloseHandle(pi.hp); CloseHandle(pi.ht); return pi.pid;
    }
    public static int ForegroundPid() { int pid; GetWindowThreadProcessId(GetForegroundWindow(), out pid); return pid; }
    public static bool Refocus(IntPtr h) {
        int pid; int fg = GetWindowThreadProcessId(GetForegroundWindow(), out pid); int me = GetCurrentThreadId();
        AttachThreadInput(me, fg, true); bool ok = SetForegroundWindow(h); AttachThreadInput(me, fg, false); return ok;
    }
}}
'@

function Get-Run { if (Test-Path $RunFile) { Get-Content $RunFile -Raw | ConvertFrom-Json } }
function Get-DevProc {
    $run = Get-Run
    if (-not $run) { return $null }
    Get-Process -Id $run.pid -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -eq 'ChainedBeasts' }
}
function Send-Cmd([string]$line, [int]$timeout = $TimeoutSec) {
    if (-not (Get-DevProc)) { throw 'dev instance is not running' }
    $id = '{0:x}' -f [DateTime]::UtcNow.Ticks
    $tmp = Join-Path $CmdDir "c-$id.tmp"
    [IO.File]::WriteAllText($tmp, $line)
    Move-Item $tmp (Join-Path $CmdDir "cmd-$id.txt")
    $reply = Join-Path $CmdDir "reply-$id.txt"
    $deadline = (Get-Date).AddSeconds($timeout)
    while (-not (Test-Path $reply)) {
        if ((Get-Date) -ge $deadline) { throw "no reply to '$line' within $timeout s" }
        Start-Sleep -Milliseconds 100
    }
    $text = [IO.File]::ReadAllText($reply); Remove-Item $reply
    $nl = $text.IndexOf("`n")
    if ($nl -lt 0) { $status = $text; $body = '' } else { $status = $text.Substring(0, $nl); $body = $text.Substring($nl + 1) }
    if ($status -ne 'ok') { throw "command failed: $body" }
    $body
}
function Restore-State($run) {
    foreach ($v in $run.registry) {
        if ($null -eq $v.value) { Remove-ItemProperty -Path $RegKey -Name $v.name -ErrorAction SilentlyContinue }
        else { Set-ItemProperty -Path $RegKey -Name $v.name -Value ([int]$v.value) -Type DWord }
    }
    $changed = @()
    foreach ($f in $SaveFiles) {
        $src = Join-Path $run.backup $f
        $live = Join-Path $SaveDir $f
        if (-not (Test-Path $src)) {
            if (Test-Path $live) { $changed += "$f (new)"; Move-Item $live (Join-Path $run.backup "$f.new") -Force }
            continue
        }
        if (-not (Test-Path $live) -or (Get-FileHash $live).Hash -ne (Get-FileHash $src).Hash) { $changed += $f; Copy-Item $src $live -Force }
    }
    if ($changed) { "REAL SAVE CHANGED during the run ($($changed -join ', ')); put back from the backup" } else { 'real save untouched' }
}

switch ($Action) {
    'start' {
        if (Get-DevProc) { throw "dev instance $Id is already running" }
        # A recorded pid counts only while that process is the game and was started when the record says.
        $ours = @(Get-ChildItem $State -Filter 'run*.json' | ForEach-Object {
            $r = Get-Content $_.FullName -Raw | ConvertFrom-Json
            $q = Get-Process -Id $r.pid -ErrorAction SilentlyContinue
            if ($q -and $q.ProcessName -eq 'ChainedBeasts' -and [math]::Abs(($q.StartTime - [datetime]$r.started).TotalSeconds) -lt 120) { $r.pid }
        })
        $other = @(Get-Process ChainedBeasts -ErrorAction SilentlyContinue | Where-Object { $ours -notcontains $_.Id })
        if ($other) { throw 'ChainedBeasts.exe is already running outside the dev rig; not starting a test instance beside it' }
        if ($Id -gt 1 -and -not $ours) { throw 'start instance 1 first' }
        Add-Type -AssemblyName System.Windows.Forms
        $screens = [System.Windows.Forms.Screen]::AllScreens
        $target = $null
        if ($Monitor -ge 1) { $target = $screens | Where-Object { $_.DeviceName -eq "\\.\DISPLAY$Monitor" } }
        if (-not $target) { $target = $screens | Where-Object { -not $_.Primary } | Select-Object -Skip ($Id - 1) -First 1 }
        if (-not $target) { $target = $screens | Where-Object { -not $_.Primary } | Select-Object -First 1 }
        if (-not $target) { $target = $screens[0] }
        $x = $target.Bounds.X + [int](($target.Bounds.Width - $Width) / 2)
        $y = $target.Bounds.Y + [int](($target.Bounds.Height - $Height) / 2)

        $backup = Join-Path $State ('save-backup\' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
        New-Item -ItemType Directory -Force $backup | Out-Null
        foreach ($f in $SaveFiles) { $p = Join-Path $SaveDir $f; if (Test-Path $p) { Copy-Item $p $backup } }
        $screenValues = @{
            'Screenmanager Fullscreen mode_h3630240806'    = 3
            'Screenmanager Resolution Width_h182942802'    = $Width
            'Screenmanager Resolution Height_h2627697771'  = $Height
            'Screenmanager Window Position X_h4088080503'  = $x
            'Screenmanager Window Position Y_h4088080502'  = $y
        }
        # Only the first instance owns the display registry values; a later one inherits what the first set.
        $saved = @()
        if ($Id -eq 1) {
            $props = Get-ItemProperty $RegKey
            $saved = foreach ($n in $screenValues.Keys) { @{ name = $n; value = $props.$n } }
            foreach ($n in $screenValues.Keys) { Set-ItemProperty -Path $RegKey -Name $n -Value ([int]$screenValues[$n]) -Type DWord }
        }

        Get-ChildItem $CmdDir -Filter '*.txt' -ErrorAction SilentlyContinue | Remove-Item
        # Started through WMI: the parent is a service, so Windows gives the game no right to take the foreground.
        $vars = @{}
        Get-ChildItem env: | ForEach-Object { $vars[$_.Name] = $_.Value }
        $vars['CB_DEV'] = '1'
        $vars['CB_DEV_ID'] = $Tag
        $vars['CB_DEV_LOG'] = $BepLog
        Remove-Item $BepLog -ErrorAction SilentlyContinue
        $vars['CB_DEV_WINDOW'] = "$x,$y,$Width,$Height"
        $vars['CB_DEV_FPS'] = "$Fps"
        if ($Stamp) { $vars['CB_DEV_STAMP'] = '1' } else { $vars.Remove('CB_DEV_STAMP') }
        $vars['CB_DEV_NOSAVE'] = if ($AllowSave) { '0' } else { '1' }
        $sand = Join-Path $State "sandbox$Tag"
        if ($Sandbox) {
            if ($ResetSandbox -and (Test-Path $sand)) { Remove-Item $sand -Recurse -Force }
            if (-not (Test-Path $sand)) {
                New-Item -ItemType Directory -Force $sand | Out-Null
                foreach ($f in $SaveFiles) { $p = Join-Path $SaveDir $f; if (Test-Path $p) { Copy-Item $p $sand } }
            }
            $vars['CB_DEV_SAVEDIR'] = $sand
        }
        $vars['SteamAppId'] = $AppId; $vars['SteamGameId'] = $AppId
        $envList = [string[]]($vars.Keys | ForEach-Object { "$_=$($vars[$_])" })
        $startup = New-CimInstance -ClassName Win32_ProcessStartup -ClientOnly -Property @{ ShowWindow = [uint16]4; EnvironmentVariables = $envList }
        $logArg = ''
        if ($Id -gt 1) { $logArg = ' -logFile "' + (Join-Path $State "player$Tag.log") + '"' }
        $before = [CbRig.Native]::GetForegroundWindow()
        $made = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{
            CommandLine = "`"$Exe`" -screen-fullscreen 0 -screen-width $Width -screen-height $Height$logArg"
            CurrentDirectory = $Game; ProcessStartupInformation = $startup }
        if ($made.ReturnValue -ne 0) { throw "Win32_Process.Create failed: $($made.ReturnValue)" }
        $procId = [int]$made.ProcessId
        @{ pid = $procId; backup = $backup; registry = @($saved); started = (Get-Date).ToString('s') } | ConvertTo-Json -Depth 4 | Set-Content $RunFile

        $stolen = 0; $up = $false
        $deadline = (Get-Date).AddSeconds(150)
        while ((Get-Date) -lt $deadline) {
            if (-not (Get-Process -Id $procId -ErrorAction SilentlyContinue)) { throw 'game exited during boot' }
            if ([CbRig.Native]::ForegroundPid() -eq $procId) { $stolen++; [void][CbRig.Native]::Refocus($before) }
            if (-not $up) { try { [void](Send-Cmd 'ping' 1); $up = $true; $settle = (Get-Date).AddSeconds(5) } catch { } }
            elseif ((Get-Date) -ge $settle) { break }
            Start-Sleep -Milliseconds 150
        }
        if (-not $up) { throw "dev harness did not answer within 150 s (see $BepLog, or BepInEx\LogOutput.log if that file is missing)" }
        $guards = [string](Send-Cmd 'guards' 10)
        $stats = $guards -match 'stats=blocked'
        $redirected = $guards -match 'saves=redirected'
        $saves = if ($redirected) { "sandboxed in $sand" } elseif ($Sandbox) { 'blocked (sandbox redirect FAILED)' } elseif ($AllowSave) { 'ALLOWED' } elseif ($guards -match 'saves=blocked') { 'blocked' } else { 'NOT BLOCKED - stop and fix before testing' }
        "started pid $procId on $($target.DeviceName) at $x,$y ${Width}x$Height; focus taken back $stolen time(s); saves $saves; Steam stats $(if ($stats) { 'blocked' } else { 'NOT BLOCKED - stop and fix before testing' })"
    }
    'stop' {
        $run = Get-Run
        if (-not $run) { 'no dev instance recorded'; break }
        $p = Get-DevProc
        if ($p) {
            try { [void](Send-Cmd 'quit' 5) } catch { }
            if (-not $p.WaitForExit(15000)) { Stop-Process -Id $p.Id -Force; 'force-stopped' }
        }
        Start-Sleep -Seconds 1
        $saveState = Restore-State $run
        Remove-Item $RunFile
        "stopped; display registry values restored; $saveState"
    }
    'cmd' { Send-Cmd $Arg }
    'shot' {
        $dir = Join-Path $State 'shots'; New-Item -ItemType Directory -Force $dir | Out-Null
        $name = if ($Arg) { $Arg } else { Get-Date -Format 'HHmmss' }
        $file = Join-Path $dir "$name.png"
        if (Test-Path $file) { Remove-Item $file }
        [void](Send-Cmd "shot $file")
        $deadline = (Get-Date).AddSeconds(10)
        while (-not (Test-Path $file) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 100 }
        Start-Sleep -Milliseconds 300
        if ($ShotWidth -gt 0) {
            Add-Type -AssemblyName System.Drawing
            $src = [System.Drawing.Image]::FromFile($file)
            if ($src.Width -gt $ShotWidth) {
                $h = [int]($src.Height * $ShotWidth / $src.Width)
                $small = New-Object System.Drawing.Bitmap $src, $ShotWidth, $h
                $src.Dispose(); $small.Save($file, [System.Drawing.Imaging.ImageFormat]::Png); $small.Dispose()
            } else { $src.Dispose() }
        }
        $file
    }
    'log' {
        $log = $BepLog
        if ($Pattern) { Select-String -Path $log -Pattern $Pattern | Select-Object -Last $Tail | ForEach-Object { $_.Line } }
        else { Get-Content $log -Tail $Tail }
    }
    'status' {
        $p = Get-DevProc
        if ($p) { "dev instance running, pid $($p.Id)" } else { 'dev instance not running' }
    }
}
