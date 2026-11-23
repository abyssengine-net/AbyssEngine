using System.Numerics;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using ImGuiNET;

namespace Abyss.Editor.App;

/// <summary>The report offered as the editor opens after a session that never ended.</summary>
internal sealed partial class Panels
{
    /// <summary>What the crash report's window is known as.</summary>
    internal const string CrashReportTitle = "Crash Report###crash-report";

    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _crashPlaces = new(StringComparer.Ordinal);

    // The frames the log has been scrolled to its end for since the window opened: its child has no
    // size the first, so the second does it too.
    private int _crashScrolled;

    /// <summary>Whether the last frame drew the crash report; see <see cref="DrawCrashReport"/>.</summary>
    internal bool CrashReportShown { get; private set; }

    /// <summary>
    /// Where a part of the crash report was during the last frame drawn, or null if it was not: <c>note</c>,
    /// <c>log</c>, <c>show-log</c>, <c>dont-send</c>, <c>send</c> and <c>close</c>.
    /// </summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfCrashReport(string key) =>
        _crashPlaces.TryGetValue(key, out (Vector2, Vector2) place) ? place : null;

    /// <summary>
    /// The report of the editor's last session, which never ended: what it is, then everything that is sent — the
    /// facts, a note to type, the log at its end — and Show Log File, Don't Send and Send Report; Close once sent.
    /// See <see cref="CrashReportViewModel"/>.
    /// </summary>
    /// <remarks>
    /// In the main window, centered and opaque, as Help ▸ About is. Escape is Don't Send, but not while the note is
    /// typed in, where it leaves the note.
    /// </remarks>
    private unsafe void DrawCrashReport()
    {
        CrashReportViewModel report = _editor.CrashReport;
        if (!report.IsOpen)
        {
            _crashScrolled = 0;
            return;
        }

        if (Waits())
        {
            return;
        }

        if (!ImGui.IsPopupOpen(CrashReportTitle))
        {
            ImGui.OpenPopup(CrashReportTitle);
        }

        ImGuiViewportPtr viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowViewport(viewport.ID);
        ImGui.SetNextWindowPos(viewport.GetCenter(), ImGuiCond.Appearing, new Vector2(0.5f, 0.5f));
        ImGui.SetNextWindowBgAlpha(1f);

        bool begun;
        fixed (byte* title = System.Text.Encoding.UTF8.GetBytes($"{Icons.Warning} {CrashReportTitle}\0"))
        {
            begun = ImGuiNative.igBeginPopupModal(title, null, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings) != 0;
        }

        if (!begun)
        {
            return;
        }

        CrashReportShown = true;
        _crashPlaces.Clear();
        float em = ImGui.GetFontSize();
        float width = em * 40f;

        ImGui.TextUnformatted(report.Froze ? "The editor stopped responding the last time it ran." : "The editor closed unexpectedly the last time it ran.");
        ImGui.Spacing();

        if (ImGui.BeginTable("##crash-facts", 2, ImGuiTableFlags.None, new Vector2(width, 0f)))
        {
            ImGui.TableSetupColumn("name", ImGuiTableColumnFlags.WidthFixed, em * 6f);
            ImGui.TableSetupColumn("value", ImGuiTableColumnFlags.WidthStretch);
            foreach ((string name, string value) in report.Facts)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                Said(name);
                ImGui.TableNextColumn();
                ImGui.PushTextWrapPos(0f);
                ImGui.TextUnformatted(value);
                ImGui.PopTextWrapPos();
            }

            ImGui.EndTable();
        }

        bool settled = report.State is CrashReportState.Sending or CrashReportState.Sent;
        ImGui.Spacing();
        Said("What you were doing");
        ImGui.BeginDisabled(settled);
        string note = report.Note;

        // The limit is in bytes, the note's in characters, which the view model keeps it to.
        if (ImGui.InputTextMultiline("##crash-note", ref note, (uint)CrashReportViewModel.NoteLimit * 4, new Vector2(width, em * 7f)))
        {
            report.Note = note;
        }

        bool typing = ImGui.IsItemActive();
        Placed(_crashPlaces, "note");
        ImGui.EndDisabled();

        ImGui.Spacing();
        Said("Log");
        if (ImGui.BeginChild("##crash-log", new Vector2(width, em * 11f), ImGuiChildFlags.Borders, ImGuiWindowFlags.HorizontalScrollbar))
        {
            IReadOnlyList<string> lines = report.Lines;
            ImGuiListClipperPtr clipper = new(ImGuiNative.ImGuiListClipper_ImGuiListClipper());
            clipper.Begin(lines.Count);
            while (clipper.Step())
            {
                for (int row = clipper.DisplayStart; row < clipper.DisplayEnd; row++)
                {
                    ImGui.TextUnformatted(lines[row]);
                }
            }

            clipper.End();
            clipper.Destroy();

            // At its end as it opens, where what went wrong is.
            if (_crashScrolled < 2)
            {
                ImGui.SetScrollHereY(1f);
                _crashScrolled++;
            }
        }

        ImGui.EndChild();
        Placed(_crashPlaces, "log");

        if (report is { State: CrashReportState.Failed, Problem: { } problem })
        {
            ImGui.Spacing();
            ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + width);
            SaidWrapped(problem, WarningColor);
            ImGui.PopTextWrapPos();
        }

        ImGui.Separator();
        if (Buttons.Text($"{Icons.FolderOpen} Show Log File"))
        {
            report.ShowLog();
        }

        Placed(_crashPlaces, "show-log");

        var button = new Vector2(em * 7f, 0f);
        float spacing = ImGui.GetStyle().ItemSpacing.X;
        bool closing = false;
        if (report.State is CrashReportState.Sent)
        {
            ImGui.SameLine(ImGui.GetCursorStartPos().X + width - button.X - ImGui.CalcTextSize("Sent").X - (em * 2f));
            Said($"{Icons.Check} Sent");
            ImGui.SameLine(ImGui.GetCursorStartPos().X + width - button.X);
            ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetColorU32(ImGuiCol.ButtonActive));
            closing = Buttons.Text("Close", button);
            ImGui.PopStyleColor();
            Placed(_crashPlaces, "close");
        }
        else
        {
            ImGui.SameLine(ImGui.GetCursorStartPos().X + width - (button.X * 2f) - spacing);
            closing = Buttons.Text("Don't Send", button);
            Placed(_crashPlaces, "dont-send");
            ImGui.SameLine();
            ImGui.BeginDisabled(report.State is CrashReportState.Sending);
            ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetColorU32(ImGuiCol.ButtonActive));
            if (Buttons.Text(report.State is CrashReportState.Sending ? "Sending…" : "Send Report", button))
            {
                report.Send();
            }

            ImGui.PopStyleColor();
            ImGui.EndDisabled();
            Placed(_crashPlaces, "send");
        }

        closing |= !typing && ImGui.IsKeyPressed(ImGuiKey.Escape, false);
        if (closing)
        {
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();

        if (closing)
        {
            report.Close();
        }
    }
}
