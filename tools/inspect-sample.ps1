<#
.SYNOPSIS
    Runs the window sample, drives its Dear ImGui interface with a real mouse, and saves a screenshot.

.DESCRIPTION
    The engine's evidence about rendering has always been indirect: the GPU names itself, the
    frame time locks to the display refresh, and `VisibleCount` reports how many meshes the
    renderer decided to submit. Every one of those can be true of a frame nobody would want to
    look at.

    This is the direct version. It starts the sample, moves the real cursor onto the editor,
    picks an entity and drags a field of it, captures the window, and prints what the program
    reported. It is run by hand, like the sample itself, because a window cannot be a unit test:
    the platform builds its event loop on the process main thread and a test harness does not
    run there.

    It earned its keep the first time it ran. Two things had been wrong for three increments and
    nothing else in the engine could have said so:

      * Every tone-mapped pixel was magenta, because `bevy_core_pipeline`'s `tonemapping_luts`
        feature was off and the fallback lookup table is one magenta texel.
      * The camera never moved, because writes through an ad-hoc query were not published to
        Bevy's change detection and propagation skips what it thinks has not changed.

    Both are fixed. This is here so the next one is found the same way.

.PARAMETER Out
    Where to save the PNG. Defaults to a file beside this script's working directory.

.PARAMETER Cubes
    How many cubes the sample should spawn.

.PARAMETER NoInput
    Capture the window without touching the panels.

.EXAMPLE
    ./tools/inspect-sample.ps1 -Out shot.png
    Drives the panels and saves a screenshot.

.NOTES
    Build the sample in Release first: `dotnet build dotnet/samples/Abyss.WindowDemo -c Release`.

    A GDI screen capture cannot read some swapchains. If every drawn pixel comes back as pure
    magenta (255, 0, 255) *including the background*, that is the desktop compositor's color key
    and not the renderer â the clear color reads correctly when the capture is honest, so check
    that pixel first.
#>
[CmdletBinding()]
param(
    [string]$Out = "sample.png",
    [int]$Cubes = 1000,

    # Draws a strip of raw triangles as well as the panels: a texture, a clip rectangle and two
    # overlapping quads. Each of those is a claim that is true in a test and can still be wrong on
    # screen, which is the whole reason this script exists.
    [switch]$Paint,

    # Leaves out the Dear ImGui interface the editor is built on, which is drawn otherwise, with the
    # library's own demo window — which is the densest collection of clip rectangles and glyphs available.
    [switch]$NoGui,
    [switch]$NoInput
)

$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

public class AbyssWindow {
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, int x, int y, uint d, IntPtr e);
  // Unicode explicitly: the default marshalling reads a UTF-16 title as ANSI and every title
  // comes back as its first character.
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowTextW(IntPtr h, StringBuilder s, int n);

  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }

  public const uint LEFTDOWN = 0x0002, LEFTUP = 0x0004;

  public static List<IntPtr> ForProcess(uint want) {
    List<IntPtr> found = new List<IntPtr>();
    EnumWindows(delegate(IntPtr h, IntPtr l) {
      uint pid; GetWindowThreadProcessId(h, out pid);
      if (pid == want && IsWindowVisible(h)) found.Add(h);
      return true;
    }, IntPtr.Zero);
    return found;
  }

  public static string Title(IntPtr h) {
    StringBuilder s = new StringBuilder(256);
    GetWindowTextW(h, s, 256);
    return s.ToString();
  }
}
"@

$repoRoot = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $repoRoot 'dotnet/samples/Abyss.WindowDemo/bin/Release/net10.0/Abyss.WindowDemo.exe'

if (-not (Test-Path $exe)) {
    throw "Build the sample first: dotnet build dotnet/samples/Abyss.WindowDemo -c Release"
}

