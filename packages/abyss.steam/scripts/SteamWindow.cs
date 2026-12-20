using System.Globalization;
using Abyss.Core;

namespace Abyss.Steam;

/// <summary>
/// The editor's window of what Steam has of the player as the game plays, Window > Steam > Player: the app's
/// achievements, each locked again with Lock, the stats of Project Settings > Steam, the player's rich
/// presence, and Reset All, which sets back every stat and achievement. Steam itself locks no achievement
/// again, which trying one needs.
/// </summary>
internal static class SteamWindow
{
    /// <summary>Its path, under the package's name in the Window menu.</summary>
    internal const string Path = "Player";

    public static void Draw(EditorUi ui, World world)
    {
        if (!world.Services.TryGet(out Steam? steam) || !steam.Connected)
        {
            ui.Row("Not connected to Steam", EditorIcon.Info);
            return;
        }

        if (!steam.StatsLoaded)
        {
            ui.Row("Loading the player's achievements and stats", EditorIcon.Info);
            return;
        }

        List<(string ApiName, string Name, bool Unlocked)> achievements = steam.AchievementsOnSteam();
        if (achievements.Count > 0)
        {
            ui.Heading("Achievements");
            foreach ((string apiName, string name, bool unlocked) in achievements)
            {
                ui.Row($"{name}  {apiName}##achievement {apiName}", unlocked ? EditorIcon.Check : EditorIcon.None);
                if (unlocked && ui.Button($"Lock##{apiName}"))
                {
                    steam.Lock(apiName);
                }
            }
        }

        List<SteamStatDefinition> stats = [.. steam.Settings.Stats.Where(stat => stat.ApiName.Length > 0)];
        if (stats.Count > 0)
        {
            ui.Heading("Stats");
            foreach (SteamStatDefinition stat in stats)
            {
                double? value = steam.StatOnSteam(stat);
                ui.Row(
                    $"{stat.Name}  {value?.ToString(CultureInfo.CurrentCulture) ?? "none on Steam"}##stat {stat.ApiName}",
                    value is null ? EditorIcon.Warning : EditorIcon.None);
            }
        }

        IReadOnlyList<KeyValuePair<string, string>> presence = steam.PresenceOnSteam();
        if (presence.Count > 0)
        {
            ui.Heading("Rich Presence");
            foreach ((string key, string value) in presence)
            {
                ui.Row($"{key}  {value}##presence {key}");
            }
        }

        ui.Separator();
        if (ui.Button("Reset All"))
        {
            steam.ResetAll();
        }
    }
}
