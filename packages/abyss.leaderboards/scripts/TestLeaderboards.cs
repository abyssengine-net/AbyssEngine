using System.Globalization;
using System.Text;
using System.Text.Json;
using Abyss.Core;

namespace Abyss.Leaderboards;

/// <summary>
/// The service that keeps the leaderboards while the game plays in the editor: the player's best on each, kept in
/// the project's cache, so it outlives Stop and the editor as a real service's does, and shown in its window, where
/// each is reset to try it once more. Each leaderboard has made-up rivals too, so a leaderboard screen has rows to
/// lay out in Play.
/// </summary>
/// <remarks>
/// <para>
/// The rivals, <c>Rival 1</c> to <c>Rival 20</c> from the best down, have scores spread around the first the player
/// made, from half of it to half as much again, so the player ranks in their middle and climbs as they improve;
/// before the player has one, or where it is 0, around a typical score of the leaderboard's format. Every fourth,
/// from <c>Rival 3</c>, is a friend. They are made the same each time from the leaderboard's ID, and made again
/// once it is reset.
/// </para>
/// <para>
/// It keeps no times, so it answers every <see cref="LeaderboardSpan"/> with the same scores, and <see cref="Show"/>
/// opens its window, in place of a service's own leaderboard screen.
/// </para>
/// <para>Engine thread: its window draws there, and the game asks it there.</para>
/// </remarks>
internal sealed class TestLeaderboards : ILeaderboardService
{
    /// <summary>Its window's path, under the package's name in the Window menu.</summary>
    internal const string WindowPath = "Test Leaderboards";

    /// <summary>Its file, in the project's cache.</summary>
    internal const string FileName = "test-leaderboards.json";

    /// <summary>How many made-up rivals each leaderboard has.</summary>
    internal const int Rivals = 20;

    /// <summary>The name of the player playing, on its leaderboards.</summary>
    internal const string PlayerName = "Test Player";

    private const string Source = "leaderboards";

    private readonly Func<string?> _file;
    private readonly Func<LeaderboardsSettings?> _settings;
    private readonly Action? _show;
    private readonly Dictionary<string, long> _best = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> _rivalsAround = new(StringComparer.Ordinal);
    private string? _loaded;

    /// <param name="file">Where it keeps the leaderboards: in the project's cache; null for nowhere, as yet.</param>
    /// <param name="settings">Project Settings > Leaderboards as it is now; null where it can't be read.</param>
    /// <param name="show">Opens its window, or brings it to the front.</param>
    internal TestLeaderboards(Func<string?> file, Func<LeaderboardsSettings?> settings, Action? show = null)
    {
        _file = file;
        _settings = settings;
        _show = show;
    }

    /// <inheritdoc/>
    public string Name => "Test Leaderboards";

    /// <inheritdoc/>
    public bool RunsHere => true;

    /// <inheritdoc/>
    public bool CanShow => true;

    /// <summary>The leaderboards of Project Settings > Leaderboards, in its order; none where it can't be read.</summary>
    internal IReadOnlyList<LeaderboardDefinition> Listed => _settings()?.Leaderboards ?? [];

    /// <summary>Whether it keeps anything: what Reset All would forget.</summary>
    internal bool Keeps => Load()._best.Count > 0;

    /// <inheritdoc/>
    public void Submit(LeaderboardDefinition board, long score)
    {
        if (Load()._best.TryGetValue(board.Id, out long best) && !board.IsBetter(score, best))
        {
            return;
        }

        Change(() =>
        {
            _best[board.Id] = score;
            _rivalsAround.TryAdd(board.Id, score);
        });
        Log.Write(LogSeverity.Info, Source, $"Leaderboards.{board.Name} has a new best, {Written(board.Format, score)}");
    }

    /// <inheritdoc/>
    public Task<LeaderboardResult> Load(LeaderboardDefinition board, LeaderboardScope scope, int count, LeaderboardSpan span, CancellationToken stopping) =>
        Task.FromResult(Loaded(board, scope, count));

