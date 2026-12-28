using System.Diagnostics;
using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>
/// The game's code that the engine runs is a line of whose code it is, not the engine's: a UI
/// class's, a plugin's, a flow's, an export's, an event's; what the engine does for that code is
/// the engine's under it; and what no line of the game's frame names is next to nothing.
/// </summary>
public sealed partial class ProfilerTests
{
    private const string PanelText = """
        {
          "abyssScene": 1,
          "ui": { "class": "Panel" },
          "assets": [],
          "entities": [
            { "id": 51, "name": "Screen", "components": { "Node": { "width": { "Percent": 100.0 }, "height": { "Percent": 100.0 } } } },
            { "id": 52, "name": "Close", "parent": 0, "components": { "Node": { "width": { "Px": 80.0 }, "height": { "Px": 30.0 } }, "Button": {} } },
            { "id": 55, "name": "Score", "parent": 0, "components": { "Text": { "0": "" } } },
            { "id": 56, "name": "Cards", "parent": 0, "components": { "Node": {} } }
          ]
        }
        """;

    private const string CardText = """
        {
          "abyssScene": 1,
          "ui": { "class": "Card" },
          "assets": [],
          "entities": [
            { "id": 61, "name": "Card", "components": { "Node": {} } }
          ]
        }
        """;

    /// <summary>
    /// A UI class's code is its own, under the interface's step that ran it: told it is shown, with
    /// the templates it makes the engine's under it and each template's class shown under those;
    /// hearing a click, with the template it takes away told it is hidden under it; its binding read
    /// under Bindings. What follows its await is a line of its own, not the async step's. The frame's
    /// lines name all but next to nothing of the time it took.
    /// </summary>
    [Fact]
    public void AUiClassesCodeIsItsOwn()
    {
        string root = Path.Combine(Path.GetTempPath(), $"abyss-profiler-ui-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(root, "ui"));
        File.WriteAllText(Path.Combine(root, "ui", "panel.ui"), PanelText);
        File.WriteAllText(Path.Combine(root, "ui", "card.ui"), CardText);
        var profile = new HostProfile();
        try
        {
            using World world = World.Create(new WorldSetup { Assets = new AssetSetup(root) });
            world.Transform();
            world.GlobalTransform();
            world.SceneLoader.Database = AssetDatabase.Open(root);
            world.SceneLoader.Prefabs = new PrefabFolder(world.SceneLoader.Database);

            // The game's session, which the classes' awaits come back to.
            using var schedule = new Schedule(world);
            _ = schedule.Begin(null, inEditor: true, out _);

            Panel? panel = null;
            AssetGuid layout = world.SceneLoader.Database.IdOf("ui/panel.ui");
            world.Ui.Register(layout, () => panel = new Panel());
            world.Ui.Register<Card>(world.SceneLoader.Database.IdOf("ui/card.ui"), static () => new Card());

            // A few frames first, so the steps' own code is compiled: compiling it, which no line
            // names, takes a millisecond and more of the first frame.
            var reader = new Reader();
            ulong frame = 0;
            profile.Start();
            _ = FrameUntil(world, profile, reader, ref frame, told => told.Frame == 3);
            SceneFile.Apply(world, SceneJson.Parse($$"""
                {
                  "abyssScene": 1,
                  "entities": [
                    { "id": 1, "name": "Main Camera", "components": { "UiDocument": { "document": { "ui": "ui/panel.ui", "guid": "{{layout}}" } } } }
                  ]
                }
                """));

            (Told shown, ulong shownNs) = FrameUntil(world, profile, reader, ref frame, told =>
                told.Lines.Any(line => line is { Name: "Panel", Role: ProfileRole.Shown }));

            Line ui = Assert.Single(shown.Lines, line => line is { Name: "UI", Engine: true });
            Line documents = Assert.Single(shown.Lines, line => line.Name == "Documents");
            Line panelShown = Assert.Single(shown.Lines, line => line is { Name: "Panel", Role: ProfileRole.Shown });
            Line made = Assert.Single(shown.Lines, line => line.Name == "Templates made");
            Line cardShown = Assert.Single(shown.Lines, line => line is { Name: "Card", Role: ProfileRole.Shown });
            Assert.Equal((ui.Number, true), (documents.Parent, documents.Engine));
            Assert.Equal((documents.Number, 1, HostProfile.Scripts), (panelShown.Parent, panelShown.Calls, panelShown.Kind));
            Assert.Equal((panelShown.Number, 3, true), (made.Parent, made.Calls, made.Engine));
            Assert.Equal((made.Number, 3), (cardShown.Parent, cardShown.Calls));
            Assert.True(cardShown.Ns >= 1_500_000, $"spun 0.5 ms three times: {cardShown.Ns}");
            Assert.True(made.Ns >= cardShown.Ns, $"the templates' classes under their making: {cardShown.Ns} of {made.Ns}");
            Assert.True(panelShown.Ns >= made.Ns + 3_000_000, $"spun 3 ms of its own beside the templates: {panelShown.Ns}, {made.Ns}");

            Line later = Assert.Single(shown.Lines, line => line is { Name: "Panel", Role: ProfileRole.Async });
            Line async = Assert.Single(shown.Lines, line => line.Name == "Async code");
            Assert.Equal((-1, 1), (later.Parent, later.Calls));
            Assert.True(later.Ns >= 2_000_000, $"spun 2 ms after its await: {later.Ns}");
            Assert.True(async.Ns < 2_000_000, $"what followed the class's await is the class's: {async.Ns}");

            Line bindings = Assert.Single(shown.Lines, line => line.Name == "Bindings");
            Line bound = Assert.Single(shown.Lines, line => line is { Name: "Panel", Role: ProfileRole.Bound });
            Assert.Equal((bindings.Number, 1), (bound.Parent, bound.Calls));
            Assert.True(bound.Ns >= 1_000_000, $"spun 1 ms as it was read: {bound.Ns}");
            Rested(shown, shownNs);

            Assert.NotNull(panel);
            panel.Close.SimulateClick();
            (Told clicked, ulong clickedNs) = FrameUntil(world, profile, reader, ref frame, told =>
                told.Lines.Any(line => line is { Name: "Panel", Role: ProfileRole.Heard }));
            Line events = Assert.Single(clicked.Lines, line => line.Name == "Events");
            Line heard = Assert.Single(clicked.Lines, line => line is { Name: "Panel", Role: ProfileRole.Heard });
            Line hidden = Assert.Single(clicked.Lines, line => line is { Name: "Card", Role: ProfileRole.Hidden });
            Assert.Equal((events.Number, 1), (heard.Parent, heard.Calls));
            Assert.Equal((heard.Number, 1), (hidden.Parent, hidden.Calls));
            Assert.True(hidden.Ns >= 500_000, $"spun 0.5 ms as it was hidden: {hidden.Ns}");
            Assert.True(heard.Ns >= hidden.Ns + 1_000_000, $"spun 1 ms of its own: {heard.Ns}, {hidden.Ns}");
            Rested(clicked, clickedNs);
        }
        finally
        {
            profile.Stop();
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException)
            {
                // A test that cannot tidy up is not a test that failed.
            }
        }
    }

