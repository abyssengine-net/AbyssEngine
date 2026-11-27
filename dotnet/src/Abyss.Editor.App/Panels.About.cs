using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using Abyss.Native;
using ImGuiNET;

namespace Abyss.Editor.App;

/// <summary>Help ▸ About.</summary>
internal sealed partial class Panels
{
    /// <summary>What the About window is known as.</summary>
    internal const string AboutTitle = "About###about";

    /// <summary>The paint texture the About window's logo is drawn from: after the store's icons.</summary>
    internal const uint AboutTexture = StoreIconTextures + StoreIconSlots;

    /// <summary>How long Copy Version Info says it copied, in seconds.</summary>
    private const double CopiedFor = 1.5;

    /// <summary>The violet of the logo's eye, its ring drawn in.</summary>
    private static readonly Vector4 LogoRing = new(0.435f, 0.416f, 0.902f, 0.55f);

    /// <summary>The color a link is drawn in: the accent the tabs are overlined with.</summary>
    private static readonly Vector4 LinkColor = new(0.48f, 0.73f, 1f, 1f);

    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _aboutPlaces = new(StringComparer.Ordinal);
    private bool _aboutLogo;
    private bool _aboutWasOpen;
    private double _aboutCopied = double.NegativeInfinity;

    /// <summary>Whether the last frame drew the About window; see <see cref="DrawAbout"/>.</summary>
    internal bool AboutShown { get; private set; }

    /// <summary>
    /// Where a part of the About window was during the last frame drawn, or null if it was not:
    /// <c>website</c>, <c>tab:Version</c>, <c>tab:ThirdParty</c>, <c>tab:License</c>,
    /// <c>component:</c> and a name, <c>copy</c> and <c>close</c>.
    /// </summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfAbout(string key) =>
        _aboutPlaces.TryGetValue(key, out (Vector2, Vector2) place) ? place : null;

    /// <summary>
    /// Help ▸ About: the logo with the splash's violet ring, the engine's name, the editor's version
    /// and the copyright, the website, and three tabs — Version, Third-Party and License — over Copy
    /// Version Info and Close. See <see cref="AboutViewModel"/>.
    /// </summary>
    /// <remarks>
    /// In the main window, centered, as the editor's other questions are, opaque where the theme's
    /// popups are not quite, with no close button of its own: Close, Enter and Escape take it away. It
    /// opens on its Version tab each time.
    /// </remarks>
    private unsafe void DrawAbout()
    {
        AboutViewModel about = _editor.About;
        if (!about.IsOpen)
        {
            _aboutWasOpen = false;
            return;
        }

        if (Waits())
        {
            return;
        }

        bool opening = !_aboutWasOpen;
        _aboutWasOpen = true;
        if (!ImGui.IsPopupOpen(AboutTitle))
        {
            ImGui.OpenPopup(AboutTitle);
        }

        ImGuiViewportPtr viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowViewport(viewport.ID);
        ImGui.SetNextWindowPos(viewport.GetCenter(), ImGuiCond.Appearing, new Vector2(0.5f, 0.5f));

        // Opaque, where the theme's popups let a little of what is under them through.
        ImGui.SetNextWindowBgAlpha(1f);

        bool begun;
        fixed (byte* title = System.Text.Encoding.UTF8.GetBytes($"{Icons.Info} {AboutTitle}\0"))
        {
            begun = ImGuiNative.igBeginPopupModal(title, null, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings) != 0;
        }

        if (!begun)
        {
            return;
        }

        AboutShown = true;
        _aboutPlaces.Clear();
        float em = ImGui.GetFontSize();
        float width = em * 34f;

        AboutHead(about, em);

        // The three tabs, over a pane of one height whichever is shown.
        ImGui.Spacing();
        if (ImGui.BeginTabBar("##about-tabs"))
        {
            foreach ((AboutTab tab, string name) in (ReadOnlySpan<(AboutTab, string)>)[(AboutTab.Version, "Version"), (AboutTab.ThirdParty, "Third-Party"), (AboutTab.License, "License")])
            {
                ImGuiTabItemFlags flags = opening && tab == about.Tab ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
                // Natively, which takes no close button where the wrapper's overload with flags has one.
                bool shown;
                fixed (byte* label = System.Text.Encoding.UTF8.GetBytes(name + "\0"))
                {
                    shown = ImGuiNative.igBeginTabItem(label, null, flags) != 0;
                }

                Placed(_aboutPlaces, $"tab:{tab}");
                if (!shown)
                {
                    continue;
                }

                if (!opening)
                {
                    about.Tab = tab;
                }

                if (ImGui.BeginChild("##about-pane", new Vector2(width, em * 13f), ImGuiChildFlags.Borders))
                {
                    switch (tab)
                    {
                        case AboutTab.Version:
                            AboutVersion(about);
                            break;
                        case AboutTab.ThirdParty:
                            AboutThirdParty(about);
                            break;
                        default:
                            AboutLicense();
                            break;
                    }
                }

                ImGui.EndChild();
                ImGui.EndTabItem();
            }

            ImGui.EndTabBar();
        }

        ImGui.Separator();

        // Copy Version Info on the left, saying so a moment once it has; Close on the right, lit.
        bool copied = ImGui.GetTime() - _aboutCopied < CopiedFor;
        if (Buttons.Text(copied ? $"{Icons.Check} Copied" : "Copy Version Info", new Vector2(em * 9f, 0f)))
        {
            ImGui.SetClipboardText(about.VersionInfo);
            _aboutCopied = ImGui.GetTime();
        }

        Placed(_aboutPlaces, "copy");

        var close = new Vector2(em * 6f, 0f);
        ImGui.SameLine(ImGui.GetCursorStartPos().X + width - close.X);
        ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetColorU32(ImGuiCol.ButtonActive));
        bool closing = Buttons.Text("Close", close);
        ImGui.PopStyleColor();
        Placed(_aboutPlaces, "close");

