using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App;

/// <summary>
/// The Logs panel: what the editor and the game said, filtered by how serious, and the details of a
/// line picked.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>
    /// What the engine, the editor and the game have said: a Clear, a Collapse, a search, a filter
    /// for each severity, and the lines, newest at the bottom.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Clear and Collapse on the left, the search filling the middle, the three filters on the
    /// right</b>, each filter a toggle with its severity's icon and how many of its kind there are. A filter that is off is drawn flat and gray; its
    /// count still counts, so a hidden error still says it is there.
    /// A line carries the same icon, in front of what it says rather than in a column of its own at
    /// the start of the row: a layout saved before there were icons keeps the first column as wide
    /// as the time and no wider.
    /// </para>
    /// <para>
    /// <b>A layout saved before this panel existed has no place for it.</b> Dear ImGui would float
    /// it - as a window of its own, here - so it is put beside the Project panel instead, where the
    /// default arrangement puts it. <c>FirstUseEver</c> is what makes that apply only to a window
    /// the file says nothing about: one somebody has since moved stays where they moved it.
    /// </para>
    /// <para>
    /// <b>Only the rows on screen are drawn</b>, through the library's list clipper, so ten
    /// thousand lines cost what forty do. And it follows the newest line while it is at the bottom,
    /// and stays put while somebody has scrolled up to read.
    /// </para>
    /// <para>
    /// <b>A click on a line picks it and shows all of it underneath</b>, with a bar between the two
    /// to drag. A click on it again lets go, and so do Escape, the details' own close button and a
    /// click on the list where there is no line; the arrow keys move from line to line. Nothing is shown underneath while nothing is picked, so the list
    /// has the whole panel until somebody asks.
    /// </para>
    /// </remarks>
    private void DrawLogs()
    {
        LogViewModel logs = _editor.Logs;

        if (!IsOpen(Logs))
        {
            return;
        }

        if (_projectDock != 0)
        {
            ImGui.SetNextWindowDockID(_projectDock, ImGuiCond.FirstUseEver);
        }

        if (!BeginPanel(Logs))
        {
            _logsDock = ImGui.GetWindowDockID();
            ImGui.End();
            return;
        }

        _logsDock = ImGui.GetWindowDockID();
        s_logPlaces.Clear();

        if (Buttons.Text("Clear"))
        {
            logs.Clear.Execute(null);
        }

        ImGui.SameLine();
        Toggle("Collapse", logs.Collapse, () => logs.Collapse = !logs.Collapse);
        Tooltips.ForItem(logs.Collapse ? "Show each line said again" : "Show a message said again once, counted");

        // The search takes what the filters leave of the row.
        ImGui.SameLine();
        ImGui.SetNextItemWidth(MathF.Max(ImGui.GetFontSize() * 6f, ImGui.GetContentRegionAvail().X - FiltersWidth(logs) - ImGui.GetStyle().ItemSpacing.X));
        string search = logs.Search;
        ImGui.SetNextItemAllowOverlap();
        if (ImGui.InputTextWithHint("##log-search", $"{Icons.MagnifyingGlass} Search", ref search, 256))
        {
            logs.Search = search;
        }

        Placed(s_logPlaces, "Search");

        // An x at the box's right end while it holds text, which empties it.
        if (logs.Search.Length > 0)
        {
            Vector2 boxMin = ImGui.GetItemRectMin();
            Vector2 boxMax = ImGui.GetItemRectMax();
            var size = new Vector2(boxMax.Y - boxMin.Y);
            Vector2 after = ImGui.GetCursorScreenPos();
            ImGui.SetCursorScreenPos(new Vector2(boxMax.X - size.X, boxMin.Y));
            ImGui.PushStyleColor(ImGuiCol.Button, Vector4.Zero);
            if (IconButton("clear-search", Icons.X, size))
            {
                logs.Search = string.Empty;
            }

            ImGui.PopStyleColor();
            Tooltips.ForItem("Clear the search");
            Placed(s_logPlaces, "Clear search");
            ImGui.SetCursorScreenPos(after);
        }
        ImGui.SameLine();
        Filters(logs);
        ImGui.Separator();

        if (logs.Dropped > 0)
        {
            Dim($"{logs.Dropped:N0} older lines are not shown: the panel keeps the newest {LogViewModel.Capacity:N0}.");
        }

        if (logs.Shown.Count == 0)
        {
            Dim(logs.Count == 0 ? "Nothing has been logged." : $"All {logs.Count:N0} lines are hidden by the filters.");
            ImGui.End();
            return;
        }

        LogKeys(logs);

        // What is picked as the frame starts is what it is laid out for. A click further down
        // changes it, and the next frame lays that out -- one frame late, rather than details
        // squeezed in under a list that has already taken the whole panel.
        LogLineViewModel? picked = logs.Selected;
        bool reveal = picked is not null && !ReferenceEquals(picked, _logsPicked);
        _logsPicked = picked;

        float room = ImGui.GetContentRegionAvail().Y;
        float bottom = ImGui.GetCursorScreenPos().Y + room;
        float shared = room - SplitterHeight - (2f * ImGui.GetStyle().ItemSpacing.Y);
        float list = 0f;

        if (picked is not null)
        {
            // Neither side is ever squeezed to nothing, whatever the share: two rows' worth each,
            // or half of what there is when there is not even that.
            float least = MathF.Min(ImGui.GetFrameHeightWithSpacing() * 2f, shared / 2f);
            float details = Math.Clamp(MathF.Round(shared * _detailsShare), least, shared - least);
            list = MathF.Max(1f, shared - details);
        }

        DrawLogLines(logs, list, reveal ? logs.SelectedIndex : -1);

        if (picked is not null)
        {
            DrawLogDetails(logs, picked, bottom, shared);
        }

        ImGui.End();
    }

    /// <summary>
    /// The keys the Logs panel answers while it has the keyboard: the arrows move from line to
    /// line, Escape lets go of the picked one, and Control+C copies it - unless the message has the
    /// keys, and copies what is picked of it instead.
    /// </summary>
    /// <remarks>
    /// Escape is what lets go of a selection in most lists, and letting go is what somebody asked to
    /// be able to do. Only while the panel or something in it was clicked last, so an arrow meant for
    /// anything else is left alone.
    /// </remarks>
    private void LogKeys(LogViewModel logs)
    {
        if (!ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows) || ImGui.GetIO().WantTextInput)
        {
            return;
        }

        if (ImGui.IsKeyPressed(ImGuiKey.UpArrow))
        {
            logs.Step(-1);
        }

        if (ImGui.IsKeyPressed(ImGuiKey.DownArrow))
        {
            logs.Step(1);
        }

        if (Popups.Escaped())
        {
            logs.Deselect();
        }

        // Control+C copies the line picked.
        if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.C) && !(LogText.HasKeyboard && LogText.HasSelection)
            && logs.Copied is { } text)
        {
            ImGui.SetClipboardText(text);
        }
    }

    /// <summary>The lines themselves: a row for each, of which only the ones on screen are drawn.</summary>
    /// <param name="height">How tall the list is, or zero for all the height there is.</param>
    /// <param name="reveal">A row to scroll to, if it is not on screen, or -1.</param>
    private unsafe void DrawLogLines(LogViewModel logs, float height, int reveal)
    {
        const ImGuiTableFlags lines =
            ImGuiTableFlags.ScrollY | ImGuiTableFlags.RowBg | ImGuiTableFlags.Resizable |
            ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.SizingFixedFit;

        if (!ImGui.BeginTable("##lines", 3, lines, new Vector2(0f, height)))
        {
            return;
        }

        ImGui.TableSetupColumn("Time", ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn("Source", ImGuiTableColumnFlags.WidthFixed, 170f);
        ImGui.TableSetupColumn("Message", ImGuiTableColumnFlags.WidthStretch);

        ImGuiListClipperPtr clipper = new(ImGuiNative.ImGuiListClipper_ImGuiListClipper());
        clipper.Begin(logs.Shown.Count);

        // The clipper draws what is on screen; a row being scrolled to is drawn wherever it is,
        // which is what lets it be found and scrolled to.
        if (reveal >= 0)
        {
            clipper.IncludeItemByIndex(reveal);
        }

        while (clipper.Step())
        {
            for (int row = clipper.DisplayStart; row < clipper.DisplayEnd; row++)
            {
                DrawLogLine(logs, logs.Shown[row], row == reveal);
            }
        }

        clipper.End();
        clipper.Destroy();

        // A click on the list below its last line, or anywhere no line is, lets go -- as a click
        // on the empty part of a folder does in a file browser.
        if (ImGui.IsWindowHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Left) && !ImGui.IsAnyItemHovered())
        {
            logs.Deselect();
        }

        // At the bottom before this frame's lines were added, so it goes to the new bottom -- unless
        // a line was picked, which is what is looked at instead.
        if (reveal < 0 && ImGui.GetScrollY() >= ImGui.GetScrollMaxY())
        {
            ImGui.SetScrollHereY(1f);
        }

        ImGui.EndTable();
    }

    /// <summary>What a filter's button says: its icon and how many there are, its name its identity.</summary>
    /// <remarks>The count is part of the label and not of its identity, or the button would be a new one every time something was said.</remarks>
    private static string FilterLabel(LogViewModel logs, LogSeverity severity, string name) => $"{IconOf(severity)} {logs.CountOf(severity):N0}###{name}";

    /// <summary>How wide the three filters are together, with the room between them.</summary>
    private static float FiltersWidth(LogViewModel logs)
    {
        ImGuiStylePtr style = ImGui.GetStyle();
        float total = style.ItemSpacing.X * (Severities.Length - 1);
        foreach ((LogSeverity severity, string name) in Severities)
        {
            total += ImGui.CalcTextSize(FilterLabel(logs, severity, name), true).X + (style.FramePadding.X * 2f);
        }

        return total;
    }

    /// <summary>A button that is on or off, drawn as the filters are: flat and gray while off.</summary>
    private void Toggle(string label, bool on, Action flip)
    {
        ImGui.PushStyleColor(ImGuiCol.Button, on ? ImGui.GetColorU32(ImGuiCol.Button) : 0u);
        ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetColorU32(on ? ImGuiCol.Text : ImGuiCol.TextDisabled));
        if (Buttons.Text(label))
        {
            flip();
            Layout.Changed();
        }

        ImGui.PopStyleColor(2);
        Placed(s_logPlaces, label);
    }

    /// <summary>The three filters, at the right-hand end of the line they are on.</summary>
    private void Filters(LogViewModel logs)
    {
        string[] labels = [.. Severities.Select(each => FilterLabel(logs, each.Severity, each.Name))];
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, ImGui.GetContentRegionAvail().X - FiltersWidth(logs)));

        for (int at = 0; at < Severities.Length; at++)
        {
            (LogSeverity severity, string name) = Severities[at];
            bool shown = logs.Shows(severity);

            if (at > 0)
            {
                ImGui.SameLine();
            }

            ImGui.PushStyleColor(ImGuiCol.Button, shown ? ImGui.GetColorU32(ImGuiCol.Button) : 0u);
            ImGui.PushStyleColor(ImGuiCol.Text, shown ? ColorOf(severity) : ImGui.GetColorU32(ImGuiCol.TextDisabled));

            if (Buttons.Text(labels[at]))
            {
                logs.Show(severity, !shown);
                Layout.Changed();
            }

            ImGui.PopStyleColor(2);
            Tooltips.ForItem(shown ? $"Hide {name.ToLowerInvariant()} lines" : $"Show {name.ToLowerInvariant()} lines");
        }
    }

    /// <summary>
    /// One line of the log: when, who, and the first line of what, in its severity's color and
    /// after its icon.
    /// </summary>
    /// <param name="reveal">Whether to scroll the list to this line, if it is not all on screen.</param>
    /// <remarks>
    /// <para>
    /// The row is one selectable across all three columns, labeled with the time, and what the
    /// other columns say is written over it: a click anywhere along the line picks it.
    /// </para>
    /// <para>
    /// No tooltip. There was one, with as much of the message as a tooltip holds, before a line
    /// could be picked; the details show all of it now, and a tooltip this near the bottom of the
    /// window hung below it and was given a window of its own each time it appeared.
    /// </para>
    /// </remarks>
    private static void DrawLogLine(LogViewModel logs, LogLineViewModel line, bool reveal)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();

        // Identified by the line rather than the row, so the pick stays on the line as rows scroll.
        ImGui.PushID(unchecked((int)line.Entry.Sequence));
        ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetColorU32(ImGuiCol.TextDisabled));

        // A double click opens the file the line names at its line, the game's first, and keeps it picked:
        // the library says it on the second press and leaves out the release after it, so it never
        // reads as a click that lets go.
        if (Buttons.Selectable(line.Time, ReferenceEquals(logs.Selected, line), ImGuiSelectableFlags.SpanAllColumns | ImGuiSelectableFlags.AllowDoubleClick))
        {
            if (ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
            {
                logs.Selected = line;
                logs.Open(line);
            }
            else
            {
                logs.Click(line);
            }
        }

        ImGui.PopStyleColor();
        Placed(s_logPlaces, $"line {line.Entry.Sequence}");
        LogLineMenu(logs, line);
        ImGui.PopID();

        if (reveal)
        {
            Reveal();
        }

        ImGui.TableNextColumn();
        Dim(line.Source);

        ImGui.TableNextColumn();
        ImGui.PushStyleColor(ImGuiCol.Text, ColorOf(line.Severity));
        ImGui.TextUnformatted(IconOf(line.Severity));
        ImGui.SameLine();
        ImGui.TextUnformatted(line.Headline);
        ImGui.PopStyleColor();

        if (line.MoreLines > 0)
        {
            ImGui.SameLine();
            Dim(line.More);
        }

        // Collapsed, how many times it was said, at the right-hand end of the row.
        if (logs.Repeats(line) is > 1 and int repeats)
        {
            string count = repeats.ToString("N0", System.Globalization.CultureInfo.CurrentCulture);
            ImGui.SameLine();
            float width = ImGui.CalcTextSize(count).X + (ImGui.GetStyle().FramePadding.X * 2f);
            ImGui.SetCursorPosX(MathF.Max(ImGui.GetCursorPosX(), ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - width));
            Vector2 at = ImGui.GetCursorScreenPos();
            var size = new Vector2(width, ImGui.GetTextLineHeight());
            ImGui.GetWindowDrawList().AddRectFilled(at, at + size, ImGui.GetColorU32(ImGuiCol.FrameBg), size.Y / 2f);
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ImGui.GetStyle().FramePadding.X);
            ImGui.TextUnformatted(count);
            s_logPlaces[$"count {line.Entry.Sequence}"] = (at, at + size);
        }
    }

    /// <summary>
    /// What a right-click on a line offers: Copy, of the whole of it. The line is picked first, so
    /// what is copied is the line the details show.
    /// </summary>
    private static void LogLineMenu(LogViewModel logs, LogLineViewModel line)
    {
        if (ImGui.IsItemClicked(ImGuiMouseButton.Right) && !ReferenceEquals(logs.Selected, line))
        {
            logs.Selected = line;
        }

        if (!ImGui.BeginPopupContextItem("##line-menu"))
        {
            return;
        }

        if (Menus.Item("Copy", Icons.Copy, OperatingSystem.IsMacOS() ? "Cmd+C" : "Ctrl+C") && logs.Copied is { } text)
        {
            ImGui.SetClipboardText(text);
        }

        Placed(s_logPlaces, "Copy");
        ImGui.EndPopup();
    }

    /// <summary>
    /// Scrolls the window the last item is in just far enough to have all of it on screen: to its
    /// top if it is above, to its bottom if it is below, and not at all if it is already there.
    /// </summary>
    private static void Reveal()
    {
        float top = ImGui.GetItemRectMin().Y;
        float bottom = ImGui.GetItemRectMax().Y;
        float from = ImGui.GetWindowPos().Y;
        float to = from + ImGui.GetWindowHeight();

        if (top < from)
        {
            ImGui.SetScrollHereY(0f);
        }
        else if (bottom > to)
        {
            ImGui.SetScrollHereY(1f);
        }
    }

    /// <summary>
    /// Underneath the lines: a bar to drag, and all of the picked line - what it is, who said it,
    /// when to the millisecond, and every line of what it said.
    /// </summary>
    /// <param name="bottom">Where the panel's contents end, on the screen.</param>
    /// <param name="shared">What the lines and the details have between them, in height.</param>
    /// <remarks>
    /// <para>
    /// <b>The list above, the whole message below</b>, and the bar between them dragged to share
    /// the panel differently - which is kept with the layout. The header of the details stays put
    /// while the message under it scrolls, so the close button is where it was however long a
    /// stack trace is.
    /// </para>
    /// <para>
    /// <b>Copied whole, or the part picked out of it.</b> The message is picked out with the mouse,
    /// and Control+C or a right-click on it copies what is picked; see <see cref="SelectableText"/>.
    /// The button beside the close button copies all of it, and so do a right-click on the line,
    /// and Control+C while nothing of the message has the keys.
    /// </para>
    /// </remarks>
    private void DrawLogDetails(LogViewModel logs, LogLineViewModel line, float bottom, float shared)
    {
        ImGui.InvisibleButton("##split", new Vector2(ImGui.GetContentRegionAvail().X, SplitterHeight));

        bool hovered = ImGui.IsItemHovered();
        bool dragging = ImGui.IsItemActive();

        if (hovered || dragging)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeNS);
        }

        if (dragging && shared > 0f)
        {
            // From where the pointer is rather than how far it moved, so a drag past either limit
            // and back finds the bar where the pointer is.
            DetailsShare = (bottom - ImGui.GetIO().MousePos.Y - (SplitterHeight / 2f)) / shared;
        }

        if (ImGui.IsItemDeactivated())
        {
            Layout.Changed();
        }

        Vector2 min = ImGui.GetItemRectMin();
        Vector2 max = ImGui.GetItemRectMax();
        float middle = MathF.Floor((min.Y + max.Y) / 2f) + 0.5f;
        ImGuiCol color = dragging ? ImGuiCol.SeparatorActive : hovered ? ImGuiCol.SeparatorHovered : ImGuiCol.Separator;
        ImGui.GetWindowDrawList().AddLine(new Vector2(min.X, middle), new Vector2(max.X, middle), ImGui.GetColorU32(color), 1f);

        if (ImGui.BeginChild("##details", Vector2.Zero))
        {
            float right = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
            float close = ImGui.GetFrameHeight();

            ImGui.AlignTextToFramePadding();
            ImGui.PushStyleColor(ImGuiCol.Text, ColorOf(line.Severity));
            ImGui.TextUnformatted($"{IconOf(line.Severity)} {NameOf(line.Severity)}");
            ImGui.PopStyleColor();
            ImGui.SameLine();
            Dim(line.Source);
            ImGui.SameLine();
            Dim(line.Stamp);

            // Copy, then close.
            float spacing = ImGui.GetStyle().ItemSpacing.X;
            ImGui.SameLine(MathF.Max(ImGui.GetCursorPosX(), right - (close * 2f) - spacing));

            if (IconButton("copy-all", Icons.Copy, new Vector2(close, close)) && logs.Copied is { } text)
            {
                ImGui.SetClipboardText(text);
            }

            Placed(s_logPlaces, "Copy all");
            Tooltips.ForItem(OperatingSystem.IsMacOS() ? "Copy all of it (Cmd+C)" : "Copy all of it (Ctrl+C)");
            ImGui.SameLine();

            if (IconButton("close", Icons.X, new Vector2(close, close)))
            {
                logs.Deselect();
            }

            Placed(s_logPlaces, "Close");

            // The files it names, each a link that opens it at its line, the game's first.
            IReadOnlyList<LogLocation> locations = logs.LocationsOf(line);
            for (int at = 0; at < locations.Count; at++)
            {
                LogLocation location = locations[at];
                float wide = ImGui.CalcTextSize(location.Shown).X;
                if (at > 0 && ImGui.GetItemRectMax().X + ImGui.GetStyle().ItemSpacing.X + wide < ImGui.GetWindowPos().X + right)
                {
                    ImGui.SameLine();
                }

                if (ImGui.TextLink(location.Shown))
                {
                    logs.Open(location);
                }

                Tooltips.ForItem(location.Path);
                Placed(s_logPlaces, $"location {at}");
            }

            ImGui.Separator();

            if (ImGui.BeginChild("##message", Vector2.Zero))
            {
                LogText.Draw("##text", line.Message);
            }

            ImGui.EndChild();
        }

        ImGui.EndChild();
    }

    /// <summary>What a severity is drawn as: Phosphor's info, warning and x-circle.</summary>
    private static string IconOf(LogSeverity severity) => severity switch
    {
        LogSeverity.Warning => Icons.Warning,
        LogSeverity.Error => Icons.XCircle,
        _ => Icons.Info,
    };

    /// <summary>What a severity is called, as its filter's tooltip and a line's details call it.</summary>
    private static string NameOf(LogSeverity severity)
    {
        foreach ((LogSeverity known, string name) in Severities)
        {
            if (known == severity)
            {
                return name;
            }
        }

        return severity.ToString();
    }

    /// <summary>What a severity is written in.</summary>
    private static uint ColorOf(LogSeverity severity) => severity switch
    {
        LogSeverity.Warning => ImGui.GetColorU32(WarningColor),
        LogSeverity.Error => ImGui.GetColorU32(ErrorColor),
        _ => ImGui.GetColorU32(ImGuiCol.Text),
    };

    /// <summary>
    /// Text in the dimmed color, taken as it is.
    /// </summary>
    /// <remarks>
    /// Not <c>TextDisabled</c>, which treats its argument as a format string: a log line is
    /// whatever somebody wrote, and "100%" in one would be read as the start of a directive.
    /// </remarks>
    private static void Dim(string text)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetColorU32(ImGuiCol.TextDisabled));
        ImGui.TextUnformatted(text);
        ImGui.PopStyleColor();
    }

    /// <summary>Text drawn as <see cref="Dim"/> draws it, wrapped where the window ends.</summary>
    private static void DimWrapped(string text)
    {
        ImGui.PushTextWrapPos(0f);
        Dim(text);
        ImGui.PopTextWrapPos();
    }
}