    /// <summary>
    /// The game's code the engine runs outside the interface is whose it is too: a plugin's Started,
    /// and what follows the awaits of its BeforeFirstScene, lines of the plugin's; the function an
    /// Until asks, the flow's that awaits it; an export the platform called, under the step that ran
    /// it; the handlers of an event. A part of the engine's that a flow's code runs is under the flow.
    /// What the Profiler's own marks allocate is in no line.
    /// </summary>
    [Fact]
    public void TheGamesCodeTheEngineRunsIsWhoseItIs()
    {
        using var world = World.Create();
        var profile = new HostProfile();
        using var schedule = new Schedule(world);
        schedule.AddPlugin(new Hooked());
        schedule.AddFlow("Waves", async flow =>
        {
            await flow.Until(() =>
            {
                Spin(2);
                return true;
            });
            using (HostProfile.Part("Spawning"))
            {
                Spin(1);
            }
        });

        void Changed() => Spin(2);
        world.Application.InBackgroundChanged += Changed;
        Told told;
        Told quiet;
        var reader = new Reader();
        profile.Start();
        try
        {
            _ = schedule.Begin(null, inEditor: true, out _);
            schedule.Started();
            world.StepAsync(Dt);
            JavaCalls.Later("Shop.Bought", () => Spin(2));
            using (HostProfile.Part("Platform calls"))
            {
                JavaCalls.Step();
            }

            world.Application.Follow(true);
            Quietly();
            told = reader.Read(profile.Finish(1, 1, Counted()));
            Quietly();
            quiet = reader.Read(profile.Finish(2, 1, Counted()));
        }
        finally
        {
            profile.Stop();
            world.Application.InBackgroundChanged -= Changed;
        }

        Line started = Assert.Single(told.Lines, line => line is { Name: nameof(Hooked), Role: ProfileRole.Started });
        Line start = Assert.Single(told.Lines, line => line is { Name: nameof(Hooked), Role: ProfileRole.FirstScene });
        Assert.Equal((-1, 1), (started.Parent, started.Calls));
        Assert.True(started.Ns >= 2_000_000, $"spun 2 ms: {started.Ns}");
        Assert.Equal(-1, start.Parent);
        Assert.True(start.Ns >= 2_000_000, $"spun 2 ms after its await: {start.Ns}");

        Line waves = Assert.Single(told.Lines, line => line.Name == "Waves");
        Line spawning = Assert.Single(told.Lines, line => line.Name == "Spawning");
        Line async = Assert.Single(told.Lines, line => line.Name == "Async code");
        Assert.Equal((waves.Number, true), (spawning.Parent, spawning.Engine));
        Assert.True(waves.Ns >= spawning.Ns + 2_000_000 && spawning.Ns >= 1_000_000, $"spun 2 ms asked and 1 ms in its part: {waves.Ns}, {spawning.Ns}");
        Assert.True(async.Ns < 2_000_000, $"the until's, the flow's and the start's 5 ms are theirs: {async.Ns}");

        Line platform = Assert.Single(told.Lines, line => line.Name == "Platform calls");
        Line bought = Assert.Single(told.Lines, line => line.Name == "Shop.Bought");
        Assert.Equal((platform.Number, ProfileRole.Export, 1), (bought.Parent, bought.Role, bought.Calls));
        Assert.True(bought.Ns >= 2_000_000, $"spun 2 ms: {bought.Ns}");
        Line changed = Assert.Single(told.Lines, line => line.Name == nameof(GameApplication.InBackgroundChanged));
        Assert.Equal((-1, ProfileRole.Event, 1), (changed.Parent, changed.Role, changed.Calls));
        Assert.True(changed.Ns >= 2_000_000, $"spun 2 ms: {changed.Ns}");

        Line held = Assert.Single(quiet.Lines, line => line.Name == "Holding");
        Line within = Assert.Single(quiet.Lines, line => line is { Name: nameof(Hooked), Role: ProfileRole.Shown });
        Assert.Equal((held.Number, 0L, 0L), (within.Parent, held.Allocated, within.Allocated));
    }

