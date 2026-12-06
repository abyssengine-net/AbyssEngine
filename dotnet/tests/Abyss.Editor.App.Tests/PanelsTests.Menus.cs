using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The bar along the top, with the Build Profile picked at its right, and the File and Edit menus with
/// each item's icon; and signing in at the right of the line along the bottom, and the account's menu.
/// </summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// Sign In, at the right end of the line along the bottom, opens the website's page where the user says yes, or
    /// finds the computer signed in by the Hub meanwhile; signed in, the account's menu opens above it instead, and its
    /// Sign Out signs the computer out.
    /// </summary>
    [Fact]
    public void SignInAtTheRightOfTheStatusLine_OpensTheWebsitesPage_AndTheAccountsMenuSignsOut()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        EditorViewModel editor = Editor();
        var kept = new KeptSecrets();
        AccountViewModel account = editor.Account = new AccountViewModel(new AbyssSite(new Uri("https://abyss.test"), new Offline()), kept, "ADA-PC");
        var opened = new List<Uri>();
        account.BrowserRequested += opened.Add;
        account.Begin();
        var panels = new Panels(editor);
        Settle(gui, panels);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Account"))));
        Assert.Equal(("abyss.test", "/authorize-app"), (Assert.Single(opened).Host, opened[0].AbsolutePath));
        Assert.Equal(AccountState.SigningIn, account.State);
        account.CancelSignIn.Execute();
        for (int wait = 0; wait < 500 && account.State is AccountState.SigningIn; wait++)
        {
            Thread.Sleep(10);
            account.Pump();
        }

        Assert.Equal(AccountState.SignedOut, account.State);

        // Signed in by the Hub meanwhile: Sign In finds it, and opens no page.
        kept.Write(account.Site.CredentialName, "abyss_pat_ada");
        Settle(gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Account"))));
        Assert.Equal(AccountState.SignedIn, account.State);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Account"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Account/Sign Out"))));
        Assert.Equal(AccountState.SignedOut, account.State);
        Assert.Null(kept.Read(account.Site.CredentialName));
        Assert.Single(opened);
    }

    /// <summary>A store of secrets in memory, for the account's tests.</summary>
    private sealed class KeptSecrets : ISecretStore
    {
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _kept = new();

        public string? Read(string name) => _kept.GetValueOrDefault(name);

        public void Write(string name, string secret) => _kept[name] = secret;

        public void Delete(string name) => _kept.TryRemove(name, out _);
    }

    /// <summary>A website the computer cannot reach.</summary>
    private sealed class Offline : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("No such host is known.");
    }

    /// <summary>
    /// File and Edit show an icon on every item, in a column of their own, in each menu's order:
    /// Undo and Redo their arrows, Cut to Delete and Select All the hierarchy's, and Play, Pause
    /// and Step the toolbar's. There is no Scene menu: File, Edit, Entity and Window.
    /// </summary>
    [Fact]
    public void TheFileAndEditMenusShowEachItemsIcon()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var panels = new Panels(Editor());
        Settle(gui, panels);

        ImFontPtr face = ImGui.GetIO().Fonts.Fonts[0];
        float bar = ImGui.GetFrameHeight();

        // No S in the menus: none is called Scene, nor Save, which is under File. The Build Profile picked, at the
        // bar's right end, is called as the game calls it: macOS on a Mac. Sign In is the line's along the bottom.
        (Vector2 Min, Vector2 Max) account = Assert.NotNull(panels.PlaceOfMenuItem("Account"));
        (Vector2 Min, Vector2 Max) profile = Assert.NotNull(panels.PlaceOfMenuItem("BuildProfile"));
        Vector2 screen = ImGui.GetMainViewport().Size;
        Assert.True(profile.Max.X > screen.X - 40f && profile.Min.Y < bar, "the profile is at the right end of the bar");
        Assert.True(account.Max.X > screen.X - 40f && account.Min.Y > screen.Y - 40f, "the account is at the right end of the line along the bottom");
        Assert.DoesNotContain(AtlasGlyph.Of(face, 'S')!.Value.Places(), place => place.TopLeft.Y < bar && place.TopLeft.X < profile.Min.X);

        (char Letter, string[] Icons)[] menus =
        [
            ('F', [Icons.FolderOpen, Icons.FloppyDisk, Icons.FloppyDiskBack, Icons.ArrowsClockwise, Icons.SignOut]),
            ('E', [Icons.ArrowCounterClockwise, Icons.ArrowClockwise, Icons.Scissors, Icons.Copy, Icons.Clipboard, Icons.PencilSimple, Icons.CopySimple, Icons.Trash, Icons.SelectionAll, Icons.Play, Icons.Pause, Icons.SkipForward]),
        ];

        foreach ((char letter, string[] icons) in menus)
        {
            // Edit before Entity, which starts with the same letter.
            (Vector2 at, Vector2 end) = AtlasGlyph.Of(face, letter)!.Value.Places()
                .Where(place => place.TopLeft.Y < bar && place.TopLeft.X < 300f)
                .MinBy(place => place.TopLeft.X);
            Click(gui, panels, (at.X + end.X) / 2f, (at.Y + end.Y) / 2f);
            Settle(gui, panels);

            List<Vector2> column =
            [
                .. icons.Select(icon => Assert.Single(
                    Places(icon),
                    place => place.TopLeft.Y > bar && place.TopLeft.Y < Height / 2f && place.TopLeft.X > at.X - 30f && place.TopLeft.X < at.X + 40f).TopLeft),
            ];

            Assert.All(column, icon => Assert.Equal(column[0].X, icon.X, 0.01f));
            Assert.True(column.Zip(column.Skip(1)).All(pair => pair.First.Y < pair.Second.Y), $"the {letter} menu's icons are not in its order");

            // Closed again by a click on the empty inspector.
            (float left, float right) = InspectorEdges(panels);
            Click(gui, panels, (left + right) / 2f, Height - 60f);
            Settle(gui, panels);
        }
    }
}
