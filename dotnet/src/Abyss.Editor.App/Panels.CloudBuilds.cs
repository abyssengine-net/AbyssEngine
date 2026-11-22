using System.Globalization;
using System.Numerics;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using ImGuiNET;

namespace Abyss.Editor.App;

/// <remarks>Build Settings' Cloud Builds: the online project's latest builds on abyssengine.net, each downloaded, stopped, or opened on the website.</remarks>
internal sealed partial class Panels
{
    /// <summary>
    /// What the account's plan refused: why, with Buy Minutes where minutes get past it, See Plans, and Close, each done
    /// through <paramref name="later"/> after the window is drawn.
    /// </summary>
    private static void DrawPlanLimit(CloudPlanLimit? refused, string id, Action<bool> seePlans, Action dismiss, ref Action? later, Action<string> placed)
    {
        if (refused is not { } limit)
        {
            return;
        }

        if (!BeginGitDialog($"{limit.Title}##{id}", out bool closed))
        {
            if (closed)
            {
                later += dismiss;
            }

            return;
        }

        ImGui.PushTextWrapPos(ImGui.GetFontSize() * 24f);
        ImGui.TextUnformatted(limit.Message);
        ImGui.PopTextWrapPos();
        ImGui.Spacing();

        var button = new Vector2(ImGui.GetFontSize() * 7f, 0f);
        bool buy = false;
        if (limit.Minutes)
        {
            buy = Buttons.Text("Buy Minutes", button);
            placed($"{id}-buy");
            ImGui.SameLine();
        }

        bool plans = Buttons.Text("See Plans", button);
        placed($"{id}-plans");
        ImGui.SameLine();
        bool close = Buttons.Text("Close", button) || ImGui.IsKeyPressed(ImGuiKey.Escape, false) || closed;
        placed($"{id}-close");

        if (buy || plans || close)
        {
            ImGui.CloseCurrentPopup();
            later += buy ? () => seePlans(true) : plans ? () => seePlans(false) : dismiss;
        }

        ImGui.EndPopup();
    }

