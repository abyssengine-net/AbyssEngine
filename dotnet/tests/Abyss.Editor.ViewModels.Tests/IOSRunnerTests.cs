using System.Diagnostics;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>Build And Run in the iOS Simulator: which simulated iPhone, and what the game writes as the Console says it.</summary>
public sealed class IOSRunnerTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"abyss-ios-runner-{Guid.NewGuid():N}");

    public IOSRunnerTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>What <c>simctl list devices available -j</c> says, read: each iOS device with the iOS it runs; another system's left out.</summary>
    [Fact]
    public void SimctlsListIsReadIntoTheSimulatorsItHas()
    {
        const string Said = """
            {
              "devices" : {
                "com.apple.CoreSimulator.SimRuntime.iOS-26-1" : [
                  { "udid" : "A3E67EC1", "name" : "iPhone 16e", "state" : "Shutdown", "isAvailable" : true },
                  { "udid" : "BE729379", "name" : "iPad Pro 13-inch (M5)", "state" : "Booted", "isAvailable" : true }
                ],
                "com.apple.CoreSimulator.SimRuntime.watchOS-26-1" : [
                  { "udid" : "C0FFEE00", "name" : "Apple Watch Ultra 3", "state" : "Shutdown", "isAvailable" : true }
                ]
              }
            }
            """;

        IReadOnlyList<IOSSimulator> simulators = IOSRunner.Simulators(Said);

        Assert.Equal(
            [new IOSSimulator("A3E67EC1", "iPhone 16e", "26.1", "Shutdown"), new IOSSimulator("BE729379", "iPad Pro 13-inch (M5)", "26.1", "Booted")],
            simulators);
        Assert.True(simulators[1].Booted);
        Assert.False(simulators[1].IPhone);
        Assert.Empty(IOSRunner.Simulators("{}"));
    }

    /// <summary>
    /// What <c>devicectl list devices -j</c> writes, read: each physical iPhone and iPad paired with this
    /// Mac, whether it is reached now and whether its Developer Mode is on; a watch, a simulated
    /// device and one not paired left out.
    /// </summary>
    [Fact]
    public void DevicectlsListIsReadIntoTheDevicesItReaches()
    {
        static string Device(string identifier, string name, string udid, string platform, string reality, string pairing, string tunnel, string developer, string transport = "localNetwork") => $$"""
            {
              "identifier" : "{{identifier}}",
              "deviceProperties" : { "name" : "{{name}}", "developerModeStatus" : "{{developer}}", "osVersionNumber" : "26.5" },
              "hardwareProperties" : { "udid" : "{{udid}}", "platform" : "{{platform}}", "reality" : "{{reality}}", "marketingName" : "{{name}} model", "deviceType" : "iPhone" },
              "connectionProperties" : { "pairingState" : "{{pairing}}", "tunnelState" : "{{tunnel}}", "transportType" : "{{transport}}" }
            }
            """;
        string json = $$"""
            {
              "info" : { "jsonVersion" : 2 },
              "result" : {
                "devices" : [
                  {{Device("CD4C", "Jane's iPhone", "00008140-000271400A7B801C", "iOS", "physical", "paired", "unavailable", "disabled")}},
                  {{Device("AB12", "Jane's iPad", "00008103-0001", "iOS", "physical", "paired", "connected", "enabled")}},
                  {{Device("EF34", "Red iPhone", "00008110-0004", "iOS", "physical", "paired", "disconnected", "enabled", "wired")}},
                  {{Device("WA7C", "Jane's Watch", "00008301-0002", "watchOS", "physical", "paired", "connected", "enabled")}},
                  {{Device("SIM1", "iPhone 17", "SIM-UDID", "iOS", "virtual", "paired", "connected", "enabled")}},
                  {{Device("NEW1", "A friend's iPhone", "00008140-0003", "iOS", "physical", "unpaired", "connected", "enabled")}}
                ]
              }
            }
            """;

        IReadOnlyList<IOSDevice> devices = IOSRunner.Devices(json);

        Assert.Equal(
            [
                new IOSDevice("CD4C", "Jane's iPhone", "00008140-000271400A7B801C", "Jane's iPhone model", Connected: false, DeveloperMode: false),
                new IOSDevice("AB12", "Jane's iPad", "00008103-0001", "Jane's iPad model", Connected: true, DeveloperMode: true),
                new IOSDevice("EF34", "Red iPhone", "00008110-0004", "Red iPhone model", Connected: false, DeveloperMode: true, Wired: true),
            ],
            devices);
        Assert.Empty(IOSRunner.Devices("""{ "result" : {} }"""));
    }

    /// <summary>
    /// A game is started in the Simulator or on a device with its command line after it, which the
    /// tool hands the game: where its add-ons are, while the Test Server serves them.
    /// </summary>
    [Fact]
    public void AGameIsStartedWithItsCommandLine()
    {
        string[] content = ["--content", "http://192.168.1.20:8790/ios-addons/"];
        Assert.Equal(
            ["simctl", "launch", "--terminate-running-process", "--stdout=out.log", "--stderr=err.log", "SIM1", "net.example.game", .. content],
            IOSRunner.SimulatorLaunch("SIM1", "net.example.game", "out.log", "err.log", content));
        Assert.Equal(
            ["devicectl", "device", "process", "launch", "--console", "--terminate-existing", "--device", "EF34", "net.example.game", .. content],
            IOSRunner.DeviceLaunch("EF34", "net.example.game", content));
        Assert.EndsWith("net.example.game", IOSRunner.DeviceLaunch("EF34", "net.example.game", [])[^1], StringComparison.Ordinal);
    }

    /// <summary>
    /// Where no device is reached, the one plugged in is named, and said to be locked where it is,
    /// before one known elsewhere; with none plugged in, the first known; with none, none.
    /// </summary>
    [Fact]
    public void ADeviceNotReachedIsNamedAsTheOnePluggedIn()
    {
        var away = new IOSDevice("CD4C", "Jane's iPhone", "PHONE", "iPhone 16e", Connected: false, DeveloperMode: true);
        var plugged = new IOSDevice("EF34", "Red iPhone", "RED", "iPhone 14", Connected: false, DeveloperMode: true, Wired: true);

        Assert.Equal("Red iPhone is locked: unlock it, then Build And Run again", IOSRunner.NotReached([away, plugged], locked: true));
        Assert.Equal(
            "Red iPhone is plugged in but not reached: unlock it and trust this Mac, then Build And Run again",
            IOSRunner.NotReached([away, plugged], locked: false));
        Assert.Equal("Jane's iPhone is not reached: plug it in by USB and unlock it, then Build And Run again", IOSRunner.NotReached([away], locked: false));
        Assert.StartsWith("no iPhone or iPad is plugged in", IOSRunner.NotReached([], locked: false), StringComparison.Ordinal);
    }

    /// <summary>
    /// An iPhone already started first; else the iPhone 16e on the newest iOS that has one; else the
    /// newest iPhone; else what is started, then anything; none for none.
    /// </summary>
    [Fact]
    public void TheSimulatorChosenIsAnIPhoneStartedThenThe16e()
    {
        var sixteen = new IOSSimulator("1", "iPhone 16e", "26.1", "Shutdown");
        var oldSixteen = new IOSSimulator("2", "iPhone 16e", "18.6", "Shutdown");
        var seventeen = new IOSSimulator("3", "iPhone 17 Pro", "26.1", "Shutdown");
        var pad = new IOSSimulator("4", "iPad Air", "26.1", "Booted");

        Assert.Equal(seventeen with { State = "Booted" }, IOSRunner.Chosen([sixteen, seventeen with { State = "Booted" }, pad]));
        Assert.Equal(sixteen, IOSRunner.Chosen([oldSixteen, seventeen, sixteen, pad]));
        Assert.Equal(seventeen, IOSRunner.Chosen([seventeen, pad]));
        Assert.Equal(pad, IOSRunner.Chosen([new IOSSimulator("5", "iPad mini", "26.1", "Shutdown"), pad]));
        Assert.Null(IOSRunner.Chosen([]));
    }

    /// <summary>
    /// A line of the engine's log, as it writes it in color to standard error: an error and a warning
    /// as its level says, its text after the level; a line with no level, a stack trace's, as it is.
    /// </summary>
    [Fact]
    public void ALineOfTheEnginesLogIsSaidAsItsLevelSays()
    {
        Assert.Equal(
            (LogSeverity.Error, "bevy_gilrs: Failed to start Gilrs. Gilrs does not support current platform."),
            IOSRunner.Line("\u001b[2m2026-11-18T01:13:43.059873Z\u001b[0m \u001b[31mERROR\u001b[0m \u001b[2mbevy_gilrs\u001b[0m\u001b[2m:\u001b[0m Failed to start Gilrs. Gilrs does not support current platform."));
        Assert.Equal((LogSeverity.Warning, "scene: a slot was left empty"), IOSRunner.Line("2026-11-18T01:13:43.335092Z  WARN scene: a slot was left empty"));
        Assert.Equal((LogSeverity.Info, "player: playing Orbit"), IOSRunner.Line("2026-11-18T01:13:43.250011Z  INFO player: playing Orbit"));
        Assert.Equal((LogSeverity.Info, "   at Abyss.Core.Player.Run(Assembly) + 0x3a8"), IOSRunner.Line("   at Abyss.Core.Player.Run(Assembly) + 0x3a8"));
        Assert.Null(IOSRunner.Line("\u001b[0m  "));
    }

    /// <summary>
    /// What <c>devicectl</c>'s launch writes following a game on a device: its own progress not
    /// said, its error said as one, and the game's lines as the engine's log says them.
    /// </summary>
    [Fact]
    public void OnADeviceDevicectlsOwnProgressIsNotSaid()
    {
        Assert.Null(IOSRunner.DeviceLine("23:03:10  Acquired tunnel connection to device."));
        Assert.Null(IOSRunner.DeviceLine("23:03:10  Enabling developer disk image services."));
        Assert.Null(IOSRunner.DeviceLine("Launched application with net.nullsoftware.cubegrid bundle identifier."));
        Assert.Null(IOSRunner.DeviceLine("Waiting for the application to terminate…"));
        Assert.Equal(
            (LogSeverity.Error, "The application failed to launch. (com.apple.dt.CoreDeviceError error 10002.)"),
            IOSRunner.DeviceLine("ERROR: The application failed to launch. (com.apple.dt.CoreDeviceError error 10002.)"));
        Assert.Equal((LogSeverity.Info, "scene: loaded scenes/grid.scene: 403 entities"), IOSRunner.DeviceLine("2026-11-18T07:03:11.634988Z  INFO scene: loaded scenes/grid.scene: 403 entities"));
        Assert.Equal((LogSeverity.Error, "player: the pack is damaged"), IOSRunner.DeviceLine("\u001b[2m2026-11-18T07:03:11.634988Z\u001b[0m \u001b[31mERROR\u001b[0m player: the pack is damaged"));
        Assert.Equal((LogSeverity.Info, "App terminated due to signal 9."), IOSRunner.DeviceLine("App terminated due to signal 9."));
    }

    /// <summary>
    /// A game <c>devicectl</c> launched: its own progress not said, the game's lines said once it
    /// says it launched, one that came before that said then, and the game's end said as it ends.
    /// </summary>
    [Fact]
    public void ALaunchedGamesLinesAreSaidThenItsEnd()
    {
        var console = new IOSRunner.DeviceConsole("Orbit", "Jane's iPhone");

        Assert.Empty(console.Take("00:36:57  Acquired tunnel connection to device."));
        Assert.Empty(console.Take("2026-11-18T08:19:42.879115Z  INFO player: playing Orbit"));
        Assert.Equal([(LogSeverity.Info, "player: playing Orbit")], console.Take("Launched application with net.abyssengine.orbit bundle identifier."));
        Assert.Empty(console.Take("Waiting for the application to terminate…"));
        Assert.Equal([(LogSeverity.Warning, "scene: a slot was left empty")], console.Take("2026-11-18T08:19:43.020944Z  WARN scene: a slot was left empty"));
        Assert.Equal((LogSeverity.Info, "Orbit ended on Jane's iPhone"), console.End());
    }

    /// <summary>
    /// A game <c>devicectl</c> could not launch: nothing it wrote said as it came, and at its end,
    /// for a locked device, that it is locked, else the innermost reason Apple gave, else the
    /// innermost error, else its error.
    /// </summary>
    [Fact]
    public void ALaunchRefusedIsSaidPlainlyAtItsEnd()
    {
        const string Locked = """
            00:36:57  Acquired usage assertion.
            ERROR: The application failed to launch. (com.apple.dt.CoreDeviceError error 10002 (0x2712))
                   BundleIdentifier = net.abyssengine.orbit
                   ----------------------------------------
                       The request to open "net.abyssengine.orbit" failed. (FBSOpenApplicationServiceErrorDomain error 1 (0x01))
                       BSErrorCodeDescription = RequestDenied
                       NSLocalizedFailureReason = The request was denied by service delegate (SBMainWorkspace) for reason: Locked ("Unable to launch net.abyssengine.orbit because the device was not, or could not be, unlocked").
                   ----------------------------------------
                           The operation couldn’t be completed. Unable to launch net.abyssengine.orbit because the device was not, or could not be, unlocked. (FBSOpenApplicationErrorDomain error 7 (0x07))
                           BSErrorCodeDescription = Locked
                           NSLocalizedFailureReason = Unable to launch net.abyssengine.orbit because the device was not, or could not be, unlocked.
            """;
        // Started with its input a socket with nothing at its other end.
        const string Unexplained = """
            ERROR: The application failed to launch. (com.apple.dt.CoreDeviceError error 10002 (0x2712))
                   ----------------------------------------
                       The operation couldn’t be completed. Invalid argument (NSPOSIXErrorDomain error 22 (0x16))
            """;
        static (LogSeverity, string) Ended(string said)
        {
            var console = new IOSRunner.DeviceConsole("Orbit", "Jane's iPhone");
            foreach (string line in said.Split('\n'))
            {
                Assert.Empty(console.Take(line));
            }

            return console.End();
        }

        Assert.Equal((LogSeverity.Error, "Orbit could not be started, as Jane's iPhone is locked: unlock it, then Build And Run again"), Ended(Locked));
        Assert.Equal(
            (LogSeverity.Error, "Orbit could not be started on Jane's iPhone: Unable to launch net.abyssengine.orbit because the device was not, or could not be, unlocked."),
            Ended(Locked.Replace("BSErrorCodeDescription = Locked", "BSErrorCodeDescription = Busy", StringComparison.Ordinal)));
        Assert.Equal(
            (LogSeverity.Error, "Orbit could not be started on Jane's iPhone: The operation couldn’t be completed. Invalid argument (NSPOSIXErrorDomain error 22 (0x16))"),
            Ended(Unexplained));
        Assert.Equal(
            (LogSeverity.Error, "Orbit could not be started on Jane's iPhone: The application failed to launch. (com.apple.dt.CoreDeviceError error 10002 (0x2712))"),
            Ended("ERROR: The application failed to launch. (com.apple.dt.CoreDeviceError error 10002 (0x2712))"));
        Assert.Equal((LogSeverity.Error, "Orbit could not be started on Jane's iPhone: devicectl said nothing of why"), Ended(string.Empty));
    }

    /// <summary>
    /// <c>devicectl</c>'s launch is given an input of its own, which its console hands the game, as
    /// it starts no game with the editor's where that is closed or a socket with nothing at its
    /// other end; its outputs read, with the Xcode named.
    /// </summary>
    [Fact]
    public void DevicectlIsGivenAnInputOfItsOwn()
    {
        string[] launch = IOSRunner.DeviceLaunch("9F1C", "net.abyssengine.orbit", []);
        ProcessStartInfo start = IOSRunner.ConsoleStart("/Applications/Xcode.app/Contents/Developer", launch);

        Assert.True(start.RedirectStandardInput);
        Assert.True(start.RedirectStandardOutput);
        Assert.True(start.RedirectStandardError);
        Assert.False(start.UseShellExecute);
        Assert.Equal("/usr/bin/xcrun", start.FileName);
        Assert.Equal(launch, start.ArgumentList);
        Assert.Equal("/Applications/Xcode.app/Contents/Developer", start.Environment["DEVELOPER_DIR"]);
    }

    /// <summary>
    /// A simulated device is shown in Xcode's Simulator, on that device, where Xcode keeps it in its
    /// Developer folder, as until Xcode 26; else in DeviceHub, among Xcode's own apps, as from Xcode
    /// 27; and in neither where Xcode has neither.
    /// </summary>
    [Fact]
    public void ASimulatedDeviceIsShownInWhatThisXcodeHas()
    {
        string developer = Path.Combine(_folder, "Xcode.app", "Contents", "Developer");
        Directory.CreateDirectory(developer);
        Assert.Null(IOSRunner.SimulatorWindow(developer, "A3E67EC1"));

        string hub = Path.Combine(_folder, "Xcode.app", "Contents", "Applications", "DeviceHub.app");
        Directory.CreateDirectory(hub);
        Assert.Equal(["-a", hub], Assert.IsType<string[]>(IOSRunner.SimulatorWindow(developer, "A3E67EC1")));

        string simulator = Path.Combine(developer, "Applications", "Simulator.app");
        Directory.CreateDirectory(simulator);
        Assert.Equal(["-a", simulator, "--args", "-CurrentDeviceUDID", "A3E67EC1"], Assert.IsType<string[]>(IOSRunner.SimulatorWindow(developer, "A3E67EC1")));
    }

    /// <summary>A file read as another process writes it: whole lines alone, the end of one not written yet waiting for the rest; all of it once nothing more will come.</summary>
    [Fact]
    public void AGrowingFileIsReadAWholeLineAtATime()
    {
        string path = Path.Combine(_folder, "game.err.log");
        File.WriteAllText(path, string.Empty);
        using var tail = new IOSRunner.Tail(path);
        using var writer = new StreamWriter(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite)) { AutoFlush = true };

        Assert.Empty(tail.Lines());
        writer.Write("first\r\nsec");
        Assert.Equal(["first"], tail.Lines());
        writer.Write("ond\n\nthi");
        Assert.Equal(["second"], tail.Lines());
        writer.Write("rd");
        Assert.Equal(["third"], tail.Lines(last: true));
        Assert.Empty(tail.Lines(last: true));
    }
}
