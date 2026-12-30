using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Abyss.Core;

/// <summary>A game's lobby, as a list of them or a code finds it (<see cref="NetLobbies"/>).</summary>
/// <param name="Code">The code its game is joined by, with <see cref="GameNetwork.JoinByCode"/>.</param>
/// <param name="Name">What its host named it.</param>
/// <param name="Players">How many players it has, its host's own among them.</param>
/// <param name="MaxPlayers">How many players it takes at most.</param>
/// <param name="Properties">What its host said of it, by key: a mode, a map, a region.</param>
public sealed record NetLobby(string Code, string Name, int Players, int MaxPlayers, IReadOnlyDictionary<string, string> Properties)
{
    /// <summary>The longest name a lobby has, in characters.</summary>
    public const int NameLength = 64;

    /// <summary>The most properties a lobby has.</summary>
    public const int MostProperties = 16;

    /// <summary>The longest key of a property, in characters: letters, digits, <c>_</c>, <c>-</c> and <c>.</c>.</summary>
    public const int KeyLength = 32;

    /// <summary>The longest value of a property, in characters.</summary>
    public const int ValueLength = 128;

    /// <summary>Whether it has room for another player.</summary>
    public bool HasRoom => Players < MaxPlayers;

    internal static void ThrowIfNoKey(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        if (key.Length > KeyLength || !key.All(symbol => char.IsAsciiLetterOrDigit(symbol) || symbol is '_' or '-' or '.'))
        {
            throw new ArgumentException($"'{key}' is no lobby property's key: letters, digits, _, - and . alone, {KeyLength} at most", nameof(key));
        }
    }
}

/// <summary>What kind of thing kept the lobbies from being listed or found.</summary>
public enum NetLobbyError
{
    /// <summary>The game is linked to no online project (Project Settings &gt; Services), whose lobbies they are.</summary>
    NoProject,

    /// <summary>The lobby service could not be reached: no network, or no answer in time. Trying again later can work.</summary>
    NotConnected,

    /// <summary>The lobby service refused, or answered with something that is no lobby: the message says what it answered.</summary>
    Refused,
}

/// <summary>Why the lobbies could not be listed or found.</summary>
/// <param name="Error">What kind of failure it was.</param>
/// <param name="Message">What happened, for the log rather than the player: in English.</param>
public sealed record NetLobbyFailure(NetLobbyError Error, string Message)
{
    /// <summary>Whether asking again later can work: where the service could not be reached, was busy, or was asked too often.</summary>
    public bool CanRetry { get; init; } = Error is NetLobbyError.NotConnected;

    /// <summary>The kind and what happened.</summary>
    public override string ToString() => $"{Error}: {Message}";
}

/// <summary>What <see cref="NetLobbies.List"/> found: the lobbies, or why there are none.</summary>
/// <param name="Lobbies">The lobbies, those with room first, the fullest first; none where listing failed.</param>
/// <param name="Failure">Why they could not be listed; null where they were.</param>
public sealed record NetLobbyListResult(IReadOnlyList<NetLobby> Lobbies, NetLobbyFailure? Failure = null);

/// <summary>What <see cref="NetLobbies.Find"/> or <see cref="NetLobbies.QuickJoin"/> found: the lobby, or why there is none.</summary>
/// <param name="Lobby">The lobby; null where the service has none, or could not be asked.</param>
/// <param name="Failure">Why the service could not be asked; null where it answered, with a lobby or with none.</param>
public sealed record NetLobbyResult(NetLobby? Lobby, NetLobbyFailure? Failure = null);

/// <summary>
/// The engine's lobbies (<see cref="GameNetwork.Lobbies"/>), which players find a game to join in: they list the lobbies
/// (<see cref="List"/>), find one by its code (<see cref="Find"/>), or join one with room (<see cref="QuickJoin"/>). A host
/// lists its game as <see cref="NetServer.Lobby"/>.
/// </summary>
/// <remarks>
/// A game's lobbies are its online project's (Project Settings &gt; Services), and its players see those of their own
/// version alone (<see cref="GameNetwork.Protocol"/>), whose games they can join. Each call answers with what it found, or
/// with why it found nothing (<see cref="NetLobbyFailure"/>), rather than throwing.
/// </remarks>
public sealed class NetLobbies
{
    private static readonly NetLobbyFailure s_noProject = new(
        NetLobbyError.NoProject,
        "the game is linked to no online project, whose lobbies these are: link it in Project Settings > Services");

