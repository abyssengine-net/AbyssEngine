using System.Numerics;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using ImGuiNET;

namespace Abyss.Editor.App;

/// <remarks>
/// Player's Cloud Key, under Android's and iOS's Publishing: whether the online project's secrets hold the platform's
/// signing key as this computer has it, and Sync, which asks first and sends it.
/// </remarks>
internal sealed partial class Panels
{
    /// <summary>What a key the website has as this computer does is written in: sage green.</summary>
    private static readonly Vector4 SyncedColor = new(0.55f, 0.86f, 0.58f, 1f);

    // The platform whose key Sync was pressed for, asked about before it is sent; null for none.
    private GamePlatform? _syncAsked;

    /// <summary>
    /// The Cloud Key row: Sync, then whether the website has the key as this computer does, kept known while
    /// <paramref name="watched"/>: not while the row is drawn switched off.
    /// </summary>
    private void DrawCloudKey(ProjectSettingsViewModel settings, float column, GamePlatform platform, bool watched)
    {
        CloudKeysViewModel keys = _editor.CloudKeys;
        if (watched)
        {
            keys.Watch(platform);
        }

        string key = $"{platform.Folder}-cloud-key";

        SettingsLabel(settings, "Cloud Key", column);
        string? whyNot = keys.WhyNotSync(platform);
        ImGui.BeginDisabled(whyNot is not null);
        if (Buttons.Text($"{Icons.CloudArrowUp} Sync##{key}"))
        {
            _syncAsked = platform;
        }

        ImGui.EndDisabled();
        SettingsPlaced(key);
        Tooltips.ForItem(whyNot ?? (platform == GamePlatform.IOS
            ? "Send the API key to the online project's secrets, for its cloud builds to sign and upload with"
            : "Send the release key to the online project's secrets, for its cloud builds to sign with"));

        ImGui.SameLine();
        string? problem = keys.ProblemOf(platform);
        (string shown, Vector4? color) = !watched ? (string.Empty, null)
            : _editor.Account.Token is null ? ("Not signed in", null)
            : _editor.Services.Linked is null ? ("No online project", null)
            : keys.StateOf(platform) switch
            {
                CloudKeyState.Missing => ("Not on abyssengine.net", (Vector4?)null),
                CloudKeyState.Same => ($"{Icons.CheckCircle} Up to date", SyncedColor),
                CloudKeyState.Different => ($"{Icons.Warning} Not the key on this computer", WarningColor),
                CloudKeyState.Online => ("On abyssengine.net", null),
                _ => (problem is null ? "Checking…" : "Not checked", null),
            };
        Said(shown, color);
        SettingsPlaced($"{key}-state");
        Warned(watched ? problem : null);

        DrawSyncQuestion(keys);
        DrawPlanLimit(keys.Limit, "cloud-key-limit", _ => keys.SeePlans(), keys.DismissLimit, ref _settingsLater, SettingsPlaced);
    }

    /// <summary>Sync's question: what is sent where, then Send, or Cancel.</summary>
    private void DrawSyncQuestion(CloudKeysViewModel keys)
    {
        if (_syncAsked is not { } platform)
        {
            return;
        }

        bool ios = platform == GamePlatform.IOS;
        if (!BeginGitDialog($"{(ios ? "Send API Key" : "Send Release Key")}##cloud-key-sync", out bool closed))
        {
            if (closed)
            {
                _settingsLater += () => _syncAsked = null;
            }

            return;
        }

        string project = _editor.Services.Project?.Name ?? "the online project";
        ImGui.PushTextWrapPos(ImGui.GetFontSize() * 24f);
        ImGui.TextUnformatted(ios
            ? $"Send the API key and its IDs to the secrets of {project}? Its cloud builds upload to TestFlight with them. No one can read them back."
            : $"Send the keystore, its key alias and their passwords to the secrets of {project}? Its cloud builds sign with them. No one can read them back.");
        ImGui.PopTextWrapPos();
        ImGui.Spacing();

        var button = new Vector2(ImGui.GetFontSize() * 6f, 0f);
        bool send = Buttons.Text("Send", button);
        SettingsPlaced("cloud-key-send");
        ImGui.SameLine();
        bool cancel = Buttons.Text("Cancel", button) || ImGui.IsKeyPressed(ImGuiKey.Escape, false) || closed;
        SettingsPlaced("cloud-key-cancel");

        if (send || cancel)
        {
            ImGui.CloseCurrentPopup();
            _settingsLater += () =>
            {
                _syncAsked = null;
                if (send)
                {
                    keys.Sync(platform);
                }
            };
        }

        ImGui.EndPopup();
    }

    /// <summary>A build that needs a key not on the website: what it needs, then Open Player at the platform's tab, or Close.</summary>
    private void DrawCloudKeyNeeded(CloudBuildViewModel cloud)
    {
        if (cloud.KeyNeeded is not { } needed)
        {
            return;
        }

        if (!BeginGitDialog($"{needed.Title}##cloud-key-needed", out bool closed))
        {
            if (closed)
            {
                _buildLater += cloud.DismissKeyNeeded;
            }

            return;
        }

        ImGui.PushTextWrapPos(ImGui.GetFontSize() * 24f);
        ImGui.TextUnformatted(needed.Message);
        ImGui.PopTextWrapPos();
        ImGui.Spacing();

        var button = new Vector2(ImGui.GetFontSize() * 7f, 0f);
        bool player = Buttons.Text("Open Player", button);
        BuildPlaced("cloud-key-player");
        ImGui.SameLine();
        bool close = Buttons.Text("Close", button) || ImGui.IsKeyPressed(ImGuiKey.Escape, false) || closed;
        BuildPlaced("cloud-key-close");

        if (player || close)
        {
            ImGui.CloseCurrentPopup();
            _buildLater += () =>
            {
                cloud.DismissKeyNeeded();
                if (player)
                {
                    OpenProjectSettings();
                    _editor.ProjectSettings.PlayerPlatform = needed.Platform;
                }
            };
        }

        ImGui.EndPopup();
    }
}
