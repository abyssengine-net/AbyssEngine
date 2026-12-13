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
    /// <summary>Whether it has room for another player.</summary>
    public bool HasRoom => Players < MaxPlayers;
}

/// <summary>
/// The engine's lobbies (<see cref="GameNetwork.Lobbies"/>): what a host hosting through the engine's relay lists its game
/// as, and what players find a game to join in. A host's game has a lobby while it has a <see cref="Name"/>; players list
/// the lobbies (<see cref="ListAsync"/>), find one by its code (<see cref="FindAsync"/>), or join one with room
/// (<see cref="QuickJoinAsync"/>).
/// </summary>
/// <remarks>
/// <para>
/// A game's lobbies are its online project's (Project Settings &gt; Services), and its players see those of their own
/// version alone (<see cref="GameNetwork.Protocol"/>), whose games they can join. A lobby lives as long as its host's game
/// on the relay: it is gone as the host stops, or the relay no longer has the game.
/// </para>
/// <para>
/// What the host says of its lobby - its name, whether it is listed, its properties - may be set every frame: it is sent
/// once it changes, at most once a second, and the players in it as they come and go.
/// </para>
/// </remarks>
public sealed class NetLobbies
{
    /// <summary>The longest name a lobby has, in characters.</summary>
    public const int NameLength = 64;

    /// <summary>The most properties a lobby has.</summary>
    public const int MostProperties = 16;

    /// <summary>The longest key of a property, in characters: letters, digits, <c>_</c>, <c>-</c> and <c>.</c>.</summary>
    public const int KeyLength = 32;

    /// <summary>The longest value of a property, in characters.</summary>
    public const int ValueLength = 128;

    private const string Source = "lobbies";

    /// <summary>How often a host's lobby is said again while nothing changes: so the lobby service, started again, has it back soon.</summary>
    private static readonly TimeSpan s_again = TimeSpan.FromSeconds(30);

    /// <summary>How long a host waits between two sayings of its lobby, however often it changes.</summary>
    private static readonly TimeSpan s_between = TimeSpan.FromSeconds(1);

