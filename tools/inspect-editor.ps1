<#
.SYNOPSIS
    Runs the editor on a game, drives its panels with the real mouse and keyboard, and saves screenshots.

.DESCRIPTION
    A window cannot be a unit test, and the two bugs this project has shipped into the editor were
    both invisible to every test in the suite: a renderer that reported itself perfectly while
    showing nothing, and a value box that could not be typed into. Both were found by looking.

    This is the repeatable version of looking. It opens dotnet/samples/Abyss.CubeGrid, a light, a
    camera and a grid of four hundred cubes. It folds a row, selects one a level down (whose
    highlight should be the width of the panel), searches four hundred entities by
    what they carry and then by name, selects the one it found, drags a number in the inspector,
    picks its color darker in the picker its swatch opens and takes it back with Ctrl+Z and again
    with Escape, makes a cube's HDR emission glow red and two stops brighter and puts it back,
    opens a folder from the project browser's tree and another by double-clicking its icon, picks a
    file, searches every folder by type, drags a file onto it from a window of its own
    (tools/drag-file.ps1) and puts one in its folder behind its back, turns the icons into a list,
    deletes the grid of four hundred cubes and puts it back to the pixel, saves the scene to a file
    and opens it again, flies the Scene panel's camera with the right button held down -- forward
    on W, turned by the mouse, its speed changed by the wheel and said over the view -- tears the
    Scene panel off into a window of its own and puts it back, tears two more off to check they
    stack by which was clicked last, and closes one and brings it back with Ctrl+5 -- saving a
    screenshot at each step for a person to read. The pointer's shape over a splitter is read back
    from the platform, because a cursor is not in a screenshot.

    **It needs a moment when nobody is using the machine, with VS Code or the editor in front.**
    Windows lets a process take the foreground from another application only if it was started by
    the one in front or injects a keystroke first; the second would type into somebody's browser,
    so this refuses instead.

    **The scene round trip is driven through the platform's own dialogs**, which is the only way to
    check them: they are separate windows belonging to a thread of their own, so a test cannot
    reach them and a screenshot of the editor cannot show them working. What it proves is the part
    that is easy to get wrong -- that the editor keeps running while a modal dialog is up, that the
    path comes back onto the engine's thread, and that what was written can be read.

    **The fold is why this exists in the repository rather than in somebody's scratch directory.**
    Opening or closing a row rebuilds the list the hierarchy is drawing from, so folding one where
    it is clicked throws in the middle of the frame and takes the editor down -- which is what it
    did, in front of somebody, with every test in the suite passing. Every other step here is
    cheap; that one is the point.

    The drag is the one that cannot be checked any other way. A panel reporting its own number back
    to itself would look identical in a screenshot; a translation the whole scene follows is the
    claim, and it is only visible in the picture.

    Nothing is captured unless the editor is genuinely the foreground window, because a screenshot
    of screen coordinates is a screenshot of whatever happens to be on top of them.

    The editor is also minimized and restored, which crashed it: a minimized window has no pixels,
    and a frame of triangles planned against a surface of zero by zero was reported as a malformed
    frame rather than as a window nobody is looking at.

    **Every position here is written down rather than asked for**, so the run only means anything
    against a known arrangement. The saved layout is therefore moved aside for the duration and put
    back afterwards: the editor opens with its default panels, the coordinates below are about
    that, and nobody loses the arrangement they dragged into place. Without this the panels are
    whatever width they were left at and the script types into whichever box happens to be there.

    The import sidecars beside the built assets are removed before the run, for the same reason:
    they are files this script writes, and a run that started from the settings the last one chose
    would be a run that proves nothing.

.PARAMETER Shot
    Where to write the screenshots, as a prefix. Defaults to a timestamped folder under the
    system temporary directory, so a run never overwrites the one it is being compared against.

.PARAMETER Configuration
    Which build of the editor to run. Debug or Release.

.PARAMETER Settle
    How long to wait for the editor to open, in milliseconds. A cold start compiles shaders.

.PARAMETER Game
    Opens this game instead of the cube grid -- its folder, as the editor's --project takes
    it -- and drives the steps that are about a game: its scene saved as it opened, its Rust
    component's field renamed and still holding what the scene held under the old name, the Game
    panel, through the camera its scene brought, a Directional Light made in the hierarchy lighting
    it, taken back and made again, an entity named as it is made and deleted, Orbits deleted with
    what is under it and put back to the pixel, Orbits duplicated with Ctrl+D, the copy dragged
    away and all of it taken back, Orbits copied with Ctrl+C and pasted twice with Ctrl+V over
    itself, one copy dragged away, and pasted under Pyramid 1 with Ctrl+Shift+V, and Pyramid 1 cut
    with Ctrl+X, let go of with Escape, cut again and moved to the top by Ctrl+V where it is in the
    world, all of it taken back, the pick moved with the arrow keys, grown with Shift+Down, and
    Orbits closed with Left and opened with Right, the middle pyramid picked by a click in the Scene
    view and let go of by one on nothing, and picked with a small one by Shift+click, Pyramid 1's Position copied from its name's menu onto Windows'
    clipboard and pasted onto Pyramid 3, and a number put there by this script pasted into a box
    with Ctrl+V, each taken back, a Plane made under the pyramids with a Directional Light and the
    middle pyramid's shadow found on it, F2 on a row, its components in the inspector, the Rust one's
    speed a slider and its radius a tooltip as their attributes say, a number dragged that its plugin that runs always
    answers while it is edited, and the drag taken back with one Ctrl+Z and done again with one
    Ctrl+Y, the same plugin made to panic on every frame and the editor going
    on, its Rust component added from the list, what opening it said in the Logs panel, its score
    (a resource, found in the hierarchy by what it carries) through Play and Stop, which bring the
    Game panel forward and put the score back, how long it has played by Bevy's clock through Play,
    Pause, Step and Stop, and a field added to its C# and another renamed with
    the editor open -- built and loaded when the editor is come back to, the renamed one keeping
    its values, and taken out and named back again with Ctrl+R; the component renamed with its
    file in the Project panel, and back; a model duplicated, copied, cut and pasted there, and its
    two copies picked together with Ctrl+click and deleted after one question; the component taken
    out of the code, kept with its
    values and saved with them, and put back holding them; and last, a panic under the
    editor's own call -- its Rust component added to an entity renamed Doomed -- which poisons the
    world and ends the editor, saying why. The sample game, dotnet/samples/Abyss.Orbit, is what the
    positions are written against, and its Wobble.cs and its Rust's lib.rs are what is changed and
    put back. The game is built before the editor starts, with both panics and the rename in it.

.EXAMPLE
    ./tools/inspect-editor.ps1

.EXAMPLE
    ./tools/inspect-editor.ps1 -Game dotnet/samples/Abyss.Orbit
