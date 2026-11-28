using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App;

/// <summary>Project Settings > Version Control's Large Files: the game's Git LFS.</summary>
internal sealed partial class Panels
{
    /// <summary>How long a Git LFS server's address is at most, as the field takes it.</summary>
    private const int LfsServerMax = 2048;

    /// <summary>
    /// Large Files under Version Control's Mode, for a game in a Git repository: where Git LFS keeps its large files,
    /// the server's address for Custom URL, what the website keeps of them, and which kinds of file. Without git-lfs,
    /// Get Git LFS. See <see cref="LargeFilesViewModel"/>.
    /// </summary>
    private void DrawLargeFiles(ProjectSettingsViewModel settings, float em)
    {
        VersionControlViewModel git = _editor.VersionControl;
        if (git.Mode != ProjectStamp.Git || git.Presence != GitPresence.Repository)
        {
            return;
        }

        LargeFilesViewModel large = _editor.LargeFiles;
        _editor.Services.Look();
        float column = em * 11f;
        ImGui.SeparatorText("Large Files");

        if (large.Installed == false)
        {
            Said("Git LFS is not on this computer.", WarningColor);
            if (Buttons.Text("Get Git LFS"))
            {
                Later(large.GetGitLfs);
            }

            SettingsPlaced("large-files-get");
        }

        ImGui.BeginDisabled(git.Doing is not null || large.Installed != true);
        SettingsLabel(settings, "Storage", column);
        LfsStorage shown = large.ShowsServer ? LfsStorage.Custom : large.Storage;
        if (ImGui.BeginCombo("##large-files-storage", LargeFilesViewModel.NameOf(shown)))
        {
            foreach (LfsStorage storage in large.Offered)
            {
                if (Buttons.Selectable(LargeFilesViewModel.NameOf(storage), storage == shown))
                {
                    Later(() => large.Use(storage));
                }

                SettingsPlaced($"large-files-storage:{storage}");
            }

            ImGui.EndCombo();
        }

        Tooltips.ForItem("Where Git LFS keeps the game's large files: the online project's storage on the website, the Git host's own, a server of yours, or nowhere");
        SettingsPlaced("large-files-storage");

        if (large.ShowsServer)
        {
            SettingsLabel(settings, "Server", column);
            string server = large.Server;
            if (ImGui.InputText("##large-files-server", ref server, LfsServerMax))
            {
                large.Server = server;
            }

            if (ImGui.IsItemDeactivatedAfterEdit())
            {
                Later(large.UseServer);
            }

            SettingsPlaced("large-files-server");
            if (large.Server.Trim().Length > 0 && large.WhyNotServer is { } why)
            {
                ImGui.SetCursorPosX(column);
                Said(why, WarningColor);
            }
        }

        if (large.Kept is { } kept)
        {
            SettingsLabel(settings, "Kept", column);
            ImGui.ProgressBar(large.KeptFraction, new Vector2(em * 8f, em * 0.45f), string.Empty);
            ImGui.SameLine();
            ImGui.TextUnformatted(kept);
            SettingsPlaced("large-files-kept");
        }

        if (large.Storage != LfsStorage.Off)
        {
            SettingsLabel(settings, "Files", column);
            float right = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
            bool first = true;
            foreach (LfsKind kind in GitLfs.Kinds)
            {
                string name = kind.ToString();
                float width = ImGui.GetFrameHeight() + ImGui.GetStyle().ItemInnerSpacing.X + ImGui.CalcTextSize(name).X;
                if (!first)
                {
                    ImGui.SameLine();
                    if (ImGui.GetCursorPosX() + width > right)
                    {
                        ImGui.NewLine();
                        ImGui.SetCursorPosX(column);
                    }
                }

                first = false;
                bool ticked = large.Kinds.Contains(kind);
                if (ImGui.Checkbox($"{name}##large-files-{name}", ref ticked))
                {
                    Later(() => large.Tick(kind, ticked));
                }

                Tooltips.ForItem(string.Join(", ", GitLfs.ExtensionsOf(kind).Select(extension => "." + extension)));
                SettingsPlaced($"large-files-kind:{kind}");
            }
        }

        ImGui.EndDisabled();
    }
}
