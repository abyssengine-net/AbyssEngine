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