    private static HttpClient? s_http;

    private readonly World _world;
    private readonly GameNetwork _network;

    internal NetLobbies(World world, GameNetwork network)
    {
        _world = world;
        _network = network;
    }

    /// <summary>The engine's lobby service, which the engine's tests name another of.</summary>
    internal static Uri Service { get; set; } = new("https://abyssengine.net/");

    /// <summary>The client lobby calls are made with, which the engine's tests answer themselves.</summary>
    internal static HttpClient Http
    {
        get => s_http ??= Made();
        set => s_http = value;
    }

    /// <summary>
    /// The lobbies listed for this game, of its version: those with room first, the fullest first; 100 at most. Where
    /// <paramref name="where"/> names properties, those with each of them alone.
    /// </summary>
    /// <param name="where">The properties a lobby has, each with the value given; none for every lobby.</param>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <exception cref="ArgumentException">A key that is no property's (<see cref="NetLobby.KeyLength"/>).</exception>
    public async Task<NetLobbyListResult> List(IReadOnlyDictionary<string, string>? where = null, CancellationToken cancellationToken = default)
    {
        var query = new StringBuilder();
        foreach ((string key, string value) in where ?? new Dictionary<string, string>())
        {
            NetLobby.ThrowIfNoKey(key);
            query.Append("&property=").Append(Uri.EscapeDataString($"{key}:{value}"));
        }

        if (_world.Application.OnlineProject is not { } project)
        {
            return new([], s_noProject);
        }

        var address = new Uri(Service, $"api/v1/lobbies?project={project:D}&protocol={_network.Protocol:x16}{query}");
        (byte[]? json, NetLobbyFailure? failure) = await Ask(address, lobbyOrNone: false, cancellationToken).ConfigureAwait(false);
        if (failure is not null || json is null)
        {
            return new([], failure);
        }

        try
        {
            using JsonDocument read = JsonDocument.Parse(json);
            return new([.. read.RootElement.EnumerateArray().Select(LobbyOf)]);
        }
        catch (Exception unread) when (IsUnread(unread))
        {
            return new([], Unread(unread));
        }
    }

    /// <summary>The lobby of the game of <paramref name="code"/>, listed or not; no lobby where there is none.</summary>
    /// <param name="code">The game's code, as <see cref="GameNetwork.JoinByCode"/> takes it.</param>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <exception cref="ArgumentException">No code.</exception>
    public async Task<NetLobbyResult> Find(string code, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        if (_world.Application.OnlineProject is not { } project)
        {
            return new(null, s_noProject);
        }

        string written = new([.. code.Where(symbol => symbol is not (' ' or '-')).Select(char.ToUpperInvariant)]);
        var address = new Uri(Service, $"api/v1/lobbies/{Uri.EscapeDataString(written)}?project={project:D}");
        (byte[]? json, NetLobbyFailure? failure) = await Ask(address, lobbyOrNone: true, cancellationToken).ConfigureAwait(false);
        if (failure is not null || json is null)
        {
            return new(null, failure);
        }

        try
        {
            using JsonDocument read = JsonDocument.Parse(json);
            return new(LobbyOf(read.RootElement));
        }
        catch (Exception unread) when (IsUnread(unread))
        {
            return new(null, Unread(unread));
        }
    }