    /// <summary>Opens its window, which shows every leaderboard, whichever is asked for.</summary>
    public void Show(LeaderboardDefinition? board, LeaderboardSpan span) => _show?.Invoke();

    /// <summary>The player's best on <paramref name="board"/>; null where it keeps none.</summary>
    internal long? BestOf(LeaderboardDefinition board) => Load()._best.TryGetValue(board.Id, out long best) ? best : null;

    /// <summary>Forgets the player's best on <paramref name="board"/>, as if they never played it; its rivals are made again around their next.</summary>
    internal void Reset(LeaderboardDefinition board) =>
        Change(() =>
        {
            _best.Remove(board.Id);
            _rivalsAround.Remove(board.Id);
        });

    /// <summary>Forgets the player's best on every leaderboard.</summary>
    internal void Forget() =>
        Change(() =>
        {
            _best.Clear();
            _rivalsAround.Clear();
        });

    /// <summary>
    /// <paramref name="score"/> written as <paramref name="format"/> counts it: <c>12500</c>, <c>1:23</c>,
    /// <c>1:02:03</c>, <c>1:23.456</c>.
    /// </summary>
    internal static string Written(LeaderboardFormat format, long score)
    {
        if (format == LeaderboardFormat.Number)
        {
            return score.ToString(CultureInfo.InvariantCulture);
        }

        // From the score's magnitude as unsigned, which long.MinValue's negation overflows.
        ulong magnitude = score < 0 ? (ulong)(-(score + 1)) + 1 : (ulong)score;
        ulong seconds = format == LeaderboardFormat.Milliseconds ? magnitude / 1000 : magnitude;
        ulong hours = seconds / 3600;
        string clock = hours > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{hours}:{seconds / 60 % 60:00}:{seconds % 60:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{seconds / 60}:{seconds % 60:00}");
        string sign = score < 0 ? "-" : string.Empty;
        return format == LeaderboardFormat.Milliseconds
            ? string.Create(CultureInfo.InvariantCulture, $"{sign}{clock}.{magnitude % 1000:000}")
            : sign + clock;
    }

    private LeaderboardResult Loaded(LeaderboardDefinition board, LeaderboardScope scope, int count)
    {
        bool friends = scope == LeaderboardScope.Friends;
        List<(string Name, long Score, bool IsPlayer)> everyone = [.. Load().RivalsOf(board).Where(rival => !friends || rival.Friend).Select(rival => (rival.Name, rival.Score, false))];
        if (BestOf(board) is { } best)
        {
            // Last, so a rival with the same score ranks first, as the one who made it earlier does on a service.
            everyone.Add((PlayerName, best, true));
        }

        List<LeaderboardEntry> ranked = [.. Ranked(board, everyone).Select((entry, place) => new LeaderboardEntry(place + 1, entry.Name, entry.Score, entry.IsPlayer))];
        LeaderboardEntry? player = ranked.Find(entry => entry.IsPlayer);
        int first = scope == LeaderboardScope.AroundPlayer && player is not null
            ? Math.Clamp(player.Rank - 1 - ((count - 1) / 2), 0, Math.Max(0, ranked.Count - count))
            : 0;
        return new LeaderboardResult([.. ranked.Skip(first).Take(count)], player, ranked.Count);
    }

    /// <summary>The rivals of <paramref name="board"/>, best first, named by their places among themselves.</summary>
    private IEnumerable<(string Name, long Score, bool Friend)> RivalsOf(LeaderboardDefinition board)
    {
        long typical = board.Format switch
        {
            LeaderboardFormat.Seconds => 120,
            LeaderboardFormat.Milliseconds => 120_000,
            _ => 1000,
        };
        long around = _rivalsAround.TryGetValue(board.Id, out long first) && first != 0 ? first : typical;
        double spread = Math.Abs((double)around) / 2;
        var random = new Random(SeedOf(board.Id));
        var scores = new List<(string Name, long Score, bool IsPlayer)>(Rivals);
        for (int rival = 0; rival < Rivals; rival++)
        {
            // Evenly over -1 to 1, each nudged within its own share, so no two land far from where they belong.
            double along = -1 + (((2 * rival) + 1 + (random.NextDouble() - 0.5)) / Rivals);
            double score = around + (spread * along);
            scores.Add((string.Empty, (long)Math.Round(Math.Clamp(score, -9.2e18, 9.2e18)), false));
        }

        return Ranked(board, scores).Select((rival, place) =>
            (string.Create(CultureInfo.InvariantCulture, $"Rival {place + 1}"), rival.Score, (place + 1) % 4 == 3));
    }

    /// <summary><paramref name="entries"/> best first by <paramref name="board"/>'s order; those with the same score as they came.</summary>
    private static IEnumerable<(string Name, long Score, bool IsPlayer)> Ranked(LeaderboardDefinition board, IEnumerable<(string Name, long Score, bool IsPlayer)> entries) =>
        board.Order == LeaderboardOrder.LowerIsBetter ? entries.OrderBy(entry => entry.Score) : entries.OrderByDescending(entry => entry.Score);

    /// <summary>A seed made of <paramref name="id"/> the same in every run: FNV-1a, where string hashes differ from run to run.</summary>
    private static int SeedOf(string id)
    {
        uint hash = 2166136261;
        foreach (char letter in id)
        {
            hash = (hash ^ letter) * 16777619;
        }

        return unchecked((int)hash);
    }

    private void Change(Action change)
    {
        Load();
        change();
        Save();
    }

    /// <summary>Reads its file once there is one to read; this, for chaining.</summary>
    private TestLeaderboards Load()
    {
        if (_loaded is not null || _file() is not { } file)
        {
            return this;
        }

        _loaded = file;
        if (!File.Exists(file))
        {
            return this;
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            if (document.RootElement.TryGetProperty("boards", out JsonElement boards) && boards.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty board in boards.EnumerateObject().Where(board => board.Value.ValueKind == JsonValueKind.Object))
                {
                    if (board.Value.TryGetProperty("best", out JsonElement best) && best.ValueKind == JsonValueKind.Number && best.TryGetInt64(out long kept))
                    {
                        _best[board.Name] = kept;
                        _rivalsAround[board.Name] =
                            board.Value.TryGetProperty("rivalsAround", out JsonElement around) && around.ValueKind == JsonValueKind.Number && around.TryGetInt64(out long first)
                                ? first
                                : kept;
                    }
                }
            }
        }
        catch (Exception failed) when (failed is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Log.Write(LogSeverity.Warning, Source, $"Test Leaderboards could not be read from {file}, so it starts with none: {failed.Message}");
        }

        return this;
    }

