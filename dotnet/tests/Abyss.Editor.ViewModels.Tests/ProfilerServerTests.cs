using System.Diagnostics;
using System.Net.WebSockets;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Built games in the Profiler: a game Build And Run started connects at its own address and is
/// shown once it does, asked to record while the Profiler records it, its frames read as the
/// editor's own, with no editor's work in them; picking the editor stops it recording, and once it
/// goes the editor's own frames are shown again. A connection at any other path is refused.
/// </summary>
[Collection(ProfilerCollection.Name)]
public sealed class ProfilerServerTests
{
    private const uint Session = 1;

    /// <summary>What the editor asks a game: that it record; with the GPU timed too (<c>ProfilerLink</c>).</summary>
    private const byte Recording = 1;

    private const byte RecordingWithGpu = 3;

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    /// <summary>The Profiler following the games once a frame, as the editor does, until <paramref name="done"/>.</summary>
    private static void Until(ProfilerViewModel profiler, bool wanted, Func<bool> done)
    {
        var clock = Stopwatch.StartNew();
        profiler.FollowGames(wanted);
        while (!done())
        {
            Assert.True(clock.Elapsed < Patience, "the Profiler waited too long for the game");
            Thread.Sleep(5);
            profiler.FollowGames(wanted);
        }
    }

    /// <summary>What the Profiler asked the game next.</summary>
    private static async Task<byte> Asked(ClientWebSocket game)
    {
        using var timeout = new CancellationTokenSource(Patience);
        byte[] told = new byte[16];
        ValueWebSocketReceiveResult heard = await game.ReceiveAsync(told.AsMemory(), timeout.Token);
        Assert.Equal((WebSocketMessageType.Binary, 1, true), (heard.MessageType, heard.Count, heard.EndOfMessage));
        return told[0];
    }

    private static async Task Send(ClientWebSocket game, byte[] records)
    {
        using var timeout = new CancellationTokenSource(Patience);
        await game.SendAsync(records, WebSocketMessageType.Binary, endOfMessage: true, timeout.Token);
    }

    private static (Uri Address, ProfiledGame Game) Expected(ProfilerServer server)
    {
        (Uri, ProfiledGame)? expected = server.Expect("Orbit", "Windows", "This PC", network: false);
        Assert.True(expected.HasValue);
        return expected.Value;
    }

    /// <summary>
    /// The game Build And Run started is shown once it connects, and asked to record, the GPU too
    /// while it is wanted; its frames are read, its link's own time the engine's and none the
    /// editor's. Picked away from, it is asked to stop; picked again, to record; once it goes, the
    /// editor's frames are shown again.
    /// </summary>
    [Fact]
    public async Task AGameBuildAndRunStartedIsShownOnceItConnects()
    {
        var profiler = new ProfilerViewModel();
        using ProfilerServer server = profiler.Server;
        (Uri address, ProfiledGame expected) = Expected(server);
        Assert.Equal(("ws", "127.0.0.1", 33), (address.Scheme, address.Host, address.AbsolutePath.Length));
        Assert.Same(expected, server.Started);
        Assert.Null(profiler.Target);
        Assert.True(profiler.Has(ProfileKind.Editor));

        using var game = new ClientWebSocket();
        using (var timeout = new CancellationTokenSource(Patience))
        {
            await game.ConnectAsync(address, timeout.Token);
        }

        Until(profiler, wanted: true, () => profiler.Target == expected);
        Assert.Equal("This PC · Orbit", Assert.Single(profiler.Games).Label);
        Assert.False(profiler.Has(ProfileKind.Editor));
        Assert.Equal(Recording, await Asked(game));
        profiler.GpuWanted = true;
        profiler.FollowGames(wanted: true);
        Assert.Equal(RecordingWithGpu, await Asked(game));

        // The game's frame as its link sends it: 3 ms of its code in a host frame of 4, in 6 of
        // Update's, in a frame of 16.
        var engine = new EngineRecords();
        var built = new ProfilerViewModel();
        await Send(game, engine.Start(Session).Take());
        await Send(game, built.EndHostFrame(7, Session, gameMs: 3, interfaceMs: 0, new ProfileCounters(48 << 20, 612 << 20, 1284, 412, 0, 0, 0))!);
        await Send(game, engine.Frame(7, 16, 4, 0, [("Update", 6)]).Take());
        Until(profiler, wanted: true, () => profiler.Frames.Count == 1);

        ProfileFrame frame = profiler.Frames[0];
        Assert.Equal(3, frame.KindMs(ProfileKind.Scripts), 3);
        Assert.Equal(3, frame.KindMs(ProfileKind.Engine), 3);
        Assert.Equal(0, frame.KindMs(ProfileKind.Editor), 3);
        profiler.Toggle(nameof(ProfileKind.Engine));
        ProfileRow link = Assert.Single(profiler.RowsOf(frame), row => row.Name == "Profiler");
        Assert.Equal((ProfileKind.Engine, 1, 1.0), (link.Kind!.Value, link.Depth, Math.Round(link.TotalMs, 3)));

        profiler.Watch(null);
        Assert.Empty(profiler.Frames);
        profiler.FollowGames(wanted: true);
        Assert.Equal(0, await Asked(game));
        profiler.Watch(expected);
        profiler.FollowGames(wanted: true);
        Assert.Equal(RecordingWithGpu, await Asked(game));
        profiler.FollowGames(wanted: false);
        Assert.Equal(0, await Asked(game));

        game.Abort();
        Until(profiler, wanted: true, () => profiler.Target is null && profiler.Games.Count == 0);
        Assert.True(profiler.Has(ProfileKind.Editor));
    }

    /// <summary>A connection at a path no game was given is refused, and so is a second at a game's.</summary>
    [Fact]
    public async Task AConnectionAtAnyOtherPathIsRefused()
    {
        var profiler = new ProfilerViewModel();
        using ProfilerServer server = profiler.Server;
        (Uri address, ProfiledGame expected) = Expected(server);
        using var timeout = new CancellationTokenSource(Patience);

        using var stranger = new ClientWebSocket();
        await Assert.ThrowsAsync<WebSocketException>(() => stranger.ConnectAsync(new Uri(address, "/" + new string('0', 32)), timeout.Token));
        using var game = new ClientWebSocket();
        await game.ConnectAsync(address, timeout.Token);
        using var again = new ClientWebSocket();
        await Assert.ThrowsAsync<WebSocketException>(() => again.ConnectAsync(address, timeout.Token));

        Until(profiler, wanted: true, () => profiler.Games.Count == 1);
        Assert.Same(expected, Assert.Single(profiler.Games));
    }
}