        closing |= ImGui.IsKeyPressed(ImGuiKey.Escape, false) || ImGui.IsKeyPressed(ImGuiKey.Enter, false) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter, false);
        if (closing)
        {
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();

        if (closing)
        {
            about.Close();
        }
    }

    /// <summary>The logo with its ring, and beside it the engine's name, the editor's version and the copyright, and the website.</summary>
    private void AboutHead(AboutViewModel about, float em)
    {
        float side = MathF.Round(em * 4.8f);
        Vector2 at = ImGui.GetCursorScreenPos();
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        Vector2 middle = at + new Vector2(side / 2f);

        if (AboutLogo())
        {
            draw.AddImage((IntPtr)AboutTexture, at, at + new Vector2(side), Vector2.Zero, Vector2.One);
        }

        draw.AddCircle(middle, (side / 2f) + 1.5f, ImGui.ColorConvertFloat4ToU32(LogoRing), 64, 2f);
        ImGui.Dummy(new Vector2(side));

        // The name bigger than the text, then the version and the copyright, then the website.
        ImGui.SameLine(0f, em);
        ImGui.BeginGroup();
        float name = em * 1.4f;
        Vector2 nameAt = ImGui.GetCursorScreenPos();
        draw.AddText(ImGui.GetFont(), name, nameAt, ImGui.GetColorU32(ImGuiCol.Text), "AbyssEngine");
        ImGui.Dummy(new Vector2(ImGui.CalcTextSize("AbyssEngine").X * 1.4f, name));
        ImGui.TextUnformatted($"Editor {EngineVersion.Current}");
        ImGui.SameLine(0f, 0f);
        Said($" · {AboutViewModel.Copyright}");
        Link(about, AboutViewModel.Website.Host, AboutViewModel.Website, "website");
        ImGui.EndGroup();
    }

    /// <summary>The Version tab: what Copy Version Info copies, a name and its value a row.</summary>
    private static void AboutVersion(AboutViewModel about)
    {
        if (!ImGui.BeginTable("##about-version", 2, ImGuiTableFlags.None))
        {
            return;
        }

        ImGui.TableSetupColumn("name", ImGuiTableColumnFlags.WidthFixed, ImGui.GetFontSize() * 6f);
        ImGui.TableSetupColumn("value", ImGuiTableColumnFlags.WidthStretch);
        foreach ((string name, string value) in about.Facts)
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

    /// <summary>The Third-Party tab: each thing the editor is built on with its license, a click opening its page.</summary>
    private void AboutThirdParty(AboutViewModel about)
    {
        if (!ImGui.BeginTable("##about-third-party", 2, ImGuiTableFlags.None))
        {
            return;
        }

        ImGui.TableSetupColumn("name", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("license", ImGuiTableColumnFlags.WidthFixed, ImGui.GetFontSize() * 13f);
        foreach (AboutComponent component in AboutViewModel.Components)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            if (Buttons.Selectable($"{component.Name}##about-{component.Name}", false, ImGuiSelectableFlags.SpanAllColumns))
            {
                about.Visit(component.Page);
            }

            Placed(_aboutPlaces, $"component:{component.Name}");
            if (ImGui.IsItemHovered())
            {
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                Tooltips.ForItem(component.Page.AbsoluteUri);
            }

            ImGui.TableNextColumn();
            Said(component.License);
        }

        ImGui.EndTable();
        ImGui.Spacing();
        if (about.Notices is null)
        {
            Wrapped("And the crates and packages under them, whose notices a built game carries in its THIRD-PARTY-NOTICES.txt.");
            return;
        }

        Wrapped("And the crates and packages under them, each with its license, in");
        Link(ThirdPartyNotices.FileName, "notices", about.OpenNotices);
    }

    /// <summary>The License tab: the engine's own, and what it means for a game made with it.</summary>
    private static void AboutLicense()
    {
        ImGui.PushTextWrapPos(0f);
        ImGui.TextUnformatted($"AbyssEngine is dual-licensed under {AboutViewModel.License.Replace(" or ", " or under ", StringComparison.Ordinal)}, at your option, as Bevy is.");
        ImGui.Spacing();
        Said("The games you make with it are yours, under whatever license you choose. A built game carries the notices its dependencies ask for in THIRD-PARTY-NOTICES.txt beside it.");
        ImGui.PopTextWrapPos();
    }

    /// <summary>A link: text in the links' color, the hand over it, its page opened by a click.</summary>
    private void Link(AboutViewModel about, string text, Uri page, string key)
    {
        Link(text, key, () => about.Visit(page));
    }

    /// <summary>A link: text in the links' color, the hand over it, <paramref name="clicked"/> done by a click.</summary>
    private void Link(string text, string key, Action clicked)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, LinkColor);
        ImGui.TextUnformatted(text);
        ImGui.PopStyleColor();
        Vector2 min = ImGui.GetItemRectMin();
        Vector2 max = ImGui.GetItemRectMax();
        _aboutPlaces[key] = (min, max);

        if (ImGui.IsItemHovered())
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            ImGui.GetWindowDrawList().AddLine(new Vector2(min.X, max.Y), max, ImGui.ColorConvertFloat4ToU32(LinkColor));
        }

        if (ImGui.IsItemClicked(ImGuiMouseButton.Left))
        {
            clicked();
        }
    }

    /// <summary>Gives the logo its paint texture, once: whether it has one to draw.</summary>
    private bool AboutLogo()
    {
        if (_aboutLogo)
        {
            return true;
        }

        if (UploadTexture is null || Splash.Logo(1f) is not { } logo)
        {
            return false;
        }

        try
        {
            UploadTexture(AboutTexture, (uint)logo.Width, (uint)logo.Height, logo.Rgba);
            _aboutLogo = true;
        }
        catch (AbyssException refused)
        {
            Log.Write(LogSeverity.Warning, "editor", $"the About window's logo could not be shown: {refused.Message}");
        }

        return _aboutLogo;
    }
}