$log = [System.IO.Path]::GetTempFileName()
$process = Start-Process -FilePath $exe -PassThru -RedirectStandardOutput $log `
    -ArgumentList (@("--frames", "0", "--cubes", "$Cubes") +
        $(if ($Paint) { @("--paint") } else { @() }) +
        $(if ($NoGui) { @("--nogui") } else { @() }))

try {
    # The sample's console is a window of the same process, and its title is the path to the
    # executable â which contains the word AbyssEngine. Match the window's own title instead.
    $target = [IntPtr]::Zero
    for ($i = 0; $i -lt 80 -and $target -eq [IntPtr]::Zero; $i++) {
        Start-Sleep -Milliseconds 250
        foreach ($handle in [AbyssWindow]::ForProcess([uint32]$process.Id)) {
            if ([AbyssWindow]::Title($handle) -like '*window demo*') { $target = $handle; break }
        }
    }

    if ($target -eq [IntPtr]::Zero) { throw "the sample never opened a window" }

    [void][AbyssWindow]::SetForegroundWindow($target)
    Start-Sleep -Milliseconds 2000

    $origin = New-Object AbyssWindow+POINT
    [void][AbyssWindow]::ClientToScreen($target, [ref]$origin)

    function Invoke-Click([int]$x, [int]$y) {
        [void][AbyssWindow]::SetCursorPos($origin.X + $x, $origin.Y + $y)
        Start-Sleep -Milliseconds 400
        [AbyssWindow]::mouse_event([AbyssWindow]::LEFTDOWN, 0, 0, 0, [IntPtr]::Zero)
        Start-Sleep -Milliseconds 200
        [AbyssWindow]::mouse_event([AbyssWindow]::LEFTUP, 0, 0, 0, [IntPtr]::Zero)
        Start-Sleep -Milliseconds 400
    }

    function Invoke-Drag([int]$x, [int]$y, [int]$dx) {
        [void][AbyssWindow]::SetCursorPos($origin.X + $x, $origin.Y + $y)
        Start-Sleep -Milliseconds 300
        [AbyssWindow]::mouse_event([AbyssWindow]::LEFTDOWN, 0, 0, 0, [IntPtr]::Zero)
        for ($step = 1; $step -le 10; $step++) {
            [void][AbyssWindow]::SetCursorPos($origin.X + $x + [int]($dx * $step / 10), $origin.Y + $y)
            Start-Sleep -Milliseconds 60
        }
        [AbyssWindow]::mouse_event([AbyssWindow]::LEFTUP, 0, 0, 0, [IntPtr]::Zero)
        Start-Sleep -Milliseconds 400
    }

    if (-not $NoInput -and -not $NoGui) {
        # The interface places itself, so these are read off a screenshot rather than computed.
        # They are client coordinates, and the rows are about twenty-nine pixels apart with a gap
        # between them -- the first attempt at these numbers landed in two of those gaps, which
        # looks exactly like input not arriving at all.
        Invoke-Click 700 201     # the demo's Widgets header: a click reaches the interface
        Invoke-Drag  140 208 120 # the Scene panel's Distance slider: a drag changes a value

        # And a real keyboard, which is the one path a synthetic input snapshot cannot stand in
        # for: the platform decodes the layout, winit reports the character, and the engine
        # carries it across as text rather than as a key.
        Invoke-Click 140 381     # the Scene panel's name field
        [System.Windows.Forms.SendKeys]::SendWait('Abyss')
        Start-Sleep -Milliseconds 600
    }

    $rect = New-Object AbyssWindow+RECT
    [void][AbyssWindow]::GetWindowRect($target, [ref]$rect)
    $width = $rect.Right - $rect.Left
    $height = $rect.Bottom - $rect.Top

    $bitmap = New-Object System.Drawing.Bitmap $width, $height
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.CopyFromScreen($rect.Left, $rect.Top, 0, 0, (New-Object System.Drawing.Size $width, $height))
    $bitmap.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)

    # One pixel of the cleared background, as the check the notes above describe.
    Write-Host ("background pixel: " + $bitmap.GetPixel([int]($width * 0.75), [int]($height * 0.8)).ToString())
    $graphics.Dispose()
    $bitmap.Dispose()

    Write-Host "saved $Out"

    [System.Windows.Forms.SendKeys]::SendWait('{ESC}')
    Start-Sleep -Milliseconds 2000
}
finally {
    if (-not $process.HasExited) { $process.Kill() }
    Write-Host '--- what the sample reported ---'
    Get-Content $log | Select-Object -Last 8
    Remove-Item $log -ErrorAction SilentlyContinue
}