    /// <summary>
    /// Joins the listed lobby with room that has the most players (<see cref="List"/>), as
    /// <see cref="GameNetwork.JoinByCode"/> does; no lobby, joining nothing, where none has room. Awaited from the game's
    /// code, which comes back to the engine thread to join.
    /// </summary>
    /// <param name="where">The properties the lobby has, each with the value given; none for any lobby.</param>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <exception cref="ArgumentException">A key that is no property's (<see cref="NetLobby.KeyLength"/>).</exception>
    public async Task<NetLobbyResult> QuickJoin(IReadOnlyDictionary<string, string>? where = null, CancellationToken cancellationToken = default)
    {
        // Comes back where the game awaited, its engine thread, as joining must.
        NetLobbyListResult listed = await List(where, cancellationToken);
        if (listed.Failure is not null)
        {
            return new(null, listed.Failure);
        }

        NetLobby? lobby = listed.Lobbies.FirstOrDefault(found => found.HasRoom);
        if (lobby is not null)
        {
            _network.JoinByCode(lobby.Code);
        }

        return new(lobby);
    }

    /// <summary>Asks the lobby service for <paramref name="address"/>: what it answered, none where it has no such lobby, or why it could not be asked.</summary>
    /// <param name="address">What to ask for.</param>
    /// <param name="lobbyOrNone">Whether it is one lobby, which the service answers 404 for where it has none; a list it always has.</param>
    /// <param name="cancellationToken">Ends the wait.</param>
    private static async Task<(byte[]? Json, NetLobbyFailure? Failure)> Ask(Uri address, bool lobbyOrNone, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage answer = await Http.GetAsync(address, cancellationToken).ConfigureAwait(false);
            if (lobbyOrNone && answer.StatusCode == HttpStatusCode.NotFound)
            {
                return (null, null);
            }

            if (!answer.IsSuccessStatusCode)
            {
                int status = (int)answer.StatusCode;
                return (null, new NetLobbyFailure(NetLobbyError.Refused, $"the lobby service answered {status}")
                {
                    CanRetry = status is 429 or >= 500,
                });
            }

            return (await answer.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false), null);
        }
        catch (HttpRequestException failed)
        {
            return (null, new NetLobbyFailure(NetLobbyError.NotConnected, $"the lobby service could not be reached: {failed.Message}"));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // The client's own timeout; the caller's cancellation is thrown, as it asked.
            return (null, new NetLobbyFailure(NetLobbyError.NotConnected, "the lobby service did not answer in time"));
        }
    }

    /// <summary>Whether <paramref name="unread"/> is what reading an answer that is no lobby throws, such as a network's sign-in page.</summary>
    private static bool IsUnread(Exception unread) =>
        unread is JsonException or KeyNotFoundException or InvalidOperationException or FormatException;

    private static NetLobbyFailure Unread(Exception unread) =>
        new(NetLobbyError.Refused, $"the lobby service answered with no lobby: {unread.Message}");

    private static NetLobby LobbyOf(JsonElement lobby)
    {
        var properties = new Dictionary<string, string>(StringComparer.Ordinal);
        if (lobby.TryGetProperty("properties", out JsonElement said) && said.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty property in said.EnumerateObject())
            {
                properties[property.Name] = property.Value.GetString() ?? string.Empty;
            }
        }

        return new NetLobby(
            lobby.GetProperty("code").GetString() ?? string.Empty,
            lobby.GetProperty("name").GetString() ?? string.Empty,
            lobby.GetProperty("players").GetInt32(),
            lobby.GetProperty("maxPlayers").GetInt32(),
            properties);
    }

    private static HttpClient Made()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("AbyssEngine", EngineVersion.Current));
        return http;
    }
}

/// <summary>
/// The lobby a server hosting through the engine's relay lists its game as, for players to find with
/// <see cref="NetLobbies"/> (<see cref="NetServer.Lobby"/>): the game has it while it has a <see cref="Name"/>.
/// </summary>
/// <remarks>
/// <para>
/// The lobby is the game's online project's (Project Settings &gt; Services), and players of the game's own version
/// alone see it (<see cref="GameNetwork.Protocol"/>). It lives as long as the host's game on the relay: it is gone as
/// the host stops, or the relay no longer has the game.
/// </para>
/// <para>
/// What the host says of its lobby - its name, whether it is listed, its properties - may be set every frame, before
/// hosting or after: it is sent once it changes, at most once a second, and the players in it as they come and go. It
/// is kept while the game hosts again.
/// </para>
/// </remarks>
public sealed class NetHostedLobby
{
    private const string Source = "lobbies";