    /// <summary>
    /// The online project's latest cloud builds, newest first: what each is for, how far it is, turning while it goes
    /// on, and when; Download for one built, Cancel for one not ended, and for any its page on the website, with its
    /// whole log, and Remove, which takes it off this list on this computer alone. Nothing while the game has no online
    /// project, or none has been asked for and nothing went wrong.
    /// </summary>
    private void DrawCloudBuilds(CloudBuildViewModel cloud)
    {
        DrawPlanLimit(cloud.Limit, "cloud-plan-limit", minutes => cloud.SeePlans(minutes), cloud.DismissLimit, ref _buildLater, BuildPlaced);
        DrawCloudKeyNeeded(cloud);
        if (cloud.Project is null || (cloud.Builds.Count == 0 && cloud.Problem is null && cloud.Note is null))
        {
            return;
        }

        ImGui.Spacing();
        BuildHeader(Icons.CloudArrowUp, "Cloud Builds", "abyssengine.net");
        if (cloud.Problem is { } problem)
        {
            SaidWrapped(problem, WarningColor);
            BuildPlaced("cloud-problem");
        }

        if (cloud.Note is { } note)
        {
            ImGui.AlignTextToFramePadding();
            Said(note);
            if (cloud.Downloaded is { } folder)
            {
                ImGui.SameLine();
                if (Buttons.Text($"{Icons.FolderOpen} Show"))
                {
                    _buildLater += () => _editor.Project.RevealOnDisk(folder);
                }

                BuildPlaced("cloud-show");
            }
        }

        if (cloud.Builds.Count == 0 || !ImGui.BeginTable("##cloud-builds", 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchProp))
        {
            return;
        }

        // Every cell is a button's height, its words in the middle of it, so a row's buttons and words line up.
        float frame = ImGui.GetFrameHeight();
        ImGui.TableSetupColumn("Build", ImGuiTableColumnFlags.WidthStretch, 1f);
        ImGui.TableSetupColumn("State", ImGuiTableColumnFlags.WidthStretch, 1.4f);
        ImGui.TableSetupColumn("When", ImGuiTableColumnFlags.WidthStretch, 1f);
        ImGui.TableSetupColumn("##actions", ImGuiTableColumnFlags.WidthFixed);
        foreach (CloudBuild build in cloud.Builds)
        {
            ImGui.PushID(build.Id.ToString("N"));
            ImGui.TableNextRow(ImGuiTableRowFlags.None, frame);

            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(build.Name);

            ImGui.TableNextColumn();
            if (!build.Ended)
            {
                float line = ImGui.GetTextLineHeight();
                Vector2 at = ImGui.GetCursorScreenPos();
                Turning(ImGui.GetWindowDrawList(), at + new Vector2(line / 2f, frame / 2f), line * 0.38f);
                ImGui.Dummy(new Vector2(line, frame));
                ImGui.SameLine();
            }

            ImGui.AlignTextToFramePadding();
            Said(StateOf(build), build.State switch
            {
                CloudBuildState.Succeeded => ImGui.GetStyle().Colors[(int)ImGuiCol.CheckMark],
                CloudBuildState.Failed => ErrorColor,
                _ => null,
            });
            Placed(_buildPlaces, $"cloud-state:{build.Id:N}");
            Tooltips.ForItem(build.Note);

            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            Said((build.FinishedAt ?? build.CreatedAt).ToLocalTime().ToString("MMM d, HH:mm", CultureInfo.InvariantCulture));

            // The row's buttons against the cell's right edge, so the website's and Remove line up from row to row
            // whichever button comes first.
            ImGui.TableNextColumn();
            string? first = build.State == CloudBuildState.Succeeded ? $"{Icons.CloudArrowDown} Download"
                : !build.Ended ? $"{Icons.XCircle} Cancel"
                : null;
            float spacing = ImGui.GetStyle().ItemSpacing.X;
            float wide = (frame * 2f) + spacing
                + (first is null ? 0f : ImGui.CalcTextSize(first).X + (ImGui.GetStyle().FramePadding.X * 2f) + spacing);
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, ImGui.GetContentRegionAvail().X - wide));
            if (build.State == CloudBuildState.Succeeded)
            {
                ImGui.BeginDisabled(cloud.Working is not null);
                if (Buttons.Text(first!))
                {
                    _buildLater += () => cloud.Download(build);
                }

                ImGui.EndDisabled();
                Placed(_buildPlaces, $"cloud-download:{build.Id:N}");
                Tooltips.ForItem(build.OutputSize is long size ? $"{build.OutputFile}, {GitLfs.Size(size)}" : build.OutputFile);
                ImGui.SameLine();
            }
            else if (!build.Ended)
            {
                if (Buttons.Text(first!))
                {
                    _buildLater += () => cloud.Cancel(build);
                }

                Placed(_buildPlaces, $"cloud-cancel:{build.Id:N}");
                ImGui.SameLine();
            }

            if (Buttons.Icon("cloud-page", Icons.Eye, new Vector2(frame)))
            {
                _buildLater += () => cloud.Visit(build);
            }

            Placed(_buildPlaces, $"cloud-page:{build.Id:N}");
            Tooltips.ForItem("Its page on abyssengine.net, with the whole log");
            ImGui.SameLine();
            if (Buttons.Icon("cloud-remove", Icons.Trash, new Vector2(frame)))
            {
                _buildLater += () => cloud.Remove(build);
            }

            Placed(_buildPlaces, $"cloud-remove:{build.Id:N}");
            Tooltips.ForItem("Remove from this list on this computer; it stays on abyssengine.net");
            ImGui.PopID();
        }

        ImGui.EndTable();
    }

    /// <summary>How far a cloud build is, as the list says it.</summary>
    private static string StateOf(CloudBuild build) => build.State switch
    {
        CloudBuildState.Uploading => "Sending its files",
        CloudBuildState.Queued => "Waiting for a machine",
        CloudBuildState.Starting => "Starting a machine",
        CloudBuildState.Building => "Building",
        CloudBuildState.Succeeded => "Built",
        CloudBuildState.Failed => "Failed",
        _ => "Canceled",
    };
}