    private static HttpClient? s_http;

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
    /// How long a host waits to say its lobby again after a saying failed. A first saying can reach the lobby service
    /// a moment before the relay told it of the game, and be refused for that alone.
    /// </summary>
    internal static TimeSpan RetryAfter { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The name of the host's lobby, which players see in a list: a lobby while it has one, none while it is empty or
    /// blank. Kept while the game hosts again.
    /// </summary>
    /// <exception cref="ArgumentException">A name longer than <see cref="NameLength"/>.</exception>
    public string Name
    {
        get => _name;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value.Length > NameLength)
            {
                throw new ArgumentException($"a lobby's name is {NameLength} characters at most, not {value.Length}", nameof(value));
            }

            if (value != _name)
            {
                _name = value;
                _changes++;
            }
        }
    }

    /// <summary>Whether the host's lobby is in the lists players see (<see cref="ListAsync"/>); not, it is found by its code alone. Listed unless it says.</summary>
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

    /// <summary>What the host's lobby says of the game, by key, which players filter the lists on.</summary>
    public IReadOnlyDictionary<string, string> Properties => _properties;

    /// <summary>A property of the host's lobby: null where it has none; set to null, it is taken away.</summary>
    /// <param name="key">Its key: letters, digits, <c>_</c>, <c>-</c> and <c>.</c>, <see cref="KeyLength"/> at most.</param>
    /// <exception cref="ArgumentException">Such a key, or a value longer than <see cref="ValueLength"/>, or one more than <see cref="MostProperties"/>.</exception>
    public string? this[string key]
    {
        get => _properties.GetValueOrDefault(key);
        set
        {
            ThrowIfNoKey(key);
            if (value is null)
            {
                if (_properties.Remove(key))
                {
                    _changes++;
                }

                return;
            }

            if (value.Length > ValueLength)
            {
                throw new ArgumentException($"a lobby's property is {ValueLength} characters at most, not {value.Length}", nameof(value));
            }

            if (_properties.TryGetValue(key, out string? held))
            {
                if (held == value)
                {
                    return;
                }
            }
            else if (_properties.Count == MostProperties)
            {
                throw new ArgumentException($"a lobby has {MostProperties} properties at most", nameof(key));
            }

            _properties[key] = value;
            _changes++;
        }
    }

    /// <summary>Whether the lobby service has the host's lobby now, as it last answered.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>
    /// The lobbies listed for this game, of its version: those with room first, the fullest first; 100 at most. Where
    /// <paramref name="where"/> names properties, those with each of them alone.
    /// </summary>
    /// <param name="where">The properties a lobby has, each with the value given; none for every lobby.</param>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <exception cref="InvalidOperationException">The game is linked to no online project.</exception>
    /// <exception cref="HttpRequestException">The lobby service could not be reached, or refused.</exception>
    public async Task<IReadOnlyList<NetLobby>> ListAsync(IReadOnlyDictionary<string, string>? where = null, CancellationToken cancellationToken = default)
    {
        var query = new StringBuilder($"api/v1/lobbies?project={Project():D}&protocol={_network.Protocol:x16}");
        foreach ((string key, string value) in where ?? new Dictionary<string, string>())
        {
            ThrowIfNoKey(key);
            query.Append("&property=").Append(Uri.EscapeDataString($"{key}:{value}"));
        }

        using HttpResponseMessage answer = await Http.GetAsync(new Uri(Service, query.ToString()), cancellationToken).ConfigureAwait(false);
        answer.EnsureSuccessStatusCode();
        byte[] json = await answer.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        using JsonDocument read = JsonDocument.Parse(json);
        return [.. read.RootElement.EnumerateArray().Select(LobbyOf)];
    }

    /// <summary>The lobby of the game of <paramref name="code"/>, listed or not; null where there is none.</summary>
    /// <param name="code">The game's code, as <see cref="GameNetwork.JoinByCode"/> takes it.</param>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <exception cref="ArgumentException">No code.</exception>
    /// <exception cref="InvalidOperationException">The game is linked to no online project.</exception>
    /// <exception cref="HttpRequestException">The lobby service could not be reached, or refused.</exception>
    public async Task<NetLobby?> FindAsync(string code, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        string written = new([.. code.Where(symbol => symbol is not (' ' or '-')).Select(char.ToUpperInvariant)]);
        var address = new Uri(Service, $"api/v1/lobbies/{Uri.EscapeDataString(written)}?project={Project():D}");
        using HttpResponseMessage answer = await Http.GetAsync(address, cancellationToken).ConfigureAwait(false);
        if (answer.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        answer.EnsureSuccessStatusCode();
        byte[] json = await answer.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        using JsonDocument read = JsonDocument.Parse(json);
        return LobbyOf(read.RootElement);
    }

    /// <summary>
    /// Joins the listed lobby with room that has the most players (<see cref="ListAsync"/>), as
    /// <see cref="GameNetwork.JoinByCode"/> does; null, joining nothing, where none has room. Awaited from the game's code,
    /// which comes back to the engine thread to join.
    /// </summary>
    /// <param name="where">The properties the lobby has, each with the value given; none for any lobby.</param>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <exception cref="InvalidOperationException">The game is linked to no online project.</exception>
    /// <exception cref="HttpRequestException">The lobby service could not be reached, or refused.</exception>
    public async Task<NetLobby?> QuickJoinAsync(IReadOnlyDictionary<string, string>? where = null, CancellationToken cancellationToken = default)
    {
        // Comes back where the game awaited, its engine thread, as joining must.
        IReadOnlyList<NetLobby> lobbies = await ListAsync(where, cancellationToken);
        NetLobby? lobby = lobbies.FirstOrDefault(listed => listed.HasRoom);
        if (lobby is not null)
        {
            _network.JoinByCode(lobby.Code);
        }

        return lobby;
    }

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
            using var request = new HttpRequestMessage(method, new Uri(Service, $"api/v1/lobbies/{code}"));
            request.Headers.Add("Abyss-Host-Key", key);
            if (body is not null)
            {
                request.Content = new ByteArrayContent(body);
                request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            }

            using HttpResponseMessage answer = await Http.SendAsync(request).ConfigureAwait(false);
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

    private Guid Project() => _world.Application.OnlineProject
        ?? throw new InvalidOperationException("the game is linked to no online project, whose lobbies these are: link it in Project Settings > Services");

    private static void ThrowIfNoKey(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        if (key.Length > KeyLength || !key.All(symbol => char.IsAsciiLetterOrDigit(symbol) || symbol is '_' or '-' or '.'))
        {
            throw new ArgumentException($"'{key}' is no lobby property's key: letters, digits, _, - and . alone, {KeyLength} at most", nameof(key));
        }
    }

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
