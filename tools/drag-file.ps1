<#
.SYNOPSIS
    Drags a file onto the editor the way a file browser does: an OLE drag from a window of this
    script's own.

.DESCRIPTION
    What inspect-editor.ps1 runs to drop a file on the editor. A drop from the desktop can only be
    checked with a real drag -- the editor hears it through winit's drop target, and nothing else
    reaches that -- and dragging out of somebody's own file browser would be driving their
    application. So this opens a small window of its own as the source: presses the left button on
    it, starts a drag of the file from it, moves the pointer to the editor, and lets go there.

    **Every step checks where it is.** The press happens only if the window under the point is this
    script's; the button is let go of over the editor only if the window under that point is the
    editor's (its process, -EditorId). Otherwise the pointer goes back to this script's window and
    lets go there, where nothing takes a drop, and the drag ends with nothing dropped anywhere.

    **It waits to be told to let go.** Once the pointer is over the editor it writes -Arrived, so
    the driver can photograph the editor while the file is on its way, and lets go when -Release
    exists, or after fifteen seconds.

    Must run in a single-threaded apartment (-STA), as OLE drag and drop requires.

.PARAMETER Path
    The file or folder to drag.
#>
param(
    [Parameter(Mandatory)] [string]$Path,
    [Parameter(Mandatory)] [int]$FromX,
    [Parameter(Mandatory)] [int]$FromY,
    [Parameter(Mandatory)] [int]$ToX,
    [Parameter(Mandatory)] [int]$ToY,
    [Parameter(Mandatory)] [int]$EditorId,
    [Parameter(Mandatory)] [string]$Arrived,
    [Parameter(Mandatory)] [string]$Release
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

Add-Type -ReferencedAssemblies System.Windows.Forms, System.Drawing @"
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

public class AbyssDragSource : Form {
  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X; public int Y; }
  [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] static extern void mouse_event(uint f, int x, int y, uint d, IntPtr e);
  [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
  [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

  readonly string _path; readonly int _toX, _toY; readonly uint _editor; readonly string _arrived, _release;
  public string Outcome = "nothing happened";
  readonly System.Windows.Forms.Timer _wait = new System.Windows.Forms.Timer { Interval = 400 };

  public AbyssDragSource(string path, int fromX, int fromY, int toX, int toY, uint editor, string arrived, string release) {
    _path = path; _toX = toX; _toY = toY; _editor = editor; _arrived = arrived; _release = release;
    FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual;
    ShowInTaskbar = false; TopMost = true; BackColor = System.Drawing.Color.SlateBlue;
    Bounds = new System.Drawing.Rectangle(fromX - 60, fromY - 30, 120, 60);
    Text = "abyss drag source";
    _wait.Tick += Press;
    Shown += (s, e) => _wait.Start();
    MouseDown += (s, e) => Drag();
  }

  static IntPtr RootAt(int x, int y) { var p = new POINT { X = x, Y = y }; return GetAncestor(WindowFromPoint(p), 2); }

  void Press(object sender, EventArgs e) {
    _wait.Stop();
    var middle = PointToScreen(new System.Drawing.Point(Width / 2, Height / 2));
    SetCursorPos(middle.X, middle.Y);
    Thread.Sleep(100);
    if (RootAt(middle.X, middle.Y) != Handle) { Outcome = "refused: this window is not under its own middle"; Close(); return; }
    mouse_event(0x0002, 0, 0, 0, IntPtr.Zero);
  }

  void Drag() {
    var home = PointToScreen(new System.Drawing.Point(Width / 2, Height / 2));
    var mover = new Thread(() => {
      Thread.Sleep(300);
      for (int step = 1; step <= 20; step++) {
        SetCursorPos(home.X + (_toX - home.X) * step / 20, home.Y + (_toY - home.Y) * step / 20);
        Thread.Sleep(40);
      }
      Thread.Sleep(300);
      File.WriteAllText(_arrived, "over the editor");
      for (int waited = 0; waited < 15000 && !File.Exists(_release); waited += 50) Thread.Sleep(50);

      uint owner; GetWindowThreadProcessId(RootAt(_toX, _toY), out owner);
      if (owner != _editor) {
        Outcome = "let go over this script's own window: the point was not the editor's";
        SetCursorPos(home.X, home.Y);
        Thread.Sleep(200);
      } else {
        Outcome = "dropped on the editor";
      }
      mouse_event(0x0004, 0, 0, 0, IntPtr.Zero);
    });
    mover.IsBackground = true;
    mover.Start();

    var data = new DataObject(DataFormats.FileDrop, new string[] { _path });
    DoDragDrop(data, DragDropEffects.Copy);
    mover.Join(20000);
    Close();
  }
}
"@

$form = New-Object AbyssDragSource -ArgumentList $Path, $FromX, $FromY, $ToX, $ToY, ([uint32]$EditorId), $Arrived, $Release
[System.Windows.Forms.Application]::Run($form)
$form.Outcome
