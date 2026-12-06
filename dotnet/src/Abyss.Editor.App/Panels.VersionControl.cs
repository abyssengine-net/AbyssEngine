using System.Globalization;
using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App;

/// <summary>
/// Window > Version Control: the branch, switched or made, and Fetch, Pull and Push at the top; the
/// files changed since the last commit, a tick each for what the next commit takes; and the
/// commit's message and Commit under them. See <see cref="VersionControlViewModel"/>.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>The Version Control panel, as Dear ImGui knows its window.</summary>
    internal const string VersionControlPanel = "Version Control";

    /// <summary>The layout file's line for the Version Control panel while it is open.</summary>
    private const string VersionControlOpenKey = "VersionControlOpen";

    /// <summary>Where each item of the Version Control panel was drawn on the last frame, by what it is: for the tests.</summary>
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _gitPlaces = new(StringComparer.Ordinal);

    /// <summary>Each file's state the Project panel marked on the last frame, by its path: for the tests.</summary>
    private readonly Dictionary<string, GitState> _gitMarked = new(StringComparer.Ordinal);

    /// <summary>The new branch's name while it is typed; null while no branch is being made.</summary>
    private string? _gitNewBranch;

    /// <summary>The branch a switch asks about, there being changes not committed; null for none.</summary>
    private string? _gitSwitchTo;

    /// <summary>The title of the dialog Discard Changes asks in.</summary>
    private const string DiscardTitle = "Discard Changes";

    /// <summary>The title of New Branch's dialog.</summary>
    private const string NewBranchTitle = "New Branch";

    /// <summary>The title of the dialog a switch with changes not committed asks in.</summary>
    private const string SwitchTitle = "Switch Branch";

    /// <summary>The title of Publish to GitHub's dialog.</summary>
    private const string PublishTitle = "Publish to GitHub";

    /// <summary>What Publish to GitHub's dialog holds while it is open: the owner picked, the name typed, private; null while it is closed.</summary>
    private (string? Owner, string Name, bool Private)? _gitPublish;

    /// <summary>The files whose changes Discard Changes asks about; null for none.</summary>
    private IReadOnlyList<string>? _gitDiscard;

    /// <summary>The panel whose Discard Changes asks, which draws its dialog: the Project panel, or Version Control.</summary>
    private string _gitDiscardIn = string.Empty;

    /// <summary>Where an item of the Version Control panel was drawn on the last frame: <c>git:commit</c>, <c>git:tick:&lt;path&gt;</c> and the like.</summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfGitItem(string key) =>
        _gitPlaces.TryGetValue(key, out (Vector2 Min, Vector2 Max) place) ? place : null;

    /// <summary>Each file's state the Project panel marked on the last frame, by its path.</summary>
    internal IReadOnlyDictionary<string, GitState> GitMarked => _gitMarked;

    /// <summary>Keeps where the item just drawn is, where it can be seen: one scrolled out of its list is not kept.</summary>
    private void GitPlaced(string key)
    {
        if (ImGui.IsItemVisible())
        {
            Placed(_gitPlaces, key);
        }
    }

    /// <summary>What each state is drawn in: a new file green whether Git has it yet or not.</summary>
    internal static Vector4 GitColor(GitState state) => state switch
    {
        GitState.Added or GitState.Untracked => new Vector4(0.55f, 0.86f, 0.58f, 1f),
        GitState.Deleted => ErrorColor,
        GitState.Renamed => new Vector4(0.48f, 0.73f, 1f, 1f),
        GitState.Conflicted => new Vector4(1f, 0.36f, 0.64f, 1f),
        _ => WarningColor,
    };

    /// <summary>What the Version Control list says a file is, at the end of its row.</summary>
    internal static string GitWord(GitState state) => state switch
    {
        GitState.Added or GitState.Untracked => "New",
        GitState.Deleted => "Deleted",
        GitState.Renamed => "Renamed",
        GitState.Conflicted => "Conflict",
        _ => "Changed",
    };

    /// <summary>The dark of a mark's ring and of the sign on it, so it stands out on any tile.</summary>
    private static readonly Vector4 GitInk = new(0.09f, 0.10f, 0.13f, 1f);

    /// <summary>
    /// A state's mark on a file in the Project panel: a disc of its color, ringed in the dark, and its
    /// sign on it in the dark - a pencil changed, a plus new, a minus deleted, an arrow renamed, an
    /// exclamation mark in conflict.
    /// </summary>
    /// <remarks>
    /// The plain signs are drawn as strokes, sharp at any size: Phosphor's Fill plus, minus and
    /// exclamation mark are a filled square with the sign cut out, which reads as a box this small.
    /// The pencil is the text's face's, which has every icon; the tiles' big faces have only the
    /// kinds of file, and drew it as the box a missing glyph is.
    /// </remarks>
    private static void GitBadge(ImDrawListPtr draw, Vector2 at, float radius, GitState state)
    {
        at = new Vector2(MathF.Round(at.X), MathF.Round(at.Y));
        uint ink = ImGui.GetColorU32(GitInk);
        draw.AddCircleFilled(at, radius + MathF.Max(1.5f, radius * 0.18f), ink);
        draw.AddCircleFilled(at, radius, ImGui.GetColorU32(GitColor(state)));

        float arm = MathF.Round(radius * 0.5f);
        float width = MathF.Max(1.6f, radius * 0.3f);
        var across = new Vector2(arm, 0f);
        var down = new Vector2(0f, arm);
        switch (state)
        {
            case GitState.Added or GitState.Untracked:
                draw.AddLine(at - across, at + across, ink, width);
                draw.AddLine(at - down, at + down, ink, width);
                break;
            case GitState.Deleted:
                draw.AddLine(at - across, at + across, ink, width);
                break;
            case GitState.Renamed:
                draw.AddLine(at - across, at + (across * 0.9f), ink, width);
                draw.AddLine(at + (across * 0.15f) - (down * 0.75f), at + (across * 0.9f), ink, width);
                draw.AddLine(at + (across * 0.15f) + (down * 0.75f), at + (across * 0.9f), ink, width);
                break;
            case GitState.Conflicted:
                draw.AddLine(at - (down * 1.05f), at + (down * 0.2f), ink, width);
                draw.AddCircleFilled(at + (down * 0.85f), width * 0.6f, ink);
                break;
            default:
                GuiRuntime.DrawTextIcon(draw, Icons.Pencil, at, radius * 1.45f, ink);
                break;
        }
    }

    private void DrawVersionControl()
    {
        VersionControlViewModel git = _editor.VersionControl;
        _gitPlaces.Clear();

        if (!IsOpen(VersionControlPanel))
        {
            return;
        }

        // With the Scene and Game panels, whose dock is the tallest, for the list's sake.
        if (DockOf(Viewport) is not 0 and uint scene)
        {
            ImGui.SetNextWindowDockID(scene, ImGuiCond.FirstUseEver);
        }

        if (!BeginPanel(VersionControlPanel))
        {
            ImGui.End();
            return;
        }

        switch (git.Presence)
        {
            case GitPresence.NoGit:
                Said("Git is not on this computer, or not on its PATH: git-scm.com has it.", WarningColor);
                break;
            case GitPresence.NoRepository:
                ImGui.AlignTextToFramePadding();
                Dim("The game is in no Git repository.");
                ImGui.SameLine();
                ImGui.BeginDisabled(git.Busy);
                if (Buttons.Text($"{Icons.GitBranch} Create Repository"))
                {
                    Later(git.CreateRepository);
                }

                ImGui.EndDisabled();
                GitPlaced("git:create");
                Tooltips.ForItem("Makes a repository of the game's folder, with the engine's .gitignore where it has none, its files the first commit");
                break;
            case GitPresence.Off:
                ImGui.AlignTextToFramePadding();
                Dim("The project uses no version control.");
                ImGui.SameLine();
                if (Buttons.Text($"{Icons.GitBranch} Use Git"))
                {
                    Later(() => git.Use(ProjectStamp.Git));
                }

                GitPlaced("git:use");
                Tooltips.ForItem("Says in settings/project.json that the project uses Git");
                break;
            case GitPresence.Unsupported:
                Said($"settings/project.json names \"{git.Mode}\" for version control, which this editor does not work with.", WarningColor);
                break;
            case GitPresence.Repository:
                DrawGitBar(git);
                DrawGitAsks(git);
                DrawGitChanges(git);
                DrawGitCommit(git);
                break;
        }

        if (git.Problem is { } problem)
        {
            SaidWrapped(problem, WarningColor);
            GitPlaced("git:problem");
        }

        ImGui.End();
    }

    /// <summary>
    /// The tick for every file, over the rows' own; the branch, its list and New Branch; Fetch, Pull
    /// and Push with how far apart the branch and its upstream are; and what Git is doing.
    /// </summary>
    private void DrawGitBar(VersionControlViewModel git)
    {
        IReadOnlyList<VersionControlRow> rows = git.Rows;
        bool all = rows.Count > 0 && rows.All(row => row.Ticked);
        ImGui.BeginDisabled(rows.Count == 0);
        if (ImGui.Checkbox("##tick-all", ref all))
        {
            bool ticked = all;
            Later(() => git.TickAll(ticked));
        }

        ImGui.EndDisabled();
        GitPlaced("git:tick-all");
        Tooltips.ForItem("Ticks every file, or none");
        ImGui.SameLine();

        GitStatus? status = git.Status;
        string branch = status is null ? string.Empty : status.Branch.Length > 0 ? status.Branch : "(no branch)";
        ImGui.SetNextItemWidth(MathF.Min(ImGui.GetFontSize() * 12f, ImGui.GetContentRegionAvail().X));
        ImGui.BeginDisabled(git.Doing is not null);
        if (ImGui.BeginCombo("##branch", $"{Icons.GitBranch} {branch}"))
        {
            foreach (string name in git.Branches)
            {
                if (Menus.Item(name, null, selected: name == status?.Branch))
                {
                    string chosen = name;
                    if (chosen != status?.Branch)
                    {
                        Later(() =>
                        {
                            if (git.Rows.Count > 0)
                            {
                                _gitSwitchTo = chosen;
                            }
                            else
                            {
                                git.Switch(chosen);
                            }
                        });
                    }
                }

                GitPlaced($"git:branch:{name}");
            }

            ImGui.Separator();
            if (Menus.Item("New Branch…", Icons.Plus))
            {
                Later(() => _gitNewBranch = string.Empty);
            }

            GitPlaced("git:new-branch");
            ImGui.EndCombo();
        }

        GitPlaced("git:branch");
        ImGui.EndDisabled();

        // A repository with no remote is offered one, made on GitHub, where the others stand.
        if (!git.HasRemote)
        {
            ImGui.SameLine();
            ImGui.BeginDisabled(git.Doing is not null);
            if (Buttons.Text($"{Icons.GithubLogo} Publish to GitHub"))
            {
                Later(() =>
                {
                    _gitPublish = (null, git.RepositoryName, true);
                    git.AskGitHub();
                });
            }

            ImGui.EndDisabled();
            GitPlaced("git:publish");
            Tooltips.ForItem("Makes a repository on GitHub, signed in as git on this computer is, and pushes the branch to it");
        }

        ImGui.SameLine();
        ImGui.BeginDisabled(git.Doing is not null || !git.HasRemote);
        if (Buttons.Text($"{Icons.ArrowsClockwise} Fetch"))
        {
            Later(git.Fetch);
        }

        GitPlaced("git:fetch");
        Tooltips.ForItem(git.HasRemote ? "Asks the remote what it has, for Pull's count" : "This repository has no remote");

        ImGui.SameLine();
        string behind = status is { Behind: > 0 } ? string.Create(CultureInfo.InvariantCulture, $" {Icons.ArrowDown}{status.Behind}") : string.Empty;
        if (Buttons.Text($"{Icons.CloudArrowDown} Pull{behind}##pull"))
        {
            Later(git.Pull);
        }

        GitPlaced("git:pull");
        ImGui.SameLine();
        string ahead = status is { Ahead: > 0 } ? string.Create(CultureInfo.InvariantCulture, $" {Icons.ArrowUp}{status.Ahead}") : string.Empty;
        if (Buttons.Text($"{Icons.CloudArrowUp} Push{ahead}##push"))
        {
            Later(git.Push);
        }

        GitPlaced("git:push");
        ImGui.EndDisabled();

        string said = git.Doing ?? (git.Rows.Count == 1 ? "1 changed" : string.Create(CultureInfo.InvariantCulture, $"{git.Rows.Count} changed"));
        ImGui.SameLine();
        float wide = ImGui.CalcTextSize(said).X;
        ImGui.SetCursorPosX(MathF.Max(ImGui.GetCursorPosX(), ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - wide));
        ImGui.AlignTextToFramePadding();
        Dim(said);

        // How far a fetch, pull or push is, as Git and git-lfs say: a large file's upload takes minutes.
        if (git.Progress is { } progress)
        {
            float em = ImGui.GetFontSize();
            float line = ImGui.GetTextLineHeight();
            ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (line - em * 0.45f) * 0.5f);
            ImGui.ProgressBar(progress.Fraction, new Vector2(em * 8f, em * 0.45f), string.Empty);
            GitPlaced("git:progress");
            ImGui.SameLine();
            ImGui.SetCursorPosY(ImGui.GetCursorPosY() - (line - em * 0.45f) * 0.5f);
            Dim(progress.Text);
        }
    }

    /// <summary>
    /// What the panel asks before it does it, each in a dialog over the editor as Delete asks: a new
    /// branch's name, a switch with changes not committed, a discard.
    /// </summary>
    private void DrawGitAsks(VersionControlViewModel git)
    {
        if (_gitNewBranch is { } typed)
        {
            DrawNewBranchQuestion(git, typed);
        }

        if (_gitSwitchTo is { } to)
        {
            DrawSwitchQuestion(git, to);
        }

        if (_gitPublish is { } publish)
        {
            DrawPublishQuestion(git, publish);
        }

        DrawGitDiscardQuestion(VersionControlPanel);
    }

    /// <summary>
    /// Publish to GitHub's dialog: the account the repository is made for, as GitHub lists those the sign-in may make one
    /// for, its name, and whether it is private; then Publish, or Cancel.
    /// </summary>
    private void DrawPublishQuestion(VersionControlViewModel git, (string? Owner, string Name, bool Private) publish)
    {
        if (!BeginGitDialog(PublishTitle, out bool closed))
        {
            if (closed)
            {
                Later(() => _gitPublish = null);
            }

            return;
        }

        (string? owner, string name, bool isPrivate) = publish;
        float field = ImGui.GetFontSize() * 16f;
        float column = ImGui.CalcTextSize("Private").X + (ImGui.GetStyle().ItemSpacing.X * 2f);
        GitHubOwners? owners = git.GitHubOwners;
        owner ??= owners?.User;

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Owner");
        ImGui.SameLine(column);
        if (git.AskingGitHub)
        {
            Dim("Asking GitHub…");
        }
        else if (git.GitHubProblem is { } problem)
        {
            ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + field);
            Said(problem, WarningColor);
            ImGui.PopTextWrapPos();
        }
        else if (owners is not null)
        {
            ImGui.SetNextItemWidth(field);
            if (ImGui.BeginCombo("##publish-owner", owner ?? string.Empty))
            {
                foreach (string each in (string[])[owners.User, .. owners.Organizations])
                {
                    if (Buttons.Selectable(each, each == owner))
                    {
                        owner = each;
                    }
                }

                ImGui.EndCombo();
            }

            GitPlaced("git:publish-owner");
        }

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Name");
        ImGui.SameLine(column);
        ImGui.SetNextItemWidth(field);
        if (ImGui.IsWindowAppearing())
        {
            ImGui.SetKeyboardFocusHere();
        }

        bool entered = ImGui.InputText("##publish-name", ref name, GitHubRepositories.NameLimit, ImGuiInputTextFlags.EnterReturnsTrue);
        GitPlaced("git:publish-name");
        string? why = GitHubRepositories.WhyNotName(name);
        if (why is not null && name.Length > 0)
        {
            ImGui.SetCursorPosX(column);
            Said(why, WarningColor);
        }

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Private");
        ImGui.SameLine(column);
        ImGui.Checkbox("##publish-private", ref isPrivate);
        GitPlaced("git:publish-private");
        Tooltips.ForItem("Only those you give it see it");
        _gitPublish = (owner, name, isPrivate);

        ImGui.Spacing();
        var button = new Vector2(ImGui.GetFontSize() * 7f, 0f);
        bool ready = why is null && owner is not null && git.Doing is null;
        ImGui.BeginDisabled(!ready);
        bool make = Buttons.Text("Publish", button) || (entered && ready);
        ImGui.EndDisabled();
        GitPlaced("git:publish-make");

        ImGui.SameLine();
        bool cancel = Buttons.Text("Cancel", button) || Popups.Escaped() || closed;
        GitPlaced("git:publish-cancel");

        if (make || cancel)
        {
            ImGui.CloseCurrentPopup();
            bool sure = make && !cancel;
            (string? chosen, string named, bool hidden) = (owner, name, isPrivate);
            Later(() =>
            {
                if (sure && chosen is not null)
                {
                    git.PublishToGitHub(chosen, named, hidden);
                }

                _gitPublish = null;
            });
        }

        ImGui.EndPopup();
    }

    /// <summary>
    /// Opens a dialog of the window drawn now, in the middle of its screen, and begins it; whether it
    /// is drawn this frame, and through <paramref name="closed"/> whether its close button was pressed.
    /// </summary>
    private static bool BeginGitDialog(string title, out bool closed)
    {
        if (!ImGui.IsPopupOpen(title))
        {
            ImGui.OpenPopup(title);
        }

        ImGuiViewportPtr viewport = ImGui.GetWindowViewport();
        ImGui.SetNextWindowViewport(viewport.ID);
        ImGui.SetNextWindowPos(viewport.GetCenter(), ImGuiCond.Appearing, new Vector2(0.5f, 0.5f));
        bool open = true;
        bool shown = ImGui.BeginPopupModal(title, ref open, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings);
        closed = !open;
        return shown;
    }

    /// <summary>New Branch's dialog: the name typed, why Git would refuse it, then Make Branch, or Cancel.</summary>
    private void DrawNewBranchQuestion(VersionControlViewModel git, string typed)
    {
        if (!BeginGitDialog(NewBranchTitle, out bool closed))
        {
            if (closed)
            {
                Later(() => _gitNewBranch = null);
            }

            return;
        }

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Name");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(ImGui.GetFontSize() * 16f);
        if (ImGui.IsWindowAppearing())
        {
            ImGui.SetKeyboardFocusHere();
        }

        bool entered = ImGui.InputText("##branch-name", ref typed, 128, ImGuiInputTextFlags.EnterReturnsTrue);
        _gitNewBranch = typed;
        GitPlaced("git:branch-name");
        string? why = git.WhyNotBranch(typed);
        if (why is not null && typed.Length > 0)
        {
            Said(why, WarningColor);
        }

        ImGui.Spacing();
        var button = new Vector2(ImGui.GetFontSize() * 7f, 0f);
        ImGui.BeginDisabled(why is not null);
        bool make = Buttons.Text("Make Branch", button) || (entered && why is null);
        ImGui.EndDisabled();
        GitPlaced("git:branch-make");

        ImGui.SameLine();
        bool cancel = Buttons.Text("Cancel", button) || Popups.Escaped() || closed;
        GitPlaced("git:branch-cancel");

        if (make || cancel)
        {
            ImGui.CloseCurrentPopup();
            bool sure = make && !cancel;
            string name = typed;
            Later(() =>
            {
                if (sure)
                {
                    git.NewBranch(name);
                }

                _gitNewBranch = null;
            });
        }

        ImGui.EndPopup();
    }

    /// <summary>What a switch with changes not committed asks first, in its dialog: Switch, or Cancel.</summary>
    private void DrawSwitchQuestion(VersionControlViewModel git, string to)
    {
        if (!BeginGitDialog(SwitchTitle, out bool closed))
        {
            if (closed)
            {
                Later(() => _gitSwitchTo = null);
            }

            return;
        }

        int changed = git.Rows.Count;
        ImGui.TextUnformatted(string.Create(CultureInfo.InvariantCulture, $"Switch to {to} with {changed} file{(changed == 1 ? "" : "s")} changed?"));
        ImGui.Spacing();
        Said("Their changes go with you where Git can carry them.");
        ImGui.Spacing();

        var button = new Vector2(ImGui.GetFontSize() * 6f, 0f);
        bool yes = Buttons.Text("Switch", button);
        GitPlaced("git:switch-sure");
        yes = yes || ImGui.IsKeyPressed(ImGuiKey.Enter, false) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter, false);

        ImGui.SameLine();
        bool no = Buttons.Text("Cancel", button);
        GitPlaced("git:switch-keep");
        no = no || Popups.Escaped() || closed;

        if (yes || no)
        {
            ImGui.CloseCurrentPopup();
            bool sure = yes && !no;
            Later(() =>
            {
                if (sure)
                {
                    git.Switch(to);
                }

                _gitSwitchTo = null;
            });
        }

        ImGui.EndPopup();
    }

    /// <summary>The changed files, a row each: its tick, its state, its path; a click picks it in the Project panel.</summary>
    private void DrawGitChanges(VersionControlViewModel git)
    {
        IReadOnlyList<VersionControlRow> rows = git.Rows;
        float commit = ImGui.GetFrameHeightWithSpacing() + DescriptionHeight + (ImGui.GetStyle().ItemSpacing.Y * 2f);
        if (!ImGui.BeginChild("##changes", new Vector2(0f, -commit), ImGuiChildFlags.Borders))
        {
            ImGui.EndChild();
            return;
        }

        float line = ImGui.GetTextLineHeight();
        foreach (VersionControlRow row in rows)
        {
            GitChange change = row.Change;
            ImGui.PushID(change.Path);
            bool ticked = row.Ticked;
            if (ImGui.Checkbox("##tick", ref ticked))
            {
                string path = change.Path;
                bool now = ticked;
                Later(() => git.Tick(path, now));
            }

            GitPlaced($"git:tick:{change.Path}");
            ImGui.SameLine();

            // The row's state and path over a selectable as wide as what is left of it.
            Vector2 at = ImGui.GetCursorScreenPos();
            if (Buttons.Selectable("##row", false, ImGuiSelectableFlags.AllowDoubleClick | ImGuiSelectableFlags.AllowOverlap))
            {
                string path = change.Path;
                Later(() => _editor.Project.ShowFile(Path.Combine(git.Home, path.Replace('/', Path.DirectorySeparatorChar))));
            }

            GitPlaced($"git:row:{change.Path}");
            if (ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left) && change.State != GitState.Deleted)
            {
                string path = change.Path;
                Later(() =>
                {
                    ProjectViewModel project = _editor.Project;
                    if (project.ShowFile(Path.Combine(git.Home, path.Replace('/', Path.DirectorySeparatorChar))))
                    {
                        project.Activate(project.PickedItems.FirstOrDefault());
                    }
                });
            }

            if (change.Was is { } was)
            {
                Tooltips.ForItem($"Renamed from {was}");
            }

            GitChangeMenu(git, change);

            // The path, its folder dimmed, a deleted file's name struck through; and what happened to
            // it as a word in its color at the row's end, the path cut short before it.
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            Vector2 end = ImGui.GetItemRectMax();
            float middle = at.Y + (ImGui.GetItemRectSize().Y / 2f);
            float y = middle - (line / 2f);
            string word = GitWord(change.State);
            float wordAt = end.X - ImGui.GetStyle().FramePadding.X - ImGui.CalcTextSize(word).X;
            int slash = change.Path.LastIndexOf('/');
            string folder = slash < 0 ? string.Empty : change.Path[..(slash + 1)];
            string name = slash < 0 ? change.Path : change.Path[(slash + 1)..];
            float nameAt = at.X + ImGui.CalcTextSize(folder).X;
            draw.PushClipRect(at, new Vector2(wordAt - ImGui.GetStyle().ItemSpacing.X, end.Y), true);
            draw.AddText(new Vector2(at.X, y), ImGui.GetColorU32(ImGuiCol.TextDisabled), folder);
            draw.AddText(new Vector2(nameAt, y), ImGui.GetColorU32(ImGuiCol.Text), name);
            if (change.State == GitState.Deleted)
            {
                float struck = MathF.Round(middle) + 0.5f;
                draw.AddLine(new Vector2(nameAt, struck), new Vector2(nameAt + ImGui.CalcTextSize(name).X, struck), ImGui.GetColorU32(GitColor(GitState.Deleted)));
            }

            draw.PopClipRect();
            draw.AddText(new Vector2(wordAt, y), ImGui.GetColorU32(GitColor(change.State)), word);
            ImGui.PopID();
        }

        ImGui.EndChild();
    }

    /// <summary>A changed file's right-click menu: Discard Changes, asked first; Show in Explorer; Copy Path.</summary>
    private void GitChangeMenu(VersionControlViewModel git, GitChange change)
    {
        if (!ImGui.BeginPopupContextItem("##menu"))
        {
            return;
        }

        if (Menus.Item("Discard Changes…", Icons.ArrowCounterClockwise))
        {
            IReadOnlyList<string> paths = [change.Path];
            Later(() =>
            {
                _gitDiscard = paths;
                _gitDiscardIn = VersionControlPanel;
            });
        }

        GitPlaced("git:menu:discard");
        string full = Path.Combine(git.Home, change.Path.Replace('/', Path.DirectorySeparatorChar));
        ImGui.BeginDisabled(change.State == GitState.Deleted);
        if (Menus.Item(RevealLabel, Icons.FolderOpen))
        {
            Later(() =>
            {
                // Picked in the Project panel as it is shown where the panel lists it; shown on the disk all the
                // same where it does not, as a game's settings.
                ProjectViewModel project = _editor.Project;
                if (project.ShowFile(full))
                {
                    project.Reveal(project.PickedItems.FirstOrDefault());
                }
                else
                {
                    project.RevealOnDisk(full);
                }
            });
        }

        GitPlaced("git:menu:reveal");
        ImGui.EndDisabled();
        if (Menus.Item("Copy Path", Icons.Copy))
        {
            ImGui.SetClipboardText(full);
        }

        ImGui.EndPopup();
    }

    /// <summary>How tall the description's box is: four lines of text.</summary>
    private static float DescriptionHeight => (ImGui.GetTextLineHeight() * 4f) + (ImGui.GetStyle().FramePadding.Y * 2f);

    /// <summary>The next commit's message, its description, and Commit, saying how many files go to which branch.</summary>
    private void DrawGitCommit(VersionControlViewModel git)
    {
        // The summary and Commit on one line, the description under them, so a short panel keeps
        // the most of its height for the list.
        string label = git.CommitLabel;
        float wide = ImGui.CalcTextSize(label).X + (ImGui.GetStyle().FramePadding.X * 2f);
        string message = git.Message;
        ImGui.SetNextItemWidth(MathF.Max(ImGui.GetFontSize() * 6f, ImGui.GetContentRegionAvail().X - wide - ImGui.GetStyle().ItemSpacing.X));
        if (ImGui.InputTextWithHint("##message", "Summary", ref message, 200))
        {
            git.Message = message;
        }

        GitPlaced("git:message");
        ImGui.SameLine();
        string? why = git.WhyNotCommit;
        ImGui.BeginDisabled(why is not null);
        if (Buttons.Text(label + "##commit"))
        {
            Later(() => git.Commit());
        }

        ImGui.EndDisabled();
        GitPlaced("git:commit");
        if (why is not null && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled | ImGuiHoveredFlags.DelayNormal))
        {
            Tooltips.Show(why);
        }

        string description = git.Description;
        if (ImGui.InputTextMultiline("##description", ref description, 4000, new Vector2(-1f, DescriptionHeight)))
        {
            git.Description = description;
        }

        GitPlaced("git:description");
    }

    /// <summary>
    /// A file's state in Git at the bottom right of its picture in the Project panel, on a disc; and a
    /// folder with a change under it, a dot there.
    /// </summary>
    private void GitMark(ImDrawListPtr draw, ProjectItemViewModel item, Vector2 at, float size)
    {
        VersionControlViewModel git = _editor.VersionControl;
        if (git.Presence != GitPresence.Repository)
        {
            return;
        }

        if (item is FolderViewModel folder)
        {
            if (git.HasChangesUnder(folder.Path))
            {
                float dot = MathF.Max(3.5f, size * 0.17f);
                draw.AddCircleFilled(at, dot + MathF.Max(1.5f, dot * 0.35f), ImGui.GetColorU32(GitInk));
                draw.AddCircleFilled(at, dot, ImGui.GetColorU32(GitColor(GitState.Modified)));
                _gitMarked[folder.Path] = GitState.Modified;
            }

            return;
        }

        if (item is not AssetEntryViewModel || git.StateOf(item.Path) is not { } state)
        {
            return;
        }

        GitBadge(draw, at, size * 0.5f, state);
        _gitMarked[item.Path] = state;
    }

    /// <summary>
    /// The Project panel's Discard Changes, for a changed file or a folder with changes under it - the
    /// files picked with it where it is picked, or everything picked for none - asked about before
    /// anything is taken back.
    /// </summary>
    private void GitDiscardItem(ProjectViewModel project, ProjectItemViewModel? item)
    {
        VersionControlViewModel git = _editor.VersionControl;
        if (git.Presence != GitPresence.Repository)
        {
            return;
        }

        IEnumerable<ProjectItemViewModel> items = item is null || project.PickedItems.Contains(item) ? project.PickedItems : [item];
        IReadOnlyList<string> changed = git.ChangedIn(items.Where(each => each is AssetEntryViewModel or FolderViewModel).Select(each => each.Path));
        if (changed.Count == 0)
        {
            return;
        }

        if (Menus.Item("Discard Changes…", Icons.ArrowCounterClockwise))
        {
            Later(() =>
            {
                _gitDiscard = changed;
                _gitDiscardIn = Project;
            });
        }

        Placed("menu:discard");
    }

    /// <summary>
    /// What Discard Changes asks, in a dialog of the panel it was picked in, as Delete asks: the file,
    /// or how many; that a new one goes to the trash, where there is one; then Discard, or Cancel.
    /// </summary>
    /// <param name="panel">The panel drawing now: the dialog is its own while its Discard Changes asks.</param>
    private void DrawGitDiscardQuestion(string panel)
    {
        if (_gitDiscard is not { } discarding || _gitDiscardIn != panel)
        {
            return;
        }

        if (!BeginGitDialog(DiscardTitle, out bool closed))
        {
            if (closed)
            {
                Later(() => _gitDiscard = null);
            }

            return;
        }

        VersionControlViewModel git = _editor.VersionControl;
        string files = discarding.Count == 1 ? discarding[0] : string.Create(CultureInfo.InvariantCulture, $"{discarding.Count} files");
        ImGui.TextUnformatted($"Discard the changes to {files}?");
        int fresh = discarding.Count(path => git.StateOf(path) is GitState.Added or GitState.Untracked);
        if (fresh > 0)
        {
            ImGui.Spacing();
            Said(fresh == discarding.Count
                ? $"{(fresh == 1 ? "It goes" : "They go")} to the {_editor.Project.TrashName}."
                : $"The new {(fresh == 1 ? "one goes" : "ones go")} to the {_editor.Project.TrashName}.");
        }

        ImGui.Spacing();
        void Place(string key)
        {
            if (panel == Project)
            {
                Placed(key);
            }
            else
            {
                GitPlaced($"git:{key}");
            }
        }

        var button = new Vector2(ImGui.GetFontSize() * 6f, 0f);
        bool yes = Buttons.Text("Discard", button);
        Place("discard:yes");
        yes = yes || ImGui.IsKeyPressed(ImGuiKey.Enter, false) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter, false);

        ImGui.SameLine();
        bool no = Buttons.Text("Cancel", button);
        Place("discard:no");
        no = no || Popups.Escaped() || closed;

        if (yes || no)
        {
            ImGui.CloseCurrentPopup();
            bool sure = yes && !no;
            Later(() =>
            {
                if (sure)
                {
                    git.Discard(discarding);
                }

                _gitDiscard = null;
            });
        }

        ImGui.EndPopup();
    }

    /// <summary>What Project Settings' Version Control offers, in its order: none, then Git.</summary>
    private static readonly string[] VersionControlModes = [ProjectStamp.NoVersionControl, ProjectStamp.Git];

    /// <summary>What a mode is called: <c>git</c> Git, <c>none</c> None, and one this editor does not know by its own name.</summary>
    internal static string VersionControlModeName(string mode) => mode switch
    {
        ProjectStamp.Git => "Git",
        ProjectStamp.NoVersionControl => "None",
        _ => mode,
    };

    /// <summary>
    /// Project Settings' Version Control: what keeps the game's history, <c>"versionControl"</c> in
    /// <c>settings/project.json</c>, picked from a list and written as it is picked.
    /// </summary>
    private void DrawVersionControlSettings(ProjectSettingsViewModel settings, float em)
    {
        VersionControlViewModel git = _editor.VersionControl;
        ImGui.TextUnformatted($"{Icons.GitBranch} {ProjectSettingsViewModel.VersionControlCategory}");
        ImGui.Separator();

        if (git.Home.Length == 0)
        {
            Said("No game is open: the editor's own scene keeps no history.");
            return;
        }

        if (git.Problem is { } problem)
        {
            SaidWrapped(problem, WarningColor);
        }

        ImGui.BeginDisabled(git.Busy);
        SettingsLabel(settings, "Mode", em * 11f);
        if (ImGui.BeginCombo("##version-control-mode", VersionControlModeName(git.Mode)))
        {
            foreach (string mode in VersionControlModes)
            {
                if (Buttons.Selectable(VersionControlModeName(mode), mode == git.Mode))
                {
                    Later(() => git.Use(mode));
                }

                SettingsPlaced($"version-control-mode:{mode}");
            }

            ImGui.EndCombo();
        }

        Tooltips.ForItem("What keeps the game's history, as settings/project.json says: Git, the computer's own, or none, and the editor runs no Git");
        SettingsPlaced("version-control-mode");
        ImGui.EndDisabled();

        DrawLargeFiles(settings, em);
    }
}