    /// <summary>A call of the game's code that may await, inside a part, and nothing in either that allocates: what its mark allocates is the Profiler's.</summary>
    private static void Quietly()
    {
        using (HostProfile.Part("Holding"))
        {
            using (HostProfile.Call(HostProfile.CodeOf(typeof(Hooked)), ProfileRole.Shown))
            {
            }
        }
    }

    /// <summary>
    /// Runs the world's frames, numbered on from <paramref name="frame"/>, until one's host record
    /// says <paramref name="done"/>: what the game's frame runs of the engine's C# timed as a host
    /// times it, and the record and that time given.
    /// </summary>
    private static (Told Told, ulong Ns) FrameUntil(World world, HostProfile profile, Reader reader, ref ulong frame, Func<Told, bool> done)
    {
        for (ulong last = frame + 300; ++frame < last;)
        {
            long started = Stopwatch.GetTimestamp();
            world.SceneLoader.Step();
            world.StepAsync(Dt);
            ulong ns = (ulong)(Stopwatch.GetElapsedTime(started).TotalMilliseconds * 1e6);
            Told told = reader.Read(profile.Finish(frame, 1, Counted()));
            if (done(told))
            {
                return (told, ns);
            }

            world.RunBevyFrame();
            world.Tick();
            Thread.Sleep(1);
        }

        throw new Xunit.Sdk.XunitException("it never happened");
    }

    /// <summary>The time of the frame no line at the top names: what runs between the steps, which is next to nothing.</summary>
    private static void Rested(Told told, ulong frameNs)
    {
        ulong named = (ulong)told.Lines.Where(line => line.Parent < 0).Sum(line => (long)line.Ns);
        Assert.True(frameNs < named + 1_000_000, $"{frameNs} ns in the frame, {named} named");
    }

    /// <summary>What the build would write half of for the panel: its classes' code each spinning, so its time shows.</summary>
    private sealed class Panel : UiView
    {
        public List<Card> Cards { get; } = [];

        public UiElement Close => Element(52);

        public UiElement Score => Element(55);

        public UiElement Holder => Element(56);

        protected override ulong RootId => 51;

        protected internal override void Shown()
        {
            Spin(2);
            for (int at = 0; at < 3; at++)
            {
                Cards.Add(Holder.Add<Card>());
            }

            Score.Bind(() =>
            {
                Spin(1);
                return "Score";
            });
            _ = Later();
        }

        protected internal override void Dispatch(ulong element, UiEventKind kind, float value)
        {
            if (element == 52 && kind == UiEventKind.Clicked)
            {
                Spin(1);
                Cards[0].Remove();
            }
        }

        private static async Task Later()
        {
            await Task.Yield();
            Spin(2);
        }
    }

    /// <summary>What the build would write half of for the card.</summary>
    private sealed class Card : UiView
    {
        protected override ulong RootId => 61;

        protected internal override void Shown() => Spin(0.5);

        protected internal override void Hidden() => Spin(0.5);
    }

    /// <summary>A plugin whose hooks spin, so their time shows.</summary>
    private sealed class Hooked : IPlugin
    {
        public void Build(Schedule schedule)
        {
        }

        public async Task BeforeFirstScene(GameStart start)
        {
            await start.NextFrame();
            Spin(2);
        }

        public void Started(World world) => Spin(2);
    }
}
