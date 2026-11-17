using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using ImGuiNET;

namespace Abyss.Editor.App;

/// <summary>Project Settings' Add-ons: the content address a built game downloads its add-ons from, and whether it reads the list there as it starts.</summary>
internal sealed partial class Panels
{
    /// <summary>The content address being typed, kept as its box is let go of; null while none is.</summary>
    private string? _addOnAddressDraft;

    private void DrawAddOnSettings(float em)
    {
        AddOnSettingsViewModel addOns = _editor.AddOnSettings;
        ImGui.TextUnformatted($"{Icons.PuzzlePiece} {ProjectSettingsViewModel.AddOnsCategory}");
        ImGui.Separator();

        if (!addOns.HasGame)
        {
            Said("No game is open: the editor's own scene has no add-ons of a game's.");
            return;
        }

        if (addOns.Problem is { } problem)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, WarningColor);
            SaidWrapped(problem);
            ImGui.PopStyleColor();
        }

        ImGui.BeginDisabled(addOns.WhyNot is not null);
        float label = em * 10f;

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Content Address");
        Tooltips.ForItem($"Where a built game downloads its add-ons from, {Abyss.Core.AddOnSettings.PlatformToken} in it the folder of the platform's build: upload builds/win64-addons to the address Windows reads, as it is. Empty, a game downloads nothing, and attaches only the add-ons on the computer");
        ImGui.SameLine(label);
        string shown = _addOnAddressDraft ?? addOns.Address;
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
        if (ImGui.InputTextWithHint("##addons-address", "https://cdn.example.com/game/{platform}/", ref shown, 512))
        {
            _addOnAddressDraft = shown;
        }

        if (ImGui.IsItemDeactivatedAfterEdit() && _addOnAddressDraft is { } typed)
        {
            Later(() => addOns.SetAddress(typed));
        }

        if (!ImGui.IsItemActive())
        {
            _addOnAddressDraft = null;
        }

        SettingsPlaced("addons-address");
        if (addOns.AddressFor(GamePlatform.Host.Folder) is { } read)
        {
            Tooltips.ForItem($"{GamePlatform.Host.Name} reads it as {read}");
        }

        if (addOns.AddressProblem is { } wrong)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, WarningColor);
            SaidWrapped($"A built game downloads no add-on: {wrong}.");
            ImGui.PopStyleColor();
        }

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("File Names");
        Tooltips.ForItem($"How add-ons are hosted. With their hash, each build of an add-on has a name of its own, levels_3f9a1c2bd4e5f607.abypack, and each version of the game reads a list of its own, {Abyss.Core.AddOnList.FileFor(addOns.Version)}, named by Player's Version: a host's cache never gives an old add-on for a new one, every version's lists and add-ons are kept in one place, and an older list put back names its own. Plain, each is levels.abypack, and every version reads {Abyss.Core.AddOnList.FileName}. On the player's computer an add-on keeps its plain name either way");
        ImGui.SameLine(label);
        string[] names = [$"With Hash, {Abyss.Core.AddOnList.FileFor(addOns.Version)}", $"Plain, {Abyss.Core.AddOnList.FileName}"];
        int named = addOns.HashedNames ? 0 : 1;
        ImGui.SetNextItemWidth(MathF.Min(ImGui.GetContentRegionAvail().X, em * 16f));
        if (ImGui.Combo("##addons-names", ref named, names, names.Length))
        {
            bool hashed = named == 0;
            Later(() => addOns.SetHashedNames(hashed));
        }

        SettingsPlaced("addons-names");

        bool check = addOns.CheckOnStart;
        if (ImGui.Checkbox("Check on Start", ref check))
        {
            Later(() => addOns.SetCheckOnStart(check));
        }

        SettingsPlaced("addons-check");
        Tooltips.ForItem("A built game reads the list at the address in the background as it starts, which may name an add-on made after it shipped or a newer build of one; else only when its code asks");
        ImGui.EndDisabled();

        // How they are tried on this computer, kept in the project's cache, not the game's settings.
        ImGui.Spacing();
        ImGui.SeparatorText("Test Server");
        bool serve = addOns.Serve;
        if (ImGui.Checkbox("Serve Add-ons", ref serve))
        {
            Later(() => addOns.SetServe(serve));
        }

        SettingsPlaced("addons-serve");
        Tooltips.ForItem($"Serve the game's builds folder on this computer as a host serves it, and have Build And Run start the game downloading its add-ons from there, builds/{GamePlatform.Host.Folder}-addons as it is, before anything is uploaded. A build keeps the Content Address, so a shipped game never downloads from this computer. Kept on this computer only");
        if (addOns.Serve && addOns.Server.Address is { } served)
        {
            ImGui.SameLine(label);
            Said(served.ToString());
            SettingsPlaced("addons-served");
        }

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Speed");
        Tooltips.ForItem("How fast the Test Server sends an add-on, and Play downloads one with the Game panel's Add-ons at To Download, as a slow connection would, to watch a download's progress. A web build's own files are sent at once");
        ImGui.SameLine(label);
        IReadOnlyList<long> speeds = AddOnSettingsViewModel.Speeds;
        int speed = Math.Max(0, speeds.ToList().IndexOf(addOns.Speed));
        string[] speedNames = [.. speeds.Select(SpeedName)];
        ImGui.SetNextItemWidth(MathF.Min(ImGui.GetContentRegionAvail().X, em * 10f));
        if (ImGui.Combo("##addons-speed", ref speed, speedNames, speedNames.Length))
        {
            long picked = speeds[speed];
            Later(() => addOns.SetSpeed(picked));
        }

        SettingsPlaced("addons-speed");
    }

    /// <summary>A speed of the Test Server's, as its list says it: Unlimited, or 4 MB/s.</summary>
    private static string SpeedName(long bytesPerSecond) => bytesPerSecond == 0 ? "Unlimited" : $"{bytesPerSecond >> 20} MB/s";
}
