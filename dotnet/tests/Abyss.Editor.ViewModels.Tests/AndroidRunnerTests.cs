using Abyss.Core;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>Build And Run for Android: the devices adb sees, and the phone's log as the Console says it.</summary>
public sealed class AndroidRunnerTests
{
    /// <summary>Each device adb lists, its model as adb names it with its spaces back, and whether it can be used; adb's own lines passed over.</summary>
    [Fact]
    public void TheDevicesAreReadFromAdb()
    {
        const string Said = """
            * daemon not running; starting now at tcp:5037
            * daemon started successfully
            List of devices attached
            RZGYC0SVS4V            device usb:1-4 product:a16xx model:SM_S166V device:a16 transport_id:1
            emulator-5554          offline
            R5CT1234               unauthorized usb:1-3 transport_id:2

            """;

        IReadOnlyList<AndroidDevice> devices = AndroidRunner.Devices(Said);

        Assert.Equal(
            [new AndroidDevice("RZGYC0SVS4V", "SM S166V", "device"), new AndroidDevice("emulator-5554", "emulator-5554", "offline"), new AndroidDevice("R5CT1234", "R5CT1234", "unauthorized")],
            devices);
        Assert.Equal([true, false, false], devices.Select(device => device.Ready));
        Assert.Empty(AndroidRunner.Devices("List of devices attached\n\n"));
    }

    /// <summary>
    /// A line of the phone's log is said at its priority, the engine's own as they are and another's
    /// with its tag before it; a line that is no log line is none.
    /// </summary>
    [Fact]
    public void ALogLineIsSaidAtItsPriority()
    {
        Assert.Equal((LogSeverity.Info, "game: started"), AndroidRunner.Line("I/abyss: game: started"));
        Assert.Equal((LogSeverity.Warning, "abyss_core::asset: no such file"), AndroidRunner.Line("W/abyss: abyss_core::asset: no such file"));
        Assert.Equal((LogSeverity.Error, "Unhandled exception. System.Exception: no"), AndroidRunner.Line("E/abyss: Unhandled exception. System.Exception: no"));
        Assert.Equal((LogSeverity.Error, "libc: Fatal signal 11 (SIGSEGV)"), AndroidRunner.Line("F/libc    : Fatal signal 11 (SIGSEGV)"));
        Assert.Equal((LogSeverity.Info, "a: b: c"), AndroidRunner.Line("D/a: b: c"));
        Assert.Null(AndroidRunner.Line("--------- beginning of main"));
        Assert.Null(AndroidRunner.Line(string.Empty));
    }

    /// <summary>
    /// The game is started at the engine's activity, and given more of its command line as a string array extra, a
    /// comma inside an argument escaped and the whole quoted for the phone's shell; none given, no extra.
    /// </summary>
    [Fact]
    public void TheGameIsStartedWithItsCommandLineAsAnExtra()
    {
        Assert.Equal(
            ["shell", "am", "start", "-n", "net.abyssengine.demo/net.abyssengine.AbyssActivity"],
            AndroidRunner.StartCommand("net.abyssengine.demo", []));
        Assert.Equal(
            ["shell", "am", "start", "-n", "net.abyssengine.demo/net.abyssengine.AbyssActivity", "--esa", "abyss.arguments", "'--content,http://127.0.0.1:8790/android-addons/,a\\,b,it'\\''s'"],
            AndroidRunner.StartCommand("net.abyssengine.demo", ["--content", "http://127.0.0.1:8790/android-addons/", "a,b", "it's"]));
    }

    /// <summary>
    /// A server on this computer an argument names, the Profiler's among them, is reached from the phone through adb,
    /// at its port; one elsewhere, at a port it does not say, or what is no address, is not.
    /// </summary>
    [Fact]
    public void AServerOnThisComputerIsReachedThroughAdb()
    {
        Assert.Equal(
            [8790, 9000, 52811],
            AndroidRunner.Reversed(["--content", "http://127.0.0.1:8790/android-addons/", "http://localhost:9000/", "http://127.0.0.1:8790/again/", "http://192.168.0.13:8791/", "http://127.0.0.1/", "--pack", "--profiler", "ws://127.0.0.1:52811/3f9c"]));
        Assert.Empty(AndroidRunner.Reversed([]));
    }
}