    /// <summary>How often a host's lobby is said again while nothing changes: so the lobby service, started again, has it back soon.</summary>
    private static readonly TimeSpan s_again = TimeSpan.FromSeconds(30);

    /// <summary>How long a host waits between two sayings of its lobby, however often it changes.</summary>
    private static readonly TimeSpan s_between = TimeSpan.FromSeconds(1);

    private readonly World _world;
    private readonly GameNetwork _network;
    private readonly SortedDictionary<string, string> _properties = new(StringComparer.Ordinal);
    private string _name = string.Empty;
    private bool _listed = true;

    /// <summary>How many times what the host says changed, and how many of them were said.</summary>
    private int _changes;
    private int _said = -1;

    /// <summary>The code, and the players, the lobby was last said with.</summary>
    private string? _saidCode;
    private int _saidPlayers;
    private long _saidAt;

    /// <summary>What was last sent, until it is answered: the status it was answered with, 0 for no answer.</summary>
    private Task<int>? _sending;
    private bool _closing;

    /// <summary>How many sayings in a row failed: the second is said in the log, once.</summary>
    private int _failures;

    internal NetHostedLobby(World world, GameNetwork network)
    {
        _world = world;
        _network = network;
    }

    /// <summary>
    /// How long a host waits to say its lobby again after a saying failed. A first saying can reach the lobby service
    /// a moment before the relay told it of the game, and be refused for that alone.
    /// </summary>
    internal static TimeSpan RetryAfter { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The lobby's name, which players see in a list: the game has a lobby while it has one, none while it is empty or
    /// blank.
    /// </summary>
    /// <exception cref="ArgumentException">A name longer than <see cref="NetLobby.NameLength"/>.</exception>
    public string Name
    {
        get => _name;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value.Length > NetLobby.NameLength)
            {
                throw new ArgumentException($"a lobby's name is {NetLobby.NameLength} characters at most, not {value.Length}", nameof(value));
            }

            if (value != _name)
            {
                _name = value;
                _changes++;
            }
        }
    }

    /// <summary>Whether the lobby is in the lists players see (<see cref="NetLobbies.List"/>); not, it is found by its code alone. Listed unless it says.</summary>
    public bool Listed
    {
        get => _listed;
        set
        {
            if (value != _listed)
            {
                _listed = value;
                _changes++;
            }
        }
    }

    /// <summary>What the lobby says of the game, by key, which players filter the lists on.</summary>
    public IReadOnlyDictionary<string, string> Properties => _properties;

    /// <summary>A property of the lobby: null where it has none; set to null, it is taken away.</summary>
    /// <param name="key">Its key: letters, digits, <c>_</c>, <c>-</c> and <c>.</c>, <see cref="NetLobby.KeyLength"/> at most.</param>
    /// <exception cref="ArgumentException">Such a key, or a value longer than <see cref="NetLobby.ValueLength"/>, or one more than <see cref="NetLobby.MostProperties"/>.</exception>
    public string? this[string key]
    {
        get => _properties.GetValueOrDefault(key);
        set
        {
            NetLobby.ThrowIfNoKey(key);
            if (value is null)
            {
                if (_properties.Remove(key))
                {
                    _changes++;
                }

                return;
            }

            if (value.Length > NetLobby.ValueLength)
            {
                throw new ArgumentException($"a lobby's property is {NetLobby.ValueLength} characters at most, not {value.Length}", nameof(value));
            }

            if (_properties.TryGetValue(key, out string? held))
            {
                if (held == value)
                {
                    return;
                }
            }
            else if (_properties.Count == NetLobby.MostProperties)
            {
                throw new ArgumentException($"a lobby has {NetLobby.MostProperties} properties at most", nameof(key));
            }

            _properties[key] = value;
            _changes++;
        }
    }

    /// <summary>Whether the lobby service has the lobby now, as it last answered.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>
    /// Once a frame: says the host's lobby where it changed, or was said long enough ago - once its relay gave it a code,
    /// while it has a name - and takes it away where its name was emptied; takes what the service answered.
    /// </summary>
    internal void Update()
    {
        if (_sending is { IsCompleted: true } sent)
        {
            int status = sent.IsCompletedSuccessfully ? sent.Result : 0;
            _sending = null;
            Answered(status);
        }

        if (_sending is not null)
        {
            return;
        }

        string? code = _network.JoinCode;
        string? key = _network.HostKey;
        if (!_network.IsServer || code is null || key is null || _world.Application.OnlineProject is not { } project)
        {
            // Its game ended, which the relay told the lobby service.
            IsOpen = false;
            _saidCode = null;
            _closing = false;
            _failures = 0;
            return;
        }

        TimeSpan since = Stopwatch.GetElapsedTime(_saidAt);
        if (string.IsNullOrWhiteSpace(_name))
        {
            // A lobby said under this code is taken away, until the service says it is gone.
            if (_saidCode == code && (_failures == 0 || since >= RetryAfter))
            {
                _closing = true;
                _saidAt = Stopwatch.GetTimestamp();
                _sending = Send(HttpMethod.Delete, code, key, null);
            }

            return;
        }

        int players = _network.Players.Count;
        bool changed = _closing || _said != _changes || _saidPlayers != players || _saidCode != code;
        TimeSpan wait = _failures > 0 ? RetryAfter : changed ? s_between : s_again;
        if (_saidCode is not null && since < wait)
        {
            return;
        }

        _said = _changes;
        _saidPlayers = players;
        _saidCode = code;
        _saidAt = Stopwatch.GetTimestamp();
        _closing = false;
        _sending = Send(HttpMethod.Put, code, key, Body(project, key, players));
    }

    /// <summary>Forgets the lobby: the network stopped, or starts again, and its game on the relay with it.</summary>
    internal void Forget()
    {
        IsOpen = false;
        _saidCode = null;
        _sending = null;
        _closing = false;
        _failures = 0;
    }

    private void Answered(int status)
    {
        // A lobby the service does not have is as gone as one it took away.
        if (status is >= 200 and < 300 || (_closing && status == (int)HttpStatusCode.NotFound))
        {
            IsOpen = !_closing;
            _failures = 0;
            if (_closing)
            {
                _saidCode = null;
            }

            return;
        }

        // No answer says nothing of whether the service has the lobby; a refusal says it does not.
        if (status != 0 && !_closing)
        {
            IsOpen = false;
        }

        if (++_failures == 2)
        {
            string why = status == 0 ? "the lobby service could not be reached" : $"the lobby service answered {status}";
            Log.Write(LogSeverity.Warning, Source, $"the game's lobby could not be said: {why}; it is tried again every few seconds");
        }
    }

    private byte[] Body(Guid project, string key, int players)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("project", project.ToString("D"));
            json.WriteString("hostKey", key);
            json.WriteString("protocol", _network.Protocol.ToString("x16", CultureInfo.InvariantCulture));
            json.WriteString("name", _name);
            json.WriteBoolean("listed", _listed);
            json.WriteNumber("players", players);
            json.WriteNumber("maxPlayers", Math.Max(players, _network.MaxPlayers));
            json.WriteStartObject("properties");
            foreach ((string name, string value) in _properties)
            {
                json.WriteString(name, value);
            }

            json.WriteEndObject();
            json.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>Sends a host's saying of its lobby; the status it was answered with, 0 for none.</summary>
    private static async Task<int> Send(HttpMethod method, string code, string key, byte[]? body)
    {
        try
        {
            using var request = new HttpRequestMessage(method, new Uri(NetLobbies.Service, $"api/v1/lobbies/{code}"));
            request.Headers.Add("Abyss-Host-Key", key);
            if (body is not null)
            {
                request.Content = new ByteArrayContent(body);
                request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            }

            using HttpResponseMessage answer = await NetLobbies.Http.SendAsync(request).ConfigureAwait(false);
            return (int)answer.StatusCode;
        }
        catch (HttpRequestException)
        {
            return 0;
        }
        catch (TaskCanceledException)
        {
            return 0;
        }
    }
}
