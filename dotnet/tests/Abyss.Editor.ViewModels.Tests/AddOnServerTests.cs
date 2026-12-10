using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The editor's add-on server, as a host serves a game's add-ons and its web build: a file whole or
/// the rest of it, one not changed answered so, a list of add-ons never kept, a folder its page,
/// nothing outside the folder served; slowed down to its speed, only the files it is told to; on the
/// next port where its own is taken, and stopped.
/// </summary>
[Collection(TestServerPorts.Name)]
public sealed class AddOnServerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-add-on-server-{Guid.NewGuid():N}");
    private readonly List<AddOnServer> _servers = [];
    private readonly HttpClient _client = new();

    // This test's own page, which no other server serves: another test's, run beside it, may take
    // a port this one let go of.
    private readonly string _page = $"<p>game {Guid.NewGuid():N}</p>";

    public AddOnServerTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "builds", "web"));
        Directory.CreateDirectory(Path.Combine(_root, "builds", "win64-addons"));
        File.WriteAllText(Path.Combine(_root, "builds", "web", "index.html"), _page);
        File.WriteAllBytes(Path.Combine(_root, "builds", "win64-addons", "levels.abypack"), [.. Enumerable.Range(0, 400_000).Select(at => (byte)at)]);
        File.WriteAllText(Path.Combine(_root, "builds", "win64-addons", "catalog_0.1.0.json"), "{}");
        File.WriteAllText(Path.Combine(_root, "secret.txt"), "not served");
    }

    private string Builds => Path.Combine(_root, "builds");

    public void Dispose()
    {
        foreach (AddOnServer server in _servers)
        {
            server.Dispose();
        }

        _client.Dispose();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// A file is sent whole, with its tag, kept by a browser that asks again each visit, from any
    /// page; the rest of it from a byte asked for; answered not changed where its tag is the one
    /// the browser has; a list of add-ons never kept, its tag never answered so; a folder is its
    /// page; and nothing missing, outside the folder or not a GET is sent.
    /// </summary>
    [Fact]
    public async Task AFileIsServedAsAHostServesIt()
    {
        AddOnServer server = Started();
        Assert.True(server.Running);
        Assert.Equal("127.0.0.1", server.Address!.Host);
        Uri pack = new(server.Address, "win64-addons/levels.abypack");

        using HttpResponseMessage whole = await _client.GetAsync(pack);
        Assert.Equal(HttpStatusCode.OK, whole.StatusCode);
        Assert.Equal(400_000, (await whole.Content.ReadAsByteArrayAsync()).Length);
        Assert.Equal("no-cache", whole.Headers.CacheControl?.ToString());
        Assert.Equal("*", whole.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Equal("bytes", whole.Headers.AcceptRanges.Single());
        string tag = whole.Headers.ETag!.Tag;

        using var rest = new HttpRequestMessage(HttpMethod.Get, pack);
        rest.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(399_990, null);
        using HttpResponseMessage partial = await _client.SendAsync(rest);
        Assert.Equal(HttpStatusCode.PartialContent, partial.StatusCode);
        Assert.Equal("bytes 399990-399999/400000", partial.Content.Headers.ContentRange?.ToString());
        Assert.Equal(Enumerable.Range(399_990, 10).Select(at => (byte)at), await partial.Content.ReadAsByteArrayAsync());

        using var again = new HttpRequestMessage(HttpMethod.Get, pack);
        again.Headers.TryAddWithoutValidation("If-None-Match", tag);
        using HttpResponseMessage kept = await _client.SendAsync(again);
        Assert.Equal(HttpStatusCode.NotModified, kept.StatusCode);

        Uri listAt = new(server.Address, "win64-addons/catalog_0.1.0.json");
        using HttpResponseMessage listed = await _client.GetAsync(listAt);
        Assert.Equal(HttpStatusCode.OK, listed.StatusCode);
        Assert.Equal("no-store", listed.Headers.CacheControl?.ToString());
        Assert.Equal("application/json", listed.Content.Headers.ContentType?.MediaType);
        using var list = new HttpRequestMessage(HttpMethod.Get, listAt);
        list.Headers.TryAddWithoutValidation("If-None-Match", listed.Headers.ETag!.Tag);
        using HttpResponseMessage listedAgain = await _client.SendAsync(list);
        Assert.Equal(HttpStatusCode.OK, listedAgain.StatusCode);
        Assert.Equal("{}", await listedAgain.Content.ReadAsStringAsync());

        using HttpResponseMessage page = await _client.GetAsync(new Uri(server.Address, "web/?content=/web-addons/"));
        Assert.Equal(_page, await page.Content.ReadAsStringAsync());
        Assert.Equal("text/html", page.Content.Headers.ContentType?.MediaType);

        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(new Uri(server.Address, "web/missing.wasm"))).StatusCode);
        Assert.StartsWith("HTTP/1.1 404", Raw(server, "GET /../secret.txt HTTP/1.1\r\nHost: x\r\n\r\n"), StringComparison.Ordinal);
        Assert.StartsWith("HTTP/1.1 404", Raw(server, "GET /%2e%2e/secret.txt HTTP/1.1\r\nHost: x\r\n\r\n"), StringComparison.Ordinal);
        Assert.StartsWith("HTTP/1.1 405", Raw(server, "POST /web/index.html HTTP/1.1\r\nHost: x\r\n\r\n"), StringComparison.Ordinal);
    }

    /// <summary>
    /// Slowed down, a file it is told to slow arrives at its speed, another at once; a second server
    /// answers on the next port, its own taken; and once stopped it answers nothing, and says so.
    /// </summary>
    [Fact]
    public async Task ItIsSlowedOnAPortOfItsOwnAndStopped()
    {
        AddOnServer server = Started();
        server.Speed = 256 << 10;
        server.Slows = file => file.EndsWith(".abypack", StringComparison.Ordinal);
        var clock = Stopwatch.StartNew();
        Assert.Equal(400_000, (await _client.GetByteArrayAsync(new Uri(server.Address!, "win64-addons/levels.abypack"))).Length);
        Assert.True(clock.Elapsed >= TimeSpan.FromSeconds(1.2), $"it took {clock.Elapsed}");

        File.WriteAllBytes(Path.Combine(Builds, "web", "game.wasm"), new byte[400_000]);
        clock.Restart();
        Assert.Equal(400_000, (await _client.GetByteArrayAsync(new Uri(server.Address!, "web/game.wasm"))).Length);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(1), $"it took {clock.Elapsed}");

        AddOnServer other = Started();
        Assert.NotEqual(server.Address!.Port, other.Address!.Port);
        Assert.Equal(_page, await _client.GetStringAsync(new Uri(other.Address, "web/index.html")));

        Uri was = other.Address;
        other.Stop();
        Assert.False(other.Running);
        Assert.Null(other.Address);
        Assert.Null(await PageAt(new Uri(was, "web/index.html")));
        Assert.Throws<ArgumentException>(() => other.Start(string.Empty));
    }

    /// <summary>
    /// Asked to, it answers the network, saying this computer's address there for a phone, and
    /// this computer still at its own; one answering this computer alone is started again for
    /// the network on its port, and one answering the network goes on doing so, whatever it is
    /// asked next, until it stops; and none takes a port another server answers.
    /// </summary>
    [Fact]
    public async Task ItAnswersTheNetworkWhereAsked()
    {
        AddOnServer server = Started();
        Assert.False(server.OnNetwork);
        Assert.Null(server.NetworkAddress);
        int port = server.Address!.Port;

        server.Start(Builds, network: true);
        Assert.True(server.OnNetwork);
        Assert.Equal(port, server.Address!.Port);
        Assert.Equal(_page, await _client.GetStringAsync(new Uri(server.Address, "web/index.html")));
        // Where a phone reaches it; the tests' servers listen on this computer alone (TestProcess), so it is said, not asked.
        if (AddOnServer.ThisComputer() is { } here)
        {
            Assert.Equal(new Uri($"http://{here}:{port}/"), server.NetworkAddress);
        }

        server.Start(Builds);
        Assert.True(server.OnNetwork);
        Assert.Equal(port, server.Address!.Port);

        // A port another server on this computer answers is passed over: in the editor, the system
        // would let one on every address share it with one on 127.0.0.1, either way round.
        AddOnServer other = Started();
        Assert.NotEqual(port, other.Address!.Port);
        var everywhere = new AddOnServer();
        _servers.Add(everywhere);
        everywhere.Start(Builds, network: true);
        Assert.NotEqual(other.Address.Port, everywhere.Address!.Port);
        Assert.NotEqual(port, everywhere.Address.Port);

        server.Stop();
        Assert.False(server.OnNetwork);
        Assert.Null(server.NetworkAddress);
    }

    /// <summary>
    /// This test's page where <paramref name="uri"/> answers with it, or null: nothing answering, or
    /// another server, which may have taken the port since.
    /// </summary>
    private async Task<string?> PageAt(Uri uri)
    {
        try
        {
            using HttpResponseMessage response = await _client.GetAsync(uri);
            string text = await response.Content.ReadAsStringAsync();
            return response.IsSuccessStatusCode && text == _page ? text : null;
        }
        catch (HttpRequestException)
        {
            return null;
        }
    }

    private AddOnServer Started()
    {
        var server = new AddOnServer();
        _servers.Add(server);
        server.Start(Builds);
        return server;
    }

    /// <summary>What the server answers a request sent as it is, which a client would tidy first.</summary>
    private static string Raw(AddOnServer server, string request)
    {
        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, server.Address!.Port);
        using NetworkStream stream = client.GetStream();
        stream.Write(Encoding.ASCII.GetBytes(request));
        using var reader = new StreamReader(stream, Encoding.ASCII);
        return reader.ReadToEnd();
    }
}