    private void Save()
    {
        if (_loaded is not { } file)
        {
            return;
        }

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssTestLeaderboards", 1);
            writer.WriteStartObject("boards");
            foreach ((string id, long best) in _best.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                writer.WriteStartObject(id);
                writer.WriteNumber("best", best);
                writer.WriteNumber("rivalsAround", _rivalsAround.GetValueOrDefault(id, best));
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, Encoding.UTF8.GetString(buffer.ToArray()));
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, Source, $"Test Leaderboards could not be written to {file}: {failed.Message}");
        }
    }
}

/// <summary>
/// Test Leaderboards' window: each leaderboard of Project Settings > Leaderboards with the player's best on it, each
/// forgotten with Reset, and all of them with Reset All.
/// </summary>
internal static class TestLeaderboardsWindow
{
    public static void Draw(EditorUi ui, TestLeaderboards test)
    {
        foreach (LeaderboardDefinition board in test.Listed.Where(board => board.Id.Length > 0))
        {
            long? best = test.BestOf(board);
            string kept = best is { } score ? $" {TestLeaderboards.Written(board.Format, score)}" : string.Empty;
            ui.Row($"{board.Name}{kept}##{board.Id}");
            if (best is not null && ui.Button($"Reset##{board.Id}"))
            {
                test.Reset(board);
            }
        }

        if (test.Keeps)
        {
            ui.Separator();
            if (ui.Button("Reset All"))
            {
                test.Forget();
            }
        }
    }
}
