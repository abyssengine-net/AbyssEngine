using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>A build's progress on the editor's taskbar button, Dock tile or launcher.</summary>
public sealed partial class TaskbarTests
{
    /// <summary>Told the same every frame, the platform is told once; nothing, which it shows untold, not at all.</summary>
    [Fact]
    public void OnlyWhatChangedIsTold()
    {
        Recorded platform = new();
        using Taskbar taskbar = new(platform);

        taskbar.Show(TaskbarProgress.None);
        Assert.Empty(platform.Shown);

        TaskbarProgress working = new(TaskbarState.Working, 0f);
        taskbar.Show(working);
        taskbar.Show(working);
        Assert.Equal([working], platform.Shown);
    }

    /// <summary>How far a build is, told in thousandths: a pack's every file is not a call to the platform.</summary>
    [Fact]
    public void HowFarIsToldInThousandths()
    {
        Recorded platform = new();
        using Taskbar taskbar = new(platform);

        taskbar.Show(new TaskbarProgress(TaskbarState.Progress, 0.5001f));
        taskbar.Show(new TaskbarProgress(TaskbarState.Progress, 0.5002f));
        taskbar.Show(new TaskbarProgress(TaskbarState.Progress, 0.5007f));

        Assert.Equal([new TaskbarProgress(TaskbarState.Progress, 0.5f), new TaskbarProgress(TaskbarState.Progress, 0.501f)], platform.Shown);
    }

    /// <summary>What the platform lost, as Windows' taskbar made again, is told again though it did not change.</summary>
    [Fact]
    public void WhatWasLostIsToldAgain()
    {
        Recorded platform = new();
        using Taskbar taskbar = new(platform);
        TaskbarProgress halfway = new(TaskbarState.Progress, 0.5f);
        taskbar.Show(halfway);

        platform.Lost = true;
        taskbar.Show(halfway);
        taskbar.Show(halfway);

        Assert.Equal([halfway, halfway], platform.Shown);
    }

    /// <summary>Disposed, it takes away what it shows, and says nothing where it shows nothing.</summary>
    [Fact]
    public void DisposedItTakesAwayWhatItShows()
    {
        Recorded shown = new();
        Taskbar showing = new(shown);
        showing.Show(new TaskbarProgress(TaskbarState.Failed, 0f));
        showing.Dispose();
        Assert.Equal(TaskbarProgress.None, shown.Shown[^1]);

        Recorded idle = new();
        new Taskbar(idle).Dispose();
        Assert.Empty(idle.Shown);

        using Taskbar none = new(null);
        none.Show(new TaskbarProgress(TaskbarState.Working, 0f));
    }

    /// <summary>
    /// On Windows, the shell's taskbar is made for a window, takes each state, hears the taskbar make the window's
    /// button through the window's subclass, and lets go; on the thread that made the window, a single-threaded
    /// apartment, as the editor's is.
    /// </summary>
    [Fact]
    [SupportedOSPlatform("windows")]
    public void OnWindowsTheShellsTaskbarIsMadeForAWindow()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Exception? failed = null;
        Thread thread = new(() =>
        {
            try
            {
                // Never shown, so it has no button; the taskbar takes or refuses each state, and is not asked which.
                nint window = CreateWindowExW(0, "STATIC", "abyss-taskbar-test", 0, 0, 0, 100, 100, 0, 0, 0, 0);
                Assert.NotEqual(0, window);
                try
                {
                    WindowsTaskbar taskbar = Assert.IsType<WindowsTaskbar>(WindowsTaskbar.For(window));
                    foreach (TaskbarState state in Enum.GetValues<TaskbarState>())
                    {
                        taskbar.Show(new TaskbarProgress(state, 0.5f));
                    }

                    Assert.False(taskbar.TakeLost());
                    _ = SendMessageW(window, RegisterWindowMessageW("TaskbarButtonCreated"), 0, 0);
                    Assert.True(taskbar.TakeLost());
                    Assert.False(taskbar.TakeLost());
                    taskbar.Dispose();
                }
                finally
                {
                    _ = DestroyWindow(window);
                }
            }
            catch (Exception exception)
            {
                failed = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failed is not null)
        {
            throw new InvalidOperationException("the taskbar's thread failed", failed);
        }
    }

    /// <summary>A platform that keeps what it was told.</summary>
    private sealed class Recorded : ITaskbarPlatform
    {
        public List<TaskbarProgress> Shown { get; } = [];

        public bool Lost { get; set; }

        public bool Show(TaskbarProgress progress)
        {
            Shown.Add(progress);
            return true;
        }

        public bool TakeLost()
        {
            bool lost = Lost;
            Lost = false;
            return lost;
        }
    }

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindowExW(uint exStyle, string type, string title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

    [LibraryImport("user32.dll")]
    private static partial int DestroyWindow(nint window);

    [LibraryImport("user32.dll")]
    private static partial nint SendMessageW(nint window, uint message, nint w, nint l);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterWindowMessageW(string name);
}
