using System.Text;
using System.Text.Json;
using Abyss.Core;

namespace Abyss.Achievements;

/// <summary>
/// The service that keeps the achievements while the game plays in the editor: each unlocked, and each
/// achievement's steps, kept in the project's cache, so they outlive Stop and the editor as a real
/// service's do, and shown in its window, where each is locked again to try it once more.
/// </summary>
/// <remarks>Engine thread: its window draws there, and the game asks it there.</remarks>
internal sealed class TestAchievements : IAchievementService
{
    /// <summary>Its window's path, under the package's name in the Window menu.</summary>
    internal const string WindowPath = "Test Achievements";

    /// <summary>Its file, in the project's cache.</summary>
    internal const string FileName = "test-achievements.json";

    private const string Source = "achievements";

    private readonly Func<string?> _file;
    private readonly Func<AchievementsSettings?> _settings;
    private readonly HashSet<string> _unlocked = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _progress = new(StringComparer.Ordinal);
    private string? _loaded;

    /// <param name="file">Where it keeps the achievements: in the project's cache; null for nowhere, as yet.</param>
    /// <param name="settings">Project Settings > Achievements as it is now; null where it can't be read.</param>
    internal TestAchievements(Func<string?> file, Func<AchievementsSettings?> settings)
    {
        _file = file;
        _settings = settings;
    }

    /// <inheritdoc/>
    public string Name => "Test Achievements";

    /// <inheritdoc/>
    public bool RunsHere => true;

    /// <summary>The achievements of Project Settings > Achievements, in its order; none where it can't be read.</summary>
    internal IReadOnlyList<AchievementDefinition> Listed => _settings()?.Achievements ?? [];

    /// <summary>Whether it keeps anything: what Reset All would forget.</summary>
    internal bool Keeps => Load()._unlocked.Count > 0 || _progress.Count > 0;

    /// <inheritdoc/>
    public bool IsUnlocked(AchievementDefinition achievement) => Load()._unlocked.Contains(achievement.Id);

    /// <inheritdoc/>
    public void Unlock(AchievementDefinition achievement)
    {
        if (Load()._unlocked.Contains(achievement.Id))
        {
            return;
        }

        Change(() => _unlocked.Add(achievement.Id));
        Log.Write(LogSeverity.Info, Source, $"Achievements.{achievement.Name} unlocked");
    }

    /// <inheritdoc/>
    public void SetProgress(AchievementDefinition achievement, int steps)
    {
        if (Load()._progress.TryGetValue(achievement.Id, out int kept) && kept == steps)
        {
            return;
        }

        Change(() => _progress[achievement.Id] = steps);
    }

    /// <summary>How many steps of <paramref name="achievement"/> it keeps; zero for none.</summary>
    internal int StepsOf(AchievementDefinition achievement) => Load()._progress.GetValueOrDefault(achievement.Id);

    /// <summary>Locks <paramref name="achievement"/> again, its steps forgotten, as if the player never had it.</summary>
    internal void Lock(AchievementDefinition achievement) =>
        Change(() =>
        {
            _unlocked.Remove(achievement.Id);
            _progress.Remove(achievement.Id);
        });

    /// <summary>Forgets every achievement and every step it keeps.</summary>
    internal void Forget() =>
        Change(() =>
        {
            _unlocked.Clear();
            _progress.Clear();
        });

    private void Change(Action change)
    {
        Load();
        change();
        Save();
    }

    /// <summary>Reads its file once there is one to read; this, for chaining.</summary>
    private TestAchievements Load()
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
            JsonElement root = document.RootElement;
            if (root.TryGetProperty("unlocked", out JsonElement unlocked) && unlocked.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement id in unlocked.EnumerateArray().Where(id => id.ValueKind == JsonValueKind.String))
                {
                    _unlocked.Add(id.GetString()!);
                }
            }

            if (root.TryGetProperty("progress", out JsonElement progress) && progress.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty steps in progress.EnumerateObject().Where(steps => steps.Value.ValueKind == JsonValueKind.Number))
                {
                    if (steps.Value.TryGetInt32(out int counted) && counted >= 0)
                    {
                        _progress[steps.Name] = counted;
                    }
                }
            }
        }
        catch (Exception failed) when (failed is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Log.Write(LogSeverity.Warning, Source, $"Test Achievements could not be read from {file}, so it starts with none: {failed.Message}");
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
            writer.WriteNumber("abyssTestAchievements", 1);
            writer.WriteStartArray("unlocked");
            foreach (string id in _unlocked.Order(StringComparer.Ordinal))
            {
                writer.WriteStringValue(id);
            }

            writer.WriteEndArray();
            writer.WriteStartObject("progress");
            foreach ((string id, int steps) in _progress.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                writer.WriteNumber(id, steps);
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
            Log.Write(LogSeverity.Warning, Source, $"Test Achievements could not be written to {file}: {failed.Message}");
        }
    }
}

/// <summary>
/// Test Achievements' window: each achievement of Project Settings > Achievements, whether it is unlocked
/// and how many of its steps are counted, each locked again with Lock, and all of them with Reset All.
/// </summary>
internal static class TestAchievementsWindow
{
    public static void Draw(EditorUi ui, TestAchievements test)
    {
        foreach (AchievementDefinition achievement in test.Listed.Where(achievement => achievement.Id.Length > 0))
        {
            bool unlocked = test.IsUnlocked(achievement);
            int steps = test.StepsOf(achievement);
            string counted = achievement.Steps > 0 ? $" {(unlocked ? achievement.Steps : steps)}/{achievement.Steps}" : string.Empty;
            ui.Row($"{achievement.Name}{counted}##{achievement.Id}", unlocked ? EditorIcon.Check : EditorIcon.None);
            if ((unlocked || steps > 0) && ui.Button($"Lock##{achievement.Id}"))
            {
                test.Lock(achievement);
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
