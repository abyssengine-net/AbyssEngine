using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using ImGuiNET;

namespace Abyss.Editor.App;

/// <summary>Project Settings' Services: the online project the game is linked to.</summary>
internal sealed partial class Panels
{
    /// <summary>How long a project's name is at most, as the website takes it.</summary>
    private const int OnlineProjectNameMax = 128;

    /// <summary>
    /// Project Settings' Services: the online project <c>settings/project.json</c> links the game to, as the website
    /// tells the account of it, with Open on Website and Unlink; or, not linked, a project made, or one of the
    /// account's linked. Signed out, Sign In. See <see cref="OnlineProjectViewModel"/>.
    /// </summary>
    private void DrawServicesSettings(ProjectSettingsViewModel settings, float em)
    {
        OnlineProjectViewModel services = _editor.Services;
        ImGui.TextUnformatted($"{Icons.CloudArrowUp} {ProjectSettingsViewModel.ServicesCategory}");
        ImGui.Separator();

        if (services.Home.Length == 0)
        {
            Said("No game is open: the editor's own scene has no online project.");
            return;
        }

        services.Look();
        if (services.Problem is { } problem)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, WarningColor);
            SaidWrapped(problem);
            ImGui.PopStyleColor();
        }

        float column = em * 11f;
        if (services.Linked is { } linked)
        {
            SettingsLabel(settings, "Online Project", column);
            if (services.Project is { } project)
            {
                ImGui.TextUnformatted(project.Name);
                ImGui.SameLine();
                Said(project.Team ? project.OwnerDisplayName : "Yours", ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]);
            }
            else if (services.Missing)
            {
                Said("None of yours: another account's, or removed", WarningColor);
            }
            else
            {
                Said("…", ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]);
            }

            SettingsPlaced("services-project");
            SettingsLabel(settings, "Id", column);
            ImGui.TextUnformatted(linked.ToString("D"));
            SettingsPlaced("services-id");
        }

        if (!services.SignedIn)
        {
            ImGui.SetCursorPosX(column);
            ImGui.BeginDisabled(!services.Account.SignIn.CanExecute(null));
            if (Buttons.Text("Sign In"))
            {
                Later(() => services.Account.SignIn.Execute(null));
            }

            SettingsPlaced("services-sign-in");
            ImGui.EndDisabled();
            return;
        }

        ImGui.BeginDisabled(services.Busy);
        if (services.Linked is not null)
        {
            ImGui.SetCursorPosX(column);
            if (Buttons.Text("Open on Website"))
            {
                Later(services.Visit);
            }

            SettingsPlaced("services-visit");
            ImGui.SameLine();
            if (Buttons.Text("Unlink"))
            {
                Later(services.Unlink);
            }

            SettingsPlaced("services-unlink");
            ImGui.EndDisabled();
            return;
        }

        SettingsLabel(settings, "New Project", column);
        string name = services.NewName;
        if (ImGui.InputText("##services-name", ref name, OnlineProjectNameMax))
        {
            services.NewName = name;
        }

        SettingsPlaced("services-name");
        SettingsLabel(settings, "Owner", column);
        string owner = services.Teams.FirstOrDefault(team => team.Name == services.NewTeam)?.DisplayName ?? "You";
        if (ImGui.BeginCombo("##services-owner", owner))
        {
            if (Buttons.Selectable("You", services.NewTeam is null))
            {
                services.NewTeam = null;
            }

            SettingsPlaced("services-owner:");
            foreach (SiteTeam team in services.Teams)
            {
                if (Buttons.Selectable($"{team.DisplayName}##{team.Name}", services.NewTeam == team.Name))
                {
                    services.NewTeam = team.Name;
                }

                SettingsPlaced($"services-owner:{team.Name}");
            }

            ImGui.EndCombo();
        }

        SettingsPlaced("services-owner");
        ImGui.SetCursorPosX(column);
        ImGui.BeginDisabled(services.NewName.Trim().Length == 0);
        if (Buttons.Text("Make Project"))
        {
            Later(services.Create);
        }

        SettingsPlaced("services-make");
        ImGui.EndDisabled();

        if (services.Projects.Count > 0)
        {
            ImGui.Spacing();
            SettingsLabel(settings, "Link", column);
            if (ImGui.BeginCombo("##services-link", "None"))
            {
                foreach (OnlineProject project in services.Projects)
                {
                    if (Buttons.Selectable($"{project.Name} — {(project.Team ? project.OwnerDisplayName : "Yours")}##{project.Id}"))
                    {
                        Later(() => services.Link(project));
                    }

                    SettingsPlaced($"services-link:{project.Id}");
                }

                ImGui.EndCombo();
            }

            SettingsPlaced("services-link");
        }

        ImGui.EndDisabled();
    }
}