#>
[CmdletBinding()]
param(
    [string]$Shot,

    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    [int]$Settle = 5000,

    # Open it and photograph it without touching anything.
    [switch]$NoInput,

    # A game to open instead of the cube grid; see .PARAMETER Game.
    [string]$Game
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

# The editor's log is read back as text -- ' WARN ' and ' INFO ' are looked for in it -- and the
# engine's terminal layer colors a line "unless the NO_COLOR environment variable is set"
# (tracing-subscriber 0.3.23, src/fmt/fmt_layer.rs:307-309), which put escape codes where the
# spaces were once a run was started from a shell without it. The editors this starts inherit it.
$env:NO_COLOR = '1'

if (-not $Shot) {
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
    $folder = Join-Path ([System.IO.Path]::GetTempPath()) "abyss-editor-$stamp"
    New-Item -ItemType Directory -Force $folder | Out-Null
    $Shot = Join-Path $folder 'editor'
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $repoRoot "dotnet/src/Abyss.Editor.App/bin/$Configuration/net10.0/AbyssEditor.exe"
if (-not (Test-Path $exe)) { throw "build it first: $exe" }

Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type @"
using System;
using System.Runtime.InteropServices;
using System.Text;

public class AbyssEditorWindow {
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool PostMessageW(IntPtr h, uint msg, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
  [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
  [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint attach, uint to, bool on);
  [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, int x, int y, uint d, IntPtr e);
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, IntPtr extra);
  [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint code, uint type);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowTextW(IntPtr h, StringBuilder s, int n);
  [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int attribute, out RECT r, int size);
  [DllImport("user32.dll")] public static extern IntPtr LoadCursorW(IntPtr instance, IntPtr name);
  [DllImport("user32.dll")] public static extern bool GetCursorInfo(ref CURSORINFO info);
  [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT point);
  [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint flags);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
  [StructLayout(LayoutKind.Sequential)] public struct CURSORINFO { public int Size; public int Flags; public IntPtr Cursor; public POINT Position; }
}
"@

# Counts pixels in a region of a shot, in window space: how many are near a color, and how many
# differ between two shots. LockBits rather than GetPixel, which takes minutes a region from
# PowerShell.
Add-Type -ReferencedAssemblies System.Drawing @"
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
public static class AbyssShotPixels {
  static int[] Rows(Bitmap bitmap, Rectangle area) {
    var data = bitmap.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
    try {
      var pixels = new int[area.Width * area.Height];
      for (int y = 0; y < area.Height; y++) Marshal.Copy(data.Scan0 + y * data.Stride, pixels, y * area.Width, area.Width);
      return pixels;
    } finally { bitmap.UnlockBits(data); }
  }
  public static int Near(string file, int x0, int y0, int x1, int y1, int r, int g, int b, int within) {
    using (var bitmap = new Bitmap(file)) {
      int n = 0;
      foreach (int argb in Rows(bitmap, Rectangle.FromLTRB(x0, y0, x1, y1))) {
        var c = Color.FromArgb(argb);
        if (Math.Abs(c.R - r) <= within && Math.Abs(c.G - g) <= within && Math.Abs(c.B - b) <= within) n++;
      }
      return n;
    }
  }
  // The pixels of an area that are yellow: red and green each at least `by` above blue and near each
  // other, as a light's shape in the Scene view is over its gray-blue, and nothing else drawn there.
  public static int Yellow(string file, int x0, int y0, int x1, int y1, int by) {
    using (var bitmap = new Bitmap(file)) {
      int n = 0;
      foreach (int argb in Rows(bitmap, Rectangle.FromLTRB(x0, y0, x1, y1))) {
        var c = Color.FromArgb(argb);
        if (c.R - c.B >= by && c.G - c.B >= by && Math.Abs(c.R - c.G) <= 30) n++;
      }
      return n;
    }
  }
  // The rows a color makes down an area: each run of lines with the color in it is one row, given
  // as the line in its middle and the furthest left the color is in it, in pairs.
  public static int[] Runs(string file, int x0, int y0, int x1, int y1, int r, int g, int b, int within) {
    using (var bitmap = new Bitmap(file)) {
      var area = Rectangle.FromLTRB(x0, y0, x1, y1);
      int[] pixels = Rows(bitmap, area);
      var found = new System.Collections.Generic.List<int>();
      int start = -1, left = int.MaxValue;
      for (int y = 0; y <= area.Height; y++) {
        int first = -1;
        for (int x = 0; y < area.Height && x < area.Width; x++) {
          var c = Color.FromArgb(pixels[y * area.Width + x]);
          if (Math.Abs(c.R - r) <= within && Math.Abs(c.G - g) <= within && Math.Abs(c.B - b) <= within) { first = x; break; }
        }
        if (first >= 0) {
          if (start < 0) { start = y; left = first; } else { left = Math.Min(left, first); }
        } else if (start >= 0) {
          found.Add(y0 + (start + y - 1) / 2);
          found.Add(x0 + left);
          start = -1;
          left = int.MaxValue;
        }
      }
      return found.ToArray();
    }
  }
  // Where a color is in an area: how many pixels are near it, and the middle of them, across and down.
  public static int[] Center(string file, int x0, int y0, int x1, int y1, int r, int g, int b, int within) {
    using (var bitmap = new Bitmap(file)) {
      var area = Rectangle.FromLTRB(x0, y0, x1, y1);
      int[] pixels = Rows(bitmap, area);
      long n = 0, sx = 0, sy = 0;
      for (int i = 0; i < pixels.Length; i++) {
        var c = Color.FromArgb(pixels[i]);
        if (Math.Abs(c.R - r) <= within && Math.Abs(c.G - g) <= within && Math.Abs(c.B - b) <= within) {
          n++; sx += i % area.Width; sy += i / area.Width;
        }
      }
      return n == 0 ? new[] { 0, 0, 0 } : new[] { (int)n, x0 + (int)(sx / n), y0 + (int)(sy / n) };
    }
  }
  // The smallest box round the pixels of an area near a color, as left, top, right and bottom, and
  // how many there are: where something drawn in that color is. All -1 and 0 for none.
  public static int[] Bounds(string file, int x0, int y0, int x1, int y1, int r, int g, int b, int within) {
    using (var bitmap = new Bitmap(file)) {
      var area = Rectangle.FromLTRB(x0, y0, x1, y1);
      int[] pixels = Rows(bitmap, area);
      int left = -1, top = -1, right = -1, bottom = -1, n = 0;
      for (int i = 0; i < pixels.Length; i++) {
        var c = Color.FromArgb(pixels[i]);
        if (Math.Abs(c.R - r) > within || Math.Abs(c.G - g) > within || Math.Abs(c.B - b) > within) continue;
        int x = x0 + i % area.Width, y = y0 + i / area.Width;
        if (n == 0) { left = right = x; top = bottom = y; }
        left = Math.Min(left, x); right = Math.Max(right, x); top = Math.Min(top, y); bottom = Math.Max(bottom, y);
        n++;
      }
      return new[] { left, top, right, bottom, n };
    }
  }
  public static int Differ(string first, string second, int x0, int y0, int x1, int y1) {
    using (var a = new Bitmap(first)) using (var b = new Bitmap(second)) {
      var area = Rectangle.FromLTRB(x0, y0, x1, y1);
      int[] pa = Rows(a, area), pb = Rows(b, area);
      int n = 0;
      for (int i = 0; i < pa.Length; i++) if (pa[i] != pb[i]) n++;
      return n;
    }
  }
  // The smallest box around every pixel two shots differ on across an area, as left, top, right
  // and bottom, and how many differ: where something that changed is drawn. All -1 and 0 for none.
  public static int[] Box(string first, string second, int x0, int y0, int x1, int y1) {
    using (var a = new Bitmap(first)) using (var b = new Bitmap(second)) {
      var area = Rectangle.FromLTRB(x0, y0, x1, y1);
      int[] pa = Rows(a, area), pb = Rows(b, area);
      int left = -1, top = -1, right = -1, bottom = -1, n = 0;
      for (int i = 0; i < pa.Length; i++) {
        if (pa[i] == pb[i]) continue;
        int x = x0 + i % area.Width, y = y0 + i / area.Width;
        if (n == 0) { left = right = x; top = bottom = y; }
        left = Math.Min(left, x); right = Math.Max(right, x); top = Math.Min(top, y); bottom = Math.Max(bottom, y);
        n++;
      }
      return new[] { left, top, right, bottom, n };
    }
  }
  // The first and last line two shots differ on across an area, and how many pixels differ: where
  // a change is, without knowing beforehand which line it is on. All three -1 and 0 for none.
  public static int[] Band(string first, string second, int x0, int y0, int x1, int y1) {
    using (var a = new Bitmap(first)) using (var b = new Bitmap(second)) {
      var area = Rectangle.FromLTRB(x0, y0, x1, y1);
      int[] pa = Rows(a, area), pb = Rows(b, area);
      int top = -1, bottom = -1, n = 0;
      for (int i = 0; i < pa.Length; i++) {
        if (pa[i] == pb[i]) continue;
        int y = y0 + i / area.Width;
        if (top < 0) top = y;
        bottom = y;
        n++;
      }
      return new[] { top, bottom, n };
    }
  }
}
"@

function Find-EditorWindow([int]$ProcessId, [string]$Title = 'AbyssEngine') {
    $script:found = [IntPtr]::Zero
    $callback = [AbyssEditorWindow+EnumProc] {
        param($handle, $lparam)
        $owner = 0
        [void][AbyssEditorWindow]::GetWindowThreadProcessId($handle, [ref]$owner)
        if ($owner -eq $ProcessId -and [AbyssEditorWindow]::IsWindowVisible($handle)) {
            # Not $title: PowerShell names ignore case, and that one is the parameter.
            $text = New-Object System.Text.StringBuilder 512
            [void][AbyssEditorWindow]::GetWindowTextW($handle, $text, 512)
            # The title, or the open scene before it: "orbit* -- Abyss.Orbit -- AbyssEngine 0.1.0",
            # the engine's version after its name.
            $said = [regex]::Replace($text.ToString(), "(?<=$([regex]::Escape($Title))) \d+(\.\d+)*$", '')
            if ($said -ceq $Title -or $said.EndsWith(" $([char]0x2014) $Title", [System.StringComparison]::Ordinal)) {
                $script:found = $handle; return $false
            }
        }
        return $true
    }
    [void][AbyssEditorWindow]::EnumWindows($callback, [IntPtr]::Zero)
    return $script:found
}

# The whole reason this function exists: a screenshot of screen coordinates is a screenshot of
# whatever is on top of them. Nothing is captured until the editor really is.
#
# Windows keeps the foreground from a process nobody is using for as long as its foreground lock
# lasts after the last input -- 200 s on one machine -- which an editor in front five seconds after
# it starts hits unless the machine has been left for minutes.
# So when VS Code is in front, which is where a run is started from, this joins VS Code's input
# queue for the moment it asks, which the lock allows (AttachThreadInput), and leaves it at once.
# Nothing is typed or clicked, and it is never done to any other application: with anything else in
# front, somebody is using it, and the run fails rather than taking the window from them.
function Assert-Foreground([IntPtr]$Handle) {
    for ($attempt = 0; $attempt -lt 12; $attempt++) {
        $front = [AbyssEditorWindow]::GetForegroundWindow()
        if ($front -eq $Handle) { return }
        [void][AbyssEditorWindow]::ShowWindow($Handle, 6)   # SW_MINIMIZE
        Start-Sleep -Milliseconds 250
        [void][AbyssEditorWindow]::ShowWindow($Handle, 9)   # SW_RESTORE

        $owner = 0
        $thread = [AbyssEditorWindow]::GetWindowThreadProcessId($front, [ref]$owner)
        $name = (Get-Process -Id $owner -ErrorAction SilentlyContinue).ProcessName
        $joined = $name -eq 'Code' -and [AbyssEditorWindow]::AttachThreadInput([AbyssEditorWindow]::GetCurrentThreadId(), $thread, $true)
        try {
            [void][AbyssEditorWindow]::BringWindowToTop($Handle)
            [void][AbyssEditorWindow]::SetForegroundWindow($Handle)
        }
        finally {
            if ($joined) { [void][AbyssEditorWindow]::AttachThreadInput([AbyssEditorWindow]::GetCurrentThreadId(), $thread, $false) }
        }
        Start-Sleep -Milliseconds 500
    }

    throw 'the editor would not come to the foreground; refusing to screenshot something else'
}

# Photographs one window and nothing else. The picture is the window's rectangle, so that a point
# measured off it is a point Invoke-Click can use -- but that rectangle is not all window. On
# Windows 10 it includes an invisible resizing border several pixels wide on three sides, which
# shows whatever is behind, and a window taller than its monitor's work area runs under the
# taskbar. Both are somebody else's pixels, so everything outside the window's visible frame
# (DWMWA_EXTENDED_FRAME_BOUNDS) and its monitor's work area is painted out rather than saved.
function Save-Window([IntPtr]$Handle, [string]$Name) {
    $rect = New-Object AbyssEditorWindow+RECT
    [void][AbyssEditorWindow]::GetWindowRect($Handle, [ref]$rect)
    $frame = New-Object AbyssEditorWindow+RECT
    if ([AbyssEditorWindow]::DwmGetWindowAttribute($Handle, 9, [ref]$frame, 16) -ne 0) { $frame = $rect }
    $width = $rect.Right - $rect.Left
    $height = $rect.Bottom - $rect.Top
    $bitmap = New-Object System.Drawing.Bitmap $width, $height
    $canvas = [System.Drawing.Graphics]::FromImage($bitmap)
    $canvas.CopyFromScreen($rect.Left, $rect.Top, 0, 0, (New-Object System.Drawing.Size $width, $height))

    # Every monitor's work area, not only the one the window is mostly on: a torn-off panel can
    # straddle two, and the half on the other is still the panel.
    $outside = New-Object System.Drawing.Region (New-Object System.Drawing.Rectangle 0, 0, $width, $height)
    foreach ($screen in [System.Windows.Forms.Screen]::AllScreens) {
        $work = $screen.WorkingArea
        $left = [Math]::Max($frame.Left, $work.Left) - $rect.Left
        $top = [Math]::Max($frame.Top, $work.Top) - $rect.Top
        $right = [Math]::Min($frame.Right, $work.Right) - $rect.Left
        $bottom = [Math]::Min($frame.Bottom, $work.Bottom) - $rect.Top
        if ($right -gt $left -and $bottom -gt $top) {
            $outside.Exclude((New-Object System.Drawing.Rectangle $left, $top, ($right - $left), ($bottom - $top)))
        }
    }
    $canvas.FillRegion([System.Drawing.Brushes]::Black, $outside)
    $outside.Dispose()

    $bitmap.Save("$Shot-$Name.png", [System.Drawing.Imaging.ImageFormat]::Png)
    $canvas.Dispose(); $bitmap.Dispose()
    Write-Host "  $Shot-$Name.png"
}

function Save-Shot([IntPtr]$Handle, [string]$Name) {
    Assert-Foreground $Handle
    Save-Window $Handle $Name
}

# The editor's process, once Start-Editor has one. Every click and every keystroke below checks
# against it first.
$script:EditorId = 0

# The exit code a step means the editor to stop with, once one does; Stop-Editor reports any other
# exit as the editor dying.
$script:expectedExit = $null

# The check every click, drag and scroll makes before the button goes down: the point is on a
# monitor, and the window the desktop would deliver it to belongs to the editor. Returns that
# window.
#
# **Why it exists.** The first version checked only that one of the editor's windows was in front.
# A click aimed near the bottom of a panel that hung below the screen was moved onto the screen's
# last row by the platform -- the taskbar -- and went there. In front says nothing about where a
# particular point lands; the desktop's own answer does.
function Assert-EditorAt([int]$X, [int]$Y) {
    $onScreen = $false
    foreach ($screen in [System.Windows.Forms.Screen]::AllScreens) {
        if ($screen.WorkingArea.Contains($X, $Y)) { $onScreen = $true }
    }
    if (-not $onScreen) { throw "refusing to click at $X,$Y`: it is not on any monitor's work area" }

    $point = New-Object AbyssEditorWindow+POINT
    $point.X = $X
    $point.Y = $Y
    $under = [AbyssEditorWindow]::GetAncestor([AbyssEditorWindow]::WindowFromPoint($point), 2)   # GA_ROOT
    $owner = 0
    [void][AbyssEditorWindow]::GetWindowThreadProcessId($under, [ref]$owner)
    if ($owner -ne $script:EditorId -or $script:EditorId -eq 0) {
        throw "refusing to click at $X,$Y`: the window there is not the editor's"
    }

    return $under
}

# The check every keystroke makes: keys go to whatever is in front, so one of the editor's windows
# -- or a dialog it opened, which is its too -- has to be.
function Assert-EditorInFront {
    $owner = 0
    [void][AbyssEditorWindow]::GetWindowThreadProcessId([AbyssEditorWindow]::GetForegroundWindow(), [ref]$owner)
    if ($owner -ne $script:EditorId -or $script:EditorId -eq 0) {
        throw 'refusing to type: none of the editor''s windows is in front'
    }
}

# Typing, through SendKeys, after that check.
function Send-Text([string]$Text) {
    Assert-EditorInFront
    [System.Windows.Forms.SendKeys]::SendWait($Text)

    # A frame's keys reach the interface before its letters, so a key sent at once -- Enter, above
    # all -- could land in the frame of the last letters and be read first, a name given without
    # them. A few frames' wait puts it after them.
    Start-Sleep -Milliseconds 300
}

# A point on a window that the window is actually showing: on a monitor, and not under anything
# else. Below its title bar, so it is not the close button.
function Find-OpenPoint([IntPtr]$Window) {
    $rect = New-Object AbyssEditorWindow+RECT
    [void][AbyssEditorWindow]::GetWindowRect($Window, [ref]$rect)

    for ($y = $rect.Top + 40; $y -lt $rect.Bottom - 10; $y += 20) {
        for ($x = $rect.Left + 20; $x -lt $rect.Right - 20; $x += 20) {
            try {
                if ((Assert-EditorAt $x $y) -eq $Window) { return @($x, $y) }
            }
            catch {
                # Not this point.
            }
        }
    }

    throw 'no part of the window is showing'
}

# The project browser lists whatever is under the asset root, and the interesting files are not
# always the first ones. Scrolling to the end and counting rows up from the bottom is stable
# against another asset being added; counting down from the top is not, and was not.
function Invoke-Scroll([IntPtr]$Handle, [int]$X, [int]$Y, [int]$Notches) {
    $rect = New-Object AbyssEditorWindow+RECT
    [void][AbyssEditorWindow]::GetWindowRect($Handle, [ref]$rect)
    [void](Assert-EditorAt ($rect.Left + $X) ($rect.Top + $Y))
    [void][AbyssEditorWindow]::SetCursorPos(($rect.Left + $X), ($rect.Top + $Y))
    Start-Sleep -Milliseconds 200

    for ($i = 0; $i -lt [Math]::Abs($Notches); $i++) {
        # WHEEL_DELTA as an unsigned parameter: a negative notch is the two's complement of 120.
        $delta = if ($Notches -lt 0) { [uint32]4294967176 } else { [uint32]120 }
        [AbyssEditorWindow]::mouse_event(0x0800, 0, 0, $delta, [IntPtr]::Zero)
        Start-Sleep -Milliseconds 80
    }

    Start-Sleep -Milliseconds 500
}

# Dragging a number is how this editor's fields are meant to be used, so it is how they are tested.
function Invoke-Drag([IntPtr]$Handle, [int]$X, [int]$Y, [int]$By) {
    $rect = New-Object AbyssEditorWindow+RECT
    [void][AbyssEditorWindow]::GetWindowRect($Handle, [ref]$rect)
    [void](Assert-EditorAt ($rect.Left + $X) ($rect.Top + $Y))
    [void][AbyssEditorWindow]::SetCursorPos(($rect.Left + $X), ($rect.Top + $Y))
    Start-Sleep -Milliseconds 300
    [AbyssEditorWindow]::mouse_event(0x0002, 0, 0, 0, [IntPtr]::Zero)   # left down

    for ($step = 1; $step -le 12; $step++) {
        [void][AbyssEditorWindow]::SetCursorPos(($rect.Left + $X + [int]($By * $step / 12)), ($rect.Top + $Y))
        Start-Sleep -Milliseconds 50
    }

    [AbyssEditorWindow]::mouse_event(0x0004, 0, 0, 0, [IntPtr]::Zero)   # left up
    Start-Sleep -Milliseconds 700
}

# Ctrl and a letter, as a keyboard sends them: virtual key *and* scan code, all four at once.
#
# **Not SendKeys**, which is fine for typing and cannot be trusted with a shortcut. It picks the
# key for a letter from the active keyboard layout, and on a layout with no 's' on it -- Russian,
# say -- it falls back to sending the character with no key at all. The engine reports keys by
# where they are on the keyboard (winit's physical key, which comes from the scan code), so the
# Ctrl arrived and the S never did, and Ctrl+S did nothing on one machine and worked on the next.
#
# All four events at once, deliberately: that lands the whole shortcut inside one frame, which is
# the case the editor used to lose -- see GuiInputTests.AShortcutInsideOneFrameKeepsItsModifier.
function Send-Chord([char]$Letter, [switch]$Shift) {
    Assert-EditorInFront
    $control = 0x11
    $shiftKey = 0x10
    $key = [byte][char]::ToUpperInvariant($Letter)
    $controlScan = [byte][AbyssEditorWindow]::MapVirtualKey($control, 0)
    $shiftScan = [byte][AbyssEditorWindow]::MapVirtualKey($shiftKey, 0)
    $keyScan = [byte][AbyssEditorWindow]::MapVirtualKey($key, 0)

    [AbyssEditorWindow]::keybd_event($control, $controlScan, 0, [IntPtr]::Zero)
    if ($Shift) { [AbyssEditorWindow]::keybd_event($shiftKey, $shiftScan, 0, [IntPtr]::Zero) }
    [AbyssEditorWindow]::keybd_event($key, $keyScan, 0, [IntPtr]::Zero)
    [AbyssEditorWindow]::keybd_event($key, $keyScan, 2, [IntPtr]::Zero)
    if ($Shift) { [AbyssEditorWindow]::keybd_event($shiftKey, $shiftScan, 2, [IntPtr]::Zero) }
    [AbyssEditorWindow]::keybd_event($control, $controlScan, 2, [IntPtr]::Zero)
}

# One key with no modifier -- Escape, an arrow -- pressed and let go, as Send-Chord sends a
# shortcut: by virtual key and scan code both, so the engine sees where it is on the keyboard.
#
# An arrow is an extended key and has to say so. Its scan code alone is the number pad's -- the
# up arrow's is the 8's -- and the engine, which goes by the scan code, would read that instead.
function Send-Key([byte]$VirtualKey, [switch]$Extended, [int]$Wait = 600) {
    Assert-EditorInFront
    $scan = [byte][AbyssEditorWindow]::MapVirtualKey($VirtualKey, 0)
    $flags = if ($Extended) { 1 } else { 0 }

    [AbyssEditorWindow]::keybd_event($VirtualKey, $scan, $flags, [IntPtr]::Zero)
    [AbyssEditorWindow]::keybd_event($VirtualKey, $scan, ($flags -bor 2), [IntPtr]::Zero)
    Start-Sleep -Milliseconds $Wait
}

# A key with a modifier held -- Shift, 0x10, and an arrow, say -- as a hand presses one: the modifier
# down a few frames before the key and up after it, as Invoke-ClickWith holds one through a click.
function Send-KeyWith([byte]$Modifier, [byte]$VirtualKey, [switch]$Extended, [int]$Wait = 600) {
    Assert-EditorInFront
    $held = [byte][AbyssEditorWindow]::MapVirtualKey($Modifier, 0)
    [AbyssEditorWindow]::keybd_event($Modifier, $held, 0, [IntPtr]::Zero)
    try {
        Start-Sleep -Milliseconds 150
        Send-Key $VirtualKey -Extended:$Extended -Wait 250
    } finally {
        [AbyssEditorWindow]::keybd_event($Modifier, $held, 2, [IntPtr]::Zero)
    }
    Start-Sleep -Milliseconds $Wait
}

function Invoke-Click([IntPtr]$Handle, [int]$X, [int]$Y, [int]$Wait = 900) {
    $rect = New-Object AbyssEditorWindow+RECT
    [void][AbyssEditorWindow]::GetWindowRect($Handle, [ref]$rect)
    [void](Assert-EditorAt ($rect.Left + $X) ($rect.Top + $Y))
    [void][AbyssEditorWindow]::SetCursorPos(($rect.Left + $X), ($rect.Top + $Y))
    Start-Sleep -Milliseconds 250
    [void](Assert-EditorAt ($rect.Left + $X) ($rect.Top + $Y))
    [AbyssEditorWindow]::mouse_event(0x0002, 0, 0, 0, [IntPtr]::Zero)   # left down
    [AbyssEditorWindow]::mouse_event(0x0004, 0, 0, 0, [IntPtr]::Zero)   # left up
    Start-Sleep -Milliseconds $Wait
}

# A click with a modifier held -- Ctrl, 0x11, or Shift, 0x10 -- as a hand makes one: the key down a
# few frames before the click and up after it, so the editor sees it held when the click lands.
function Invoke-ClickWith([IntPtr]$Handle, [int]$X, [int]$Y, [byte]$VirtualKey, [int]$Wait = 900) {
    Assert-EditorInFront
    $scan = [byte][AbyssEditorWindow]::MapVirtualKey($VirtualKey, 0)
    [AbyssEditorWindow]::keybd_event($VirtualKey, $scan, 0, [IntPtr]::Zero)
    try {
        Start-Sleep -Milliseconds 150
        Invoke-Click $Handle $X $Y 250
    } finally {
        [AbyssEditorWindow]::keybd_event($VirtualKey, $scan, 2, [IntPtr]::Zero)
    }
    Start-Sleep -Milliseconds $Wait
}

# Two clicks at a point, a moment apart, with the checks a click makes: a double-click, which opens
# a folder in the project browser. Well inside the library's double-click time, 0.3 s.
function Invoke-DoubleClick([IntPtr]$Handle, [int]$X, [int]$Y, [int]$Wait = 900) {
    $rect = New-Object AbyssEditorWindow+RECT
    [void][AbyssEditorWindow]::GetWindowRect($Handle, [ref]$rect)
    [void](Assert-EditorAt ($rect.Left + $X) ($rect.Top + $Y))
    [void][AbyssEditorWindow]::SetCursorPos(($rect.Left + $X), ($rect.Top + $Y))
    Start-Sleep -Milliseconds 250
    [void](Assert-EditorAt ($rect.Left + $X) ($rect.Top + $Y))
    [AbyssEditorWindow]::mouse_event(0x0002, 0, 0, 0, [IntPtr]::Zero)   # left down
    [AbyssEditorWindow]::mouse_event(0x0004, 0, 0, 0, [IntPtr]::Zero)   # left up
    Start-Sleep -Milliseconds 80
    [AbyssEditorWindow]::mouse_event(0x0002, 0, 0, 0, [IntPtr]::Zero)
    [AbyssEditorWindow]::mouse_event(0x0004, 0, 0, 0, [IntPtr]::Zero)
    Start-Sleep -Milliseconds $Wait
}

# Files the run puts in the build's asset folder, taken out again in the finally at the end, whether
# or not the steps that remove them got that far.
$script:putInAssets = @()

# A file dragged from outside and let go of over the editor, as a file browser drags one: through
# tools/drag-file.ps1, which drags it from a small window of its own over the editor at From and
# lets go at To, window coordinates both. Photographs the editor as $ShotName while the file is on
# its way, before anything is let go of: the drag's source window is in front then, so the shot is
# taken without the check that the editor is.
#
# **Never from somebody's file browser.** The helper presses only on its own window and lets go
# only where the editor is; see its description. And it is stopped here if anything fails, as every
# probe stops what it starts.
function Invoke-FileDrag([IntPtr]$Handle, [string]$Path, [int]$FromX, [int]$FromY, [int]$ToX, [int]$ToY, [string]$ShotName) {
    $rect = New-Object AbyssEditorWindow+RECT
    [void][AbyssEditorWindow]::GetWindowRect($Handle, [ref]$rect)
    [void](Assert-EditorAt ($rect.Left + $FromX) ($rect.Top + $FromY))
    [void](Assert-EditorAt ($rect.Left + $ToX) ($rect.Top + $ToY))

    $arrived = "$Shot-drag-arrived.txt"
    $release = "$Shot-drag-release.txt"
    $said = "$Shot-drag-said.txt"
    Remove-Item $arrived, $release, $said -ErrorAction SilentlyContinue

    $arguments = @(
        '-NoProfile', '-STA', '-ExecutionPolicy', 'Bypass',
        '-File', "`"$(Join-Path $PSScriptRoot 'drag-file.ps1')`"",
        '-Path', "`"$Path`"",
        '-FromX', ($rect.Left + $FromX), '-FromY', ($rect.Top + $FromY),
        '-ToX', ($rect.Left + $ToX), '-ToY', ($rect.Top + $ToY),
        '-EditorId', $script:EditorId,
        '-Arrived', "`"$arrived`"", '-Release', "`"$release`""
    )
    $helper = Start-Process powershell -PassThru -WindowStyle Hidden -RedirectStandardOutput $said -ArgumentList $arguments

    try {
        $deadline = (Get-Date).AddSeconds(30)
        while (-not (Test-Path $arrived)) {
            if ($helper.HasExited) { throw "the drag ended before it reached the editor: $(Get-Content $said -Raw)" }
            if ((Get-Date) -gt $deadline) { throw 'the drag did not reach the editor within 30 s' }
            Start-Sleep -Milliseconds 100
        }

        Start-Sleep -Milliseconds 800
        Save-Window $Handle $ShotName
        New-Item -ItemType File $release | Out-Null

        if (-not $helper.WaitForExit(20000)) { throw 'the drag did not end within 20 s of being let go' }
    }
    finally {
        if (-not $helper.HasExited) {
            Stop-Process -Id $helper.Id -Force

            # Its left button was pressed and may not have been let go of. Let go of it here, if
            # the pointer is over the editor; anywhere else, the next real click does it.
            $at = [System.Windows.Forms.Cursor]::Position
            try { [void](Assert-EditorAt $at.X $at.Y); [AbyssEditorWindow]::mouse_event(0x0004, 0, 0, 0, [IntPtr]::Zero) } catch { }
        }
    }

    $outcome = (Get-Content $said -Raw).Trim()
    if ($outcome -ne 'dropped on the editor') { throw "the drag did not drop on the editor: $outcome" }
}

# The pointer rested at a point without a click, with the checks a click makes: what shows a
# tooltip, which the library draws only for a pointer that has stopped.
function Invoke-Hover([IntPtr]$Handle, [int]$X, [int]$Y, [int]$Wait = 1500) {
    $rect = New-Object AbyssEditorWindow+RECT
    [void][AbyssEditorWindow]::GetWindowRect($Handle, [ref]$rect)
    [void](Assert-EditorAt ($rect.Left + $X) ($rect.Top + $Y))
    [void][AbyssEditorWindow]::SetCursorPos(($rect.Left + $X), ($rect.Top + $Y))
    Start-Sleep -Milliseconds $Wait
}

# The right button, pressed and let go at a point, with the same checks a left click makes: what
# opens a menu on a section's header in the inspector.
function Invoke-RightClick([IntPtr]$Handle, [int]$X, [int]$Y, [int]$Wait = 700) {
    $rect = New-Object AbyssEditorWindow+RECT
    [void][AbyssEditorWindow]::GetWindowRect($Handle, [ref]$rect)
    [void](Assert-EditorAt ($rect.Left + $X) ($rect.Top + $Y))
    [void][AbyssEditorWindow]::SetCursorPos(($rect.Left + $X), ($rect.Top + $Y))
    Start-Sleep -Milliseconds 250
    [void](Assert-EditorAt ($rect.Left + $X) ($rect.Top + $Y))
    [AbyssEditorWindow]::mouse_event(0x0008, 0, 0, 0, [IntPtr]::Zero)   # right down
    [AbyssEditorWindow]::mouse_event(0x0010, 0, 0, 0, [IntPtr]::Zero)   # right up
    Start-Sleep -Milliseconds $Wait
}

# The right button pressed at a point and held: in the Scene panel's view, the camera flies until
# Stop-Flying lets go. The editor has the mouse while a button is down, so its release goes to the
# editor wherever the pointer is.
function Start-Flying([IntPtr]$Handle, [int]$X, [int]$Y) {
    $rect = New-Object AbyssEditorWindow+RECT
    [void][AbyssEditorWindow]::GetWindowRect($Handle, [ref]$rect)
    [void](Assert-EditorAt ($rect.Left + $X) ($rect.Top + $Y))
    [void][AbyssEditorWindow]::SetCursorPos(($rect.Left + $X), ($rect.Top + $Y))
    Start-Sleep -Milliseconds 250
    [void](Assert-EditorAt ($rect.Left + $X) ($rect.Top + $Y))
    [AbyssEditorWindow]::mouse_event(0x0008, 0, 0, 0, [IntPtr]::Zero)   # right down
    Start-Sleep -Milliseconds 300
}

# The right button let go of, where the pointer is now, which has to be over the editor still.
function Stop-Flying {
    $point = [System.Windows.Forms.Cursor]::Position
    [void](Assert-EditorAt $point.X $point.Y)
    [AbyssEditorWindow]::mouse_event(0x0010, 0, 0, 0, [IntPtr]::Zero)   # right up
    Start-Sleep -Milliseconds 500
}

# A key held down for a while and let go, with the check every keystroke makes: what moves a flying
# camera for as long as it is down. By scan code too, so the engine sees where it is on the keyboard.
function Send-Held([byte]$VirtualKey, [int]$Milliseconds) {
    Assert-EditorInFront
    $scan = [byte][AbyssEditorWindow]::MapVirtualKey($VirtualKey, 0)
    [AbyssEditorWindow]::keybd_event($VirtualKey, $scan, 0, [IntPtr]::Zero)
    Start-Sleep -Milliseconds $Milliseconds
    [AbyssEditorWindow]::keybd_event($VirtualKey, $scan, 2, [IntPtr]::Zero)
    Start-Sleep -Milliseconds 400
}

# The mouse moved by so much, in ten steps, as a hand moves it: relative moves, which reach the
# engine's raw motion, the thing that turns a flying camera. Not past the editor: the point it ends
# at is checked before and after.
function Move-Mouse([int]$Right, [int]$Down) {
    $point = [System.Windows.Forms.Cursor]::Position
    [void](Assert-EditorAt ($point.X + $Right) ($point.Y + $Down))
    for ($i = 0; $i -lt 10; $i++) {
        [AbyssEditorWindow]::mouse_event(0x0001, [int]($Right / 10), [int]($Down / 10), 0, [IntPtr]::Zero)
        Start-Sleep -Milliseconds 20
    }
    Start-Sleep -Milliseconds 400
    $point = [System.Windows.Forms.Cursor]::Position
    [void](Assert-EditorAt $point.X $point.Y)
}

# The wheel rolled where the pointer is, away from the person for a positive number of notches.
function Invoke-Wheel([int]$Notches) {
    $point = [System.Windows.Forms.Cursor]::Position
    [void](Assert-EditorAt $point.X $point.Y)
    for ($i = 0; $i -lt [Math]::Abs($Notches); $i++) {
        $delta = if ($Notches -lt 0) { [uint32]4294967176 } else { [uint32]120 }
        [AbyssEditorWindow]::mouse_event(0x0800, 0, 0, $delta, [IntPtr]::Zero)
        Start-Sleep -Milliseconds 80
    }
    Start-Sleep -Milliseconds 150
}

# Pressed at one point, moved to another in twelve steps with the button held, photographed there
# before letting go if a name is given, and let go: a drag inside the editor, as a hand makes one.
function Invoke-DragTo([IntPtr]$Handle, [int]$X, [int]$Y, [int]$ToX, [int]$ToY, [string]$ShotName = '') {
    $rect = New-Object AbyssEditorWindow+RECT
    [void][AbyssEditorWindow]::GetWindowRect($Handle, [ref]$rect)
    [void](Assert-EditorAt ($rect.Left + $X) ($rect.Top + $Y))
    [void](Assert-EditorAt ($rect.Left + $ToX) ($rect.Top + $ToY))
    [void][AbyssEditorWindow]::SetCursorPos(($rect.Left + $X), ($rect.Top + $Y))
    Start-Sleep -Milliseconds 300
    [AbyssEditorWindow]::mouse_event(0x0002, 0, 0, 0, [IntPtr]::Zero)   # left down

    # A frame or more with the button down where it went down: the editor reads the pointer once a
    # frame, and a move inside the frame of the press would be where it saw the press.
    Start-Sleep -Milliseconds 250

    for ($step = 1; $step -le 12; $step++) {
        [void][AbyssEditorWindow]::SetCursorPos(
            ($rect.Left + $X + [int](($ToX - $X) * $step / 12)),
            ($rect.Top + $Y + [int](($ToY - $Y) * $step / 12)))
        Start-Sleep -Milliseconds 50
    }

    Start-Sleep -Milliseconds 400
    if ($ShotName) { Save-Shot $Handle $ShotName }
    [AbyssEditorWindow]::mouse_event(0x0004, 0, 0, 0, [IntPtr]::Zero)   # left up
    Start-Sleep -Milliseconds 900
}

# Pressed at one point and moved to another with the button held, as Invoke-DragTo drags, Escape
# pressed while it is still held and the pointer moved on, and only then let go: a drag taken back.
function Invoke-DragEscaped([IntPtr]$Handle, [int]$X, [int]$Y, [int]$ToX, [int]$ToY) {
    $rect = New-Object AbyssEditorWindow+RECT
    [void][AbyssEditorWindow]::GetWindowRect($Handle, [ref]$rect)
    [void](Assert-EditorAt ($rect.Left + $X) ($rect.Top + $Y))
    [void](Assert-EditorAt ($rect.Left + $ToX) ($rect.Top + $ToY))
    [void][AbyssEditorWindow]::SetCursorPos(($rect.Left + $X), ($rect.Top + $Y))
    Start-Sleep -Milliseconds 300
    [AbyssEditorWindow]::mouse_event(0x0002, 0, 0, 0, [IntPtr]::Zero)   # left down
    try {
        Start-Sleep -Milliseconds 250
        for ($step = 1; $step -le 12; $step++) {
            [void][AbyssEditorWindow]::SetCursorPos(
                ($rect.Left + $X + [int](($ToX - $X) * $step / 12)),
                ($rect.Top + $Y + [int](($ToY - $Y) * $step / 12)))
            Start-Sleep -Milliseconds 50
        }

        Start-Sleep -Milliseconds 300
        Send-Key 0x1B -Wait 300
        [void][AbyssEditorWindow]::SetCursorPos(($rect.Left + $ToX + 20), ($rect.Top + $ToY))
        Start-Sleep -Milliseconds 300
    } finally {
        [AbyssEditorWindow]::mouse_event(0x0004, 0, 0, 0, [IntPtr]::Zero)   # left up
    }
    Start-Sleep -Milliseconds 900
}

# Folders the run made in the build's asset folder, taken out again in the finally at the end.
$script:madeFolders = @()

# Takes out a folder the run made, putting back first whatever in it the run did not make: a drag
# that went wrong would otherwise take one of the build's own files with it.
function Remove-MadeFolder([string]$Folder) {
    if (-not (Test-Path -LiteralPath $Folder)) { return }
    $parent = Split-Path -Parent $Folder

    foreach ($entry in Get-ChildItem -LiteralPath $Folder -Force) {
        if ($entry.Name -notlike 'drive-*') {
            Move-Item -LiteralPath $entry.FullName (Join-Path $parent $entry.Name) -Force
            Write-Host "  put $($entry.Name) back where it was" -ForegroundColor Yellow
        }
    }

    Remove-Item -LiteralPath $Folder -Recurse -Force
}

# Paths the run deleted through the editor, which the platform put in the Recycle Bin: taken back
# out for good in the finally at the end, so a run leaves the bin as it found it.
$script:putInBin = @()

# Deletes for good what the Recycle Bin holds that was deleted from $Original, and says how many
# there were. Windows keeps each deleted item as two files in the bin's folder for the user: $R...,
# the item, and $I..., which says where it was. Version 2 of $I, Windows 10's: a version, a size and
# a time, eight bytes each, then the path's length in characters and the path in UTF-16.
function Remove-FromRecycleBin([string]$Original) {
    $sid = [System.Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    $bin = Join-Path ([System.IO.Path]::GetPathRoot($Original)) ('$Recycle.Bin\' + $sid)
    $found = 0
    if (-not (Test-Path -LiteralPath $bin)) { return 0 }

    foreach ($info in Get-ChildItem -LiteralPath $bin -Force -Filter '$I*') {
        $bytes = [System.IO.File]::ReadAllBytes($info.FullName)
        if ($bytes.Length -lt 28 -or [BitConverter]::ToInt64($bytes, 0) -ne 2) { continue }
        $length = [BitConverter]::ToInt32($bytes, 24)
        $was = [System.Text.Encoding]::Unicode.GetString($bytes, 28, [Math]::Max(0, $length - 1) * 2)

        if ($was -ieq $Original) {
            $item = Join-Path $bin ('$R' + $info.Name.Substring(2))
            Remove-Item -LiteralPath $item -Force -Recurse -ErrorAction SilentlyContinue
            Remove-Item -LiteralPath $info.FullName -Force
            $found++
        }
    }

    return $found
}

# A panel's own window, photographed with the editor in front. Not through Save-Shot, whose
# foreground check would minimize and restore the panel's window instead of the editor: a torn-off
# panel is owned by the main window, so it is on top whenever the main window is.
function Save-PanelShot([IntPtr]$Owner, [IntPtr]$Panel, [string]$Name) {
    Assert-Foreground $Owner
    Start-Sleep -Milliseconds 300
    Save-Window $Panel $Name
}

# Drags from a point in the window to a point on the desktop, through the points in between.
# Dear ImGui undocks a tab only once it has been pulled past a threshold, and follows it frame by
# frame after that, so a drag that jumped straight to the end would be a click in two places.
function Invoke-Tear([IntPtr]$Handle, [int]$X, [int]$Y, [int]$ToX, [int]$ToY) {
    Assert-Foreground $Handle
    $rect = New-Object AbyssEditorWindow+RECT
    [void][AbyssEditorWindow]::GetWindowRect($Handle, [ref]$rect)
    $fromX = $rect.Left + $X
    $fromY = $rect.Top + $Y

    [void](Assert-EditorAt $fromX $fromY)
    [void][AbyssEditorWindow]::SetCursorPos($fromX, $fromY)
    Start-Sleep -Milliseconds 250
    [AbyssEditorWindow]::mouse_event(0x0002, 0, 0, 0, [IntPtr]::Zero)
    Start-Sleep -Milliseconds 150

    $steps = 60
    for ($step = 1; $step -le $steps; $step++) {
        $atX = [int]($fromX + ($ToX - $fromX) * $step / $steps)
        $atY = [int]($fromY + ($ToY - $fromY) * $step / $steps)
        [void][AbyssEditorWindow]::SetCursorPos($atX, $atY)
        Start-Sleep -Milliseconds 25
    }

    Start-Sleep -Milliseconds 300
    [AbyssEditorWindow]::mouse_event(0x0004, 0, 0, 0, [IntPtr]::Zero)
    Start-Sleep -Milliseconds 1500
}

# Which of the platform's own cursors is showing, by the IDC_ number it was loaded from. A cursor
# is not in a screenshot, so this is the only way to see one.
# Whether the pointer is showing at all, as the platform says: CURSOR_SHOWING in its flags. Asked
# because a screenshot has no pointer in it either way.
function Get-CursorShowing {
    $info = New-Object AbyssEditorWindow+CURSORINFO
    $info.Size = [System.Runtime.InteropServices.Marshal]::SizeOf($info)
    [void][AbyssEditorWindow]::GetCursorInfo([ref]$info)
    return ($info.Flags -band 1) -ne 0
}

function Get-CursorShape {
    $info = New-Object AbyssEditorWindow+CURSORINFO
    $info.Size = [System.Runtime.InteropServices.Marshal]::SizeOf($info)
    [void][AbyssEditorWindow]::GetCursorInfo([ref]$info)
    foreach ($known in @(@(32512, 'arrow'), @(32513, 'text'), @(32644, 'left-right'), @(32645, 'up-down'), @(32642, 'diagonal'))) {
        if ($info.Cursor -eq [AbyssEditorWindow]::LoadCursorW([IntPtr]::Zero, [IntPtr]$known[0])) { return $known[1] }
    }
    return 'something else'
}

# How far the bright core of an icon is from the middle of a button in a shot, across and down: the
# button as its left, top, right and bottom pixels. The icon is the interface's text color.
function Get-IconOffset([string]$File, [int[]]$Button) {
    $icon = [AbyssShotPixels]::Bounds($File, $Button[0], $Button[1], $Button[2] + 1, $Button[3] + 1, 222, 227, 237, 40)
    if ($icon[4] -eq 0) { throw "no icon in the button at $($Button -join ', ') in $File" }
    $across = (($icon[0] + $icon[2]) - ($Button[0] + $Button[2])) / 2
    $down = (($icon[1] + $icon[3]) - ($Button[1] + $Button[3])) / 2
    return @($across, $down)
}

# The editor's own top-level windows, top of the stack first, by title. EnumWindows walks the
# desktop in z-order, which is the whole reason for asking it rather than anything else.
function Get-EditorStack([int]$ProcessId) {
    $script:stack = New-Object System.Collections.Generic.List[string]
    $callback = [AbyssEditorWindow+EnumProc] {
        param($handle, $lparam)
        $owner = 0
        [void][AbyssEditorWindow]::GetWindowThreadProcessId($handle, [ref]$owner)
        if ($owner -eq $ProcessId -and [AbyssEditorWindow]::IsWindowVisible($handle)) {
            $text = New-Object System.Text.StringBuilder 256
            [void][AbyssEditorWindow]::GetWindowTextW($handle, $text, 256)
            if ($text.Length -gt 0) { $script:stack.Add($text.ToString()) }
        }
        return $true
    }
    [void][AbyssEditorWindow]::EnumWindows($callback, [IntPtr]::Zero)
    return , $script:stack.ToArray()
}

# The message box the editor says why it stopped in, once its own windows are gone: titled with the
# engine's name and version alone, where the editor's window says its scene and game before it.
function Find-StoppedBox([int]$ProcessId) {
    $script:box = [IntPtr]::Zero
    $callback = [AbyssEditorWindow+EnumProc] {
        param($handle, $lparam)
        $owner = 0
        [void][AbyssEditorWindow]::GetWindowThreadProcessId($handle, [ref]$owner)
        if ($owner -eq $ProcessId -and [AbyssEditorWindow]::IsWindowVisible($handle)) {
            $text = New-Object System.Text.StringBuilder 256
            [void][AbyssEditorWindow]::GetWindowTextW($handle, $text, 256)
            if ($text.ToString() -match '^AbyssEngine \d') { $script:box = $handle }
        }
        return $true
    }
    [void][AbyssEditorWindow]::EnumWindows($callback, [IntPtr]::Zero)
    return $script:box
}

# How many windows of the editor's are showing, titled or not. A tooltip or popup the library gave a
# window of its own has no title -- the library's name for it is all after '##', which it does not
# show -- so the stack above, which lists windows by title, would never see one.
function Get-EditorWindowCount([int]$ProcessId) {
    $script:count = 0
    $callback = [AbyssEditorWindow+EnumProc] {
        param($handle, $lparam)
        $owner = 0
        [void][AbyssEditorWindow]::GetWindowThreadProcessId($handle, [ref]$owner)
        if ($owner -eq $ProcessId -and [AbyssEditorWindow]::IsWindowVisible($handle)) { $script:count++ }
        return $true
    }
    [void][AbyssEditorWindow]::EnumWindows($callback, [IntPtr]::Zero)
    return $script:count
}

# The editor's showing windows, titled or not, each with its handle and its size in pixels.
function Get-EditorWindowSizes([int]$ProcessId) {
    $script:sizes = New-Object System.Collections.Generic.List[object]
    $callback = [AbyssEditorWindow+EnumProc] {
        param($handle, $lparam)
        $owner = 0
        [void][AbyssEditorWindow]::GetWindowThreadProcessId($handle, [ref]$owner)
        if ($owner -eq $ProcessId -and [AbyssEditorWindow]::IsWindowVisible($handle)) {
            $rect = New-Object AbyssEditorWindow+RECT
            [void][AbyssEditorWindow]::GetWindowRect($handle, [ref]$rect)
            $script:sizes.Add([pscustomobject]@{ Handle = $handle; Width = $rect.Right - $rect.Left; Height = $rect.Bottom - $rect.Top })
        }
        return $true
    }
    [void][AbyssEditorWindow]::EnumWindows($callback, [IntPtr]::Zero)
    return , $script:sizes.ToArray()
}

# A click at a point on the desktop that has to land on one particular window of the editor's -- a
# torn-off panel is a window of its own, so Invoke-Click's window-relative coordinates do not reach
# it. Refused if anything else is at the point, the editor's other windows included.
function Invoke-ClickAt([IntPtr]$Expect, [int]$X, [int]$Y, [int]$Wait = 900) {
    if ((Assert-EditorAt $X $Y) -ne $Expect) {
        throw "refusing to click at $X,$Y`: another of the editor's windows is over the one meant"
    }

    [void][AbyssEditorWindow]::SetCursorPos($X, $Y)
    Start-Sleep -Milliseconds 250
    [AbyssEditorWindow]::mouse_event(0x0002, 0, 0, 0, [IntPtr]::Zero)
    [AbyssEditorWindow]::mouse_event(0x0004, 0, 0, 0, [IntPtr]::Zero)
    Start-Sleep -Milliseconds $Wait
}

function Start-Editor([string]$Tag, [string[]]$Arguments = @(), [string]$Title = 'AbyssEngine') {
    $errors = Join-Path (Split-Path -Parent $Shot) "stderr-$Tag.txt"
    $output = Join-Path (Split-Path -Parent $Shot) "stdout-$Tag.txt"

    # The markers of editors this killed, which would open the next with the crash report over
    # everything. One an editor still running holds open cannot be opened alone, and is left.
    $logs = Join-Path $env:LOCALAPPDATA 'AbyssEngine\Logs'
    if (Test-Path $logs) {
        foreach ($marker in Get-ChildItem $logs -Filter 'editor-*.session') {
            try {
                [System.IO.File]::Open($marker.FullName, 'Open', 'ReadWrite', 'None').Dispose()
                Remove-Item $marker.FullName -ErrorAction SilentlyContinue
            }
            catch [System.IO.IOException] { }
        }
    }

    Write-Host "running $exe ($Tag) $($Arguments -join ' ')"
    if ($Arguments.Count -gt 0) {
        $process = Start-Process $exe -ArgumentList $Arguments -PassThru -RedirectStandardError $errors -RedirectStandardOutput $output
    }
    else {
        $process = Start-Process $exe -PassThru -RedirectStandardError $errors -RedirectStandardOutput $output
    }
    $script:EditorId = $process.Id

    # Held from the start, or the exit code is not there to read when the process has exited:
    # Start-Process opens no handle of its own that keeps it.
    [void]$process.Handle
    Start-Sleep -Milliseconds $Settle

    # A game is built before its window opens, so its window is waited for rather than expected:
    # up to a minute more, which is a build that had nothing to do and a cold start besides.
    $window = Find-EditorWindow $process.Id $Title
    $waited = [System.Diagnostics.Stopwatch]::StartNew()
    while ($window -eq [IntPtr]::Zero -and $waited.Elapsed.TotalSeconds -lt 60 -and -not $process.HasExited) {
        Start-Sleep -Milliseconds 500
        $window = Find-EditorWindow $process.Id $Title
    }

    # Once it is there, as long again as a start is given, for its first frames.
    if ($waited.Elapsed.TotalMilliseconds -gt 500) { Start-Sleep -Milliseconds $Settle }
    if ($window -eq [IntPtr]::Zero) {
        Stop-Tree $process
        throw ("no editor window appeared ($Tag)" +
            $(if ($Arguments -contains '--project') { ': a game is built before its window opens, so build it first, in Release' } else { '' }))
    }

    # Stopped here if it cannot come to the front, because nothing else would stop it: the caller
    # only learns of an editor this returns. One left running would save its layout over the one
    # this script put back.
    try {
        Assert-Foreground $window
    }
    catch {
        $process.Kill()
        throw
    }

    # Into the top left-hand corner of the main monitor's work area, at the size it opened at.
    # Windows opens each new window a little further down and right than the last, so a run could
    # find the window far enough down that the line along its bottom was under the taskbar -- and
    # every position below is written down against the window, so it has to be all on screen.
    $area = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
    [void][AbyssEditorWindow]::SetWindowPos($window, [IntPtr]::Zero, $area.Left, $area.Top, 0, 0, 0x0015)

    Start-Sleep -Milliseconds 1500

    return @{ Process = $process; Window = $window; Errors = $errors }
}

# Add Component under the last section, in the inspector scrolled to its end: a surface's section
# reaches the panel's bottom, since its switches have a row each, and the button is there whether
# or not the section goes past it.
function Open-AddComponent([IntPtr]$Window) {
    Invoke-Scroll $Window 1285 450 -20
    Invoke-Click $Window 1285 795 900
}

# Play, Pause and Step, in the middle of the bar across the top, in window space.
$playAt = @(686, 42)
$pauseAt = @(728, 42)
$stepAt = @(770, 42)

# What is driven in a game, against the sample game's scene: the hierarchy lists its camera, its
# root, the pyramid in the middle and six going round it.
function Invoke-GameSteps([IntPtr]$Window) {
    # What the game's plugin found as it was installed (Edit-OrbitRust): the engine's clock, which
    # it would otherwise have added itself, and the renderer's sub-app, which a plugin that draws
    # sets itself up in. Both are there only because the game's plugins come after the world's
    # window, assets and renderer.
    $found = @(Get-Content $editor.Errors | Where-Object { $_.Contains("orbit found Bevy's clock") })
    if ($found.Count -ne 1) { throw "the game's plugin said what it found $($found.Count) times, not once" }
    Write-Host "  $($found[0])"
    if (-not ($found[0].Contains('clock there') -and $found[0].Contains('RenderApp'))) {
        throw "the game's plugin was installed before what the world was made with: $($found[0])"
    }

    # The sample's scene saved as it opened, before anything is changed: what a load starts
    # a field as is not written, of the game's Rust component and of its C# one alike. The first
    # pyramid's Orbit keeps its radius and speed and not its angle of zero, which is Orbit's own
    # default; its Wobble keeps its height and speed and not its phase of zero; the second's keep
    # both; and the ring they hang from says it is there and nothing more. Orbit's speed is called
    # pace in this build (Edit-OrbitRust), so it is written as pace, holding what the file
    # held as speed; and Orbit is called Orbiting, so the file's Orbit is written as Orbiting.
    $sceneSaved = Join-Path (Split-Path -Parent $Shot) 'game-driven.scene'
    Save-SceneAs $Window $sceneSaved
    $saved = Read-Scene $sceneSaved
    if ($saved['abyssScene'] -ne 9) { throw "the scene was written at version $($saved['abyssScene']), not 9" }

    $byName = @{}
    foreach ($entity in @($saved['entities'])) { $byName[$entity['name']] = $entity }
    if ($byName.Count -ne 9) { throw "the scene was written with $($byName.Count) entities, not 9" }

    $keys = { param($entity, $component) (@($entity['components'][$component].Keys) | Sort-Object) -join ',' }
    $first = & $keys $byName['Pyramid 1'] 'Orbiting'
    $bob = & $keys $byName['Pyramid 1'] 'Wobble'
    $second = & $keys $byName['Pyramid 2'] 'Orbiting'
    $bob2 = & $keys $byName['Pyramid 2'] 'Wobble'
    Write-Host "  Pyramid 1 wrote Orbiting {$first} and Wobble {$bob}; Pyramid 2 Orbiting {$second} and Wobble {$bob2}"
    if ($first -ne 'pace,radius') { throw "Pyramid 1's Orbiting wrote {$first}, not its radius and pace alone" }
    if ($bob -ne 'Height,Speed') { throw "Pyramid 1's Wobble wrote {$bob}, not its height and speed alone" }
    if ($second -ne 'angle,pace,radius') { throw "Pyramid 2's Orbiting wrote {$second}" }
    if ($bob2 -ne 'Height,Phase,Speed') { throw "Pyramid 2's Wobble wrote {$bob2}" }
    foreach ($entity in @($saved['entities'])) {
        if ($entity.ContainsKey('components') -and $entity['components'].ContainsKey('Orbit')) { throw "'$($entity['name'])' wrote Orbit, which is called Orbiting now" }
    }

    $opened = Read-Scene $script:orbitSceneFile
    foreach ($name in 'Pyramid 1', 'Pyramid 2') {
        $then = @(@($opened['entities']) | Where-Object { $_['name'] -eq $name })[0]['components']['Orbit']['speed']
        $now = $byName[$name]['components']['Orbiting']['pace']
        if ($null -eq $then -or [double]$now -ne [double]$then) {
            throw "$name's Orbit held speed $then in the file and Orbiting wrote pace $now"
        }
        Write-Host "  $name's Orbit: speed $then in the file, Orbiting's pace $now written"
    }

    $ring = $byName['Orbits']
    if (@($ring['transform'].Keys).Count -ne 0 -or $ring['visibility'] -ne 'Inherited') {
        throw "the ring wrote more than that it is there: $(@($ring['transform'].Keys) -join ',') / $($ring['visibility'])"
    }
    Write-Host "  $(Assert-NothingStartedWritten $saved) transform fields written, the ring's none"

    $said = @(Get-Content $editor.Errors | Where-Object { $_.Contains(' WARN scene: ') })
    if ($said.Count -ne 0) { throw "the save said: $($said -join ' / ')" }
    Assert-Foreground $Window

    # And the sample's scene opened again, as the run found it. Saving gave every entity the id the
    # file names it by, which the inspector lists, and that moved everything under it, where the
    # steps after this one click.
    Open-OrbitScene $Window 2
    Write-Host '  and opened again as it was found: 9 entities'
    Start-Sleep -Milliseconds 600

    # The Game panel, a tab beside the Scene panel's: the game through the camera its scene brought
    # -- up and back, looking down at where everything goes round -- rather than through the
    # editor's. Ctrl+2 brings it forward, and Ctrl+1 the Scene panel back.
    Send-Chord '2'
    Start-Sleep -Milliseconds 900
    Save-Shot $Window 'game-view'
    Send-Chord '1'
    Start-Sleep -Milliseconds 600

    # A light made in the hierarchy: a right-click on no row, Light, and Directional
    # Light. The sample's scene has none, so the engine's own lit it; the new one is the scene's,
    # last at the top and picked, turned to shine down at a slant and casting shadows, and the
    # engine's stands aside for it, so the Game view changes. Ctrl+Z takes it away and the
    # Game view is as it was to the pixel, the engine's light back; Ctrl+Y makes it again, as
    # another entity, and the Game view is as it was with it to the pixel; Ctrl+Z once more leaves
    # the scene as it was found. Escape does not close a menu here, so each is closed by a choice.
    # The menu opens at the pointer: Cut, Copy, Paste, Paste Special, Rename, Duplicate and Delete,
    # twenty pixels apart from fifteen down, all grayed but what can be pasted; then Select All,
    # Create Empty, 3D Object at 210 down, Light the row below it, and Light's own menu beside it.
    # What is made arrives with its name ready to type over, which takes the keys --
    # Ctrl+2 and Ctrl+Z among them, as in any box being typed in -- so Enter gives it as it is.
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-before-light'
    Invoke-RightClick $Window 100 450 700
    Save-Shot $Window 'game-create-menu'
    Invoke-Hover $Window 150 680 700
    Save-Shot $Window 'game-create-light-menu'
    Invoke-Click $Window 400 680 1200
    Save-Shot $Window 'game-light-naming'
    Send-Key 0x0D 900
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-light-made'
    $newRow = [AbyssShotPixels]::Differ("$Shot-game-before-light.png", "$Shot-game-light-made.png", 8, 300, 290, 316)
    $oldRows = [AbyssShotPixels]::Differ("$Shot-game-before-light.png", "$Shot-game-light-made.png", 8, 166, 290, 299)

    # The light made is marked in the Scene view: picked, its shape is drawn round where
    # it is, in the middle of the view -- a disc and eight rays in the lights' yellow, which nothing
    # else there is. A click on nothing lets go of it, its row and its shape; a click on its icon,
    # over the big pyramid, picks it again before the pyramid behind it, the rows and the shape as
    # they were when it was made.
    Invoke-Click $Window 420 200 900
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-light-let-go'
    Invoke-Click $Window 709 352 900
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-light-clicked'
    $shapeBefore = [AbyssShotPixels]::Yellow("$Shot-game-before-light.png", 296, 109, 1122, 594, 40)
    $shapeMade = [AbyssShotPixels]::Yellow("$Shot-game-light-made.png", 296, 109, 1122, 594, 40)
    $shapeGone = [AbyssShotPixels]::Yellow("$Shot-game-light-let-go.png", 296, 109, 1122, 594, 40)
    $shapeBack = [AbyssShotPixels]::Yellow("$Shot-game-light-clicked.png", 296, 109, 1122, 594, 40)
    $letGoRow = [AbyssShotPixels]::Differ("$Shot-game-light-made.png", "$Shot-game-light-let-go.png", 8, 300, 290, 316)
    $clickedRows = [AbyssShotPixels]::Differ("$Shot-game-light-made.png", "$Shot-game-light-clicked.png", 8, 166, 290, 590)
    Write-Host "  the light's shape: $shapeBefore yellow pixels before it was made, $shapeMade picked, $shapeGone let go, $shapeBack picked by its icon; let go, its row $letGoRow pixels changed; picked by its icon, the rows $clickedRows from made"
    if ($shapeBefore -ne 0) { throw "the Scene view had yellow before the light was made: $shapeBefore pixels" }
    if ($shapeMade -lt 40) { throw "the light made, picked, has no shape drawn: $shapeMade yellow pixels" }
    if ($shapeGone -ne 0) { throw "the light let go of still has its shape drawn: $shapeGone yellow pixels" }
    if ($letGoRow -lt 20) { throw "a click on nothing did not let go of the light: $letGoRow pixels of its row changed" }
    if ($clickedRows -ne 0) { throw "a click on the light's icon did not pick it as it was made: $clickedRows pixels of the rows differ" }
    if ($shapeBack -lt 40) { throw "the light picked by its icon has no shape drawn: $shapeBack yellow pixels" }
    Send-Chord '2'
    Start-Sleep -Milliseconds 900
    Save-Shot $Window 'game-lit'
    Send-Chord 'z'
    Start-Sleep -Milliseconds 900
    Save-Shot $Window 'game-unlit'
    Send-Chord 'y'
    Start-Sleep -Milliseconds 1200
    Save-Shot $Window 'game-relit'
    Send-Chord 'z'
    Start-Sleep -Milliseconds 900
    Send-Chord '1'
    Start-Sleep -Milliseconds 600
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-light-undone'
    $lit = [AbyssShotPixels]::Differ("$Shot-game-view.png", "$Shot-game-lit.png", 300, 80, 1120, 590)
    $unlit = [AbyssShotPixels]::Differ("$Shot-game-view.png", "$Shot-game-unlit.png", 300, 80, 1120, 590)
    $relit = [AbyssShotPixels]::Differ("$Shot-game-lit.png", "$Shot-game-relit.png", 300, 80, 1120, 590)
    $rowsBack = [AbyssShotPixels]::Differ("$Shot-game-before-light.png", "$Shot-game-light-undone.png", 8, 166, 290, 590)
    Write-Host "  a Directional Light made: its row $newRow pixels, the rows above $oldRows; the Game view $lit pixels changed, undone $unlit, made again $relit from made; the rows undone $rowsBack"
    if ($newRow -lt 50) { throw "no row came for the light made: $newRow pixels" }
    if ($oldRows -ne 0) { throw "the rows above the light made changed: $oldRows pixels" }
    if ($lit -lt 5000) { throw "the light made did not light the game: $lit pixels of the Game view changed" }
    if ($unlit -ne 0) { throw "Ctrl+Z did not light the game as it was: $unlit pixels of the Game view differ" }
    if ($relit -ne 0) { throw "Ctrl+Y did not light the game as the light made did: $relit pixels differ" }
    if ($rowsBack -ne 0) { throw "the hierarchy is not as it was after the light was taken back: $rowsBack pixels differ" }

    # An entity named as it is made, and deleted (gaps 112 and 113): Ctrl+Shift+N makes one last at
    # the top with its name ready to type over, as every new entity starts; what is typed and Enter
    # name it, which Ctrl+Z takes back and Ctrl+Y gives again; Delete takes it out of the world and
    # the rows are as they were found; Ctrl+Z brings it back as it was, named and picked, and two
    # more take back the name and the entity, leaving the rows as they were found again.
    Send-Chord 'n' -Shift
    Start-Sleep -Milliseconds 1200
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-naming'
    Send-Text 'Spawner'
    Send-Key 0x0D 900
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-named'
    Send-Chord 'z'
    Start-Sleep -Milliseconds 900
    Save-Shot $Window 'game-name-undone'
    Send-Chord 'y'
    Start-Sleep -Milliseconds 900
    Save-Shot $Window 'game-name-redone'
    Send-Key 0x2E -Extended 1200
    Save-Shot $Window 'game-spawner-deleted'
    Send-Chord 'z'
    Start-Sleep -Milliseconds 1200
    Save-Shot $Window 'game-spawner-back'
    Send-Chord 'z'
    Start-Sleep -Milliseconds 900
    Send-Chord 'z'
    Start-Sleep -Milliseconds 1200
    Save-Shot $Window 'game-spawner-gone'
    $naming = [AbyssShotPixels]::Differ("$Shot-game-light-undone.png", "$Shot-game-naming.png", 8, 300, 290, 316)
    $named = [AbyssShotPixels]::Differ("$Shot-game-naming.png", "$Shot-game-named.png", 8, 300, 290, 316)
    $nameUndone = [AbyssShotPixels]::Differ("$Shot-game-named.png", "$Shot-game-name-undone.png", 8, 300, 290, 316)
    $nameRedone = [AbyssShotPixels]::Differ("$Shot-game-named.png", "$Shot-game-name-redone.png", 8, 166, 290, 590)
    $deleted = [AbyssShotPixels]::Differ("$Shot-game-light-undone.png", "$Shot-game-spawner-deleted.png", 8, 166, 290, 590)
    $back = [AbyssShotPixels]::Differ("$Shot-game-named.png", "$Shot-game-spawner-back.png", 8, 166, 290, 590)
    $gone = [AbyssShotPixels]::Differ("$Shot-game-light-undone.png", "$Shot-game-spawner-gone.png", 8, 166, 290, 590)
    Write-Host "  an entity made with Ctrl+Shift+N: its name ready to type $naming pixels, typed and given $named from that, taken back $nameUndone, given again $nameRedone from given; deleted, the rows as found but $deleted; back $back from named; all of it taken back, the rows as found but $gone"
    if ($naming -lt 50) { throw "Ctrl+Shift+N made no row with a name to type: $naming pixels" }
    if ($named -lt 20) { throw "the name typed and Enter changed nothing on the row: $named pixels" }
    if ($nameUndone -lt 20) { throw "Ctrl+Z did not take the name back: $nameUndone pixels" }
    if ($nameRedone -ne 0) { throw "Ctrl+Y did not give the name again as it was: $nameRedone pixels differ" }
    if ($deleted -ne 0) { throw "Delete did not leave the rows as they were found: $deleted pixels differ" }
    if ($back -ne 0) { throw "Ctrl+Z did not bring the entity deleted back as it was: $back pixels differ" }
    if ($gone -ne 0) { throw "taking all of it back did not leave the rows as they were found: $gone pixels differ" }

    # Orbits deleted, with the six pyramids and the middle under it: the Game view keeps only what is
    # not under it, and Ctrl+Z puts all seven back as they were -- every value kept whole, as Stop
    # keeps them -- so the Game view is as it was to the pixel, and the rows too, Orbits picked.
    Invoke-Click $Window 100 188 900
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-orbits-picked'
    Send-Key 0x2E -Extended 1200
    Send-Chord '2'
    Start-Sleep -Milliseconds 900
    Save-Shot $Window 'game-orbits-deleted'
    Send-Chord 'z'
    Start-Sleep -Milliseconds 1200
    Save-Shot $Window 'game-orbits-back'
    Send-Chord '1'
    Start-Sleep -Milliseconds 600
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-orbits-restored'
    $emptied = [AbyssShotPixels]::Differ("$Shot-game-view.png", "$Shot-game-orbits-deleted.png", 300, 80, 1120, 590)
    $refilled = [AbyssShotPixels]::Differ("$Shot-game-view.png", "$Shot-game-orbits-back.png", 300, 80, 1120, 590)
    $rowsAgain = [AbyssShotPixels]::Differ("$Shot-game-orbits-picked.png", "$Shot-game-orbits-restored.png", 8, 166, 290, 590)
    Write-Host "  Orbits deleted with what is under it: the Game view $emptied pixels changed; Ctrl+Z, and it differs by $refilled, the rows by $rowsAgain"
    if ($emptied -lt 1000) { throw "deleting Orbits left the Game view as it was: $emptied pixels changed" }
    if ($refilled -ne 0) { throw "Ctrl+Z did not put Orbits back as it was: $refilled pixels of the Game view differ" }
    if ($rowsAgain -ne 0) { throw "Ctrl+Z did not put Orbits' rows back as they were: $rowsAgain pixels differ" }

    # Orbits duplicated with Ctrl+D: Orbits (1), a copy of it and the
    # middle and six pyramids under it, right after it among the rows and picked, exactly where it
    # is -- so the Game view is as it was to the pixel -- until the copy's Position X is dragged,
    # and it moves away with all seven. Ctrl+Z takes the drag back, and the Game view is as it was;
    # Ctrl+Z again takes the copy out, and the rows are as they were, Orbits picked again by a
    # click; Ctrl+Y puts the copy back as it was taken, the rows as they were with it to the pixel;
    # and Ctrl+Z leaves the scene as it was found.
    Invoke-Click $Window 100 188 900
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-dup-before'
    Send-Chord 'd'
    Start-Sleep -Milliseconds 1200
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-dup-made'
    Send-Chord '2'
    Start-Sleep -Milliseconds 900
    Save-Shot $Window 'game-dup-view'
    Invoke-Drag $Window 1290 157 70
    Invoke-Hover $Window 1285 450 600
    Save-Shot $Window 'game-dup-moved'
    Send-Chord 'z'
    Start-Sleep -Milliseconds 900
    Save-Shot $Window 'game-dup-unmoved'
    Send-Chord 'z'
    Start-Sleep -Milliseconds 1200
    Send-Chord '1'
    Start-Sleep -Milliseconds 600
    Invoke-Click $Window 100 188 900
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-dup-undone'
    Send-Chord 'y'
    Start-Sleep -Milliseconds 1200
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-dup-redone'
    Send-Chord 'z'
    Start-Sleep -Milliseconds 1200
    Invoke-Click $Window 100 188 900
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-dup-gone'
    $copyRows = [AbyssShotPixels]::Differ("$Shot-game-dup-before.png", "$Shot-game-dup-made.png", 8, 166, 290, 590)
    $underOrbits = [AbyssShotPixels]::Differ("$Shot-game-dup-before.png", "$Shot-game-dup-made.png", 8, 197, 290, 300)
    $overlaid = [AbyssShotPixels]::Differ("$Shot-game-view.png", "$Shot-game-dup-view.png", 300, 80, 1120, 590)
    $movedAway = [AbyssShotPixels]::Differ("$Shot-game-view.png", "$Shot-game-dup-moved.png", 300, 80, 1120, 590)
    $unmoved = [AbyssShotPixels]::Differ("$Shot-game-view.png", "$Shot-game-dup-unmoved.png", 300, 80, 1120, 590)
    $copyUndone = [AbyssShotPixels]::Differ("$Shot-game-dup-before.png", "$Shot-game-dup-undone.png", 8, 166, 290, 590)
    $copyRedone = [AbyssShotPixels]::Differ("$Shot-game-dup-made.png", "$Shot-game-dup-redone.png", 8, 166, 290, 590)
    $copyGone = [AbyssShotPixels]::Differ("$Shot-game-dup-before.png", "$Shot-game-dup-gone.png", 8, 166, 290, 590)
    Write-Host "  Orbits duplicated with Ctrl+D: the rows $copyRows pixels changed, those under Orbits $underOrbits; the Game view $overlaid from as found; the copy dragged, $movedAway; the drag taken back, $unmoved; the copy taken out, the rows differ by $copyUndone; put back, $copyRedone from made; taken out again, $copyGone"
    if ($copyRows -lt 500) { throw "Ctrl+D made no rows for a copy of Orbits: $copyRows pixels changed" }
    if ($underOrbits -ne 0) { throw "the rows under Orbits changed when it was duplicated: $underOrbits pixels" }
    if ($overlaid -ne 0) { throw "the copy of Orbits is not where Orbits is: $overlaid pixels of the Game view differ" }
    if ($movedAway -lt 500) { throw "dragging the copy's Position X did not move it: $movedAway pixels of the Game view changed" }
    if ($unmoved -ne 0) { throw "Ctrl+Z did not take the copy's drag back: $unmoved pixels of the Game view differ" }
    if ($copyUndone -ne 0) { throw "Ctrl+Z did not take the copy of Orbits out: $copyUndone pixels of the rows differ" }
    if ($copyRedone -ne 0) { throw "Ctrl+Y did not put the copy of Orbits back as it was: $copyRedone pixels of the rows differ" }
    if ($copyGone -ne 0) { throw "Ctrl+Z did not leave the rows as they were found: $copyGone pixels differ" }

    # Orbits copied with Ctrl+C and pasted with Ctrl+V: with Main Camera
    # picked, a copy goes last among the entities at the top, where Orbits is in the world -- so the
    # Game view is as it was to the pixel -- as Orbits (1), picked, the rows above it as they were;
    # pasted again, Orbits (2), from what was copied. The second copy's Position X dragged moves it
    # away with the seven under it; three Ctrl+Z, and the Game view and the rows are as they were
    # found.
    Invoke-Click $Window 100 188 900
    Send-Chord 'c'
    Start-Sleep -Milliseconds 700
    Invoke-Click $Window 100 173 900
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-paste-before'
    Send-Chord 'v'
    Start-Sleep -Milliseconds 1200
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-pasted'
    Send-Chord 'v'
    Start-Sleep -Milliseconds 1200
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-pasted-again'
    Send-Chord '2'
    Start-Sleep -Milliseconds 900
    Save-Shot $Window 'game-paste-view'
    Invoke-Drag $Window 1290 157 70
    Invoke-Hover $Window 1285 450 600
    Save-Shot $Window 'game-paste-moved'
    foreach ($undo in 1..3) {
        Send-Chord 'z'
        Start-Sleep -Milliseconds 1000
    }
    Invoke-Hover $Window 1285 450 600
    Save-Shot $Window 'game-paste-undone-view'
    Send-Chord '1'
    Start-Sleep -Milliseconds 600
    Invoke-Click $Window 100 173 900
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-paste-undone'
    $pasteRows = [AbyssShotPixels]::Differ("$Shot-game-paste-before.png", "$Shot-game-pasted.png", 8, 166, 290, 590)
    $pasteAbove = [AbyssShotPixels]::Differ("$Shot-game-paste-before.png", "$Shot-game-pasted.png", 8, 181, 290, 300)
    $pasteAgain = [AbyssShotPixels]::Differ("$Shot-game-pasted.png", "$Shot-game-pasted-again.png", 8, 421, 290, 590)
    $pasteOver = [AbyssShotPixels]::Differ("$Shot-game-view.png", "$Shot-game-paste-view.png", 300, 80, 1120, 590)
    $pasteMoved = [AbyssShotPixels]::Differ("$Shot-game-view.png", "$Shot-game-paste-moved.png", 300, 80, 1120, 590)
    $pasteUndoneView = [AbyssShotPixels]::Differ("$Shot-game-view.png", "$Shot-game-paste-undone-view.png", 300, 80, 1120, 590)
    $pasteUndone = [AbyssShotPixels]::Differ("$Shot-game-paste-before.png", "$Shot-game-paste-undone.png", 8, 166, 290, 590)
    Write-Host "  Orbits copied and pasted at the top: the rows $pasteRows pixels changed, those above the copy $pasteAbove; pasted again, $pasteAgain below the first copy; the Game view $pasteOver from as found; the second copy dragged, $pasteMoved; three Ctrl+Z, the Game view $pasteUndoneView from as found and the rows $pasteUndone"
    if ($pasteRows -lt 500) { throw "Ctrl+V made no rows for a copy of Orbits: $pasteRows pixels changed" }
    if ($pasteAbove -ne 0) { throw "the rows above the copy pasted changed: $pasteAbove pixels" }
    if ($pasteAgain -lt 500) { throw "Ctrl+V a second time made no rows for another copy: $pasteAgain pixels changed" }
    if ($pasteOver -ne 0) { throw "the copies of Orbits are not where Orbits is: $pasteOver pixels of the Game view differ" }
    if ($pasteMoved -lt 500) { throw "dragging the second copy's Position X did not move it: $pasteMoved pixels of the Game view changed" }
    if ($pasteUndoneView -ne 0) { throw "three Ctrl+Z did not leave the Game view as it was found: $pasteUndoneView pixels differ" }
    if ($pasteUndone -ne 0) { throw "three Ctrl+Z did not leave the rows as they were: $pasteUndone pixels differ" }

    # Ctrl+Shift+V pastes what was copied under Pyramid 1, holding the transform Orbits holds: its
    # middle and six pyramids again, around Pyramid 1, and eight rows more below Pyramid 1's, the
    # rows above it as they were. One Ctrl+Z takes them out.
    Invoke-Click $Window 100 218 900
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-child-before'
    Send-Chord 'v' -Shift
    Start-Sleep -Milliseconds 1200
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-child-pasted'
    Send-Chord '2'
    Start-Sleep -Milliseconds 900
    Invoke-Hover $Window 1285 450 600
    Save-Shot $Window 'game-child-view'
    Send-Chord 'z'
    Start-Sleep -Milliseconds 1000
    Invoke-Hover $Window 1285 450 600
    Save-Shot $Window 'game-child-undone-view'
    Send-Chord '1'
    Start-Sleep -Milliseconds 600
    Invoke-Click $Window 100 218 900
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-child-undone'
    $childAbove = [AbyssShotPixels]::Differ("$Shot-game-child-before.png", "$Shot-game-child-pasted.png", 8, 166, 290, 210)
    $childRows = [AbyssShotPixels]::Differ("$Shot-game-child-before.png", "$Shot-game-child-pasted.png", 8, 166, 290, 590)
    $childView = [AbyssShotPixels]::Differ("$Shot-game-view.png", "$Shot-game-child-view.png", 300, 80, 1120, 590)
    $childUndoneView = [AbyssShotPixels]::Differ("$Shot-game-view.png", "$Shot-game-child-undone-view.png", 300, 80, 1120, 590)
    $childUndone = [AbyssShotPixels]::Differ("$Shot-game-child-before.png", "$Shot-game-child-undone.png", 8, 166, 290, 590)
    Write-Host "  pasted under Pyramid 1 with Ctrl+Shift+V: the rows $childRows pixels changed, those above it $childAbove; the Game view $childView; Ctrl+Z, the Game view $childUndoneView from as found and the rows $childUndone"
    if ($childRows -lt 500) { throw "Ctrl+Shift+V made no rows under Pyramid 1: $childRows pixels changed" }
    if ($childAbove -ne 0) { throw "the rows above Pyramid 1 changed: $childAbove pixels" }
    if ($childView -lt 200) { throw "the copy pasted under Pyramid 1 drew nothing: $childView pixels of the Game view changed" }
    if ($childUndoneView -ne 0) { throw "Ctrl+Z did not take the copy under Pyramid 1 out: $childUndoneView pixels of the Game view differ" }
    if ($childUndone -ne 0) { throw "Ctrl+Z did not leave the rows as they were: $childUndone pixels differ" }

    # Pyramid 1 cut with Ctrl+X: its row faint, the mark of what is cut, and nothing else changed;
    # Escape lets go of it, and the rows are as they were. Cut again, and with Main Camera picked,
    # Ctrl+V moves it last among the entities at the top, where it is in the world, so the Game view
    # is as it was but for the rounding of working its transform out against no parent; Ctrl+Z puts
    # it back under Orbits, and the rows are as they were.
    Invoke-Click $Window 100 218 900
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-cut-before'
    Send-Chord 'x'
    Start-Sleep -Milliseconds 700
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-cut'
    Send-Key 0x1B 700
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-cut-escaped'
    Send-Chord 'x'
    Start-Sleep -Milliseconds 700
    Invoke-Click $Window 100 173 900
    Send-Chord 'v'
    Start-Sleep -Milliseconds 1200
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-cut-pasted'
    Send-Chord '2'
    Start-Sleep -Milliseconds 900
    Invoke-Hover $Window 1285 450 600
    Save-Shot $Window 'game-cut-view'
    Send-Chord 'z'
    Start-Sleep -Milliseconds 1000
    Send-Chord '1'
    Start-Sleep -Milliseconds 600
    Invoke-Click $Window 100 218 900
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-cut-undone'
    $cutRow = [AbyssShotPixels]::Differ("$Shot-game-cut-before.png", "$Shot-game-cut.png", 8, 211, 290, 226)
    $cutElsewhere = [AbyssShotPixels]::Differ("$Shot-game-cut-before.png", "$Shot-game-cut.png", 8, 166, 290, 210) +
        [AbyssShotPixels]::Differ("$Shot-game-cut-before.png", "$Shot-game-cut.png", 8, 227, 290, 590)
    $cutEscaped = [AbyssShotPixels]::Differ("$Shot-game-cut-before.png", "$Shot-game-cut-escaped.png", 8, 166, 290, 590)
    $cutMoved = [AbyssShotPixels]::Differ("$Shot-game-cut-before.png", "$Shot-game-cut-pasted.png", 8, 166, 290, 590)
    $cutView = [AbyssShotPixels]::Differ("$Shot-game-view.png", "$Shot-game-cut-view.png", 300, 80, 1120, 590)
    $cutUndone = [AbyssShotPixels]::Differ("$Shot-game-cut-before.png", "$Shot-game-cut-undone.png", 8, 166, 290, 590)
    Write-Host "  Pyramid 1 cut: its row $cutRow pixels changed, the rest $cutElsewhere; Escape, the rows $cutEscaped from before; cut and pasted at the top, the rows $cutMoved changed and the Game view $cutView; Ctrl+Z, the rows $cutUndone"
    if ($cutRow -lt 20) { throw "Ctrl+X did not mark Pyramid 1's row: $cutRow pixels changed" }
    if ($cutElsewhere -ne 0) { throw "Ctrl+X changed rows other than Pyramid 1's: $cutElsewhere pixels" }
    if ($cutEscaped -ne 0) { throw "Escape did not let go of what was cut: $cutEscaped pixels of the rows differ" }
    if ($cutMoved -lt 200) { throw "Ctrl+V did not move Pyramid 1: $cutMoved pixels of the rows changed" }
    if ($cutView -gt 300) { throw "Pyramid 1 did not stay where it was in the world: $cutView pixels of the Game view changed" }
    if ($cutUndone -ne 0) { throw "Ctrl+Z did not put Pyramid 1 back under Orbits: $cutUndone pixels of the rows differ" }

    # Several picked with Ctrl+click and Shift+click: Pyramid 1 clicked, Pyramid 3 added
    # with Ctrl -- its row highlighted and no other changed -- and Main Camera with Shift, which
    # adds it and what is between it and the first picked, Orbits and Middle, and leaves Pyramid 2
    # out. Pyramids 1 and 3 picked again and deleted with one Delete: both gone from the Game view,
    # and one Ctrl+Z puts both back, the Game view and the rows as they were. Dragged together onto
    # Main Camera, both go under it, where they are in the world kept, and one Ctrl+Z puts both
    # back. With Pyramid 1 clicked, so the hierarchy has the keys again, Ctrl+A picks every row, and
    # a click below the last lets go of them.
    Invoke-Click $Window 100 218 900
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-multi-one'
    Invoke-ClickWith $Window 100 248 0x11
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-multi-two'
    Invoke-ClickWith $Window 100 173 0x10
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-multi-range'
    Invoke-Click $Window 100 218 900
    Invoke-ClickWith $Window 100 248 0x11
    Send-Key 0x2E -Extended 1200
    Send-Chord '2'
    Start-Sleep -Milliseconds 900
    Invoke-Hover $Window 1285 450 600
    Save-Shot $Window 'game-multi-deleted-view'
    Send-Chord 'z'
    Start-Sleep -Milliseconds 1200
    Invoke-Hover $Window 1285 450 600
    Save-Shot $Window 'game-multi-back-view'
    Send-Chord '1'
    Start-Sleep -Milliseconds 600
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-multi-back'
    Invoke-DragTo $Window 100 248 100 173
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-multi-dragged'
    Send-Chord '2'
    Start-Sleep -Milliseconds 900
    Invoke-Hover $Window 1285 450 600
    Save-Shot $Window 'game-multi-dragged-view'
    Send-Chord 'z'
    Start-Sleep -Milliseconds 1200
    Invoke-Hover $Window 1285 450 600
    Save-Shot $Window 'game-multi-undragged-view'
    Send-Chord '1'
    Start-Sleep -Milliseconds 600
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-multi-undragged'
    Invoke-Click $Window 100 218 900
    Send-Chord 'a'
    Start-Sleep -Milliseconds 700
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-multi-all'
    Invoke-Click $Window 100 450 900
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-multi-none'
    $addedRow = [AbyssShotPixels]::Differ("$Shot-game-multi-one.png", "$Shot-game-multi-two.png", 8, 241, 290, 255)
    $addedElsewhere = [AbyssShotPixels]::Differ("$Shot-game-multi-one.png", "$Shot-game-multi-two.png", 8, 166, 290, 240) +
        [AbyssShotPixels]::Differ("$Shot-game-multi-one.png", "$Shot-game-multi-two.png", 8, 256, 290, 590)
    $addedPanel = [AbyssShotPixels]::Differ("$Shot-game-multi-one.png", "$Shot-game-multi-two.png", 1130, 80, 1440, 590)
    $rangeAbove = [AbyssShotPixels]::Differ("$Shot-game-multi-two.png", "$Shot-game-multi-range.png", 8, 166, 290, 210)
    $rangeBelow = [AbyssShotPixels]::Differ("$Shot-game-multi-two.png", "$Shot-game-multi-range.png", 8, 211, 290, 590)
    $bothGone = [AbyssShotPixels]::Differ("$Shot-game-view.png", "$Shot-game-multi-deleted-view.png", 300, 80, 1120, 590)
    $bothBackView = [AbyssShotPixels]::Differ("$Shot-game-view.png", "$Shot-game-multi-back-view.png", 300, 80, 1120, 590)
    $bothBack = [AbyssShotPixels]::Differ("$Shot-game-multi-two.png", "$Shot-game-multi-back.png", 8, 166, 290, 590)
    $bothMoved = [AbyssShotPixels]::Differ("$Shot-game-multi-two.png", "$Shot-game-multi-dragged.png", 8, 166, 290, 590)
    $bothMovedView = [AbyssShotPixels]::Differ("$Shot-game-view.png", "$Shot-game-multi-dragged-view.png", 300, 80, 1120, 590)
    $unmovedView = [AbyssShotPixels]::Differ("$Shot-game-view.png", "$Shot-game-multi-undragged-view.png", 300, 80, 1120, 590)
    $unmoved = [AbyssShotPixels]::Differ("$Shot-game-multi-two.png", "$Shot-game-multi-undragged.png", 8, 166, 290, 590)
    $allRows = [AbyssShotPixels]::Differ("$Shot-game-multi-one.png", "$Shot-game-multi-all.png", 8, 166, 290, 590)
    $noneRow = [AbyssShotPixels]::Differ("$Shot-game-multi-one.png", "$Shot-game-multi-none.png", 8, 211, 290, 225)
    $noneElsewhere = [AbyssShotPixels]::Differ("$Shot-game-multi-one.png", "$Shot-game-multi-none.png", 8, 166, 290, 210) +
        [AbyssShotPixels]::Differ("$Shot-game-multi-one.png", "$Shot-game-multi-none.png", 8, 226, 290, 590)
    Write-Host "  Pyramid 3 added with Ctrl: its row $addedRow pixels changed, the others $addedElsewhere, the inspector $addedPanel; Main Camera with Shift: the rows above Pyramid 1 $rangeAbove, the rest $rangeBelow; both pyramids deleted with one Delete, the Game view $bothGone; one Ctrl+Z, $bothBackView from as found and the rows $bothBack; dragged onto Main Camera, the rows $bothMoved and the Game view $bothMovedView; one Ctrl+Z, the Game view $unmovedView and the rows $unmoved; Ctrl+A, the rows $allRows; a click below them, Pyramid 1's row $noneRow and the rest $noneElsewhere"
    if ($addedRow -lt 20) { throw "Ctrl+click did not highlight Pyramid 3's row: $addedRow pixels changed" }
    if ($addedElsewhere -ne 0) { throw "Ctrl+click changed rows other than Pyramid 3's: $addedElsewhere pixels" }
    if ($addedPanel -lt 200) { throw "the inspector did not change for two picked: $addedPanel pixels" }
    if ($rangeAbove -lt 60) { throw "Shift+click did not pick Main Camera, Orbits and Middle: $rangeAbove pixels changed" }
    if ($rangeBelow -ne 0) { throw "Shift+click changed Pyramid 1 to Pyramid 3, or what is below: $rangeBelow pixels" }
    if ($bothGone -lt 500) { throw "Delete did not take both pyramids out of the Game view: $bothGone pixels changed" }
    if ($bothBackView -ne 0) { throw "one Ctrl+Z did not put both pyramids back: $bothBackView pixels of the Game view differ" }
    if ($bothBack -ne 0) { throw "one Ctrl+Z did not leave the rows as they were, both picked: $bothBack pixels differ" }
    if ($bothMoved -lt 200) { throw "dragging both pyramids onto Main Camera did not move them: $bothMoved pixels of the rows changed" }
    if ($bothMovedView -gt 300) { throw "both pyramids did not stay where they were in the world: $bothMovedView pixels of the Game view changed" }
    if ($unmovedView -ne 0) { throw "one Ctrl+Z did not put both pyramids back where they were: $unmovedView pixels of the Game view differ" }
    if ($unmoved -ne 0) { throw "one Ctrl+Z did not put both pyramids' rows back: $unmoved pixels differ" }
    if ($allRows -lt 200) { throw "Ctrl+A did not pick every row: $allRows pixels changed" }
    if ($noneRow -lt 20) { throw "a click below the rows did not let go of what was picked: $noneRow pixels of Pyramid 1's row changed" }
    if ($noneElsewhere -ne 0) { throw "a click below the rows left a row picked: $noneElsewhere pixels differ" }

    # The keys, as the hierarchy answers them: from Pyramid 1, Down picks Pyramid 2 and
    # nothing else; Shift+Down adds Pyramid 3; Up, from Pyramid 3, picks Pyramid 2 alone again, the
    # rows as after Down. Left on Pyramid 2, which has nothing under it, picks Orbits, the row it is
    # under; Left again closes Orbits, and Right opens it, the rows as before. End picks Pyramid 6,
    # the last row, and Home Main Camera, the first.
    Invoke-Click $Window 100 218 900
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-keys-one'
    Send-Key 0x28 -Extended
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-keys-down'
    Send-KeyWith 0x10 0x28 -Extended
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-keys-shift'
    Send-Key 0x26 -Extended
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-keys-up'
    Send-Key 0x25 -Extended
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-keys-parent'
    Send-Key 0x25 -Extended
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-keys-closed'
    Send-Key 0x27 -Extended
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-keys-opened'
    Send-Key 0x23 -Extended
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-keys-end'
    Send-Key 0x24 -Extended
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-keys-home'
    $downLeft = [AbyssShotPixels]::Differ("$Shot-game-keys-one.png", "$Shot-game-keys-down.png", 8, 211, 290, 225)
    $downReached = [AbyssShotPixels]::Differ("$Shot-game-keys-one.png", "$Shot-game-keys-down.png", 8, 226, 290, 240)
    $downElsewhere = [AbyssShotPixels]::Differ("$Shot-game-keys-one.png", "$Shot-game-keys-down.png", 8, 166, 290, 210) +
        [AbyssShotPixels]::Differ("$Shot-game-keys-one.png", "$Shot-game-keys-down.png", 8, 241, 290, 590)
    $shiftAdded = [AbyssShotPixels]::Differ("$Shot-game-keys-down.png", "$Shot-game-keys-shift.png", 8, 241, 290, 255)
    $shiftElsewhere = [AbyssShotPixels]::Differ("$Shot-game-keys-down.png", "$Shot-game-keys-shift.png", 8, 166, 290, 240) +
        [AbyssShotPixels]::Differ("$Shot-game-keys-down.png", "$Shot-game-keys-shift.png", 8, 256, 290, 590)
    $upAgain = [AbyssShotPixels]::Differ("$Shot-game-keys-down.png", "$Shot-game-keys-up.png", 8, 166, 290, 590)
    $parentRow = [AbyssShotPixels]::Differ("$Shot-game-keys-up.png", "$Shot-game-keys-parent.png", 8, 181, 290, 195)
    $parentLeft = [AbyssShotPixels]::Differ("$Shot-game-keys-up.png", "$Shot-game-keys-parent.png", 8, 226, 290, 240)
    $parentElsewhere = [AbyssShotPixels]::Differ("$Shot-game-keys-up.png", "$Shot-game-keys-parent.png", 8, 166, 290, 180) +
        [AbyssShotPixels]::Differ("$Shot-game-keys-up.png", "$Shot-game-keys-parent.png", 8, 196, 290, 225) +
        [AbyssShotPixels]::Differ("$Shot-game-keys-up.png", "$Shot-game-keys-parent.png", 8, 241, 290, 590)
    $closedRows = [AbyssShotPixels]::Differ("$Shot-game-keys-parent.png", "$Shot-game-keys-closed.png", 8, 196, 290, 300)
    $closedAbove = [AbyssShotPixels]::Differ("$Shot-game-keys-parent.png", "$Shot-game-keys-closed.png", 8, 166, 290, 180)
    $opened = [AbyssShotPixels]::Differ("$Shot-game-keys-parent.png", "$Shot-game-keys-opened.png", 8, 166, 290, 590)
    $endRow = [AbyssShotPixels]::Differ("$Shot-game-keys-opened.png", "$Shot-game-keys-end.png", 8, 286, 290, 300)
    $endLeft = [AbyssShotPixels]::Differ("$Shot-game-keys-opened.png", "$Shot-game-keys-end.png", 8, 181, 290, 195)
    $endElsewhere = [AbyssShotPixels]::Differ("$Shot-game-keys-opened.png", "$Shot-game-keys-end.png", 8, 166, 290, 180) +
        [AbyssShotPixels]::Differ("$Shot-game-keys-opened.png", "$Shot-game-keys-end.png", 8, 196, 290, 285) +
        [AbyssShotPixels]::Differ("$Shot-game-keys-opened.png", "$Shot-game-keys-end.png", 8, 301, 290, 590)
    $homeRow = [AbyssShotPixels]::Differ("$Shot-game-keys-end.png", "$Shot-game-keys-home.png", 8, 166, 290, 180)
    $homeElsewhere = [AbyssShotPixels]::Differ("$Shot-game-keys-end.png", "$Shot-game-keys-home.png", 8, 181, 290, 285) +
        [AbyssShotPixels]::Differ("$Shot-game-keys-end.png", "$Shot-game-keys-home.png", 8, 301, 290, 590)
    Write-Host "  Down from Pyramid 1: its row $downLeft pixels changed, Pyramid 2's $downReached, the rest $downElsewhere; Shift+Down, Pyramid 3's row $shiftAdded, the rest $shiftElsewhere; Up, the rows $upAgain from after Down; Left, Orbits' row $parentRow, Pyramid 2's $parentLeft, the rest $parentElsewhere; Left again, the rows below Orbits $closedRows and Main Camera's $closedAbove; Right, the rows $opened from before; End, Pyramid 6's row $endRow, Orbits' $endLeft, the rest $endElsewhere; Home, Main Camera's row $homeRow, the rest but Pyramid 6's $homeElsewhere"
    if ($downLeft -lt 20 -or $downReached -lt 20) { throw "Down did not move the pick from Pyramid 1 to Pyramid 2: $downLeft and $downReached pixels changed" }
    if ($downElsewhere -ne 0) { throw "Down changed rows other than Pyramids 1 and 2: $downElsewhere pixels" }
    if ($shiftAdded -lt 20) { throw "Shift+Down did not add Pyramid 3: $shiftAdded pixels of its row changed" }
    if ($shiftElsewhere -ne 0) { throw "Shift+Down changed rows other than Pyramid 3's: $shiftElsewhere pixels" }
    if ($upAgain -ne 0) { throw "Up from Pyramid 3 did not pick Pyramid 2 alone: $upAgain pixels of the rows differ from after Down" }
    if ($parentRow -lt 20 -or $parentLeft -lt 20) { throw "Left on Pyramid 2 did not pick Orbits: Orbits' row $parentRow and Pyramid 2's $parentLeft pixels changed" }
    if ($parentElsewhere -ne 0) { throw "Left on Pyramid 2 changed other rows: $parentElsewhere pixels" }
    if ($closedRows -lt 300) { throw "Left on Orbits did not close it: $closedRows pixels of the rows below it changed" }
    if ($closedAbove -ne 0) { throw "closing Orbits changed Main Camera's row: $closedAbove pixels" }
    if ($opened -ne 0) { throw "Right did not open Orbits as it was: $opened pixels of the rows differ" }
    if ($endRow -lt 20 -or $endLeft -lt 20) { throw "End did not pick Pyramid 6: its row $endRow and Orbits' $endLeft pixels changed" }
    if ($endElsewhere -ne 0) { throw "End changed rows other than Orbits' and Pyramid 6's: $endElsewhere pixels" }
    if ($homeRow -lt 20) { throw "Home did not pick Main Camera: $homeRow pixels of its row changed" }
    if ($homeElsewhere -ne 0) { throw "Home changed rows other than Main Camera's and Pyramid 6's: $homeElsewhere pixels" }

    # A click in the Scene view picks what is drawn under the pointer: with Main Camera picked by
    # Home, a click on the big pyramid in the middle picks Middle, and its row is highlighted in
    # Main Camera's place; a click on nothing lets go; Shift+click on Middle and then on the pyramid
    # on the left picks both, Middle's row staying as it was. The first click is high on the
    # pyramid: Main Camera's far plane, seen edge on, has its top and bottom dots at its foot, and a
    # dot under the pointer takes the press first.
    Send-Chord '1'
    Start-Sleep -Milliseconds 600
    Invoke-Click $Window 709 346 900
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-scene-picked'
    Invoke-Click $Window 420 200 900
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-scene-none'
    Invoke-ClickWith $Window 709 346 0x10
    Invoke-ClickWith $Window 533 353 0x10
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-scene-shift'
    $pickedFrom = [AbyssShotPixels]::Differ("$Shot-game-keys-home.png", "$Shot-game-scene-picked.png", 8, 166, 290, 180)
    $pickedRow = [AbyssShotPixels]::Differ("$Shot-game-keys-home.png", "$Shot-game-scene-picked.png", 8, 196, 290, 210)
    $pickedElsewhere = [AbyssShotPixels]::Differ("$Shot-game-keys-home.png", "$Shot-game-scene-picked.png", 8, 181, 290, 195) +
        [AbyssShotPixels]::Differ("$Shot-game-keys-home.png", "$Shot-game-scene-picked.png", 8, 211, 290, 590)
    $noneRow = [AbyssShotPixels]::Differ("$Shot-game-scene-picked.png", "$Shot-game-scene-none.png", 8, 196, 290, 210)
    $noneElsewhere = [AbyssShotPixels]::Differ("$Shot-game-scene-picked.png", "$Shot-game-scene-none.png", 8, 166, 290, 195) +
        [AbyssShotPixels]::Differ("$Shot-game-scene-picked.png", "$Shot-game-scene-none.png", 8, 211, 290, 590)
    $shiftMiddle = [AbyssShotPixels]::Differ("$Shot-game-scene-picked.png", "$Shot-game-scene-shift.png", 8, 196, 290, 210)
    $shiftPyramid = [AbyssShotPixels]::Differ("$Shot-game-scene-picked.png", "$Shot-game-scene-shift.png", 8, 211, 290, 300)
    $shiftAbove = [AbyssShotPixels]::Differ("$Shot-game-scene-picked.png", "$Shot-game-scene-shift.png", 8, 166, 290, 195)
    # And what is picked is outlined in orange round the shape it makes: Middle's pyramid, nothing
    # once it is let go of, and both pyramids picked together, more of it. Within 30 of it, as the
    # Move handle drawn on what is picked has a red X arrow, within 50 of it.
    $outlined = [AbyssShotPixels]::Near("$Shot-game-scene-picked.png", 296, 109, 1122, 594, 255, 102, 0, 30)
    $unoutlined = [AbyssShotPixels]::Near("$Shot-game-scene-none.png", 296, 109, 1122, 594, 255, 102, 0, 30)
    $bothOutlined = [AbyssShotPixels]::Near("$Shot-game-scene-shift.png", 296, 109, 1122, 594, 255, 102, 0, 30)
    $outlineAround = [AbyssShotPixels]::Near("$Shot-game-scene-picked.png", 660, 290, 760, 380, 255, 102, 0, 30)
    Write-Host "  A click on the middle pyramid: Main Camera's row $pickedFrom pixels changed, Middle's $pickedRow, the rest $pickedElsewhere; a click on nothing, Middle's row $noneRow and the rest $noneElsewhere; Shift+click on it and a pyramid, Middle's row $shiftMiddle from picked alone, the pyramids' $shiftPyramid, above $shiftAbove; the outline $outlined orange pixels, $outlineAround of them round the middle pyramid, let go $unoutlined, both picked $bothOutlined"
    if ($outlined -lt 60 -or $outlineAround -ne $outlined) { throw "Middle picked is not outlined round its pyramid alone: $outlined orange pixels, $outlineAround round it" }
    if ($unoutlined -ne 0) { throw "what was let go of is still outlined: $unoutlined orange pixels" }
    if ($bothOutlined -le $outlined) { throw "two pyramids picked are not both outlined: $bothOutlined orange pixels against $outlined for one" }
    if ($pickedFrom -lt 20 -or $pickedRow -lt 20) { throw "a click in the Scene view did not pick Middle in Main Camera's place: $pickedFrom and $pickedRow pixels changed" }
    if ($pickedElsewhere -ne 0) { throw "a click in the Scene view changed other rows: $pickedElsewhere pixels" }
    if ($noneRow -lt 20) { throw "a click on nothing in the Scene view did not let go of Middle: $noneRow pixels of its row changed" }
    if ($noneElsewhere -ne 0) { throw "a click on nothing in the Scene view changed other rows: $noneElsewhere pixels" }
    if ($shiftMiddle -ne 0) { throw "Shift+click did not keep Middle picked: $shiftMiddle pixels of its row differ from picked alone" }
    if ($shiftPyramid -lt 20) { throw "Shift+click on a pyramid did not add it: $shiftPyramid pixels of the pyramids' rows changed" }
    if ($shiftAbove -ne 0) { throw "Shift+click changed Main Camera's or Orbits' row: $shiftAbove pixels" }

    # And what the game draws with its gizmos while it is edited. Its Rust, with Bevy's: the sample's
    # orbits' circles in a pale blue, (89,204,255), faint, and seen edge on from here, the six of them
    # one line along the horizon, as strong as one bright one. Its C#, a system of the sample's
    # editor-only plugin, WobbleGizmos, which the editor said it built as the editor's alone: Pyramid
    # 4's bob, a magenta line up through it with a box at each end, (242,115,217), only while it is
    # picked.
    $orbits = [AbyssShotPixels]::Near("$Shot-game-scene-none.png", 296, 109, 1122, 594, 89, 204, 255, 40)
    $bobNone = [AbyssShotPixels]::Near("$Shot-game-scene-none.png", 296, 109, 1122, 594, 242, 115, 217, 30)
    $bobPicked = [AbyssShotPixels]::Near("$Shot-game-scene-shift.png", 296, 109, 1122, 594, 242, 115, 217, 30)
    $editorOnly = Measure-Said "'s C# plugins: OrbitGame, WobbleGizmos (editor only)"
    Write-Host "  the game's gizmos: its orbits' circles $orbits pixels; Pyramid 4's bob $bobNone pixels with nothing picked and $bobPicked with it picked; WobbleGizmos said to be the editor's alone $editorOnly times"
    if ($orbits -lt 300) { throw "the sample's orbits are not drawn while the game is edited: $orbits pixels of them" }
    if ($bobNone -ne 0) { throw "a bob is drawn with nothing picked: $bobNone pixels" }
    if ($bobPicked -lt 20) { throw "Pyramid 4 picked does not have its bob drawn: $bobPicked pixels" }
    if ($editorOnly -lt 1) { throw "the editor did not say it built WobbleGizmos as the editor's alone" }

    # The handles of the Move, Rotate and Scale tools (W, E, R): Middle picked alone, its Move
    # handle at its middle, the X arrow red and going right from it. Dragged sixty pixels
    # along it, Middle moves, its Position X with it in the inspector, and nothing else is picked;
    # one Ctrl+Z puts it back to the pixel. Taken again and let go after Escape, it is back as it
    # was. E draws the Rotate handle and R the Scale handle; the tools' Rotate button draws the
    # Rotate handle as E did, and W the Move handle again, to the pixel.
    Invoke-Click $Window 420 200 900
    Invoke-Click $Window 709 346 900
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-handle-before'
    $arrow = [AbyssShotPixels]::Center("$Shot-game-handle-before.png", 715, 290, 830, 390, 210, 64, 35, 25)
    if ($arrow[0] -lt 20) { throw "Middle picked has no X arrow in the X axis's red right of it: $($arrow[0]) pixels" }
    $arrowX = [int]$arrow[1]
    $arrowY = [int]$arrow[2]
    Invoke-DragTo $Window $arrowX $arrowY ($arrowX + 60) $arrowY
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-handle-moved'
    Send-Chord 'z'
    Start-Sleep -Milliseconds 600
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-handle-undone'
    Invoke-DragEscaped $Window $arrowX $arrowY ($arrowX + 60) $arrowY
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-handle-escaped'
    Send-Key 0x45
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-handle-rotate'
    Send-Key 0x52
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-handle-scale'
    Invoke-Click $Window 346 93 900
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-handle-rotate-button'
    Send-Key 0x57
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-handle-move-again'
    $handleMoved = [AbyssShotPixels]::Differ("$Shot-game-handle-before.png", "$Shot-game-handle-moved.png", 296, 109, 1122, 594)
    $positionMoved = [AbyssShotPixels]::Differ("$Shot-game-handle-before.png", "$Shot-game-handle-moved.png", 1256, 148, 1430, 166)
    $rowsMoved = [AbyssShotPixels]::Differ("$Shot-game-handle-before.png", "$Shot-game-handle-moved.png", 8, 166, 290, 590)
    $handleUndone = [AbyssShotPixels]::Differ("$Shot-game-handle-before.png", "$Shot-game-handle-undone.png", 296, 109, 1122, 594)
    $positionUndone = [AbyssShotPixels]::Differ("$Shot-game-handle-before.png", "$Shot-game-handle-undone.png", 1256, 148, 1430, 166)
    $handleEscaped = [AbyssShotPixels]::Differ("$Shot-game-handle-before.png", "$Shot-game-handle-escaped.png", 296, 109, 1122, 594)
    $positionEscaped = [AbyssShotPixels]::Differ("$Shot-game-handle-before.png", "$Shot-game-handle-escaped.png", 1256, 148, 1430, 166)
    $rotateDrawn = [AbyssShotPixels]::Differ("$Shot-game-handle-before.png", "$Shot-game-handle-rotate.png", 350, 130, 1122, 594)
    $scaleDrawn = [AbyssShotPixels]::Differ("$Shot-game-handle-rotate.png", "$Shot-game-handle-scale.png", 350, 130, 1122, 594)
    $rotateButton = [AbyssShotPixels]::Differ("$Shot-game-handle-rotate.png", "$Shot-game-handle-rotate-button.png", 296, 109, 1122, 594)
    $moveAgain = [AbyssShotPixels]::Differ("$Shot-game-handle-before.png", "$Shot-game-handle-move-again.png", 296, 109, 1122, 594)
    $handleRows = [AbyssShotPixels]::Differ("$Shot-game-handle-before.png", "$Shot-game-handle-move-again.png", 8, 166, 290, 590)
    Write-Host "  Middle's X arrow at $arrowX,$arrowY ($($arrow[0]) red pixels): dragged, the Scene view $handleMoved pixels changed, Position $positionMoved, the rows $rowsMoved; Ctrl+Z, the Scene view $handleUndone from before and Position $positionUndone; dragged and Escape, $handleEscaped and $positionEscaped; E, the view $rotateDrawn from Move; R, $scaleDrawn from Rotate; the Rotate button, $rotateButton from E; W, $moveAgain from before and the rows $handleRows"
    if ($handleMoved -lt 500) { throw "dragging Middle's X arrow did not move it: $handleMoved pixels of the Scene view changed" }
    if ($positionMoved -lt 20) { throw "dragging Middle's X arrow did not change its Position in the inspector: $positionMoved pixels" }
    if ($rowsMoved -ne 0) { throw "dragging the X arrow changed the hierarchy's rows: $rowsMoved pixels" }
    if ($handleUndone -ne 0 -or $positionUndone -ne 0) { throw "Ctrl+Z did not put Middle back: $handleUndone pixels of the Scene view and $positionUndone of Position differ" }
    if ($handleEscaped -ne 0 -or $positionEscaped -ne 0) { throw "Escape did not take the drag back: $handleEscaped pixels of the Scene view and $positionEscaped of Position differ" }
    if ($rotateDrawn -lt 200) { throw "E did not draw the Rotate handle: $rotateDrawn pixels changed" }
    if ($scaleDrawn -lt 200) { throw "R did not draw the Scale handle: $scaleDrawn pixels changed" }
    if ($rotateButton -ne 0) { throw "the tools' Rotate button did not draw what E did: $rotateButton pixels differ" }
    if ($moveAgain -ne 0 -or $handleRows -ne 0) { throw "W did not draw the Move handle as before: $moveAgain pixels of the view and $handleRows of the rows differ" }

    # Several edited together in the inspector: Pyramid 3 alone, then Pyramid 1 clicked
    # and Pyramid 3 added with Ctrl, so Pyramid 3 is drawn with both. Their Position X and Z differ
    # -- 1.8 and -1.716, 0 and 2.935 -- and are dashes, their Y is 0 for both and stays a number,
    # and their names differ, so the name is a dash too. Position X dragged moves both in the Game
    # view and is a number again, both having it, while Z stays a dash; one Ctrl+Z puts both back,
    # the Game view and the row as they were to the pixel.
    Invoke-Click $Window 100 248 900
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-several-alone'
    Invoke-Click $Window 100 218 900
    Invoke-ClickWith $Window 100 248 0x11
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-several-two'
    Send-Chord '2'
    Start-Sleep -Milliseconds 900
    Invoke-Hover $Window 1285 450 600
    Save-Shot $Window 'game-several-view'
    Invoke-Drag $Window 1290 157 70
    Invoke-Hover $Window 1285 450 600
    Save-Shot $Window 'game-several-dragged'
    Send-Chord 'z'
    Start-Sleep -Milliseconds 1200
    Invoke-Hover $Window 1285 450 600
    Save-Shot $Window 'game-several-undone'
    Send-Chord '1'
    Start-Sleep -Milliseconds 600
    $severalName = [AbyssShotPixels]::Differ("$Shot-game-several-alone.png", "$Shot-game-several-two.png", 1165, 86, 1380, 106)
    $severalX = [AbyssShotPixels]::Differ("$Shot-game-several-alone.png", "$Shot-game-several-two.png", 1262, 147, 1306, 167)
    $severalY = [AbyssShotPixels]::Differ("$Shot-game-several-alone.png", "$Shot-game-several-two.png", 1320, 147, 1364, 167)
    $severalZ = [AbyssShotPixels]::Differ("$Shot-game-several-alone.png", "$Shot-game-several-two.png", 1378, 147, 1422, 167)
    $severalMoved = [AbyssShotPixels]::Differ("$Shot-game-several-view.png", "$Shot-game-several-dragged.png", 300, 80, 1120, 590)
    $severalNumber = [AbyssShotPixels]::Differ("$Shot-game-several-two.png", "$Shot-game-several-dragged.png", 1262, 147, 1306, 167)
    $severalStill = [AbyssShotPixels]::Differ("$Shot-game-several-two.png", "$Shot-game-several-dragged.png", 1378, 147, 1422, 167)
    $severalBack = [AbyssShotPixels]::Differ("$Shot-game-several-view.png", "$Shot-game-several-undone.png", 300, 80, 1120, 590)
    $severalRow = [AbyssShotPixels]::Differ("$Shot-game-several-two.png", "$Shot-game-several-undone.png", 1256, 147, 1426, 167)
    Write-Host "  Pyramids 1 and 3 picked, from Pyramid 3 alone: the name $severalName pixels changed, Position X $severalX, Y $severalY, Z $severalZ; X dragged, the Game view $severalMoved, X $severalNumber and Z $severalStill; one Ctrl+Z, the Game view $severalBack and the row $severalRow"
    if ($severalName -lt 10) { throw "the names of two pyramids picked were not a dash: $severalName pixels changed" }
    if ($severalX -lt 10) { throw "Position X, which the pyramids differ in, was not a dash: $severalX pixels changed" }
    if ($severalY -ne 0) { throw "Position Y, which both pyramids hold as 0, changed: $severalY pixels" }
    if ($severalZ -lt 10) { throw "Position Z, which the pyramids differ in, was not a dash: $severalZ pixels changed" }
    if ($severalMoved -lt 500) { throw "dragging Position X with two picked did not move them: $severalMoved pixels of the Game view changed" }
    if ($severalNumber -lt 10) { throw "Position X dragged did not become the number both hold: $severalNumber pixels changed" }
    if ($severalStill -ne 0) { throw "Position Z changed when X was dragged: $severalStill pixels" }
    if ($severalBack -ne 0) { throw "one Ctrl+Z did not put both pyramids back: $severalBack pixels of the Game view differ" }
    if ($severalRow -ne 0) { throw "one Ctrl+Z did not put the Position row back to its dashes: $severalRow pixels differ" }

    # Copied and pasted through the platform's clipboard: Pyramid 1 alone, a right-click
    # on Position's name and Copy, which puts it on Windows' clipboard as Vector3(x,y,z), where this
    # script reads it; Pyramid 3, the same menu's Paste, which moves it onto Pyramid 1 in the Game
    # view, and one Ctrl+Z, which puts it back. Then Position Y's box clicked, which gives it the
    # keyboard: Ctrl+C puts its 0 on the clipboard, and a number this script puts there, as any
    # other program could, is pasted with Ctrl+V and taken back.
    # The menu opens at the pointer, Copy its first item and Paste its second.
    Set-Clipboard -Value 'abyss-drive'
    Invoke-Click $Window 100 218 900
    Invoke-RightClick $Window 1180 157 700
    Save-Shot $Window 'game-clipboard-menu'
    Invoke-Click $Window 1230 177 900
    $copiedRow = Get-Clipboard -Raw
    Invoke-Click $Window 100 248 900
    Send-Chord '2'
    Start-Sleep -Milliseconds 900
    Invoke-Hover $Window 1285 450 600
    Save-Shot $Window 'game-clipboard-view'
    Invoke-RightClick $Window 1180 157 700
    Invoke-Click $Window 1230 198 900
    Invoke-Hover $Window 1285 450 600
    Save-Shot $Window 'game-clipboard-pasted'
    Send-Chord 'z'
    Start-Sleep -Milliseconds 1200
    Invoke-Hover $Window 1285 450 600
    Save-Shot $Window 'game-clipboard-undone'
    Invoke-Click $Window 1342 157 900
    Send-Chord 'c'
    Start-Sleep -Milliseconds 600
    $copiedBox = Get-Clipboard -Raw
    Set-Clipboard -Value '1.5'
    Send-Chord 'v'
    Start-Sleep -Milliseconds 900
    Invoke-Hover $Window 1285 450 600
    Save-Shot $Window 'game-clipboard-raised'
    Send-Chord 'z'
    Start-Sleep -Milliseconds 1200
    Invoke-Hover $Window 1285 450 600
    Save-Shot $Window 'game-clipboard-lowered'
    Send-Chord '1'
    Start-Sleep -Milliseconds 600
    $clipPasted = [AbyssShotPixels]::Differ("$Shot-game-clipboard-view.png", "$Shot-game-clipboard-pasted.png", 300, 80, 1120, 590)
    $clipUndone = [AbyssShotPixels]::Differ("$Shot-game-clipboard-view.png", "$Shot-game-clipboard-undone.png", 300, 80, 1120, 590)
    $clipRaised = [AbyssShotPixels]::Differ("$Shot-game-clipboard-view.png", "$Shot-game-clipboard-raised.png", 300, 80, 1120, 590)
    $clipLowered = [AbyssShotPixels]::Differ("$Shot-game-clipboard-view.png", "$Shot-game-clipboard-lowered.png", 300, 80, 1120, 590)
    Write-Host "  Pyramid 1's Position copied from its name's menu: '$copiedRow'; pasted onto Pyramid 3, the Game view $clipPasted pixels changed, and one Ctrl+Z, $clipUndone from before; Position Y's box, Ctrl+C: '$copiedBox'; 1.5 put on the clipboard and Ctrl+V, the Game view $clipRaised, and Ctrl+Z, $clipLowered"
    if ($copiedRow -notmatch '^Vector3\(-?[0-9.]+(E-?[0-9]+)?,-?[0-9.]+(E-?[0-9]+)?,-?[0-9.]+(E-?[0-9]+)?\)$') { throw "Copy on Position's name did not put a Vector3 on the clipboard: '$copiedRow'" }
    if ($clipPasted -lt 500) { throw "Paste on Pyramid 3's Position did not move it: $clipPasted pixels of the Game view changed" }
    if ($clipUndone -ne 0) { throw "one Ctrl+Z did not take the paste back: $clipUndone pixels of the Game view differ" }
    if ($copiedBox -ne '0') { throw "Ctrl+C on Position Y's box did not copy its 0: '$copiedBox'" }
    if ($clipRaised -lt 500) { throw "Ctrl+V of 1.5 into Position Y did not raise the pyramid: $clipRaised pixels of the Game view changed" }
    if ($clipLowered -ne 0) { throw "one Ctrl+Z did not take the pasted 1.5 back: $clipLowered pixels of the Game view differ" }

    # A plane made in the hierarchy for the light to cast shadows on: a Directional Light
    # made first, casting shadows, and the middle pyramid switched off and on in the Game view,
    # which with nothing under it changes the pixels it covers and hardly any others -- that is
    # where the pyramid is. Then a Plane from the 3D Object menu, ten units square, dragged down to
    # a Position Y of about -1.5 under the pyramids, and the middle pyramid switched off again: now
    # many pixels change outside where it is, which is its shadow on the plane. Ctrl+Z, one for
    # each, leaves the Game view as it was found. The 3D Object menu opens beside its row, its items
    # twenty pixels apart: Cube, Sphere, Capsule, Cylinder, Plane.
    Invoke-RightClick $Window 100 450 700
    Invoke-Hover $Window 150 680 700
    Invoke-Click $Window 400 680 1200
    Send-Key 0x0D 900
    Send-Chord '2'
    Start-Sleep -Milliseconds 900
    Invoke-Hover $Window 1285 450 600
    Save-Shot $Window 'game-sun-lit'
    Invoke-Click $Window 100 203 900
    Invoke-Click $Window 1145 96 900
    Invoke-Hover $Window 1285 450 600
    Save-Shot $Window 'game-sun-no-middle'
    Send-Chord 'z'
    Start-Sleep -Milliseconds 900
    Invoke-RightClick $Window 100 450 700
    Invoke-Hover $Window 150 660 700
    Save-Shot $Window 'game-objects-menu'
    Invoke-Click $Window 400 740 1200
    Send-Key 0x0D 900
    Invoke-Drag $Window 1350 157 -150
    Invoke-Hover $Window 1285 450 600
    Save-Shot $Window 'game-plane'
    Invoke-Click $Window 100 203 900
    Invoke-Click $Window 1145 96 900
    Invoke-Hover $Window 1285 450 600
    Save-Shot $Window 'game-plane-no-middle'
    foreach ($undo in 1..4) {
        Send-Chord 'z'
        Start-Sleep -Milliseconds 900
    }
    Invoke-Hover $Window 1285 450 600
    Save-Shot $Window 'game-plane-undone'
    Send-Chord '1'
    Start-Sleep -Milliseconds 600
    $middle = [AbyssShotPixels]::Box("$Shot-game-sun-lit.png", "$Shot-game-sun-no-middle.png", 300, 80, 1120, 590)
    if ($middle[4] -lt 100) { throw "switching the middle pyramid off changed $($middle[4]) pixels of the Game view: it is not where it was looked for" }
    $inside = @(($middle[0] - 2), ($middle[1] - 2), ($middle[2] + 3), ($middle[3] + 3))
    $withPlane = [AbyssShotPixels]::Differ("$Shot-game-sun-lit.png", "$Shot-game-plane.png", 300, 80, 1120, 590)
    $shadow = [AbyssShotPixels]::Differ("$Shot-game-plane.png", "$Shot-game-plane-no-middle.png", 300, 80, 1120, 590) -
        [AbyssShotPixels]::Differ("$Shot-game-plane.png", "$Shot-game-plane-no-middle.png", $inside[0], $inside[1], $inside[2], $inside[3])
    $noShadow = [AbyssShotPixels]::Differ("$Shot-game-sun-lit.png", "$Shot-game-sun-no-middle.png", 300, 80, 1120, 590) -
        [AbyssShotPixels]::Differ("$Shot-game-sun-lit.png", "$Shot-game-sun-no-middle.png", $inside[0], $inside[1], $inside[2], $inside[3])
    $planeUndone = [AbyssShotPixels]::Differ("$Shot-game-view.png", "$Shot-game-plane-undone.png", 300, 80, 1120, 590)
    Write-Host "  a Plane under the pyramids: the middle pyramid is at ($($middle[0]),$($middle[1]))-($($middle[2]),$($middle[3])); with a Directional Light and no plane, switching it off changes $noShadow pixels outside it; the plane made and dragged to Y -1.5, $withPlane pixels of the Game view changed; switching the pyramid off now changes $shadow pixels outside it, its shadow; all of it taken back, the Game view differs from as found by $planeUndone"
    if ($withPlane -lt 5000) { throw "the plane made changed only $withPlane pixels of the Game view" }
    if ($shadow - $noShadow -lt 200) { throw "the middle pyramid casts no shadow on the plane: $shadow pixels outside it changed, and $noShadow with no plane" }
    if ($planeUndone -ne 0) { throw "taking the plane and the light back did not leave the Game view as it was found: $planeUndone pixels differ" }

    # F2 on Pyramid 1 puts a box where its name is, and Escape takes it away with the name as it was.
    Invoke-Click $Window 100 218 900
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-f2-before'
    Send-Key 0x71 900
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-f2-box'
    Send-Text 'Rock'
    Send-Key 0x1B 900
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-f2-escaped'
    $box = [AbyssShotPixels]::Differ("$Shot-game-f2-before.png", "$Shot-game-f2-box.png", 8, 211, 290, 226)
    $escaped = [AbyssShotPixels]::Differ("$Shot-game-f2-before.png", "$Shot-game-f2-escaped.png", 8, 166, 290, 590)
    Write-Host "  F2 on Pyramid 1: a box where its name is, $box pixels; typed over and Escape, the rows differ by $escaped"
    if ($box -lt 50) { throw "F2 put no box where Pyramid 1's name is: $box pixels" }
    if ($escaped -ne 0) { throw "Escape did not leave Pyramid 1 as it was: $escaped pixels differ" }

    # One of the six: the game's Rust component and its C# one in the inspector, one above the
    # other, and nothing on the C# side declaring the first.
    Invoke-Click $Window 100 218 900
    Save-Shot $Window 'game-pyramid'

    # The Rust component's fields say how they are shown, as the C# one's do: Orbit's
    # speed has a range, so it is a slider, whose grab is drawn in its row and in no other of
    # Orbit's; and its radius has a tooltip, which shows while the pointer rests on its name.
    # Measured by pixels in window space: the grab is the style's SliderGrab, (56,97,153).
    $pyramid = "$Shot-game-pyramid.png"
    $grab = [AbyssShotPixels]::Near($pyramid, 1256, 428, 1440, 447, 56, 97, 153, 12)
    $elsewhere = [AbyssShotPixels]::Near($pyramid, 1256, 400, 1440, 419, 56, 97, 153, 12) +
        [AbyssShotPixels]::Near($pyramid, 1256, 456, 1440, 475, 56, 97, 153, 12)
    if ($grab -lt 20 -or $elsewhere -ne 0) {
        throw "Orbit's speed is not the only slider in Orbit: $grab pixels of a grab in its row, $elsewhere in the radius's and the angle's"
    }
    Invoke-Hover $Window 1180 409 1500
    Save-Shot $Window 'game-radius-tooltip'
    $tip = [AbyssShotPixels]::Differ($pyramid, "$Shot-game-radius-tooltip.png", 1124, 80, 1440, 600)
    if ($tip -lt 300) { throw "the radius's tooltip did not show: $tip pixels of the inspector changed" }
    Write-Host "  Orbit's speed is a slider ($grab pixels of its grab), and its radius shows a tooltip ($tip pixels)"

    # A field's name is written as words: the transform's Position, which has no tooltip
    # of its own, says what the code calls it, translation, when the pointer rests on it. Then the
    # Debug view, at the end of the inspector's header, writes the code's names, for the eye; and
    # switched off again, the inspector is as it was, to the pixel.
    Invoke-Hover $Window 1160 157 1500
    Save-Shot $Window 'game-position-tooltip'
    $said = [AbyssShotPixels]::Differ($pyramid, "$Shot-game-position-tooltip.png", 1124, 80, 1440, 600)
    if ($said -lt 300) { throw "Position did not say what the code calls it: $said pixels of the inspector changed" }
    Invoke-Click $Window 1399 96 900
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-debug-names'
    Invoke-Click $Window 1399 96 900
    Invoke-Hover $Window 700 560 600
    Save-Shot $Window 'game-debug-off'
    $debug = [AbyssShotPixels]::Differ($pyramid, "$Shot-game-debug-names.png", 1124, 110, 1440, 600)
    $back = [AbyssShotPixels]::Differ($pyramid, "$Shot-game-debug-off.png", 1124, 110, 1440, 600)
    if ($debug -lt 1000 -or $back -ne 0) {
        throw "the Debug view changed $debug pixels of the inspector, and switched off left $back changed"
    }
    Write-Host "  Position says what the code calls it ($said pixels); Debug changes $debug pixels and gives them back"

    # Its angle, dragged: the game's plugin that runs always -- OrbitPlacing, named
    # #[execute_always] -- puts it where the new angle says while the game is edited, and nothing
    # goes round, since the rest of the game waits for Play. One Ctrl+Z takes the whole drag back,
    # where it once took back one frame of it; Ctrl+Y does it again; and Ctrl+Z once more leaves it
    # where it was for the rest of the run. The pointer stays where the drag let go throughout, so
    # the pictures differ by nothing else.
    Invoke-Drag $Window 1340 465 120
    Save-Shot $Window 'game-angle-dragged'
    Send-Chord 'z'
    Start-Sleep -Milliseconds 700
    Save-Shot $Window 'game-angle-undone'
    Send-Chord 'y'
    Start-Sleep -Milliseconds 700
    Save-Shot $Window 'game-angle-redone'
    Send-Chord 'z'
    Start-Sleep -Milliseconds 700
    Save-Shot $Window 'game-angle-back'

    # A panic in the game's Rust. This run made the sample's OrbitPlacing, which runs always, refuse
    # a negative radius with an assert! (Edit-OrbitRust). The radius dragged below zero makes it
    # panic on every frame from then on: a system that panicked has not run as far as Bevy is
    # concerned, so its Changed<Orbit> goes on matching. The editor goes on. The log says where it
    # panicked once, then once every hundred frames; Play plays the rest of the game around it; and
    # the radius dragged back above zero puts the pyramid on its circle again.
    Invoke-Drag $Window 1340 409 -300
    Wait-Said "a system that always runs, in the game's Update panicked at" 1 30
    Save-Shot $Window 'game-panicking'
    Wait-Said "a system that always runs, in the game's Update has now panicked 100 frames in a row" 1 30
    Invoke-Click $Window 170 607 900
    Save-Shot $Window 'game-panic-logs'
    Send-Chord 'p'
    Start-Sleep -Milliseconds 900
    Save-Shot $Window 'game-panic-playing'
    Start-Sleep -Milliseconds 1000
    Save-Shot $Window 'game-panic-playing-later'
    Send-Chord 'p'
    Start-Sleep -Milliseconds 900
    Send-Chord '1'
    Start-Sleep -Milliseconds 600
    Save-Shot $Window 'game-panic-stopped'
    Invoke-Drag $Window 1340 409 300
    Save-Shot $Window 'game-panic-over'

    # The pyramid in the middle has neither. The Add Component list offers the game's Rust
    # component by typing part of its name, and taking it puts the pyramid on its circle -- a
    # meter out, by what always runs -- without starting it going round.
    Invoke-Click $Window 100 203 900
    Save-Shot $Window 'game-middle'
    Open-AddComponent $Window
    Send-Text ('orbit')
    Start-Sleep -Milliseconds 700
    Save-Shot $Window 'game-add-typed'
    Send-Text ('{ENTER}')
    Start-Sleep -Milliseconds 1500
    Save-Shot $Window 'game-orbit-added'
    Invoke-Scroll $Window 1285 450 60

    # And taken back. The pyramid stays where it was put: what runs while a game is edited changes
    # the scene for good, and the history holds only what was done by hand.
    Send-Chord 'z'
    Start-Sleep -Milliseconds 900
    Save-Shot $Window 'game-orbit-undone'

    # What opening the game said: the build, the library the engine is, the game's components, its
    # C# plugin and the plugins Rust installed.
    Invoke-Click $Window 170 607 900
    Save-Shot $Window 'game-logs'

    # The game's score, Turns, is a resource: an entity of the engine's, shown with the Engine box
    # ticked and found by what it carries. Selected, the inspector shows it through Play and Stop.
    Invoke-Click $Window 150 96 600
    Send-Text 't:Turns'
    Start-Sleep -Milliseconds 700
    Invoke-Click $Window 224 124 700
    Invoke-Click $Window 100 173 900
    Save-Shot $Window 'game-turns'

    # Play with Ctrl+P, which brings the Game panel forward: the pyramids go round, which is the
    # game's Rust, and bob, which is its C#; and the score counts the turns. A second apart, two
    # pictures say all of it is moving. Ctrl+P again stops, and every pyramid is back where it was,
    # and the score is what it was at Play. The Game panel stays in front.
    Send-Chord 'p'
    Start-Sleep -Milliseconds 900
    Save-Shot $Window 'game-playing'
    Start-Sleep -Milliseconds 1000
    Save-Shot $Window 'game-playing-later'
    Send-Chord 'p'
    Start-Sleep -Milliseconds 900
    Save-Shot $Window 'game-stopped'

    # The hierarchy as it was: the search cleared and the engine's entities hidden again.
    Invoke-Click $Window 181 120 600
    Invoke-Click $Window 224 124 700

    # How long the game has played, Played: what Bevy's clock says, read by the sample. It counts
    # from zero at Play rather than from when the editor opened, stands still while the game is
    # paused, and moves on by one frame at a step; Stop puts it back to what it was at Play.
    Invoke-Click $Window 150 96 600
    Send-Text 't:Played'
    Start-Sleep -Milliseconds 700
    Invoke-Click $Window 224 124 700
    Invoke-Click $Window 100 173 900
    Save-Shot $Window 'game-played'
    Send-Chord 'p'
    Start-Sleep -Milliseconds 1900
    Invoke-Click $Window $pauseAt[0] $pauseAt[1] 900
    Save-Shot $Window 'game-played-paused'
    Start-Sleep -Milliseconds 1000
    Save-Shot $Window 'game-played-paused-later'
    Invoke-Click $Window $stepAt[0] $stepAt[1] 900
    Save-Shot $Window 'game-played-stepped'
    Send-Chord 'p'
    Start-Sleep -Milliseconds 900
    Save-Shot $Window 'game-played-stopped'
    Invoke-Click $Window 181 120 600
    Invoke-Click $Window 224 124 700

    # Refresh. A field added to the game's Wobble with the editor open marks its scripts stale; the
    # editor builds them when it has the keyboard again -- minimized and brought back here, which is
    # what coming back to it from another program is -- and loads what the build made: the pyramid
    # keeps its speed, keeps its height under the name Lift, which says it was called Height
    # ([FormerlySerializedAs]), and has the new field, at zero. Wobble is listed where it was, above
    # Orbit, though the new build registered it after everything else.
    Invoke-Click $Window 100 218 900
    Edit-Wobble
    [void][AbyssEditorWindow]::ShowWindow($Window, 6)   # SW_MINIMIZE
    Start-Sleep -Milliseconds 1500
    [void][AbyssEditorWindow]::ShowWindow($Window, 9)   # SW_RESTORE
    Assert-Foreground $Window
    Start-Sleep -Milliseconds 600
    Save-Shot $Window 'game-building'
    Wait-Said "reloaded $(Split-Path -Leaf $Game)'s scripts" 1
    Start-Sleep -Milliseconds 900
    Save-Shot $Window 'game-reloaded'

    # The component itself renamed too: Wobble is Bobbing in this build, saying
    # it was called Wobble, and the reload moved what each pyramid's Wobble held onto it. Saved, the
    # scene writes Bobbing, and the file's Wobble's Height as its Lift.
    $renamed = Join-Path (Split-Path -Parent $Shot) 'game-renamed.scene'
    Save-SceneAs $Window $renamed
    Assert-Bobbing (Read-Scene $renamed) 'the reload'

    # And the sample's scene opened again, which names Wobble. Nothing is called that now -- the name
    # stopped finding the component the reload moved away from -- so the file's Wobble is read into
    # Bobbing, saying nothing. Saved again to check it, and opened again after, since saving gave
    # every entity the id the inspector lists (see the first reopen).
    Open-OrbitScene $Window 3
    $reopened = Join-Path (Split-Path -Parent $Shot) 'game-reopened.scene'
    Save-SceneAs $Window $reopened
    Assert-Bobbing (Read-Scene $reopened) 'the open'
    $said = @(Get-Content $editor.Errors | Where-Object { $_.Contains(' WARN scene: ') })
    if ($said.Count -ne 0) { throw "opening the scene said: $($said -join ' / ')" }
    Open-OrbitScene $Window 4
    Invoke-Click $Window 100 218 900
    Save-Shot $Window 'game-reopened'

    # And taken out again, built with Ctrl+R rather than by coming back: the height named Height
    # again, saying it was called Lift, so it comes back again. The file is put back byte for byte
    # when the run ends.
    Undo-WobbleEdit
    Send-Chord 'r'
    Wait-Said "reloaded $(Split-Path -Leaf $Game)'s scripts" 2
    Start-Sleep -Milliseconds 900
    Save-Shot $Window 'game-refreshed'

    # Playing what was loaded: the C# plugin built from the new assembly.
    Send-Chord 'p'
    Start-Sleep -Milliseconds 900
    Save-Shot $Window 'game-playing-again'
    Send-Chord 'p'
    Start-Sleep -Milliseconds 900
    Save-Shot $Window 'game-stopped-again'

    # And the Scene panel back, through the editor's camera, as it was before any of it.
    Send-Chord '1'
    Start-Sleep -Milliseconds 700
    Save-Shot $Window 'game-scene-again'

    # The game's scripts in the Project panel: scripts, beside the game's assets on the disk, is a
    # top-level folder of the tree of its own, below assets and at the same left edge. The tree's
    # rows are found by their amber folders: assets, its models and scenes, then scripts.
    # Logs is in front by now: its tab beside Project's, which brings the panel back.
    $contents = @(225, 652, 1115, 780)
    $tree = @(18, 652, 218, 810)
    Invoke-Click $Window 66 607 700
    Invoke-Hover $Window 900 770 900
    Save-Shot $Window 'game-project'
    $runs = [AbyssShotPixels]::Runs("$Shot-game-project.png", $tree[0], $tree[1], $tree[2], $tree[3], 217, 179, 107, 12)
    $rows = @(for ($at = 0; $at -lt $runs.Count; $at += 2) { ,@($runs[$at], $runs[$at + 1]) })
    Write-Host "  the tree's rows (middle, left edge): $(($rows | ForEach-Object { "($($_[0]),$($_[1]))" }) -join ' ')"
    if ($rows.Count -ne 4) { throw "the tree has $($rows.Count) rows of folders, not assets, models, scenes and scripts" }
    if ($rows[3][1] -ne $rows[0][1]) { throw "scripts starts at x $($rows[3][1]) and assets at $($rows[0][1]): the top-level folders are not level" }
    if ($rows[1][1] -le $rows[0][1]) { throw "models is not indented under assets" }

    # Clicked, the scripts show their two, Program.cs and Wobble.cs, as C# files: no folders
    # among them, and not what the assets showed.
    Invoke-Click $Window 97 $rows[3][0] 900
    Invoke-Hover $Window 900 770 900
    Save-Shot $Window 'game-scripts'
    $amber = [AbyssShotPixels]::Near("$Shot-game-scripts.png", $contents[0], $contents[1], $contents[2], $contents[3], 217, 179, 107, 12)
    $changed = [AbyssShotPixels]::Differ("$Shot-game-project.png", "$Shot-game-scripts.png", $contents[0], $contents[1], $contents[2], $contents[3])
    Write-Host "  scripts: $amber amber pixels among the icons, $changed pixels changed from the assets"
    if ($amber -gt 50) { throw "scripts shows folders: $amber amber pixels among its icons" }
    if ($changed -lt 1000) { throw "the click on scripts changed $changed pixels of the icons" }

    # t:script, a search by a file's kind, finds the same two from wherever the panel is:
    # the icons the same to the pixel.
    Invoke-Click $Window 980 638 700
    Send-Text 't:script'
    Start-Sleep -Milliseconds 700
    Invoke-Hover $Window 900 770 900
    Save-Shot $Window 'game-scripts-found'
    $found = [AbyssShotPixels]::Differ("$Shot-game-scripts.png", "$Shot-game-scripts-found.png", $contents[0], $contents[1], $contents[2], $contents[3])
    Write-Host "  t:script: $found pixels of the icons differ from the scripts folder's"
    if ($found -ne 0) { throw "t:script found other than the scripts folder shows: $found pixels differ" }
    Invoke-Click $Window 1100 638 700

    # A script picked says where it is and offers Open, which is not pressed: it opens whatever
    # the platform opens a C# file with, and that is somebody's own program.
    Invoke-Click $Window 265 690 900
    Invoke-Hover $Window 900 770 900
    Save-Shot $Window 'game-script-picked'
    $status = [AbyssShotPixels]::Differ("$Shot-game-scripts.png", "$Shot-game-script-picked.png", 225, 784, 1000, 806)
    Write-Host "  Program.cs picked: $status pixels of the status line changed"
    if ($status -lt 300) { throw "picking Program.cs changed $status pixels of the status line" }

    # And the inspector shows it: the assembly the game built, that it declares no
    # component, Open, and its text, numbered. Wobble.cs beside it declares Wobble, and its text is
    # another.
    $inspector = @(1130, 80, 1440, 590)
    $shown = [AbyssShotPixels]::Differ("$Shot-game-scripts.png", "$Shot-game-script-picked.png", $inspector[0], $inspector[1], $inspector[2], $inspector[3])
    Invoke-Click $Window 347 690 900
    Invoke-Hover $Window 900 770 900
    Save-Shot $Window 'game-script-wobble'
    $other = [AbyssShotPixels]::Differ("$Shot-game-script-picked.png", "$Shot-game-script-wobble.png", $inspector[0], $inspector[1], $inspector[2], $inspector[3])
    Write-Host "  the inspector: $shown pixels changed for Program.cs, and $other more for Wobble.cs"
    if ($shown -lt 3000) { throw "the inspector did not show Program.cs: $shown pixels changed" }
    if ($other -lt 1000) { throw "the inspector did not show Wobble.cs: $other pixels changed from Program.cs" }

    # And back in assets the panel is as it was, to the pixel.
    Invoke-Click $Window 97 $rows[0][0] 900
    Invoke-Hover $Window 900 770 900
    Save-Shot $Window 'game-project-again'
    $back = [AbyssShotPixels]::Differ("$Shot-game-project.png", "$Shot-game-project-again.png", 18, 630, 1115, 806)
    Write-Host "  back in assets: $back pixels of the Project panel differ"
    if ($back -ne 0) { throw "the Project panel back in assets differs by $back pixels" }

    # A component renamed with its file: Wobble.cs renamed Hovering.cs in the panel, with F2. The
    # editor renames the struct in it and in the Program.cs that registers it -- every Wobble that
    # means the struct, and not the system's name, which is a string -- rewrites the sample's scene,
    # which names it, and builds the game at once. The inspector shows Hovering where Wobble was,
    # holding what it held, and a save writes Hovering with the file's values. Named Wobble.cs again
    # the same way, the three files are as they were, to the byte, and the inspector is as it was,
    # to the pixel.
    $kept = @{
        wobble  = [System.IO.File]::ReadAllBytes($script:wobbleFile)
        program = [System.IO.File]::ReadAllBytes($script:programFile)
        scene   = [System.IO.File]::ReadAllBytes($script:orbitSceneFile)
    }
    $wobbles = Read-Scene $script:orbitSceneFile
    $inspector = @(1130, 80, 1430, 590)
    $reloaded = "reloaded $(Split-Path -Leaf $Game)'s scripts"

    # Saved first, since a save gives every entity the id the inspector lists, and the inspector is
    # compared across the rename.
    Save-SceneAs $Window (Join-Path (Split-Path -Parent $Shot) 'game-rename-start.scene')
    $started = Measure-Said $reloaded

    # Pyramid 1, picked in the hierarchy, is what the inspector is compared by: a script picked is
    # shown in its place, so it is picked again for each look at it.
    $pyramid = @(100, 218)
    Invoke-Click $Window 97 $rows[3][0] 900
    Invoke-Click $Window $pyramid[0] $pyramid[1] 900
    Invoke-Hover $Window 900 770 900
    Save-Shot $Window 'game-rename-before'
    Invoke-Click $Window 345 690 900
    Invoke-Hover $Window 900 770 900
    Save-Shot $Window 'game-rename-script'
    Send-Key 0x71
    $reloads = Measure-Said $reloaded
    Send-Text 'Hovering'
    Send-Key 0x0D
    Wait-Said 'renamed the component Wobble to Hovering in Hovering.cs, Program.cs and orbit.scene' 1 60
    Wait-Said $reloaded ($reloads + 1)
    Start-Sleep -Milliseconds 900
    Invoke-Hover $Window 900 770 900
    Save-Shot $Window 'game-renamed-script'

    # The script, still picked, as its file now reads: its component's row says Hovering, and
    # nothing under it says the loaded build lacks it, which the text read before the rename
    # rewrote it would, so Open is where it was.
    $row = [AbyssShotPixels]::Differ("$Shot-game-rename-script.png", "$Shot-game-renamed-script.png", 1130, 166, 1440, 188)
    $under = [AbyssShotPixels]::Differ("$Shot-game-rename-script.png", "$Shot-game-renamed-script.png", 1130, 190, 1440, 236)
    Write-Host "  Hovering.cs in the inspector: $row pixels of its component's row changed, $under under it"
    if ($row -lt 50) { throw "the inspector's component row did not change to Hovering: $row pixels" }
    if ($under -ne 0) { throw "the inspector shows more under the component than before the rename: $under pixels, the script read before the rename rewrote it" }

    Invoke-Click $Window $pyramid[0] $pyramid[1] 900
    Invoke-Hover $Window 900 770 900
    Save-Shot $Window 'game-renamed-with-file'

    if (Test-Path $script:wobbleFile) { throw 'Wobble.cs is still there after the panel renamed it' }
    $meant = { param($bytes) [regex]::Replace([System.Text.Encoding]::UTF8.GetString($bytes), '\bWobble\b', 'Hovering').Replace('schedule.Add("Hovering"', 'schedule.Add("Wobble"') }
    if ([System.IO.File]::ReadAllText($script:hoveringFile) -ne (& $meant $kept.wobble)) { throw 'Hovering.cs is not Wobble.cs with the struct renamed wherever it was meant' }
    if ([System.IO.File]::ReadAllText($script:programFile) -ne (& $meant $kept.program)) { throw 'Program.cs is not as it was with the struct renamed wherever it was meant' }
    Write-Host '  Hovering.cs and Program.cs: Wobble renamed Hovering wherever it meant the struct, and the system still named "Wobble"'

    $rewritten = Read-Scene $script:orbitSceneFile
    $saved = Join-Path (Split-Path -Parent $Shot) 'game-hovering.scene'
    Save-SceneAs $Window $saved
    $written = Read-Scene $saved
    $count = 0
    foreach ($then in $wobbles['entities']) {
        if ($null -eq $then['components'] -or -not $then['components'].ContainsKey('Wobble')) { continue }
        $count += 1
        $name = $then['name']
        $before = $then['components']['Wobble']
        foreach ($what in @(@('the rewritten scene', $rewritten), @('the saved scene', $written))) {
            $entity = @($what[1]['entities'] | Where-Object { $_['name'] -eq $name })[0]
            if ($entity['components'].ContainsKey('Wobble')) { throw "in $($what[0]), $name names Wobble, which is called Hovering now" }
            $now = $entity['components']['Hovering']
            if ($null -eq $now -or $now['Height'] -ne $before['Height'] -or $now['Speed'] -ne $before['Speed']) {
                throw "in $($what[0]), $name's Hovering does not hold the Height $($before['Height']) and Speed $($before['Speed']) its Wobble held"
            }
        }
    }
    Write-Host "  the scene rewritten and the one saved: $count pyramids' Hovering holds what their Wobble held"

    # Only the component's name changed in the inspector: one line of text's height, and nothing
    # of the rows under it.
    $band = [AbyssShotPixels]::Band("$Shot-game-rename-before.png", "$Shot-game-renamed-with-file.png", $inspector[0], $inspector[1], $inspector[2], $inspector[3])
    Write-Host "  the inspector: $($band[2]) pixels changed, from line $($band[0]) to $($band[1])"
    if ($band[2] -lt 50) { throw "the inspector changed $($band[2]) pixels, where Wobble is called Hovering now" }
    if ($band[1] - $band[0] -gt 16) { throw "the inspector changed from line $($band[0]) to $($band[1]), more than the component's name" }

    # Named back: Hovering.cs is first of the two now. The box starts with the name picked and
    # not its .cs, as the platform's file manager does, so the name alone is typed.
    Invoke-Click $Window 265 690 900
    Send-Key 0x71
    $reloads = Measure-Said $reloaded
    Send-Text 'Wobble'
    Send-Key 0x0D
    Wait-Said 'renamed the component Hovering to Wobble in Program.cs, Wobble.cs and orbit.scene' 1 60
    Wait-Said $reloaded ($reloads + 1)
    Start-Sleep -Milliseconds 900
    Invoke-Click $Window $pyramid[0] $pyramid[1] 900
    Invoke-Hover $Window 900 770 900
    Save-Shot $Window 'game-renamed-back'
    if (Test-Path $script:hoveringFile) { throw 'Hovering.cs is still there after the panel named it Wobble.cs again' }
    foreach ($file in @(@('Wobble.cs', $script:wobbleFile, $kept.wobble), @('Program.cs', $script:programFile, $kept.program), @('orbit.scene', $script:orbitSceneFile, $kept.scene))) {
        $now = [System.IO.File]::ReadAllBytes($file[1])
        if ([Convert]::ToBase64String($now) -ne [Convert]::ToBase64String($file[2])) { throw "$($file[0]) is not as it was before the rename, named back" }
    }
    $again = [AbyssShotPixels]::Differ("$Shot-game-rename-before.png", "$Shot-game-renamed-back.png", $inspector[0], $inspector[1], $inspector[2], $inspector[3])
    Write-Host "  named back: Wobble.cs, Program.cs and orbit.scene as they were, to the byte; the inspector $again pixels from before"
    if ($again -ne 0) { throw "the inspector named back differs from before the rename by $again pixels" }

    # Built once a rename, though the Save As dialog gave the editor the keyboard back in between:
    # the files the rename wrote are not a change to the scripts the build that followed read.
    $built = (Measure-Said $reloaded) - $started
    Write-Host "  the scripts built and loaded $built times for the two renames"
    if ($built -ne 2) { throw "the scripts were built and loaded $built times for two renames" }

    # Files duplicated, copied, cut and pasted in the Project panel with Ctrl+D, Ctrl+C,
    # Ctrl+X and Ctrl+V. The model is duplicated beside itself as pyramid 1.gltf, and the copy
    # picked; the copy copied and pasted into scenes; what was pasted there cut -- drawn at half its
    # strength, and as it was, to the pixel, once Escape lets go of it -- and cut again and pasted
    # into models, where its name is taken, so it takes the next number. Each copy is another asset,
    # an identity of its own in its sidecar, and what was cut keeps its own. The run takes the
    # copies away.
    $assetsDir = Split-Path -Parent (Split-Path -Parent $script:orbitSceneFile)
    $model = Join-Path $assetsDir 'models\pyramid.gltf'
    $modelKept = @{ file = [System.IO.File]::ReadAllBytes($model); sidecar = [System.IO.File]::ReadAllBytes("$model.abyss") }
    $idOf = { param($file) (Get-Content "$file.abyss" -Raw | ConvertFrom-Json).guid }
    $modelId = & $idOf $model

    Invoke-Click $Window 97 $rows[1][0] 900
    Invoke-Click $Window 265 690 900
    Send-Chord 'd'
    Wait-Said 'duplicated pyramid.gltf as pyramid 1.gltf' 1 30
    Start-Sleep -Milliseconds 900
    $first = Join-Path $assetsDir 'models\pyramid 1.gltf'
    if ([Convert]::ToBase64String([System.IO.File]::ReadAllBytes($first)) -ne [Convert]::ToBase64String($modelKept.file)) { throw 'pyramid 1.gltf is not a copy of pyramid.gltf' }
    $firstId = & $idOf $first
    if (-not $firstId -or $firstId -eq $modelId) { throw "pyramid 1.gltf's sidecar holds $firstId, not an identity of its own beside pyramid.gltf's $modelId" }
    Write-Host "  Ctrl+D: pyramid 1.gltf, the model's bytes, its own identity $firstId beside $modelId"

    Send-Chord 'c'
    Invoke-Click $Window 97 $rows[2][0] 900
    Send-Chord 'v'
    Wait-Said 'pasted a copy of pyramid 1.gltf into assets/scenes' 1 30
    Start-Sleep -Milliseconds 900
    $pasted = Join-Path $assetsDir 'scenes\pyramid 1.gltf'
    $pastedId = & $idOf $pasted
    if (-not (Test-Path $first)) { throw 'the copy was moved by a paste, not copied' }
    if (-not $pastedId -or $pastedId -eq $firstId -or $pastedId -eq $modelId) { throw "the pasted copy's sidecar holds $pastedId, not an identity of its own" }
    Write-Host "  Ctrl+C and Ctrl+V into scenes: another copy, its own identity $pastedId"

    # The pasted copy, picked, is the second of scenes' files, after orbit.scene.
    $tile = @(308, 652, 386, 780)
    Invoke-Hover $Window 900 770 900
    Save-Shot $Window 'game-copy-pasted'
    Send-Chord 'x'
    Start-Sleep -Milliseconds 700
    Invoke-Hover $Window 900 770 900
    Save-Shot $Window 'game-copy-cut'
    Send-Key 0x1B
    Invoke-Hover $Window 900 770 900
    Save-Shot $Window 'game-copy-uncut'
    $faded = [AbyssShotPixels]::Differ("$Shot-game-copy-pasted.png", "$Shot-game-copy-cut.png", $tile[0], $tile[1], $tile[2], $tile[3])
    $fadedElsewhere = [AbyssShotPixels]::Differ("$Shot-game-copy-pasted.png", "$Shot-game-copy-cut.png", $contents[0], $contents[1], $tile[0] - 1, $contents[3]) +
        [AbyssShotPixels]::Differ("$Shot-game-copy-pasted.png", "$Shot-game-copy-cut.png", $tile[2] + 1, $contents[1], $contents[2], $contents[3])
    $unfaded = [AbyssShotPixels]::Differ("$Shot-game-copy-pasted.png", "$Shot-game-copy-uncut.png", $contents[0], $contents[1], $contents[2], $contents[3])
    Write-Host "  Ctrl+X: $faded pixels of the copy's icon and name changed, $fadedElsewhere elsewhere; Escape: $unfaded from before"
    if ($faded -lt 200) { throw "the cut copy changed $faded pixels; it is not drawn faintly" }
    if ($fadedElsewhere -ne 0) { throw "cutting the copy changed $fadedElsewhere pixels of the other icons" }
    if ($unfaded -ne 0) { throw "after Escape the icons differ from before the cut by $unfaded pixels" }

    Send-Chord 'x'
    Invoke-Click $Window 97 $rows[1][0] 900
    Send-Chord 'v'
    Wait-Said 'moved pyramid 1.gltf into assets/models as pyramid 2.gltf' 1 30
    Start-Sleep -Milliseconds 900
    $moved = Join-Path $assetsDir 'models\pyramid 2.gltf'
    if (Test-Path $pasted) { throw 'what was cut is still in scenes after the paste' }
    if ((& $idOf $moved) -ne $pastedId) { throw "pyramid 2.gltf holds $(& $idOf $moved), not the identity $pastedId it was cut with" }
    Write-Host "  Ctrl+X and Ctrl+V into models: moved as pyramid 2.gltf, its name taken there, keeping $pastedId"

    # More than one file picked, and deleted together. models' icons are pyramid 1.gltf,
    # pyramid 2.gltf and pyramid.gltf, in name order: a click picks the first copy, Ctrl+click adds
    # the second -- its icon lit and the first's as it was -- and the inspector counts them, a row
    # for their kind; one Delete asks about both, Enter says yes, and each goes to the Recycle Bin
    # with its sidecar, from where the run takes them out again, for good.
    $firstTile = @(240, 660, 296, 770)
    $secondTile = @(318, 660, 376, 770)
    Invoke-Click $Window 265 690 900
    Invoke-Hover $Window 900 770 900
    Save-Shot $Window 'game-files-one'
    Invoke-ClickWith $Window 347 690 0x11
    Invoke-Hover $Window 900 770 900
    Save-Shot $Window 'game-files-two'
    $added = [AbyssShotPixels]::Differ("$Shot-game-files-one.png", "$Shot-game-files-two.png", $secondTile[0], $secondTile[1], $secondTile[2], $secondTile[3])
    $stayed = [AbyssShotPixels]::Differ("$Shot-game-files-one.png", "$Shot-game-files-two.png", $firstTile[0], $firstTile[1], $firstTile[2], $firstTile[3])
    $counted = [AbyssShotPixels]::Differ("$Shot-game-files-one.png", "$Shot-game-files-two.png", 1130, 80, 1440, 590)
    Write-Host "  Ctrl+click on pyramid 2.gltf: its icon $added pixels changed, pyramid 1.gltf's $stayed; the inspector $counted"
    if ($added -lt 200) { throw "Ctrl+click did not light pyramid 2.gltf's icon: $added pixels" }
    if ($stayed -ne 0) { throw "Ctrl+click changed pyramid 1.gltf's icon by $stayed pixels; it let go of it" }
    if ($counted -lt 1000) { throw "the inspector did not count the two picked: $counted pixels changed" }

    $script:putInBin += @($first, "$first.abyss", $moved, "$moved.abyss")
    Send-Key 0x2E -Extended 1200
    Save-Shot $Window 'game-files-asked'
    $asked = [AbyssShotPixels]::Differ("$Shot-game-files-two.png", "$Shot-game-files-asked.png", 420, 300, 1020, 520)
    if ($asked -lt 2000) { throw "Delete did not ask first: $asked pixels changed" }
    Send-Key 0x0D
    Wait-Said 'put pyramid 1.gltf in the Recycle Bin' 1 15
    Wait-Said 'put pyramid 2.gltf in the Recycle Bin' 1 15
    Start-Sleep -Milliseconds 900
    if ((Test-Path $first) -or (Test-Path "$first.abyss") -or (Test-Path $moved) -or (Test-Path "$moved.abyss")) { throw 'a copy or its sidecar is still there after one Delete' }
    $binned = (Remove-FromRecycleBin $first) + (Remove-FromRecycleBin "$first.abyss") + (Remove-FromRecycleBin $moved) + (Remove-FromRecycleBin "$moved.abyss")
    Write-Host "  one Delete, asked once ($asked pixels): both copies and their sidecars were $binned items in the Recycle Bin, taken out again"
    if ($binned -ne 4) { throw "the Recycle Bin held $binned of the two copies and their sidecars, not all four" }

    foreach ($file in @(@($model, $modelKept.file), @("$model.abyss", $modelKept.sidecar))) {
        if ([Convert]::ToBase64String([System.IO.File]::ReadAllBytes($file[0])) -ne [Convert]::ToBase64String($file[1])) { throw "$($file[0]) changed while it was copied" }
    }

    # A script's copy declares a component of its own name. The run's own Drift.cs, a component and
    # nothing else, is put in the scripts and built; duplicated in the panel, its copy is Drift1.cs,
    # declaring Drift1 wherever Drift meant the struct, and the editor builds it at once: the
    # inspector shows the copy's component with nothing under it to say the loaded build lacks it,
    # as it shows the original's.
    $scriptsDir = Split-Path -Parent $script:wobbleFile
    $drift = Join-Path $scriptsDir 'Drift.cs'
    $driftText = "using Abyss.Core;`n`nnamespace Abyss.Orbit;`n`n" +
        "/// <summary>Drifts: a <see cref=`"Drift`"/> put here by inspect-editor.ps1 and taken out again.</summary>`n" +
        "[AbyssComponent]`npublic partial struct Drift`n{`n    public float Rate;`n`n    public static Drift Slow => new Drift { Rate = 0.5f };`n}`n"
    [System.IO.File]::WriteAllText($drift, $driftText, (New-Object System.Text.UTF8Encoding $false))
    Invoke-Click $Window 97 $rows[3][0] 900
    $reloads = Measure-Said $reloaded
    Send-Chord 'r'
    Wait-Said $reloaded ($reloads + 1)
    Start-Sleep -Milliseconds 900

    # Drift.cs, Program.cs and Wobble.cs.
    Invoke-Click $Window 265 690 900
    Invoke-Hover $Window 900 770 900
    Save-Shot $Window 'game-copy-script'
    $reloads = Measure-Said $reloaded
    Send-Chord 'd'
    Wait-Said 'duplicated Drift.cs as Drift1.cs' 1 30
    Wait-Said $reloaded ($reloads + 1)
    Start-Sleep -Milliseconds 900
    Invoke-Hover $Window 900 770 900
    Save-Shot $Window 'game-copy-script-copied'
    $driftCopy = Join-Path $scriptsDir 'Drift1.cs'
    if ([System.IO.File]::ReadAllText($driftCopy) -ne [regex]::Replace($driftText, '\bDrift\b', 'Drift1')) { throw 'Drift1.cs is not Drift.cs with the struct called Drift1 wherever it meant it' }
    $row = [AbyssShotPixels]::Differ("$Shot-game-copy-script.png", "$Shot-game-copy-script-copied.png", 1130, 166, 1440, 188)
    $under = [AbyssShotPixels]::Differ("$Shot-game-copy-script.png", "$Shot-game-copy-script-copied.png", 1130, 190, 1440, 236)
    Write-Host "  Ctrl+D on Drift.cs: Drift1.cs declares Drift1, built at once; the inspector's component row $row pixels changed, $under under it"
    # One digit more, which gameL1 measured at 34 pixels.
    if ($row -lt 20) { throw "the inspector's component row did not change to Drift1: $row pixels" }
    if ($under -ne 0) { throw "the inspector shows more under Drift1 than under Drift: $under pixels, a build lacking it" }

    # The sample's own Wobble.cs declares its plugins and its system beside its component, which a
    # copy declares again: the copy's component is Wobble1 all the same, the copy says the game will
    # not build, as a warning, and it does not, what was loaded staying. Taken away with Drift's two
    # and built again, the game builds, and its scripts are as they were, to the byte.
    Invoke-Click $Window 511 690 900
    $failed = Measure-Said 'did not build, so what was loaded stays'
    Send-Chord 'd'
    $twice = 'Wobble1.cs declares OrbitGame, Wobbling, WobbleGizmos, [assembly: AbyssPlugin<OrbitGame>] and [assembly: AbyssPlugin<WobbleGizmos>] as Wobble.cs does, beside its component, so the game will not build until one of them is renamed'
    Wait-Said $twice 1 30
    Wait-Said 'did not build, so what was loaded stays' ($failed + 1) 180
    $wobbleCopy = Join-Path $scriptsDir 'Wobble1.cs'
    if (-not [System.IO.File]::ReadAllText($wobbleCopy).Contains('public partial struct Wobble1')) { throw 'Wobble1.cs does not declare Wobble1' }
    $warned = @(Get-Content $editor.Errors | Where-Object { $_.Contains($twice) })
    if (-not $warned[0].Contains(' WARN ')) { throw "the copy's word on its build was not a warning: $($warned[0])" }
    Write-Host '  Ctrl+D on Wobble.cs: Wobble1.cs declares Wobble1, says what it declares again as a warning, and the game did not build'

    Remove-Item $wobbleCopy, $drift, $driftCopy -Force
    $reloads = Measure-Said $reloaded
    Send-Chord 'r'
    Wait-Said $reloaded ($reloads + 1) 180
    foreach ($file in @(@('Wobble.cs', $script:wobbleFile, $kept.wobble), @('Program.cs', $script:programFile, $kept.program))) {
        if ([Convert]::ToBase64String([System.IO.File]::ReadAllBytes($file[1])) -ne [Convert]::ToBase64String($file[2])) { throw "$($file[0]) changed while it was copied" }
    }
    $left = @(Get-ChildItem $scriptsDir -File | ForEach-Object Name)
    if (($left -join ',') -ne 'Program.cs,Wobble.cs') { throw "the scripts are $($left -join ', ') after the copies were taken away" }
    Write-Host '  the copies taken away: the game built again, Wobble.cs and Program.cs as they were'

    # The sample's scene opened again, as it was before the saves above gave every entity an id,
    # which the inspector lists: what comes after finds the inspector as it did.
    Open-OrbitScene $Window 5
    Invoke-Click $Window 97 $rows[0][0] 900
    Invoke-Click $Window 170 607 700

    # A component taken out of the code keeps what it holds until it is put back. Wobble
    # taken out of the sample, and built with Ctrl+R: the pyramids keep it, the inspector says no
    # code declares it and shows what it holds, grayed, and a save writes it with its values. Put
    # back and built again, it holds what it held, and the inspector is as it was, to the pixel.
    # Saved first, since a save gives every entity the id the inspector lists.
    Save-SceneAs $Window (Join-Path (Split-Path -Parent $Shot) 'game-missing-start.scene')
    Invoke-Click $Window 100 218 900
    Invoke-Hover $Window 900 770 900
    Save-Shot $Window 'game-wobble-before'
    $wobbles = Read-Scene $script:orbitSceneFile
    $carried = @($wobbles['entities'] | Where-Object { $null -ne $_['components'] -and $_['components'].ContainsKey('Wobble') }).Count

    Remove-Wobble
    $reloads = Measure-Said $reloaded
    Send-Chord 'r'
    Wait-Said $reloaded ($reloads + 1)
    Wait-Said "'Wobble' is not in $(Split-Path -Leaf $Game) any more: what it holds on the $carried entities is kept until it is back." 1 30
    Start-Sleep -Milliseconds 900
    Invoke-Hover $Window 900 770 900
    Save-Shot $Window 'game-wobble-missing'
    $warned = [AbyssShotPixels]::Near("$Shot-game-wobble-missing.png", $inspector[0], $inspector[1], $inspector[2], $inspector[3], 245, 199, 82, 12)
    $shown = [AbyssShotPixels]::Differ("$Shot-game-wobble-before.png", "$Shot-game-wobble-missing.png", $inspector[0], $inspector[1], $inspector[2], $inspector[3])
    Write-Host "  Wobble taken out: kept on $carried pyramids; the inspector $shown pixels changed, $warned of them a warning's amber"
    if ($warned -lt 100) { throw "the inspector shows $warned pixels of a warning's amber for the Wobble no code declares" }
    if ($shown -lt 1000) { throw "the inspector changed $shown pixels when Wobble was taken out of the code" }

    $kept = Join-Path (Split-Path -Parent $Shot) 'game-missing.scene'
    Save-SceneAs $Window $kept
    $written = Read-Scene $kept
    foreach ($then in $wobbles['entities']) {
        if ($null -eq $then['components'] -or -not $then['components'].ContainsKey('Wobble')) { continue }
        $before = $then['components']['Wobble']
        $now = @($written['entities'] | Where-Object { $_['name'] -eq $then['name'] })[0]['components']['Wobble']
        if ($null -eq $now -or $now['Height'] -ne $before['Height'] -or $now['Speed'] -ne $before['Speed']) {
            throw "saved while no code declares it, $($then['name'])'s Wobble does not hold the Height $($before['Height']) and Speed $($before['Speed']) it held"
        }
    }
    Write-Host "  saved while no code declares it: $carried pyramids' Wobble written with what it held"

    Undo-WobbleRemoval
    $reloads = Measure-Said $reloaded
    Send-Chord 'r'
    Wait-Said $reloaded ($reloads + 1)
    Wait-Said "'Wobble' is in $(Split-Path -Leaf $Game) again, with what it held on the $carried entities." 1 30
    Start-Sleep -Milliseconds 900
    Invoke-Hover $Window 900 770 900
    Save-Shot $Window 'game-wobble-back'
    $back = [AbyssShotPixels]::Differ("$Shot-game-wobble-before.png", "$Shot-game-wobble-back.png", $inspector[0], $inspector[1], $inspector[2], $inspector[3])
    Write-Host "  Wobble put back: the inspector $back pixels from before it was taken out"
    if ($back -ne 0) { throw "the inspector with Wobble put back differs from before it was taken out by $back pixels" }

    # Its going is a warning, what it holds kept or not; its coming back is not.
    $lines = Get-Content $editor.Errors
    $gone = @($lines | Where-Object { $_.Contains("'Wobble' is not in") })
    $again = @($lines | Where-Object { $_.Contains("'Wobble' is in") -and $_.Contains('again') })
    if ($gone.Count -ne 1 -or -not $gone[0].Contains(' WARN ')) { throw "Wobble's going was not said once, as a warning: $($gone -join ' / ')" }
    if ($again.Count -ne 1 -or -not $again[0].Contains(' INFO ')) { throw "Wobble's coming back was not said once, as information: $($again -join ' / ')" }
    Write-Host '  said: its going as a warning, and its coming back as information'

    # Opened again for what comes after, as the rename's step does. The Logs panel is still in
    # front, as that step left it, so nothing is clicked in the bottom panel: its tree's rows are
    # log lines now.
    Open-OrbitScene $Window 6

    # A script made in the Project panel: the + button's Component Script makes
    # NewComponent.cs in the open folder of the scripts, a component named as the file is, and has
    # its name typed. Health typed renames the file, and so the component, and the game is built:
    # Add Component then finds Health, which it found nothing by before. In the assets the item is
    # grayed, and says why.
    $healthFile = Join-Path (Split-Path -Parent $script:wobbleFile) 'Health.cs'
    $newFile = Join-Path (Split-Path -Parent $script:wobbleFile) 'NewComponent.cs'
    $list = @(1140, 560, 1430, 800)

    Invoke-Click $Window 100 203 900
    Open-AddComponent $Window
    Send-Text 'Health'
    Start-Sleep -Milliseconds 700
    Save-Shot $Window 'game-health-before'
    Invoke-Click $Window 800 65 700
    Invoke-Scroll $Window 1285 450 60

    Invoke-Click $Window 66 607 700
    Invoke-Click $Window 97 $rows[0][0] 900
    Invoke-Click $Window 28 638 700
    Save-Shot $Window 'game-make-menu'
    Invoke-Hover $Window 62 677 1500
    Save-Shot $Window 'game-script-grayed'
    $why = [AbyssShotPixels]::Differ("$Shot-game-make-menu.png", "$Shot-game-script-grayed.png", 18, 630, 1115, 806)
    Write-Host "  in assets, Component Script grayed: $why pixels of the Project panel changed, resting on it"
    if ($why -lt 1000) { throw "resting on the grayed Component Script in assets changed $why pixels, where it says why" }
    Invoke-Click $Window 800 65 700
    if (Test-Path $newFile) { throw 'the grayed Component Script made a script in the assets' }

    Invoke-Click $Window 97 $rows[3][0] 900
    Invoke-Click $Window 28 638 700
    Invoke-Click $Window 62 677 900
    Wait-Said 'made the script scripts/NewComponent.cs' 1 10
    if (-not (Test-Path $newFile)) { throw 'Component Script in the scripts made no NewComponent.cs' }
    Save-Shot $Window 'game-script-naming'

    $reloads = Measure-Said $reloaded
    Send-Text 'Health'
    Send-Key 0x0D
    Wait-Said 'renamed the component NewComponent to Health in Health.cs' 1 60
    Wait-Said $reloaded ($reloads + 1)
    Start-Sleep -Milliseconds 900

    if (Test-Path $newFile) { throw 'NewComponent.cs is still there after it was named Health' }
    $text = [System.IO.File]::ReadAllText($healthFile)
    foreach ($meant in @('namespace Abyss.Orbit;', '[AbyssComponent]', 'public partial struct Health', 'public float Value;')) {
        if (-not $text.Contains($meant)) { throw "Health.cs does not say '$meant'" }
    }
    if ($text.Contains('NewComponent')) { throw 'Health.cs still names NewComponent' }
    Write-Host '  Health.cs: a component called Health, in the game''s namespace, with one field'

    Invoke-Click $Window 100 203 900
    Open-AddComponent $Window
    Send-Text 'Health'
    Start-Sleep -Milliseconds 700
    Save-Shot $Window 'game-health-after'
    Invoke-Click $Window 800 65 700
    Invoke-Scroll $Window 1285 450 60
    $listed = [AbyssShotPixels]::Differ("$Shot-game-health-before.png", "$Shot-game-health-after.png", $list[0], $list[1], $list[2], $list[3])
    Write-Host "  Add Component, Health typed: $listed pixels of the list changed since the script was made"
    if ($listed -lt 300) { throw "Add Component lists nothing new by Health after the script was made: $listed pixels changed" }

    # Last, because it ends the editor. This run made Orbit's insert hook panic on an entity called
    # Doomed (Edit-OrbitRust). The middle pyramid renamed Doomed, and Orbit added to it from the
    # list: the add panics inside the engine, under the editor's call, which leaves a world nothing
    # can be trusted to. The engine refuses every call on it after that, ends the loop, and the
    # editor exits saying what the panic was.
    Invoke-Click $Window 100 203 900
    Invoke-Click $Window 1270 96 500
    Send-Chord 'a'
    Send-Text 'Doomed'
    Send-Key 0x0D
    Save-Shot $Window 'game-doomed'
    Open-AddComponent $Window
    Send-Text 'orbit'
    Start-Sleep -Milliseconds 700
    Save-Shot $Window 'game-doomed-typed'
    $script:expectedExit = 70
    Send-Text '{ENTER}'

    # Its window gone with the world, it says why in a message box, which waits for its OK: shot, and
    # closed as its OK would close it.
    $box = [IntPtr]::Zero
    $waited = [Diagnostics.Stopwatch]::StartNew()
    while ($box -eq [IntPtr]::Zero -and $waited.Elapsed.TotalSeconds -lt 20 -and -not $editor.Process.HasExited) {
        Start-Sleep -Milliseconds 200
        $box = Find-StoppedBox $editor.Process.Id
    }
    if ($box -eq [IntPtr]::Zero) { throw 'the editor said in no message box why it stopped' }
    Start-Sleep -Milliseconds 300
    Save-Shot $box 'game-stopped-box'
    [void][AbyssEditorWindow]::PostMessageW($box, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)
    Write-Host '  a message box said why it stopped, and was closed'

    if (-not $editor.Process.WaitForExit(20000)) {
        throw 'the editor went on after a panic under its call poisoned the world'
    }
    Write-Host "  the editor stopped, with exit code $($editor.Process.ExitCode)"
    if ($editor.Process.ExitCode -ne 70) { throw "the editor stopped with $($editor.Process.ExitCode), not 70" }
    $said = Get-Content $editor.Errors -Raw
    foreach ($expected in @('The editor stopped: the engine panicked', 'poisoned by a panic', 'an orbit cannot be added to Doomed')) {
        if (-not $said.Contains($expected)) { throw "the editor did not say '$expected' as it stopped" }
    }
    Write-Host '  it said why: the panic, where it was raised, and that the world was poisoned'
}

# The sample's Wobble, and the Program that registers it, as they were before Edit-Wobble, to be
# put back byte for byte however the run ends.
$script:wobbleFile = Join-Path $repoRoot 'dotnet/samples/Abyss.Orbit/scripts/Wobble.cs'
$script:wobbleKept = $null
$script:programFile = Join-Path $repoRoot 'dotnet/samples/Abyss.Orbit/scripts/Program.cs'
$script:programKept = $null

# Both, as Remove-Wobble found them, for Undo-WobbleRemoval; Restore-Wobble puts back the run's own.
$script:wobbleOut = $null

# What the Project panel renames Wobble.cs to, and back from; taken away however the run ends,
# before Wobble.cs is put back.
$script:hoveringFile = Join-Path $repoRoot 'dotnet/samples/Abyss.Orbit/scripts/Hovering.cs'

# Adds a field to the sample's Wobble and renames another, keeping what the file held. The height is
# Lift now, and says what it was called, so what each pyramid held under Height comes across. And
# the component is renamed too, Bobbing, saying it was called Wobble, in
# Program.cs as well, which registers it.
function Edit-Wobble {
    $script:wobbleKept = [System.IO.File]::ReadAllBytes($script:wobbleFile)
    $script:programKept = [System.IO.File]::ReadAllBytes($script:programFile)
    $text = [System.Text.Encoding]::UTF8.GetString($script:wobbleKept)
    $program = [System.Text.Encoding]::UTF8.GetString($script:programKept)
    $anchor = '    /// <summary>Where it is in its bob, in radians.</summary>'
    if (-not $text.Contains($anchor) -or -not $text.Contains('public float Height;') -or -not $text.Contains('bob.Height') -or
        -not $text.Contains('public partial struct Wobble') -or -not $program.Contains('Wobble.Register(world);')) {
        throw "Wobble.cs or Program.cs has changed; nothing to add the field before or to rename"
    }
    $field = "    /// <summary>How far it leans, added by inspect-editor.ps1 and taken out again.</summary>`n" +
        "    [Range(0f, 1f)]`n    public float Tilt;`n`n"
    $text = $text.Replace($anchor, $field + $anchor)
    $text = $text.Replace('public float Height;', "[FormerlySerializedAs(`"Height`")]`n    public float Lift;")
    $text = $text.Replace('bob.Height', 'bob.Lift')
    $text = [regex]::Replace($text, '\bWobble\b', 'Bobbing')
    $text = $text.Replace('public partial struct Bobbing', "[FormerlySerializedAs(`"Wobble`")]`npublic partial struct Bobbing")
    $program = [regex]::Replace($program, '\bWobble\b', 'Bobbing')
    [System.IO.File]::WriteAllText($script:wobbleFile, $text, (New-Object System.Text.UTF8Encoding $false))
    [System.IO.File]::WriteAllText($script:programFile, $program, (New-Object System.Text.UTF8Encoding $false))
    Write-Host '  Wobble.cs: Tilt added, Height renamed Lift, and Wobble renamed Bobbing'
}

# Takes the field out again and gives the height and the component their names back, each saying
# what it was called, so their values come back too. The files are put back byte for byte at the end
# of the run.
function Undo-WobbleEdit {
    $text = [System.Text.Encoding]::UTF8.GetString($script:wobbleKept)
    $text = $text.Replace('public float Height;', "[FormerlySerializedAs(`"Lift`")]`n    public float Height;")
    $text = $text.Replace('public partial struct Wobble', "[FormerlySerializedAs(`"Bobbing`")]`npublic partial struct Wobble")
    [System.IO.File]::WriteAllText($script:wobbleFile, $text, (New-Object System.Text.UTF8Encoding $false))
    [System.IO.File]::WriteAllBytes($script:programFile, $script:programKept)
    Write-Host '  Wobble.cs: Tilt taken out, Lift named Height again, and Bobbing named Wobble again'
}

# Takes the sample's Wobble out of its code: Wobble.cs keeps only the game's plugin, adding nothing,
# and Program.cs no longer registers it. What both held is kept for Undo-WobbleRemoval, and the files
# as the run found them for Restore-Wobble, if Edit-Wobble has not kept them already.
function Remove-Wobble {
    $script:wobbleOut = @{
        wobble  = [System.IO.File]::ReadAllBytes($script:wobbleFile)
        program = [System.IO.File]::ReadAllBytes($script:programFile)
    }
    if ($null -eq $script:wobbleKept) { $script:wobbleKept = $script:wobbleOut.wobble }
    if ($null -eq $script:programKept) { $script:programKept = $script:wobbleOut.program }
    $program = [System.Text.Encoding]::UTF8.GetString($script:wobbleOut.program)
    if (-not $program.Contains('Wobble.Register(world);') -or -not $program.Contains('<see cref="Wobble"/>')) {
        throw "Program.cs has changed; nothing to take Wobble out of"
    }
    $program = $program.Replace('Wobble.Register(world);', '').Replace('<see cref="Wobble"/>', 'Wobble')
    $plugin = "using Abyss.Core;`nusing Abyss.Orbit;`n`n" +
        "// Wobble taken out by inspect-editor.ps1, and put back before the run ends.`n" +
        "[assembly: AbyssPlugin<OrbitGame>]`n`nnamespace Abyss.Orbit;`n`n" +
        "/// <summary>The game's C#, adding nothing while Wobble is out.</summary>`n" +
        "public sealed class OrbitGame : IPlugin`n{`n    /// <inheritdoc/>`n    public void Build(Schedule schedule)`n    {`n    }`n}`n"
    [System.IO.File]::WriteAllText($script:wobbleFile, $plugin, (New-Object System.Text.UTF8Encoding $false))
    [System.IO.File]::WriteAllText($script:programFile, $program, (New-Object System.Text.UTF8Encoding $false))
    Write-Host '  Wobble.cs: Wobble taken out, the plugin left adding nothing; Program.cs no longer registers it'
}

# Puts Wobble back in the sample's code as Remove-Wobble found it, byte for byte.
function Undo-WobbleRemoval {
    [System.IO.File]::WriteAllBytes($script:wobbleFile, $script:wobbleOut.wobble)
    [System.IO.File]::WriteAllBytes($script:programFile, $script:wobbleOut.program)
    $script:wobbleOut = $null
    Write-Host '  Wobble.cs and Program.cs: Wobble put back'
}

# Puts the sample's Wobble and Program back as they were, if Edit-Wobble changed them.
function Restore-Wobble {
    if ($null -ne $script:wobbleKept) {
        [System.IO.File]::WriteAllBytes($script:wobbleFile, $script:wobbleKept)
        $script:wobbleKept = $null
        Write-Host '  Wobble.cs: put back'
    }
    if ($null -ne $script:programKept) {
        [System.IO.File]::WriteAllBytes($script:programFile, $script:programKept)
        $script:programKept = $null
        Write-Host '  Program.cs: put back'
    }
}

# Opens the sample's scene again through Ctrl+O, as the run found it, and checks that it opened with
# its 9 entities: the count is how many times the editor has said so by then, once from the command
# line and once for every Ctrl+O.
function Open-OrbitScene([IntPtr]$Window, [int]$Times) {
    Send-Chord 'o'
    Start-Sleep -Seconds 3
    if ([AbyssEditorWindow]::GetForegroundWindow() -eq $Window) { throw 'Ctrl+O opened no dialog' }
    Send-Text ($script:orbitSceneFile)
    Start-Sleep -Milliseconds 700
    Send-Text ('{ENTER}')
    Start-Sleep -Seconds 3
    Assert-Foreground $Window

    $opened = @(Get-Content $editor.Errors | Where-Object { $_.Contains('opened orbit.scene: 9 entities') })
    if ($opened.Count -ne $Times) { throw "the sample's scene did not open again with its 9 entities" }
}

# Throws unless both pyramids wrote Bobbing and not Wobble, holding what the sample's scene holds
# under Wobble: its Height as Lift, and its Speed.
function Assert-Bobbing($Saved, [string]$After) {
    $file = Read-Scene $script:orbitSceneFile
    foreach ($name in 'Pyramid 1', 'Pyramid 2') {
        $then = @(@($file['entities']) | Where-Object { $_['name'] -eq $name })[0]['components']['Wobble']
        $entity = @(@($Saved['entities']) | Where-Object { $_['name'] -eq $name })[0]
        if ($entity['components'].ContainsKey('Wobble')) { throw "after $After, $name wrote Wobble, which is called Bobbing now" }
        $now = $entity['components']['Bobbing']
        if ($null -eq $now) { throw "after $After, $name wrote no Bobbing" }
        if ([double]$now['Lift'] -ne [double]$then['Height'] -or [double]$now['Speed'] -ne [double]$then['Speed']) {
            throw "after $After, $name's Bobbing holds Lift $($now['Lift']) and Speed $($now['Speed']), where the file's Wobble holds Height $($then['Height']) and Speed $($then['Speed'])"
        }
        Write-Host "  after $After, $name's Bobbing holds Lift $($now['Lift']) and Speed $($now['Speed']): the file's Wobble's Height and Speed"
    }
}

# The sample's scene, as it was before the run: the game steps save the scene they opened through
# Save As, whose dialog offers this file's name, and a name typed over it that did not land would
# write over it -- as a Ctrl+S would, which writes a scene back to the file it came from. Put back
# byte for byte however the run ends, and said if it had to be.
$script:orbitSceneFile = Join-Path $repoRoot 'dotnet/samples/Abyss.Orbit/assets/scenes/orbit.scene'
$script:orbitSceneKept = $null

function Restore-OrbitScene {
    if ($null -ne $script:orbitSceneKept) {
        $now = [System.IO.File]::ReadAllBytes($script:orbitSceneFile)
        if ([Convert]::ToBase64String($now) -ne [Convert]::ToBase64String($script:orbitSceneKept)) {
            [System.IO.File]::WriteAllBytes($script:orbitSceneFile, $script:orbitSceneKept)
            Write-Host '  orbit.scene: the run had written it, and it is put back' -ForegroundColor Yellow
        }
        $script:orbitSceneKept = $null
    }
}

# The game the steps without -Game are written against: dotnet/samples/Abyss.CubeGrid, a light, a
# camera and four hundred cubes under Cube Grid (tools/make-cube-grid.cs). Its import cache is thrown
# away before it opens, so every run imports from nothing; its assets are put back as they were however
# the run ends, every file the run wrote, changed or made; and the editor's own icons are copied into
# them for the Project panel's steps, which open icons/logo, and taken away with the rest.
$script:gridFolder = Join-Path $repoRoot 'dotnet/samples/Abyss.CubeGrid'
$script:gridAssets = Join-Path $script:gridFolder 'assets'
$script:gridTitle = "Abyss.CubeGrid $([char]0x2014) AbyssEngine"
$script:gridKept = $null

function Open-Grid {
    Remove-Item (Join-Path $script:gridFolder 'cache') -Recurse -Force -ErrorAction SilentlyContinue
    $script:gridKept = @{
        Files   = @{}
        Folders = @(Get-ChildItem $script:gridAssets -Recurse -Directory | ForEach-Object { $_.FullName })
    }
    foreach ($file in Get-ChildItem $script:gridAssets -Recurse -File) {
        $script:gridKept.Files[$file.FullName] = [System.IO.File]::ReadAllBytes($file.FullName)
    }

    # The logos the Project panel's steps count tiles in: abyss_128.png the third, and a file named
    # drive-crate.png the ninth once a folder is made before them.
    $logo = New-Item -ItemType Directory -Force (Join-Path $script:gridAssets 'icons/logo')
    foreach ($name in 'abyss.ico', 'abyss_1024.png', 'abyss_128.png', 'abyss_16.png', 'abyss_24.png', 'abyss_256.png', 'abyss_32.png') {
        Copy-Item (Join-Path $repoRoot "assets/icons/logo/$name") $logo.FullName
    }

    # The Scene panel looking at the grid from where its Main Camera stands, the camera's outline in
    # front of it, as the editor keeps a scene's view (SceneViews): its pivot the grid's middle, and
    # its size that distance times the sine of half the panel's 45 degrees.
    $scene = Get-Content (Join-Path $script:gridAssets 'scenes/grid.scene') -Raw | ConvertFrom-Json
    $distance = ($scene.entities | Where-Object { $_.PSObject.Properties['name'] -and $_.name -eq 'Main Camera' }).transform.'translation.z'
    $id = ((Get-Content (Join-Path $script:gridFolder 'settings/build.json') -Raw | ConvertFrom-Json).scenes | Select-Object -First 1).guid
    $views = [ordered]@{
        version   = 1
        lastScene = $id
        scenes    = @{ $id = [ordered]@{ pivot = @(0, 0, 0); rotation = @(0, 0, 0, 1); size = $distance * [Math]::Sin([Math]::PI / 8); orthographic = $false; twoD = $false } }
    }
    $cache = New-Item -ItemType Directory -Force (Join-Path $script:gridFolder 'cache')
    [System.IO.File]::WriteAllText((Join-Path $cache.FullName 'scene-views.json'), ($views | ConvertTo-Json -Depth 5))
}

function Restore-Grid {
    if ($null -eq $script:gridKept) { return }

    foreach ($file in Get-ChildItem $script:gridAssets -Recurse -File) {
        if (-not $script:gridKept.Files.ContainsKey($file.FullName)) { Remove-Item $file.FullName -Force }
    }
    foreach ($folder in @(Get-ChildItem $script:gridAssets -Recurse -Directory | Sort-Object { $_.FullName.Length } -Descending)) {
        if ($script:gridKept.Folders -notcontains $folder.FullName) { Remove-Item $folder.FullName -Recurse -Force }
    }
    foreach ($path in $script:gridKept.Files.Keys) {
        $was = $script:gridKept.Files[$path]
        if (-not (Test-Path $path) -or [Convert]::ToBase64String([System.IO.File]::ReadAllBytes($path)) -ne [Convert]::ToBase64String($was)) {
            [System.IO.File]::WriteAllBytes($path, $was)
            Write-Host "  $($path.Substring($script:gridAssets.Length + 1)): the run had changed it, and it is put back" -ForegroundColor Yellow
        }
    }

    $script:gridKept = $null
}

# Saves the open scene through Save As -- Ctrl+Shift+S, since Ctrl+S writes a scene opened from a
# file back to that file -- and the platform's own dialog, to a path typed into it.
# The dialog is a window of somebody else's on a thread of its own, so what is typed goes to whatever
# is in front -- which is the dialog, by then.
function Save-SceneAs([IntPtr]$Window, [string]$Path) {
    # One an earlier run left would make the dialog stop to ask about replacing it -- and the Enter
    # below answers the question it asks first -- and would pass the check whatever was written.
    if (Test-Path $Path) { Remove-Item $Path }

    Send-Chord 's' -Shift
    Start-Sleep -Seconds 3
    if ([AbyssEditorWindow]::GetForegroundWindow() -eq $Window) { throw 'Ctrl+Shift+S opened no dialog' }

    Send-Text ($Path)
    Start-Sleep -Milliseconds 700
    Send-Text ('{ENTER}')
    Start-Sleep -Seconds 3

    if (-not (Test-Path $Path)) { throw "nothing was written to $Path" }
    Write-Host "  wrote $([int]((Get-Item $Path).Length / 1024)) KB of scene to $(Split-Path -Leaf $Path)"
}

# A scene file as dictionaries, read with the framework's own reader, which takes the empty key an
# enum that is a component itself is written under.
function Read-Scene([string]$Path) {
    Add-Type -AssemblyName System.Web.Extensions
    $reader = New-Object System.Web.Script.Serialization.JavaScriptSerializer
    $reader.MaxJsonLength = [int]::MaxValue
    return $reader.DeserializeObject([System.IO.File]::ReadAllText($Path))
}

# Throws where a saved transform holds what a load starts it as -- the identity -- since a scene
# leaves out a field that holds what a load gives it. Returns how many fields were written.
function Assert-NothingStartedWritten($Saved) {
    $identity = @{ 'rotation.w' = 1; 'scale.x' = 1; 'scale.y' = 1; 'scale.z' = 1 }
    $written = 0
    foreach ($entity in @($Saved['entities'])) {
        if (-not $entity.ContainsKey('transform')) { continue }
        foreach ($field in @($entity['transform'].Keys)) {
            $written++
            $starts = if ($identity.ContainsKey($field)) { $identity[$field] } else { 0 }
            if ([double]$entity['transform'][$field] -eq $starts) {
                throw "'$($entity['name'])' wrote its $field of $starts, which a load starts it as"
            }
        }
    }
    return $written
}

# The sample's Rust, as it was before Edit-OrbitRust, to be put back byte for byte however the run
# ends.
$script:orbitRustFile = Join-Path $repoRoot 'dotnet/samples/Abyss.Orbit/rust/src/lib.rs'
$script:orbitRustKept = $null

# Makes the sample's OrbitPlacing panic on a negative radius, keeping what the file held. The game
# is built with it before the editor starts, since a game's Rust is built only when the editor
# opens it.
function Edit-OrbitRust {
    $script:orbitRustKept = [System.IO.File]::ReadAllBytes($script:orbitRustFile)
    $text = [System.Text.Encoding]::UTF8.GetString($script:orbitRustKept)
    $anchor = '        put(orbit, &mut transform);'
    if (-not $text.Contains($anchor)) {
        throw "the sample's lib.rs has changed; nothing to put the assert! before"
    }
    $newline = if ($text.Contains("`r`n")) { "`r`n" } else { "`n" }
    $assert = '        assert!(orbit.radius >= 0.0, "an orbit''s radius cannot be negative: {}", orbit.radius);'
    $text = $text.Replace($anchor, $assert + $newline + $anchor)

    # And Orbit's insert hook panics on an entity called Doomed: a panic under a call the editor
    # makes, which a game's schedule does not catch, so it reaches the engine's boundary.
    $require = '#[require(Transform)]'
    if (-not $text.Contains($require)) {
        throw "the sample's lib.rs has changed; nothing to put the hook beside"
    }
    $text = $text.Replace($require, $require + $newline + '#[component(on_insert = refuse_doomed)]')
    $hook = @(
        '',
        '/// Added by inspect-editor.ps1 and taken out again.',
        'fn refuse_doomed(',
        '    world: bevy_ecs::world::DeferredWorld,',
        '    context: bevy_ecs::lifecycle::HookContext,',
        ') {',
        '    let name = world.get::<bevy_ecs::name::Name>(context.entity);',
        '    if name.is_some_and(|name| name.as_str() == "Doomed") {',
        '        panic!("an orbit cannot be added to Doomed");',
        '    }',
        '}',
        '')
    $text = $text.TrimEnd() + $newline + ($hook -join $newline)

    # And OrbitPlugin adds Bevy's clock if it is not there, as a crate from Bevy's ecosystem does,
    # and says what it found. It is installed after the window, the assets and the renderer, so it
    # should find the engine's clock and the renderer's sub-app; installed before them, as it once
    # was, it added a clock of its own and the engine's own addition ended the editor.
    $build = '        app.register_type::<Orbit>()'
    if (-not $text.Contains($build)) {
        throw "the sample's lib.rs has changed; nothing to put the clock before"
    }
    $asking = @(
        '        // Added by inspect-editor.ps1 and taken out again.',
        '        let clock = app.is_plugin_added::<bevy_time::TimePlugin>();',
        '        if !clock {',
        '            app.add_plugins(bevy_time::TimePlugin);',
        '        }',
        '        let found: Vec<String> =',
        '            app.sub_apps().sub_apps.keys().map(|label| format!("{label:?}")).collect();',
        '        let clock = if clock { "there" } else { "missing" };',
        '        eprintln!("orbit found Bevy''s clock {clock}, and sub-apps {found:?}");',
        '')
    $text = $text.Replace($build, ($asking -join $newline) + $build)

    # And Orbit's speed is called pace, saying it was called speed, as a C# script's field says
    # it with [FormerlySerializedAs]. The sample's scene was written before, and holds
    # speed; it should open with its values where pace is now, and save them under that name.
    $field = '    pub speed: f32,'
    if (-not $text.Contains($field)) {
        throw "the sample's lib.rs has changed; no speed to rename"
    }
    $text = [regex]::Replace($text, '\bspeed\b', 'pace')
    $text = $text.Replace('    pub pace: f32,', '    #[reflect(@abyss_ffi::FormerlySerializedAs("speed"))]' + $newline + '    pub pace: f32,')

    # And Orbit itself is called Orbiting, saying it was called Orbit, on the type (
    # remainder). The sample's scene names Orbit; it should open into Orbiting, and save under that
    # name. The panic above is on Orbiting's hook, and typing 'orbit' still finds it in the list.
    $struct = 'pub struct Orbit {'
    if (-not $text.Contains($struct)) {
        throw "the sample's lib.rs has changed; no Orbit to rename"
    }
    $text = [regex]::Replace($text, '\bOrbit\b', 'Orbiting')
    $text = $text.Replace('pub struct Orbiting {', '#[reflect(@abyss_ffi::FormerlySerializedAs("Orbit"))]' + $newline + 'pub struct Orbiting {')

    [System.IO.File]::WriteAllText($script:orbitRustFile, $text, (New-Object System.Text.UTF8Encoding $false))
    Write-Host "  lib.rs: OrbitPlacing panics on a negative radius, Orbit on an entity called Doomed, OrbitPlugin adds Bevy's clock if it is missing, Orbit's speed is called pace, and Orbit is called Orbiting"
}

# Puts the sample's Rust back as it was, if Edit-OrbitRust changed it. The next build of the game
# builds it again.
function Restore-OrbitRust {
    if ($null -ne $script:orbitRustKept) {
        [System.IO.File]::WriteAllBytes($script:orbitRustFile, $script:orbitRustKept)
        $script:orbitRustKept = $null
        Write-Host '  lib.rs: put back'
    }
}

# Waits until the editor has said something a number of times in its log, which it writes to
# standard error: how long a build takes is the SDK's business, and a fixed wait would be too short
# on a cold machine and slow on a warm one.
# How many times the editor has said something in its log so far.
function Measure-Said([string]$Text) {
    if (-not (Test-Path $editor.Errors)) { return 0 }
    return @(Get-Content $editor.Errors | Where-Object { $_.Contains($Text) }).Count
}

function Wait-Said([string]$Text, [int]$Times, [int]$Seconds = 120) {
    $deadline = (Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $deadline) {
        if ($editor.Process.HasExited) { throw "the editor stopped while waiting for '$Text'" }
        if (Test-Path $editor.Errors) {
            $found = @(Get-Content $editor.Errors | Where-Object { $_.Contains($Text) })
            if ($found.Count -ge $Times) { return }
        }
        Start-Sleep -Milliseconds 500
    }

    throw "the editor did not say '$Text' within $Seconds s"
}

function Stop-Editor($Editor) {
    if ($Editor.Process.HasExited -and $Editor.Process.ExitCode -eq $script:expectedExit) {
        Write-Host "  the editor had stopped, as the run meant it to, with exit code $script:expectedExit"
    }
    elseif ($Editor.Process.HasExited) {
        Write-Host "THE EDITOR DIED: exit code $($Editor.Process.ExitCode)" -ForegroundColor Red
    }
    else {
        # Asked to close first, as its window's close button asks, when nothing it started is still
        # running: an editor killed while its GPU is drawing can be left with a thread in the graphics
        # driver, dead to every kill, holding its files and its video memory until the GPU itself is
        # restarted. Its own window, not a panel's, which would close the panel only.
        # Killed if it has not gone in ten seconds.
        $children = @(Get-CimInstance Win32_Process -Filter "ParentProcessId = $($Editor.Process.Id)" -ErrorAction SilentlyContinue)
        if ($children.Count -eq 0 -and $Editor.Window -ne [IntPtr]::Zero) {
            [void][AbyssEditorWindow]::PostMessageW($Editor.Window, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)   # WM_CLOSE

            # A run changes the scene, so the editor asks whether to save it before it goes; N is
            # Don't Save. Only while it is in front, as every key this sends: never taken by force.
            if (-not $Editor.Process.WaitForExit(3000) -and [AbyssEditorWindow]::GetForegroundWindow() -eq $Editor.Window) {
                $scan = [byte][AbyssEditorWindow]::MapVirtualKey(0x4E, 0)
                [AbyssEditorWindow]::keybd_event(0x4E, $scan, 0, [IntPtr]::Zero)
                [AbyssEditorWindow]::keybd_event(0x4E, $scan, 2, [IntPtr]::Zero)
            }

            [void]$Editor.Process.WaitForExit(10000)
        }

        Stop-Tree $Editor.Process
    }

    Start-Sleep -Milliseconds 400
}

# Ends the editor and whatever it started. An editor with a game open builds it with the .NET SDK,
# which runs cargo, and a Kill of the editor alone leaves cargo and rustc running after it.
function Stop-Tree($Process) {
    if ($Process.HasExited) { return }

    if ([System.Environment]::OSVersion.Platform -eq 'Win32NT') {
        & taskkill.exe /PID $Process.Id /T /F 2>&1 | Out-Null
    }
    else {
        $Process.Kill()
    }

    $Process.WaitForExit(5000) | Out-Null
}

# The coordinates below are about the default arrangement, so the saved one is moved out of the
# way rather than reset -- which would be the same thing to the editor and a loss to whoever had
# arranged it. It lives beside the executable now rather than in the roaming profile, because it
# is the library that writes it and the library is given a path.
$layout = Join-Path (Split-Path -Parent $exe) 'layout.ini'
$stashed = "$layout.inspect-stash"
$hadLayout = Test-Path $layout
if ($hadLayout) { Move-Item $layout $stashed -Force }

$editor = $null

try {
    # What the person running this had copied, put back at the end: the editor's copy and paste go
    # through the platform's clipboard, and this run reads and writes it to check they do.
    $script:keptClipboard = Get-Clipboard -Raw -ErrorAction SilentlyContinue

    if ($Game) {
        # "Abyss.Orbit -- AbyssEngine", after the open scene, with the dash spelled as a code point
        # for the reason the Russian search below is: this file has no byte order mark.
        $folder = (Resolve-Path (Join-Path $repoRoot $Game)).Path
        $gameTitle = "$(Split-Path -Leaf $folder) $([char]0x2014) AbyssEngine"

        # Built here rather than by the editor, whose build of a game's Rust in Release can take
        # longer than Start-Editor waits for a window.
        if (-not $NoInput) {
            $script:orbitSceneKept = [System.IO.File]::ReadAllBytes($script:orbitSceneFile)
            Edit-OrbitRust
            & dotnet build $folder -c $Configuration -nologo -nodeReuse:false -v q | Out-Host
            if ($LASTEXITCODE -ne 0) { throw "the game did not build with the panicking OrbitPlacing" }
        }

        $editor = Start-Editor 'game' @('--project', "`"$folder`"", '--scene', 'scenes/orbit.scene') $gameTitle
        $window = $editor.Window

        Save-Shot $window 'game-opened'

        if (-not $NoInput) {
            Invoke-GameSteps $window
        }

        Write-Host ''
        Write-Host '--- what the editor wrote to stderr ---'
        if (Test-Path $editor.Errors) { Get-Content $editor.Errors | Select-Object -First 20 }
        return
    }

    Open-Grid
    $editor = Start-Editor 'first' @('--project', "`"$script:gridFolder`"", '--scene', 'scenes/grid.scene') $script:gridTitle
    $window = $editor.Window

    Save-Shot $window 'opened'

    if (-not $NoInput) {
        # The pointer over the splitter between the hierarchy and the scene has to say it can be
        # dragged. Read back from the platform, because the whole chain is the claim: Dear ImGui
        # asks for the arrow, the interface passes it to the engine, Bevy to winit, winit to Win32.
        Assert-Foreground $window
        $rect = New-Object AbyssEditorWindow+RECT
        [void][AbyssEditorWindow]::GetWindowRect($window, [ref]$rect)
        [void][AbyssEditorWindow]::SetCursorPos(($rect.Left + 296), ($rect.Top + 300))
        Start-Sleep -Milliseconds 700
        $shape = Get-CursorShape
        if ($shape -ne 'left-right') { throw "the pointer over the splitter was '$shape', not the left-right arrow" }
        Write-Host '  over the splitter: the left-right arrow'

        # The Game panel: the grid through the camera its scene holds, far enough back to see all of
        # it. Ctrl+2, then Ctrl+1 back.
        Send-Chord '2'
        Start-Sleep -Milliseconds 900
        Save-Shot $window 'game-view'
        Send-Chord '1'
        Start-Sleep -Milliseconds 600

        # That camera in the inspector: one Camera section under the transform, its
        # Projection from a list, then Field of View -- a slider, its grab Dear ImGui's blue -- then
        # Clipping Planes, Near above Far. A number's text is 222 bright on its box.
        Save-Shot $window 'camera-before'
        Invoke-Click $window 100 211 900
        Save-Shot $window 'camera-section'

        # Picked, the camera's view is drawn over the Scene panel's, the middle dot of its far side on
        # the view's top edge; and nothing of it over the row of tools above the view, which is as it
        # was before, to the pixel. It was drawn over the row, and the camera's lines with it. From
        # x 300, past the splitter at the panel's left, which the pointer before the click lit.
        $rowOverlaid = [AbyssShotPixels]::Differ("$Shot-camera-before.png", "$Shot-camera-section.png", 300, 77, 1120, 109)
        $edgeOverlaid = [AbyssShotPixels]::Differ("$Shot-camera-before.png", "$Shot-camera-section.png", 300, 109, 1120, 116)
        Write-Host "  Main Camera picked: the Scene panel's row of tools $rowOverlaid pixels changed, the top of the view $edgeOverlaid"
        if ($edgeOverlaid -lt 10) { throw "the picked camera's shape does not reach the view's top, so its row proves nothing: $edgeOverlaid pixels" }
        if ($rowOverlaid -ne 0) { throw "the picked camera's shape is drawn over the Scene panel's row of tools: $rowOverlaid pixels" }

        # The hierarchy's + has its icon in its middle, where it was up and to the left of it. The
        # button is as tall as the search box beside it, which is FrameBg, and ends two pixels before.
        $search = [AbyssShotPixels]::Bounds("$Shot-camera-section.png", 20, 84, 290, 110, 43, 48, 61, 2)
        $tall = $search[3] - $search[1] + 1
        $plus = @(($search[0] - 2 - $tall), $search[1], ($search[0] - 3), $search[3])
        $plusOff = Get-IconOffset "$Shot-camera-section.png" $plus
        Write-Host "  the hierarchy's + at $($plus -join ', '): its icon $($plusOff -join ', ') from its middle"
        if ([Math]::Abs($plusOff[0]) -gt 1 -or [Math]::Abs($plusOff[1]) -gt 1) { throw "the hierarchy's + is not in the middle of its button: $($plusOff -join ', ')" }
        $grab = [AbyssShotPixels]::Near("$Shot-camera-section.png", 1256, 315, 1426, 336, 56, 97, 153, 6)
        $near = [AbyssShotPixels]::Near("$Shot-camera-section.png", 1290, 343, 1426, 364, 222, 222, 222, 30)
        $far = [AbyssShotPixels]::Near("$Shot-camera-section.png", 1290, 371, 1426, 392, 222, 222, 222, 30)
        Write-Host "  the camera's Field of View slider: $grab pixels of its grab; Near $near and Far $far bright pixels"
        if ($grab -lt 20) { throw "Field of View was not a slider under Projection: $grab pixels of a grab" }
        if ($near -lt 10 -or $far -lt 10) { throw "the clipping planes were not under Field of View: Near $near, Far $far" }

        # The camera's Order, a whole number, dragged forty pixels: a whole number a pixel, and
        # still there once let go of -- where it moved a hundredth a pixel, shown as fractions the
        # world had cut off, and went back to 0 when let go of. Ctrl+Z puts it back.
        Invoke-Drag $window 1300 465 40
        Invoke-Hover $window 700 560 1200
        Save-Shot $window 'camera-order-dragged'
        Send-Chord 'z'
        Start-Sleep -Milliseconds 700
        Invoke-Hover $window 700 560 1200
        Save-Shot $window 'camera-order-undone'
        $dragged = [AbyssShotPixels]::Differ("$Shot-camera-section.png", "$Shot-camera-order-dragged.png", 1256, 455, 1426, 476)
        $undone = [AbyssShotPixels]::Differ("$Shot-camera-section.png", "$Shot-camera-order-undone.png", 1256, 455, 1426, 476)
        Write-Host "  the camera's Order dragged: $dragged pixels of its box changed; Ctrl+Z, $undone from as it was"
        if ($dragged -lt 10) { throw "the camera's Order went back to what it was once let go of: $dragged pixels changed" }
        if ($undone -ne 0) { throw "Ctrl+Z did not put the camera's Order back: $undone pixels differ" }

        # Made orthographic from the list, its item the second, 20 pixels a line under the box: it
        # starts at a Size of 5, a plain number where the slider was, and the Game view through
        # the camera fills with the grid, where Bevy's own orthographic projection, one world unit
        # to a pixel, left it a speck -- more than 99% of the view the Game panel's background,
        # (89, 97, 116), where perspective leaves 57%. The size dragged a little further zooms the
        # view out; Ctrl+Z twice makes the camera perspective again, the view as it was.
        Invoke-Click $window 1340 297 900
        Save-Shot $window 'camera-projection-list'
        Invoke-Click $window 1320 344 900
        Invoke-Hover $window 700 560 600
        Save-Shot $window 'camera-orthographic'
        $grab = [AbyssShotPixels]::Near("$Shot-camera-orthographic.png", 1256, 315, 1426, 336, 56, 97, 153, 6)
        $size = [AbyssShotPixels]::Near("$Shot-camera-orthographic.png", 1256, 315, 1426, 336, 222, 222, 222, 30)
        Write-Host "  made orthographic, its Size: $size bright pixels, $grab of a slider's grab"
        if ($grab -ne 0 -or $size -lt 5) { throw "Size was not where Field of View was: $size bright pixels, $grab of a grab" }
        Send-Chord '2'
        Start-Sleep -Milliseconds 900
        Save-Shot $window 'game-orthographic'
        Send-Chord '1'
        Start-Sleep -Milliseconds 600
        Invoke-Drag $window 1300 325 120
        Invoke-Hover $window 700 560 600
        Save-Shot $window 'camera-sized'
        Send-Chord '2'
        Start-Sleep -Milliseconds 900
        Save-Shot $window 'game-sized'
        Send-Chord '1'
        Start-Sleep -Milliseconds 600
        Send-Chord 'z'
        Start-Sleep -Milliseconds 700
        Send-Chord 'z'
        Start-Sleep -Milliseconds 700
        Send-Chord '2'
        Start-Sleep -Milliseconds 900
        Save-Shot $window 'game-perspective-back'
        Send-Chord '1'
        Start-Sleep -Milliseconds 600
        $made = [AbyssShotPixels]::Differ("$Shot-game-view.png", "$Shot-game-orthographic.png", 300, 80, 1120, 590)
        $empty = [AbyssShotPixels]::Near("$Shot-game-orthographic.png", 300, 80, 1120, 590, 89, 97, 116, 3)
        $zoomed = [AbyssShotPixels]::Differ("$Shot-game-orthographic.png", "$Shot-game-sized.png", 300, 80, 1120, 590)
        $unmade = [AbyssShotPixels]::Differ("$Shot-game-view.png", "$Shot-game-perspective-back.png", 300, 80, 1120, 590)
        Write-Host "  made orthographic, the Game view changed $made pixels, $empty of 418200 left background; sized, $zoomed more; Ctrl+Z twice, $unmade from as it was"
        if ($made -lt 20000) { throw "choosing Orthographic did not change the Game view: $made pixels" }
        if ($empty -gt 209100) { throw "made orthographic, the grid did not fill the Game view: $empty of its 418200 pixels are background" }
        if ($zoomed -lt 20000) { throw "the size dragged did not zoom the Game view: $zoomed pixels" }
        if ($unmade -gt 2000) { throw "Ctrl+Z did not make the camera perspective again: $unmade pixels of the Game view differ" }

        # The hierarchy arranged by dragging: a row dropped onto another goes under it, and one
        # dropped at the top or bottom of a row moves above or below it. Main Camera dragged onto
        # the middle of Directional Light's row: the row outlined while it is over it, in the drop
        # target's light blue, and let go of, the camera under the light -- where it is in the world
        # kept, so the Game view through it is as it was. Then Cube Grid dragged to the top quarter
        # of the light's row: a line along its top, and let go of, the grid first. Each taken back
        # with Ctrl+Z, and the rows as they were: those under the scene's row, whose name is marked
        # with an asterisk once anything has changed.
        $rows = @(8, 189, 290, 590)
        Send-Chord '2'
        Start-Sleep -Milliseconds 900
        Save-Shot $window 'arrange-game-before'
        Send-Chord '1'
        Start-Sleep -Milliseconds 600
        Save-Shot $window 'arrange-before'

        Invoke-DragTo $window 100 211 110 196 'arrange-onto'
        $outline = [AbyssShotPixels]::Near("$Shot-arrange-onto.png", 8, 187, 292, 207, 122, 186, 255, 40)
        Invoke-Hover $window 1285 450 400
        Save-Shot $window 'arrange-under'
        $changed = [AbyssShotPixels]::Differ("$Shot-arrange-before.png", "$Shot-arrange-under.png", 8, 187, 290, 219)
        $below = [AbyssShotPixels]::Differ("$Shot-arrange-before.png", "$Shot-arrange-under.png", 8, 220, 290, 590)
        Send-Chord '2'
        Start-Sleep -Milliseconds 900
        Save-Shot $window 'arrange-game-under'
        Send-Chord '1'
        Start-Sleep -Milliseconds 600
        $moved = [AbyssShotPixels]::Differ("$Shot-arrange-game-before.png", "$Shot-arrange-game-under.png", 300, 80, 1120, 590)
        Write-Host "  Main Camera onto Directional Light: $outline pixels of outline over it; the two rows $changed pixels changed and the rows under them $below; the Game view $moved"
        if ($outline -lt 100) { throw "the light's row was not outlined while the camera was over it: $outline pixels" }
        if ($changed -lt 100) { throw "the camera did not go under the light: $changed pixels of their rows changed" }
        if ($below -ne 0) { throw "the rows under them changed: $below pixels" }
        if ($moved -gt 2000) { throw "the camera did not stay where it was in the world: $moved pixels of the Game view changed" }

        # And dragged back out, to the top quarter of Cube Grid's row, where it was: its transform
        # what it was to the last digit, so the rows, the inspector and the Game view are as they
        # were, pixel for pixel. A move out and back once gave a scale of 1 back as 0.999999.
        Invoke-DragTo $window 100 211 110 220 'arrange-out-drag'
        Invoke-Hover $window 1285 450 400
        Save-Shot $window 'arrange-out'
        $rowsOut = [AbyssShotPixels]::Differ("$Shot-arrange-before.png", "$Shot-arrange-out.png", $rows[0], $rows[1], $rows[2], $rows[3])
        $inspectorOut = [AbyssShotPixels]::Differ("$Shot-arrange-before.png", "$Shot-arrange-out.png", 1130, 80, 1440, 590)
        Send-Chord '2'
        Start-Sleep -Milliseconds 900
        Save-Shot $window 'arrange-game-out'
        Send-Chord '1'
        Start-Sleep -Milliseconds 600
        $gameOut = [AbyssShotPixels]::Differ("$Shot-arrange-game-before.png", "$Shot-arrange-game-out.png", 300, 80, 1120, 590)
        Write-Host "  and back out: $rowsOut pixels of the rows differ, $inspectorOut of the inspector and $gameOut of the Game view"
        if ($rowsOut -ne 0) { throw "the camera did not go back where it was: $rowsOut pixels of the hierarchy differ" }
        if ($inspectorOut -ne 0) { throw "the camera's transform is not what it was: $inspectorOut pixels of the inspector differ" }
        if ($gameOut -ne 0) { throw "the camera is not where it was: $gameOut pixels of the Game view differ" }

        # Both moves taken back, the last first.
        Send-Chord 'z'
        Start-Sleep -Milliseconds 600
        Send-Chord 'z'
        Start-Sleep -Milliseconds 900
        Save-Shot $window 'arrange-undone'
        $back = [AbyssShotPixels]::Differ("$Shot-arrange-before.png", "$Shot-arrange-undone.png", $rows[0], $rows[1], $rows[2], $rows[3])
        if ($back -ne 0) { throw "Ctrl+Z did not put the camera back: $back pixels of the hierarchy differ" }

        # Against the hierarchy with the grid picked, as a drop picks what it moved and its undo
        # picks it again.
        Invoke-Click $window 100 226 700
        Invoke-Hover $window 1285 450 400
        Save-Shot $window 'arrange-grid-picked'

        Invoke-DragTo $window 100 226 110 190 'arrange-above'
        $line = [AbyssShotPixels]::Near("$Shot-arrange-above.png", 8, 185, 292, 193, 122, 186, 255, 40)
        Invoke-Hover $window 1285 450 400
        Save-Shot $window 'arrange-reordered'
        $reordered = [AbyssShotPixels]::Differ("$Shot-arrange-grid-picked.png", "$Shot-arrange-reordered.png", 8, 187, 290, 219)
        Write-Host "  Cube Grid above Directional Light: $line pixels of line; the first rows $reordered pixels changed"
        if ($line -lt 100) { throw "no line was drawn above the light's row: $line pixels" }
        if ($reordered -lt 100) { throw "the grid did not go first: $reordered pixels of the first rows changed" }

        Send-Chord 'z'
        Start-Sleep -Milliseconds 900
        Save-Shot $window 'arrange-reundone'
        $back = [AbyssShotPixels]::Differ("$Shot-arrange-grid-picked.png", "$Shot-arrange-reundone.png", $rows[0], $rows[1], $rows[2], $rows[3])
        if ($back -ne 0) { throw "Ctrl+Z did not put the grid back: $back pixels of the hierarchy differ" }
        Write-Host '  both taken back: the hierarchy as it was'

        # Cube Grid deleted with the four hundred cubes under it: the Scene view empties,
        # and one Ctrl+Z puts all 401 back as they were -- every value kept whole, as Stop keeps a
        # world's -- so the Scene view is as it was to the pixel, and so are the rows above the
        # cubes, the grid picked, and each cube's row as far as its name. The cubes have no names,
        # so a row reads its entity's number, and what comes back is another entity with another
        # number.
        Invoke-Click $window 100 226 700
        Invoke-Hover $window 1285 450 400
        Save-Shot $window 'grid-picked'
        Send-Key 0x2E -Extended 1500
        Save-Shot $window 'grid-deleted'
        Send-Chord 'z'
        Start-Sleep -Milliseconds 1500
        Invoke-Hover $window 1285 450 400
        Save-Shot $window 'grid-back'
        $emptied = [AbyssShotPixels]::Differ("$Shot-grid-picked.png", "$Shot-grid-deleted.png", 300, 80, 1120, 590)
        $gridBack = [AbyssShotPixels]::Differ("$Shot-grid-picked.png", "$Shot-grid-back.png", 300, 80, 1120, 590)
        $gridRows = [AbyssShotPixels]::Differ("$Shot-grid-picked.png", "$Shot-grid-back.png", $rows[0], $rows[1], $rows[2], 233) +
            [AbyssShotPixels]::Differ("$Shot-grid-picked.png", "$Shot-grid-back.png", $rows[0], 234, 84, $rows[3])
        $gridNumbers = [AbyssShotPixels]::Differ("$Shot-grid-picked.png", "$Shot-grid-back.png", 85, 234, $rows[2], $rows[3])
        Write-Host "  Cube Grid deleted with its 400 cubes: the Scene view $emptied pixels changed; Ctrl+Z, and it differs by $gridBack, the rows by $gridRows but for the cubes' numbers, $gridNumbers"
        if ($emptied -lt 5000) { throw "deleting Cube Grid left the Scene view as it was: $emptied pixels changed" }
        if ($gridBack -ne 0) { throw "Ctrl+Z did not put the grid back as it was: $gridBack pixels of the Scene view differ" }
        if ($gridRows -ne 0) { throw "Ctrl+Z did not put the grid's rows back as they were: $gridRows pixels differ" }

        # Cube Grid duplicated with Ctrl+D, with the four hundred cubes under it, folded first so its
        # rows do not push the copy's out of sight: Cube Grid (1) goes right after it, picked, exactly
        # where it is, so the Scene view is as it was to the pixel; dragged by its Position X, eight
        # hundred cubes are drawn, four hundred moved. Ctrl+Z takes the drag back and Ctrl+Z the copy,
        # and the Scene view and the rows are as they were, the grid picked again by a click and then
        # opened, as the steps after this one expect it.
        Invoke-Click $window 38 226 700
        Invoke-Hover $window 1285 450 400
        Save-Shot $window 'grid-dup-before'
        Send-Chord 'd'
        Start-Sleep -Milliseconds 2000
        Invoke-Hover $window 1285 450 400
        Save-Shot $window 'grid-dup-made'
        Invoke-Drag $window 1290 185 70
        Invoke-Hover $window 1285 450 400
        Save-Shot $window 'grid-dup-moved'
        Send-Chord 'z'
        Start-Sleep -Milliseconds 900
        Send-Chord 'z'
        Start-Sleep -Milliseconds 1500
        Invoke-Click $window 100 226 700
        Invoke-Hover $window 1285 450 400
        Save-Shot $window 'grid-dup-undone'
        Invoke-Click $window 38 226 700
        $gridOverlaid = [AbyssShotPixels]::Differ("$Shot-grid-dup-before.png", "$Shot-grid-dup-made.png", 300, 80, 1120, 590)
        $gridCopyRows = [AbyssShotPixels]::Differ("$Shot-grid-dup-before.png", "$Shot-grid-dup-made.png", $rows[0], 234, $rows[2], $rows[3])
        $gridMoved = [AbyssShotPixels]::Differ("$Shot-grid-dup-before.png", "$Shot-grid-dup-moved.png", 300, 80, 1120, 590)
        $gridUndoneView = [AbyssShotPixels]::Differ("$Shot-grid-dup-before.png", "$Shot-grid-dup-undone.png", 300, 80, 1120, 590)
        $gridUndoneRows = [AbyssShotPixels]::Differ("$Shot-grid-dup-before.png", "$Shot-grid-dup-undone.png", $rows[0], $rows[1], $rows[2], $rows[3])
        Write-Host "  Cube Grid duplicated with Ctrl+D: the Scene view $gridOverlaid pixels from before, the rows below the grid's $gridCopyRows changed; the copy dragged, $gridMoved; both taken back, the Scene view $gridUndoneView, the rows $gridUndoneRows"
        if ($gridCopyRows -lt 500) { throw "Ctrl+D made no rows for a copy of Cube Grid: $gridCopyRows pixels changed" }
        if ($gridOverlaid -ne 0) { throw "the copy of Cube Grid is not where the grid is: $gridOverlaid pixels of the Scene view differ" }
        if ($gridMoved -lt 5000) { throw "dragging the copy's Position X did not move its cubes: $gridMoved pixels of the Scene view changed" }
        if ($gridUndoneView -ne 0) { throw "Ctrl+Z twice did not leave the Scene view as it was: $gridUndoneView pixels differ" }
        if ($gridUndoneRows -ne 0) { throw "Ctrl+Z twice did not leave the rows as they were: $gridUndoneRows pixels differ" }

        # The coordinates below are measured off a screenshot and are therefore in *window* space,
        # which is what Invoke-Click offsets from -- the title bar and the frame are included. The
        # first attempt at them was in client space, which put every click about thirty pixels too
        # high and focused the panel's tab instead of the control under it.

        # The grid is the third row: the editor's own window and the camera that draws its panels
        # used to be listed above it, and are the engine's machinery now, behind the Engine toggle.
        # Fold a row, before a search hides the one that has children. This is the step the editor
        # died on: closing a row rewrites the list the panel is walking, so folding it where it is
        # clicked ends the frame in an exception rather than in a fold.
        Invoke-Click $window 38 226 700
        Save-Shot $window 'folded'

        # And open it again, so the rest of the run starts from the arrangement it expects.
        Invoke-Click $window 38 226 700

        # Pick one of the cubes under it, a level down. Its highlight should run the width of the
        # panel, from the edge under the indentation to the scroll bar -- which is what it did not
        # do when somebody sent a screenshot of it stopping where the indentation ended.
        Invoke-Click $window 150 262 700
        Save-Shot $window 'nested-selected'

        # Turn this one about Y from the middle box of its Rotation row. Reported as ignored, once:
        # the spin system set every rotation from an angle it kept, so the edit was put back before
        # it was drawn. Nothing turns while the scene is edited now, until Play. The last picture,
        # four seconds later, is the one that says it stayed.
        Save-Shot $window 'cube-still'
        Invoke-Drag $window 1350 213 60
        Save-Shot $window 'cube-rotated'

        # Longer than the inspector holds a value it is waiting to see back, three seconds: past
        # that, what it shows is what the world has, and not what was typed.
        Start-Sleep -Milliseconds 4000
        Save-Shot $window 'cube-still-rotated'

        # The cube's speed says how it is shown: [Range] makes it a slider and [Tooltip] says what
        # it means when the pointer rests on its name, on the left of its row. The name was once at
        # the editor's right-hand edge, where a tooltip left to the library hung past the window and
        # opened as a window of its own -- so the editor's windows are still counted while it shows.
        $before = Get-EditorWindowCount $script:EditorId
        Invoke-Hover $window 1180 409 1500
        $during = Get-EditorWindowCount $script:EditorId
        Save-Shot $window 'speed-tooltip'
        if ($during -ne $before) { throw "the tooltip opened a window of its own: $before windows before, $during while it showed" }
        Write-Host "  the speed's tooltip: $during window(s), as before it"

        # A click three quarters of the way along the slider sets the speed there, which a click on
        # an ordinary number does not; Ctrl+Z puts it back.
        Invoke-Click $window 1329 409 700
        Save-Shot $window 'speed-slid'
        Send-Chord 'z'
        Start-Sleep -Milliseconds 700
        Save-Shot $window 'speed-undone'

        # The cube's surface, six notches down: its emission is an HDR color, whose swatch says
        # so. Picked red from the top right of its square, the cubes drawn with it glow; the +2
        # swatch under its intensity makes them four times as bright; and Escape puts it back, the
        # Scene view as it was to the pixel.
        Invoke-Scroll $window 1285 450 -6
        Invoke-Hover $window 700 300 400
        Save-Shot $window 'glow-before'
        Invoke-Click $window 1340 550 900
        Invoke-Hover $window 700 300 400
        Save-Shot $window 'glow-picker'
        Invoke-Click $window 1398 108 900
        Invoke-Hover $window 700 300 400
        Save-Shot $window 'glow-red'
        Invoke-Click $window 1392 512 900
        Invoke-Hover $window 700 300 400
        Save-Shot $window 'glow-bright'
        Send-Key 0x1B 900
        Invoke-Hover $window 700 300 400
        Save-Shot $window 'glow-escaped'
        Invoke-Scroll $window 1285 450 60
        $red = [AbyssShotPixels]::Differ("$Shot-glow-before.png", "$Shot-glow-red.png", 300, 80, 1120, 590)
        $bright = [AbyssShotPixels]::Differ("$Shot-glow-red.png", "$Shot-glow-bright.png", 300, 80, 1120, 590)
        $unglowed = [AbyssShotPixels]::Differ("$Shot-glow-before.png", "$Shot-glow-escaped.png", 300, 80, 1120, 590)
        Write-Host "  the cube's emission, HDR: red, $red pixels of the Scene view changed; two stops brighter, $bright more; Escape, $unglowed differ from before"
        if ($red -lt 20000) { throw "the emission picked red made nothing glow: $red pixels changed" }
        if ($bright -lt 5000) { throw "the +2 swatch did not brighten the glow: $bright pixels changed" }
        if ($unglowed -ne 0) { throw "Escape did not put the emission back: $unglowed pixels differ" }

        # Debug shows the field as it is stored, a number, with no drawer. It
        # lists fourteen components, and the speed is near the end of them.
        Invoke-Click $window 1411 96 700
        Invoke-Scroll $window 1280 500 -15
        Save-Shot $window 'speed-debug'
        Invoke-Scroll $window 1280 500 15
        Invoke-Click $window 1411 96 500

        # The menu on Spin's header, opened near the window's right-hand edge, hangs past it and is
        # given a window of its own -- which has to be the menu's size. Bevy opens no window smaller
        # than 180 by 120 unless told otherwise, and a smaller one was drawn stretched to fill that:
        # a rotation box's tooltip at the edge of a narrower editor showed it.
        $known = @((Get-EditorWindowSizes $script:EditorId) | ForEach-Object { $_.Handle })
        Invoke-RightClick $window 1428 381 900
        $opened = @((Get-EditorWindowSizes $script:EditorId) | Where-Object { $known -notcontains $_.Handle })
        if ($opened.Count -ne 1) { throw "the menu at the edge opened $($opened.Count) windows, not one" }
        Save-PanelShot $window $opened[0].Handle 'edge-menu'
        Write-Host "  the menu at the edge: a window of $($opened[0].Width) by $($opened[0].Height)"
        if ($opened[0].Width -ge 180 -and $opened[0].Height -ge 120) {
            throw "the menu's window is $($opened[0].Width) by $($opened[0].Height): Bevy's smallest window, not the menu"
        }
        Send-Key 0x1B

        # Pick the grid itself and switch it off with the checkbox at the start of the inspector's
        # header: every cube under it goes with it, as everything under an entity does, and the rows
        # under it in the hierarchy are drawn faintly. Then on again, which brings back all of them,
        # since none was switched off itself.
        Invoke-Click $window 100 226 700
        Invoke-Click $window 1147 96 900
        Save-Shot $window 'grid-off'
        Invoke-Click $window 1147 96 900
        Save-Shot $window 'grid-on'

        # The grid's Visibility is an enum, and a list now: Hidden hides every cube under it. It was
        # listed at the bottom as something the engine could not describe, and a scene brought a
        # hidden grid back shown. Then Ctrl+Z shows it again.
        Invoke-Click $window 1345 297 700
        Save-Shot $window 'visibility-list'
        Invoke-Click $window 1345 343 900
        Save-Shot $window 'visibility-hidden'
        Send-Chord 'z'
        Start-Sleep -Milliseconds 900
        Save-Shot $window 'visibility-undone'

        # Rest the pointer on the search box without clicking, which is the only way its tooltip
        # is ever drawn -- and a tooltip is a table of its own, so drawing it wrong would take the
        # editor down on a hover that no other step here makes.
        $rect = New-Object AbyssEditorWindow+RECT
        [void][AbyssEditorWindow]::GetWindowRect($window, [ref]$rect)
        [void][AbyssEditorWindow]::SetCursorPos(($rect.Left + 150), ($rect.Top + 96))
        Start-Sleep -Milliseconds 1500
        if ($editor.Process.HasExited) { throw 'the editor died drawing the search box tooltip' }
        Save-Shot $window 'search-hint'

        # Find everything carrying a component, which is the question somebody actually has in
        # front of four hundred rows: the cubes spin and the grid they hang from does not, so the
        # picture should be the grid drawn faintly as context and every cube under it.
        Invoke-Click $window 150 96 500
        Send-Text ('t:spin')
        Start-Sleep -Milliseconds 900
        Save-Shot $window 'searched-by-component'

        # Russian, in the same box. It drew as question marks until the atlas asked for every
        # character the typeface has; the picture should show the word itself, and 'no match'
        # rather than an error. SendKeys sends a character the active layout lacks as a Unicode
        # packet, so this works on an English layout and a Russian one alike.
        #
        # Spelled as code points, 'Куб №1', because Windows PowerShell reads a script with no byte
        # order mark in the system's code page, and a literal would arrive as something else.
        Send-Chord 'a'
        Send-Text ([string]::new([char[]](0x041A, 0x0443, 0x0431, 0x20, 0x2116, 0x31)))
        Start-Sleep -Milliseconds 900
        Save-Shot $window 'searched-in-russian'

        # Then find something among them by name, replacing what was typed rather than adding to
        # it -- every word in the box has to hold, so the two together would find nothing.
        Send-Chord 'a'
        Send-Text ('Directional')
        Start-Sleep -Milliseconds 900
        Save-Shot $window 'searched'

        # Pick the row it found, which is what fills the inspector.
        Invoke-Click $window 150 197 900
        Save-Shot $window 'selected'

        # Drag the selected entity's translation.x. A drag rather than typing, because a number in the
        # inspector is a box that drags, and dragging is what a person reaches for first. The
        # transform is the first section of the normal view, under the header.
        Invoke-Drag $window 1290 185 70
        Save-Shot $window 'dragged'

        # Dragged back as far, its row reads as it did, to the pixel: a drag lands on its step,
        # where adding hundredths and taking them away again left 2.235174e-10 in a box that had
        # said 0. Then dragged again, as the steps after this one expect.
        Invoke-Drag $window 1290 185 -70
        Invoke-Hover $window 150 197 400
        Save-Shot $window 'dragged-back'
        $draggedBack = [AbyssShotPixels]::Differ("$Shot-selected.png", "$Shot-dragged-back.png", 1130, 173, 1440, 198)
        Write-Host "  Position X dragged 70 pixels right and back: $draggedBack pixels of its row differ from before"
        if ($draggedBack -ne 0) { throw "a number dragged there and back reads differently: $draggedBack pixels of its row differ" }
        Invoke-Drag $window 1290 185 70

        # Turn it about Y by dragging the middle box of the Rotation row, which shows degrees rather
        # than the quaternion the engine keeps: the shading across the cubes moves with the light.
        Invoke-Drag $window 1350 213 60
        Save-Shot $window 'rotated'

        # Rename it in the header, replacing the name rather than adding to it, and press Enter:
        # one rename, which the hierarchy shows -- and which still matches the search. Then take
        # it back with Ctrl+Z, which is the rename alone and not the drag before it.
        Invoke-Click $window 1270 96 500
        Send-Chord 'a'
        Send-Text ('Directional Sun')
        Send-Key 0x0D
        Save-Shot $window 'renamed'
        Send-Chord 'z'
        Start-Sleep -Milliseconds 700
        Save-Shot $window 'rename-undone'

        # The Debug view at the end of the header: everything the light carries, as the engine
        # lists it. Then back to the normal view.
        Invoke-Click $window 1411 96 700
        Save-Shot $window 'debug'
        Invoke-Click $window 1411 96 500

        # The light's color is one swatch, and a click opens its picker inside the window, above
        # the swatch, which is too near the bottom for it to fit below. A click in the bottom left
        # of its square makes the light nearly black, and the scene goes dark while the picker is
        # open; a click on the empty inspector closes it, keeping the color, and one Ctrl+Z puts
        # the light back, to the pixel. Opened again and made dark, Escape puts back the color it
        # opened with, and the scene is as it was again.
        Invoke-Hover $window 700 300 400
        Save-Shot $window 'color-before'
        Invoke-Click $window 1345 465 900
        Invoke-Hover $window 700 300 400
        Save-Shot $window 'color-picker'
        Invoke-Click $window 1200 272 900
        Invoke-Hover $window 700 300 400
        Save-Shot $window 'color-dark'
        Invoke-Click $window 1285 700 900
        Send-Chord 'z'
        Start-Sleep -Milliseconds 900
        Invoke-Hover $window 700 300 400
        Save-Shot $window 'color-undone'
        Invoke-Click $window 1345 465 900
        Invoke-Click $window 1200 272 900
        Send-Key 0x1B 900
        Invoke-Hover $window 700 300 400
        Save-Shot $window 'color-escaped'
        $picker = [AbyssShotPixels]::Differ("$Shot-color-before.png", "$Shot-color-picker.png", 1130, 50, 1440, 480)
        $dark = [AbyssShotPixels]::Differ("$Shot-color-before.png", "$Shot-color-dark.png", 300, 80, 1120, 590)
        $undone = [AbyssShotPixels]::Differ("$Shot-color-before.png", "$Shot-color-undone.png", 300, 80, 1440, 590)
        $escaped = [AbyssShotPixels]::Differ("$Shot-color-before.png", "$Shot-color-escaped.png", 300, 80, 1440, 590)
        Write-Host "  the light's color: its picker changed $picker pixels of the inspector; made dark, $dark of the Scene view; taken back with Ctrl+Z, the view and the inspector differ by $undone; made dark again and Escape, by $escaped"
        if ($picker -lt 20000) { throw "a click on the light's color opened no picker: $picker pixels of the inspector changed" }
        if ($dark -lt 50000) { throw "a click in the picker's square did not darken the light: $dark pixels of the Scene view changed" }
        if ($undone -ne 0) { throw "Ctrl+Z did not put the light's color back: $undone pixels differ" }
        if ($escaped -ne 0) { throw "Escape did not put back the color the picker opened with: $escaped pixels differ" }

        # Add Component, under the last section: the list opens with its search box taking the
        # keyboard, 'Point' finds the point light, and Enter puts it on. Then Ctrl+Z takes off
        # everything that add put on.
        Invoke-Click $window 1285 582 900
        Save-Shot $window 'add-list'
        Send-Text ('Point')
        Start-Sleep -Milliseconds 500
        Save-Shot $window 'add-typed'
        Send-Key 0x0D 900
        Save-Shot $window 'added'
        Send-Chord 'z'
        Start-Sleep -Milliseconds 900
        Save-Shot $window 'add-undone'

        # Remove Component, from the menu a right-click on the light's header opens: the scene's own
        # light goes, the engine's comes back as it does in a scene with none, and the transform
        # stays. Then Ctrl+Z puts the light back as it was, and the engine's stands aside again.
        Invoke-RightClick $window 1219 269 700
        Save-Shot $window 'section-menu'
        Invoke-Click $window 1245 290 900
        Save-Shot $window 'removed'
        Send-Chord 'z'
        Start-Sleep -Milliseconds 900
        Save-Shot $window 'remove-undone'

        # Play, from the button in the middle of the bar across the top: the panels turn orange, the
        # button shows pressed, the Game panel comes forward, and the cubes turn. A second apart,
        # two pictures say they are moving. Pause holds them -- two more pictures, the same -- and
        # Step moves them on by one frame. Stop, with Ctrl+P, puts every cube back where it was, the
        # one turned by hand above included, and the panels back as they were.
        Invoke-Click $window $playAt[0] $playAt[1] 1200
        Save-Shot $window 'playing'
        Start-Sleep -Milliseconds 1000
        Save-Shot $window 'playing-later'
        Invoke-Click $window $pauseAt[0] $pauseAt[1] 900
        Save-Shot $window 'paused'
        Start-Sleep -Milliseconds 1000
        Save-Shot $window 'paused-later'
        Invoke-Click $window $stepAt[0] $stepAt[1] 900
        Save-Shot $window 'stepped'
        Send-Chord 'p'
        Start-Sleep -Milliseconds 900
        Save-Shot $window 'stopped'

        # The Game panel stays in front after Stop; Ctrl+1 brings the Scene panel back for the rest.
        Send-Chord '1'
        Start-Sleep -Milliseconds 600
        Save-Shot $window 'scene-again'

        # And the project browser along the bottom, in two columns: the folders as a tree on
        # the left, what is in the open one as icons on the right. It opens on the root, whose five
        # folders are drawn amber (#D9B36B) -- about a thousand pixels each at the icons' starting
        # size -- and so are the tree's six rows. Nothing else on the screen is that color.
        $contents = @(225, 652, 1115, 780)
        $tree = @(18, 652, 218, 810)
        Save-Shot $window 'project'
        $amber = [AbyssShotPixels]::Near("$Shot-project.png", $contents[0], $contents[1], $contents[2], $contents[3], 217, 179, 107, 12)
        $rows = [AbyssShotPixels]::Near("$Shot-project.png", $tree[0], $tree[1], $tree[2], $tree[3], 217, 179, 107, 12)
        Write-Host "  the root's folders: $amber amber pixels among the icons, $rows in the tree"
        if ($amber -lt 4000) { throw "the root's five folders are not amber: $amber pixels near #D9B36B" }
        if ($rows -lt 400) { throw "the tree's folders are not amber: $rows pixels near #D9B36B" }

        # A click on icons in the tree shows what is in it: one folder, logo.
        Invoke-Click $window 97 677 900
        Save-Shot $window 'project-icons'
        $amber = [AbyssShotPixels]::Near("$Shot-project-icons.png", $contents[0], $contents[1], $contents[2], $contents[3], 217, 179, 107, 12)
        if ($amber -lt 700 -or $amber -gt 1400) { throw "icons should show one folder; $amber amber pixels among the icons" }

        # A double-click on logo's icon opens it: seven images and no folders, and the
        # tree opened down to it -- a row more than it had.
        Invoke-DoubleClick $window 265 690 900
        Save-Shot $window 'project-logo'
        $amber = [AbyssShotPixels]::Near("$Shot-project-logo.png", $contents[0], $contents[1], $contents[2], $contents[3], 217, 179, 107, 12)
        $grown = [AbyssShotPixels]::Near("$Shot-project-logo.png", $tree[0], $tree[1], $tree[2], $tree[3], 217, 179, 107, 12)
        Write-Host "  in logo: $amber amber pixels among the icons, $grown in the tree"
        if ($amber -gt 50) { throw "the double-click did not open logo: $amber amber pixels are still among the icons" }
        if ($grown -le $rows) { throw "the tree did not open down to logo: $grown amber pixels in it, $rows before" }

        # Picking a file fills the inspector with the importer rather than with components, which is
        # the one-selection rule made visible: the third icon, icons/logo/abyss_128.png, after
        # abyss.ico and abyss.png.
        Invoke-Click $window 428 690 900
        # The pointer off the icons, so no tooltip is in the shot the search is compared with.
        Invoke-Hover $window 900 770 1200
        Save-Shot $window 'asset'
        $inspector = [AbyssShotPixels]::Differ("$Shot-project-logo.png", "$Shot-asset.png", 1130, 80, 1440, 590)
        Write-Host "  picking abyss_128.png changed $inspector pixels of the inspector"
        if ($inspector -lt 500) { throw "picking abyss_128.png left the inspector as it was ($inspector pixels)" }

        # The search looks through every folder, whichever is open: t:model finds the one model.
        # Then the button at the box's end empties it, and the open folder is back as it was.
        Invoke-Click $window 980 638 600
        Send-Text 't:model'
        Start-Sleep -Milliseconds 900
        Save-Shot $window 'project-search'
        $found = [AbyssShotPixels]::Differ("$Shot-asset.png", "$Shot-project-search.png", $contents[0], $contents[1], $contents[2], $contents[3])
        if ($found -lt 1000) { throw "searching for t:model changed $found pixels of the icons" }
        Invoke-Click $window 1100 638 900
        Invoke-Hover $window 900 770 1200
        Save-Shot $window 'project-searched'
        $back = [AbyssShotPixels]::Differ("$Shot-asset.png", "$Shot-project-searched.png", $contents[0], $contents[1], $contents[2], $contents[3])
        Write-Host "  t:model changed $found pixels of the icons; cleared, $back differ from before"
        if ($back -ne 0) { throw "clearing the search did not bring the folder back as it was: $back pixels differ" }

        # A file dragged in from the desktop, as a file browser drags one, from a window of
        # tools/drag-file.ps1's own over the Scene panel to the Project panel's icons. While it is on
        # its way the Project panel is lit in the accent (122,186,255), saying where it will go; let
        # go of, it is copied into the open folder, icons/logo, given an identity, and picked, so
        # the inspector shows its importer.
        $assets = $script:gridAssets
        $logo = Join-Path $assets 'icons\logo'
        $desk = Join-Path (Split-Path -Parent $Shot) 'desk-tile.png'
        Copy-Item (Join-Path $logo 'abyss_16.png') $desk -Force
        $script:putInAssets += @((Join-Path $logo 'desk-tile.png'), (Join-Path $logo 'watched-tile.png'))

        Invoke-FileDrag $window $desk 700 330 900 720 'drop-hover'
        $lit = [AbyssShotPixels]::Near("$Shot-drop-hover.png", 10, 620, 1118, 815, 122, 186, 255, 16)
        Write-Host "  while the file was on its way: $lit accent pixels on the Project panel"
        if ($lit -lt 2000) { throw "the Project panel did not light up for the file on its way: $lit accent pixels" }

        # The drag's source was in front; a click on the title bar brings the editor back.
        Invoke-Click $window 800 15 600
        Wait-Said 'copied desk-tile.png into assets/icons/logo' 1 15
        if (-not (Test-Path (Join-Path $logo 'desk-tile.png'))) { throw 'the drop copied nothing into icons/logo' }
        if (-not (Test-Path (Join-Path $logo 'desk-tile.png.abyss'))) { throw 'the copy was given no identity' }
        if (-not (Test-Path $desk)) { throw 'the drop moved the file rather than copying it' }
        Invoke-Hover $window 900 770 1200
        Save-Shot $window 'dropped'
        $inspector = [AbyssShotPixels]::Differ("$Shot-project-searched.png", "$Shot-dropped.png", 1130, 80, 1440, 590)
        Write-Host "  the copy picked changed $inspector pixels of the inspector"
        if ($inspector -lt 200) { throw "the copy was not picked: the inspector changed by $inspector pixels" }

        # Another program saving a file into the folder: it shows without a Refresh, as does its
        # going. Then the copy goes too, abyss_128.png is picked again, and the panel is as it was.
        Copy-Item (Join-Path $logo 'abyss_16.png') (Join-Path $logo 'watched-tile.png')
        Start-Sleep -Milliseconds 1500
        Save-Shot $window 'watched'
        $watched = [AbyssShotPixels]::Differ("$Shot-dropped.png", "$Shot-watched.png", $contents[0], $contents[1], $contents[2], $contents[3])
        Write-Host "  a file saved from elsewhere changed $watched pixels of the icons"
        if ($watched -lt 300) { throw "a file saved from elsewhere did not show: $watched pixels changed" }

        foreach ($name in 'desk-tile.png', 'watched-tile.png') {
            Remove-Item (Join-Path $logo $name), (Join-Path $logo "$name.abyss") -Force -ErrorAction SilentlyContinue
        }
        Start-Sleep -Milliseconds 1500
        Invoke-Click $window 428 690 900
        Invoke-Hover $window 900 770 1200
        Save-Shot $window 'unwatched'
        $icons = [AbyssShotPixels]::Differ("$Shot-project-searched.png", "$Shot-unwatched.png", $contents[0], $contents[1], $contents[2], $contents[3])
        $inspector = [AbyssShotPixels]::Differ("$Shot-project-searched.png", "$Shot-unwatched.png", 1130, 80, 1440, 590)
        Write-Host "  both gone and abyss_128.png picked again: $icons pixels of the icons and $inspector of the inspector differ from before"
        if ($icons -ne 0 -or $inspector -ne 0) { throw "the folder is not as it was before the drop: $icons and $inspector pixels differ" }

        # Files moved, renamed, made and deleted in the panel, each file with its sidecar. First a
        # folder, made in icons/logo with the + button at the start of the path's line, named as it
        # is made: its box has the keyboard, with the whole name chosen, so typing replaces it.
        $made = Join-Path $logo 'drive-moved'
        $crate = Join-Path $logo 'drive-crate.png'
        $script:madeFolders += @($made, (Join-Path $logo 'New Folder'))
        $script:putInAssets += @($crate)
        Invoke-Click $window 28 638 700
        Save-Shot $window 'make-menu'
        Invoke-Click $window 62 657 900
        if (-not (Test-Path (Join-Path $logo 'New Folder'))) { throw 'the + button made no folder in icons/logo' }
        Send-Text 'drive-moved'
        Send-Key 0x0D
        Wait-Said 'renamed New Folder to drive-moved' 1 15
        if (-not (Test-Path $made)) { throw 'the new folder was not named drive-moved' }
        Invoke-Hover $window 900 770 1200
        Save-Shot $window 'folder-made'
        $amber = [AbyssShotPixels]::Near("$Shot-folder-made.png", $contents[0], $contents[1], $contents[2], $contents[3], 217, 179, 107, 12)
        Write-Host "  made and named drive-moved: $amber amber pixels among the icons"
        if ($amber -lt 700) { throw "the new folder is not among the icons: $amber amber pixels" }

        # A file saved into icons/logo from elsewhere, given its identity by the watcher, then
        # dragged from its icon, the ninth, onto the folder's, the first: moved there, sidecar and
        # all, the same sidecar. While it is on its way the folder is lit as somewhere to let go.
        Copy-Item (Join-Path $logo 'abyss_16.png') $crate
        Start-Sleep -Milliseconds 1500
        $identity = Get-Content "$crate.abyss" -Raw
        if (-not $identity) { throw 'the file saved into icons/logo was given no identity' }
        Invoke-DragTo $window 921 690 265 690 'moving'
        $lit = [AbyssShotPixels]::Near("$Shot-moving.png", 218, 645, 312, 787, 122, 186, 255, 16)
        Write-Host "  on its way onto the folder: $lit accent pixels around the folder's tile"
        if ($lit -lt 150) { throw "the folder was not lit while the file was over it: $lit accent pixels" }
        Wait-Said 'moved drive-crate.png into assets/icons/logo/drive-moved' 1 15
        $moved = Join-Path $made 'drive-crate.png'
        if (-not (Test-Path $moved) -or (Test-Path $crate)) { throw 'the drag did not move drive-crate.png into drive-moved' }
        if ((Get-Content "$moved.abyss" -Raw) -ne $identity) { throw 'the moved file did not keep its sidecar' }
        if (Test-Path "$crate.abyss") { throw 'the sidecar was left behind' }

        # Opened, the file picked, and F2: its name is typed where it is shown, the part before the
        # extension chosen, so typing replaces that and keeps .png.
        Invoke-DoubleClick $window 265 690 900
        Invoke-Click $window 265 690 900
        Send-Key 0x71
        Save-Shot $window 'renaming'
        Send-Text 'drive-renamed'
        Send-Key 0x0D
        Wait-Said 'renamed drive-crate.png to drive-renamed.png' 1 15
        $renamed = Join-Path $made 'drive-renamed.png'
        if (-not (Test-Path $renamed)) { throw 'F2 did not rename drive-crate.png to drive-renamed.png' }
        if ((Get-Content "$renamed.abyss" -Raw) -ne $identity) { throw 'the renamed file did not keep its sidecar' }
        Invoke-Hover $window 900 770 1200
        Save-Shot $window 'renamed'

        # Delete asks first, over the panel, saying where it goes; Enter says yes, and the file and
        # its sidecar are in the Recycle Bin, where they can be put back from -- and from where this
        # run takes them out again, for good.
        $script:putInBin += @($renamed, "$renamed.abyss")
        Send-Key 0x2E -Extended
        Save-Shot $window 'delete-asked'
        $asked = [AbyssShotPixels]::Differ("$Shot-renamed.png", "$Shot-delete-asked.png", 420, 300, 1020, 520)
        Write-Host "  Delete asked first: $asked pixels over the middle changed"
        if ($asked -lt 2000) { throw "Delete did not ask first: $asked pixels changed" }
        Send-Key 0x0D
        Wait-Said 'put drive-renamed.png in the Recycle Bin' 1 15
        if ((Test-Path $renamed) -or (Test-Path "$renamed.abyss")) { throw 'the file or its sidecar is still there after Delete' }
        $binned = (Remove-FromRecycleBin $renamed) + (Remove-FromRecycleBin "$renamed.abyss")
        Write-Host "  deleted: the file and its sidecar were $binned items in the Recycle Bin, taken out again"
        if ($binned -ne 2) { throw "the Recycle Bin held $binned of the file and its sidecar, not both" }

        # The folder goes from elsewhere, the panel goes back to icons/logo, and it is as it was.
        Remove-MadeFolder $made
        Start-Sleep -Milliseconds 1500
        Invoke-Click $window 428 690 900
        Invoke-Hover $window 900 770 1200
        Save-Shot $window 'edited-away'
        $icons = [AbyssShotPixels]::Differ("$Shot-project-searched.png", "$Shot-edited-away.png", $contents[0], $contents[1], $contents[2], $contents[3])
        $inspector = [AbyssShotPixels]::Differ("$Shot-project-searched.png", "$Shot-edited-away.png", 1130, 80, 1440, 590)
        Write-Host "  all of it gone and abyss_128.png picked again: $icons pixels of the icons and $inspector of the inspector differ from before"
        if ($icons -ne 0 -or $inspector -ne 0) { throw "the folder is not as it was before the edits: $icons and $inspector pixels differ" }

        # The slider at the bottom's right-hand end, all the way to the left: a list, one line each,
        # as the panel was before it had icons. Then back, near where it was.
        Invoke-Drag $window 1025 795 -60
        Save-Shot $window 'project-list'
        $listed = [AbyssShotPixels]::Differ("$Shot-project-searched.png", "$Shot-project-list.png", $contents[0], $contents[1], $contents[2], $contents[3])
        Write-Host "  the list changed $listed pixels of the icons"
        if ($listed -lt 3000) { throw "the slider at its left end did not make a list: $listed pixels changed" }
        Invoke-Drag $window 997 795 28
        Save-Shot $window 'project-icons-again'

        # The Logs panel, the tab beside the Project panel. What it shows first is what Bevy said
        # while the window and the renderer came up -- which adapter it picked, above all -- said
        # before there was a panel to show it and kept for it. At x 170 since the tabs have icons,
        # which made the Project tab in front of it about twenty pixels wider.
        Invoke-Click $window 170 607 700
        Save-Shot $window 'logs'

        # Hide information, which is most of it: what is left is what went wrong. Info is the first
        # of the three filters at the right-hand end of the panel's toolbar, its icon and its count,
        # and x 992 is on it at the counts a run on the grid has: each digit a warning or an error count
        # gains moves it about eight pixels left.
        Invoke-Click $window 992 638 500
        Save-Shot $window 'logs-filtered'
        Invoke-Click $window 992 638 500

        # Back to the project browser, and then to the log again the other way: a click on the line
        # along the bottom, the status bar, which opens the Logs panel.
        Invoke-Click $window 67 607 500
        Invoke-Click $window 700 826 700
        Save-Shot $window 'logs-from-status'
        Invoke-Click $window 67 607 500

        # Minimize and restore. A minimized window has no pixels, which used to be reported as a
        # malformed frame -- so this step is the one that ends with the editor still running.
        [void][AbyssEditorWindow]::ShowWindow($window, 6)
        Start-Sleep -Milliseconds 1500
        if ($editor.Process.HasExited) { throw 'the editor died when it was minimized' }
        [void][AbyssEditorWindow]::ShowWindow($window, 9)
        Assert-Foreground $window
        Start-Sleep -Milliseconds 1200
        Save-Shot $window 'restored'

        # Save the scene through the platform's own dialog, Save As -- Ctrl+S writes a scene opened
        # from a file back to it -- and read the file back off the disk. The dialog is a window of
        # somebody else's on a thread of its own, so what is typed goes to whatever is in front --
        # which is the dialog, by then.
        $scene = Join-Path (Split-Path -Parent $Shot) 'driven.scene'

        # A file this script wrote in an earlier run into the same folder, which the dialog would
        # stop to ask about replacing -- and the Enter below answers the question it asks first.
        # And a file left there would pass the check below whether anything was written or not.
        if (Test-Path $scene) { Remove-Item $scene }

        Send-Chord 's' -Shift
        Start-Sleep -Seconds 3

        if ([AbyssEditorWindow]::GetForegroundWindow() -eq $window) {
            throw 'Ctrl+Shift+S opened no dialog'
        }

        Send-Text ($scene)
        Start-Sleep -Milliseconds 700
        Send-Text ('{ENTER}')
        Start-Sleep -Seconds 3

        if (-not (Test-Path $scene)) { throw "nothing was written to $scene" }
        Write-Host "  wrote $([int]((Get-Item $scene).Length / 1024)) KB of scene"

        # What the file says (gaps 74, 76 and 77): version 9, every entity's transform as its own, no
        # GlobalTransform, no visibility on anything drawn, since a mesh brings one where something
        # draws, and nothing of a transform that a load starts it as. Read with the framework's own
        # reader, which takes the empty key an enum that is a component itself is written under.
        Add-Type -AssemblyName System.Web.Extensions
        $reader = New-Object System.Web.Script.Serialization.JavaScriptSerializer
        $reader.MaxJsonLength = [int]::MaxValue
        $saved = $reader.DeserializeObject([System.IO.File]::ReadAllText($scene))
        if ($saved['abyssScene'] -ne 9) { throw "the scene was written at version $($saved['abyssScene']), not 9" }
        Write-Host "  $(Assert-NothingStartedWritten $saved) transform fields written"

        $entities = @($saved['entities'])
        $drawn = @($entities | Where-Object { $_.ContainsKey('mesh') })
        $placed = @($entities | Where-Object { $_.ContainsKey('transform') })
        $shown = @($entities | Where-Object { $_.ContainsKey('visibility') })
        $global = @($entities | Where-Object { $_.ContainsKey('components') -and $_['components'].ContainsKey('GlobalTransform') })

        Write-Host "  $($entities.Count) entities, $($drawn.Count) drawn, $($placed.Count) with a transform, $($shown.Count) with a visibility of their own"
        if ($placed.Count -ne $entities.Count) { throw 'an entity was written without its transform' }
        if ($global.Count -ne 0) { throw 'a GlobalTransform was written' }
        if (@($drawn | Where-Object { $_.ContainsKey('visibility') }).Count -ne 0) {
            throw 'a mesh entity was written with the visibility its mesh brings'
        }

        # The camera's projection, not written at all: the aspect ratio the Game panel gave
        # it is all that differs of it, and Bevy works that out again from where the camera draws.
        $cameras = @($entities | Where-Object { $_['name'] -eq 'Main Camera' })
        if ($cameras.Count -ne 1) { throw "the scene was written with $($cameras.Count) entities called Main Camera" }
        $written = @($cameras[0]['components'].Keys | Sort-Object)
        Write-Host "  the camera wrote $($written -join ', ')"
        if ($written -contains 'Projection') { throw "the camera wrote its projection: $($reader.Serialize($cameras[0]['components']['Projection']))" }

        # And nothing said about it: what the file cannot hold of the camera, its render graph, the
        # camera brings back as it is, so there is nothing a person needs telling.
        $said = @(Get-Content $editor.Errors | Where-Object { $_.Contains(' WARN scene: ') })
        if ($said.Count -ne 0) { throw "the save said: $($said -join ' / ')" }

        Assert-Foreground $window
        Start-Sleep -Milliseconds 900
        Save-Shot $window 'saved'

        # And open it again, which despawns what is there and builds the file in its place.
        Send-Chord 'o'
        Start-Sleep -Seconds 3

        if ([AbyssEditorWindow]::GetForegroundWindow() -eq $window) {
            throw 'Ctrl+O opened no dialog'
        }

        Send-Text ($scene)
        Start-Sleep -Milliseconds 700
        Send-Text ('{ENTER}')
        Start-Sleep -Seconds 3

        Assert-Foreground $window
        Start-Sleep -Milliseconds 900
        Save-Shot $window 'scene-opened'

        # What the save and the open said, in the log: a line each, and the notes as warnings.
        Invoke-Click $window 170 607 700
        Save-Shot $window 'logs-after-scene'

        # A line picked shows all of it underneath. The first line is the adapter Bevy picked, which
        # is longer than the panel is wide.
        Invoke-Click $window 800 669 700
        Save-Shot $window 'logs-details'

        # Ctrl+C copies it, all of it, onto Windows' clipboard, ending in a line break.
        Set-Clipboard -Value 'abyss-drive'
        Send-Chord 'c'
        Start-Sleep -Milliseconds 600
        $copiedLine = Get-Clipboard -Raw
        Write-Host "  the line picked copied with Ctrl+C: '$("$copiedLine".Trim())'"
        if (-not $copiedLine -or $copiedLine -eq 'abyss-drive') { throw "Ctrl+C did not copy the line picked in the Logs panel" }
        if (-not $copiedLine.EndsWith("`r`n")) { throw "the line copied from the Logs panel did not end with a line break" }

        # Copy all and close have their icons in their middles, where they were three or four pixels
        # to the right of them: each button is its Button color round its icon.
        foreach ($button in @(@('Copy all', 1040, 1088), @('close', 1088, 1122))) {
            $box = [AbyssShotPixels]::Bounds("$Shot-logs-details.png", $button[1], 735, $button[2], 772, 51, 59, 74, 2)
            if ($box[4] -lt 100) { throw "the Logs details' $($button[0]) button was not found: $($box -join ', ')" }
            $off = Get-IconOffset "$Shot-logs-details.png" $box[0..3]
            Write-Host "  the Logs details' $($button[0]) at $($box[0..3] -join ', '): its icon $($off -join ', ') from its middle"
            if ([Math]::Abs($off[0]) -gt 1 -or [Math]::Abs($off[1]) -gt 1) { throw "the Logs details' $($button[0]) icon is not in the middle of its button: $($off -join ', ')" }
        }

        # Part of the message picked out with the mouse: the text cursor over it, a drag
        # along it showing what it passes over in the color of picked text, and Ctrl+C copying that
        # much of it rather than the line.
        $message = [AbyssShotPixels]::Runs("$Shot-logs-details.png", 8, 772, 1110, 800, 222, 227, 237, 40)
        if ($message.Count -lt 2) { throw "the picked line's message was not found under its details" }
        $lineY = $message[0]
        $lineX = $message[1]
        $rect = New-Object AbyssEditorWindow+RECT
        [void][AbyssEditorWindow]::GetWindowRect($window, [ref]$rect)
        [void](Assert-EditorAt ($rect.Left + $lineX + 60) ($rect.Top + $lineY))
        [void][AbyssEditorWindow]::SetCursorPos(($rect.Left + $lineX + 60), ($rect.Top + $lineY))
        Start-Sleep -Milliseconds 600
        $overMessage = Get-CursorShape
        Invoke-DragTo $window ($lineX + 1) $lineY ($lineX + 150) $lineY
        Save-Shot $window 'logs-part-picked'
        # Picked text's color over the panel's, blended as sRGB (38, 70, 110) or as linear light
        # (41, 82, 135): between the two.
        $partShown = [AbyssShotPixels]::Near("$Shot-logs-part-picked.png", $lineX, ($lineY - 9), ($lineX + 152), ($lineY + 9), 40, 76, 122, 16)
        Set-Clipboard -Value 'abyss-drive'
        Send-Chord 'c'
        Start-Sleep -Milliseconds 600
        $copiedPart = Get-Clipboard -Raw
        Write-Host "  over the message the pointer is the '$overMessage' cursor; dragged along it, $partShown pixels in the color of picked text, and Ctrl+C copied '$copiedPart'"
        if ($overMessage -ne 'text') { throw "the pointer over the picked line's message is '$overMessage', not the text cursor" }
        if ($partShown -lt 200) { throw "a drag along the message showed nothing picked: $partShown pixels" }
        if (-not $copiedPart -or $copiedPart -eq 'abyss-drive' -or $copiedPart.Length -lt 5 -or
            $copiedPart.Length -ge $copiedLine.TrimEnd().Length -or -not $copiedLine.StartsWith($copiedPart)) {
            throw "Ctrl+C after a drag along the message did not copy the start of it: '$copiedPart'"
        }

        # Clicked again, it is let go of, and the list has the panel back.
        Invoke-Click $window 800 669 700
        Save-Shot $window 'logs-let-go'

        # The scene's note, which is the sixth line: picking it squeezes the list, so it is below
        # what is left of the list until the list scrolls it back into view.
        Invoke-Click $window 800 764 700
        Save-Shot $window 'logs-note-details'

        # Up a line with the arrow key, and let go with Escape.
        Send-Key 0x26 -Extended
        Save-Shot $window 'logs-arrow-up'
        Send-Key 0x1B
        Save-Shot $window 'logs-escaped'
        Invoke-Click $window 67 607 500

        # Flying: the right button held down in the Scene panel's view, W held for
        # a moment moves the camera forward, the mouse moved right turns it, and the wheel rolled
        # away speeds it up and says the speed over the view -- only there, and for a moment. Let
        # go, nothing moves, and W alone moves nothing. Last of the steps that look at the scene,
        # since every one after it sees it from wherever the camera went.
        Save-Shot $window 'fly-before'
        Start-Flying $window 710 335
        try {
            $hiddenHeld = -not (Get-CursorShowing)
            Send-Held 0x57 600
            Save-Shot $window 'fly-forward'
            Move-Mouse 150 0
            $hiddenTurning = -not (Get-CursorShowing)
            Save-Shot $window 'fly-turned'
            Invoke-Wheel 1
            Save-Shot $window 'fly-speed'
        }
        finally {
            Stop-Flying
        }

        # The pointer is out of sight while the camera flies, and back where it was taken once it is
        # let go.
        $shownAgain = Get-CursorShowing
        $rect = New-Object AbyssEditorWindow+RECT
        [void][AbyssEditorWindow]::GetWindowRect($window, [ref]$rect)
        $pointer = [System.Windows.Forms.Cursor]::Position
        $wandered = [Math]::Abs($pointer.X - ($rect.Left + 710)) + [Math]::Abs($pointer.Y - ($rect.Top + 335))
        Write-Host "  the pointer while flying: hidden when held $hiddenHeld, turning $hiddenTurning; shown again $shownAgain, $wandered pixels from where it was taken"
        if (-not ($hiddenHeld -and $hiddenTurning)) { throw "the pointer showed while the camera flew (held: $hiddenHeld, turning: $hiddenTurning hidden)" }
        if (-not $shownAgain) { throw 'the pointer stayed hidden after the camera was let go' }
        if ($wandered -gt 1) { throw "the pointer was let go $wandered pixels from where it was taken" }

        Start-Sleep -Milliseconds 1800
        Save-Shot $window 'fly-landed'
        Send-Held 0x57 600
        Save-Shot $window 'fly-walked'

        $forward = [AbyssShotPixels]::Differ("$Shot-fly-before.png", "$Shot-fly-forward.png", 300, 80, 1120, 590)
        $turned = [AbyssShotPixels]::Differ("$Shot-fly-forward.png", "$Shot-fly-turned.png", 300, 80, 1120, 590)
        $said = [AbyssShotPixels]::Differ("$Shot-fly-turned.png", "$Shot-fly-speed.png", 560, 380, 860, 480)
        $elsewhere = [AbyssShotPixels]::Differ("$Shot-fly-turned.png", "$Shot-fly-speed.png", 300, 80, 1120, 590) - $said
        $landed = [AbyssShotPixels]::Differ("$Shot-fly-turned.png", "$Shot-fly-landed.png", 300, 80, 1120, 590)
        $walked = [AbyssShotPixels]::Differ("$Shot-fly-landed.png", "$Shot-fly-walked.png", 300, 80, 1120, 590)
        Write-Host "  flying: W moved the camera ($forward pixels of the Scene view), the mouse turned it ($turned), the wheel said its speed ($said pixels, $elsewhere elsewhere); let go, $landed changed and W alone $walked"
        if ($forward -lt 20000) { throw "W with the right button held did not move the camera: $forward pixels changed" }
        if ($turned -lt 20000) { throw "the mouse with the right button held did not turn the camera: $turned pixels changed" }
        if ($said -lt 100) { throw "the wheel while flying said no speed over the view: $said pixels changed" }
        if ($elsewhere -ne 0) { throw "the wheel while flying changed the view outside where the speed is said: $elsewhere pixels" }
        if ($landed -ne 0) { throw "letting go of the camera moved it, or the speed was still said: $landed pixels changed" }
        if ($walked -ne 0) { throw "W without the right button moved the camera: $walked pixels changed" }

        # Tear the Scene panel off into a window of its own, somewhere to the right of the main
        # one. The game has to go with it: the camera is moved into the new window, and the main
        # window's interface starts clearing the hole the panel left rather than showing whatever
        # the game last drew there.
        $rect = New-Object AbyssEditorWindow+RECT
        [void][AbyssEditorWindow]::GetWindowRect($window, [ref]$rect)
        $desktop = [System.Windows.Forms.SystemInformation]::VirtualScreen
        $toX = [Math]::Min($rect.Right + 350, $desktop.Right - 450)

        Invoke-Tear $window 352 65 $toX ($rect.Top + 200)

        $panel = Find-EditorWindow $editor.Process.Id 'Scene'
        if ($panel -eq [IntPtr]::Zero) { throw 'tearing the Scene panel off made no window' }

        Save-PanelShot $window $panel 'torn-off-scene'
        Save-Shot $window 'torn-off-main'

        # And back, which is what Window > Reset Layout is for: docking the panel again closes the
        # window it was in, and the camera comes home with it. The item is the last, below the fifteen
        # panels, a separator, Addressables and Packages and another separator: items twenty pixels
        # apart from 66, a separator eight. Window comes after Tools.
        Invoke-Click $window 215 42 500
        Save-Shot $window 'window-menu'
        Invoke-Click $window 200 422 1200
        Save-Shot $window 'layout-reset'

        $clock = [System.Diagnostics.Stopwatch]::StartNew()
        while ((Find-EditorWindow $editor.Process.Id 'Scene') -ne [IntPtr]::Zero) {
            if ($clock.ElapsedMilliseconds -gt 3000) {
                $left = Find-EditorWindow $editor.Process.Id 'Scene'
                $where = New-Object AbyssEditorWindow+RECT
                [void][AbyssEditorWindow]::GetWindowRect($left, [ref]$where)
                throw "resetting the layout left the Scene panel in a window of its own ($left at $($where.Left),$($where.Top))"
            }

            Start-Sleep -Milliseconds 100
        }

        # Two panels torn off, one put down inside the editor and one hanging off its edge, over
        # the first. Whichever was clicked last has to be in front. It was not: the one inside was
        # merged into the main window, and the other -- a window owned by the main one -- stayed
        # above it whatever was clicked. Reported by somebody who tore two off.
        [void][AbyssEditorWindow]::GetWindowRect($window, [ref]$rect)
        Invoke-Tear $window 63 607 ($rect.Left + 320) ($rect.Top + 150)
        Invoke-Tear $window 1190 65 ($rect.Left + 1000) ($rect.Top + 200)

        $project = Find-EditorWindow $editor.Process.Id 'Project'
        $inspector = Find-EditorWindow $editor.Process.Id 'Inspector'
        if ($project -eq [IntPtr]::Zero) { throw 'the Project panel put down inside the editor got no window of its own' }
        if ($inspector -eq [IntPtr]::Zero) { throw 'the Inspector panel got no window of its own' }

        $projectRect = New-Object AbyssEditorWindow+RECT
        [void][AbyssEditorWindow]::GetWindowRect($project, [ref]$projectRect)

        # Somewhere on each that is showing -- asked of the desktop rather than guessed, because
        # where the panels land depends on where the platform put the editor this time, and a
        # guess once put a click below the bottom of the screen.
        $at = Find-OpenPoint $project
        Invoke-ClickAt $project $at[0] $at[1]
        $stack = Get-EditorStack $editor.Process.Id
        if ([Array]::IndexOf($stack, 'Project') -gt [Array]::IndexOf($stack, 'Inspector')) {
            throw "clicking Project left it under Inspector: $($stack -join ' > ')"
        }
        Save-PanelShot $window $project 'stacked-project-front'

        $at = Find-OpenPoint $inspector
        Invoke-ClickAt $inspector $at[0] $at[1]
        $stack = Get-EditorStack $editor.Process.Id
        if ([Array]::IndexOf($stack, 'Inspector') -gt [Array]::IndexOf($stack, 'Project')) {
            throw "clicking Inspector left it under Project: $($stack -join ' > ')"
        }
        Write-Host "  stacked by what was clicked last: $($stack -join ' > ')"

        # Close the Project panel with the button on its title bar, then bring it back with Ctrl+5.
        # The button is the library's: a font's height square, a frame's padding in from the right.
        # Brought forward first, so nothing of the other panel can be over its corner -- by an empty
        # stretch of its title bar, where a click opens nothing. The first open point is the Project
        # panel's + button, and a click there would open its menu, which would take the close click.
        [void][AbyssEditorWindow]::GetWindowRect($project, [ref]$projectRect)
        Invoke-ClickAt $project ($projectRect.Left + 300) ($projectRect.Top + 11)
        [void][AbyssEditorWindow]::GetWindowRect($project, [ref]$projectRect)
        Invoke-ClickAt $project ($projectRect.Right - 16) ($projectRect.Top + 11) 1200
        if ((Find-EditorWindow $editor.Process.Id 'Project') -ne [IntPtr]::Zero) {
            Save-PanelShot $window $project 'close-after'
            Save-PanelShot $window $inspector 'close-after-inspector'
            throw 'the close button left the Project panel open'
        }

        Send-Chord '5'
        Start-Sleep -Milliseconds 1500
        if ((Find-EditorWindow $editor.Process.Id 'Project') -eq [IntPtr]::Zero) { throw 'Ctrl+5 did not bring the Project panel back' }
        Write-Host '  closed with its button, and back with Ctrl+5'
    }

    Write-Host ''
    Write-Host '--- what the editor wrote to stderr ---'
    if (Test-Path $editor.Errors) { Get-Content $editor.Errors | Select-Object -First 20 }
}
finally {
    if ($editor) { Stop-Editor $editor }
    foreach ($put in $script:putInAssets) {
        Remove-Item $put, "$put.abyss" -Force -Recurse -ErrorAction SilentlyContinue
    }
    foreach ($binned in $script:putInBin) {
        [void](Remove-FromRecycleBin $binned)
    }
    foreach ($folder in $script:madeFolders) {
        Remove-MadeFolder $folder
    }
    foreach ($renamed in @(Get-ChildItem (Split-Path -Parent $script:hoveringFile) -Filter 'Hovering*' -File)) {
        Remove-Item $renamed.FullName -Force
        Write-Host "  $($renamed.Name): the panel had renamed Wobble.cs to it, and it is taken away" -ForegroundColor Yellow
    }
    foreach ($made in @(Get-ChildItem (Split-Path -Parent $script:hoveringFile) -File | Where-Object { $_.Name -like 'NewComponent*.cs' -or $_.Name -eq 'Health.cs' -or $_.Name -like 'Drift*.cs' -or $_.Name -match '^Wobble\d+\.cs$' })) {
        Remove-Item $made.FullName -Force
        Write-Host "  $($made.Name): the run or the panel made it, and it is taken away"
    }
    foreach ($copied in @(Get-ChildItem (Split-Path -Parent (Split-Path -Parent $script:orbitSceneFile)) -Recurse -File | Where-Object { $_.Name -match '^pyramid \d+\.gltf(\.abyss)?$' })) {
        Remove-Item $copied.FullName -Force
        Write-Host "  $($copied.Name): the panel copied it, and it is taken away" -ForegroundColor Yellow
    }
    Restore-Wobble
    Restore-OrbitRust
    Restore-OrbitScene
    Restore-Grid
    if ($null -ne $script:keptClipboard) { Set-Clipboard -Value $script:keptClipboard }

    if (Test-Path $layout) { Remove-Item $layout -Force }
    if ($hadLayout) { Move-Item $stashed $layout -Force }
}

Write-Host ''
Write-Host "shots in $(Split-Path -Parent $Shot)" -ForegroundColor Green
