using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>Project Settings' Services: the online project the game is linked to.</summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// Signed out, the page offers Sign In and nothing else; signed in, Make Project makes the game a project and
    /// links it in <c>settings/project.json</c>, the page then showing it with Open on Website and Unlink, which
    /// takes the link out of the file.
    /// </summary>
    [Fact]
    public void ServicesMakesTheGameAProjectAndLinksIt()
    {
        using var folder = new Folders("rock.mat");
        ProjectStamp.Now.Write(folder.Home);
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var editor = new EditorViewModel(new Nowhere());
        var website = new ProjectsWebsite();
        var site = new AbyssSite(new Uri("https://abyss.test"), website);
        var kept = new KeptSecrets();
        editor.Account = new AccountViewModel(site, kept, "ADA-PC");
        editor.Account.Begin();
        editor.Project.Scan(folder.Root);
        var panels = new Panels(editor);
        Settle(gui, panels);

        OnEdit(gui, panels, "Edit/Project Settings...");
        Click(gui, panels, Middle(panels.SettingsPlaces[$"category:{ProjectSettingsViewModel.ServicesCategory}"]));
        Assert.True(panels.SettingsPlaces.ContainsKey("services-sign-in"));
        Assert.False(panels.SettingsPlaces.ContainsKey("services-make"));

        kept.Write(site.CredentialName, "abyss_pat_ada");
        editor.Account = new AccountViewModel(site, kept, "ADA-PC");
        editor.Account.Begin();
        Until(gui, panels, editor, () => panels.SettingsPlaces.ContainsKey("services-link"));
        Assert.False(panels.SettingsPlaces.ContainsKey("services-sign-in"));
        Assert.Equal(folder.Home.TrimEnd(Path.DirectorySeparatorChar).Split(Path.DirectorySeparatorChar)[^1], editor.Services.NewName);

        Click(gui, panels, Middle(panels.SettingsPlaces["services-make"]));
        Until(gui, panels, editor, () => panels.SettingsPlaces.ContainsKey("services-unlink"));
        Assert.Equal(editor.Services.Project!.Id, ProjectStamp.Read(folder.Home)!.OnlineProject);
        Assert.True(panels.SettingsPlaces.ContainsKey("services-visit"));

        Click(gui, panels, Middle(panels.SettingsPlaces["services-unlink"]));
        Assert.Null(ProjectStamp.Read(folder.Home)!.OnlineProject);
        Until(gui, panels, editor, () => panels.SettingsPlaces.ContainsKey("services-make"));
    }

    private static void Until(GuiRuntime gui, Panels panels, EditorViewModel editor, Func<bool> done)
    {
        DateTime until = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (true)
        {
            editor.Account.Pump();
            editor.Services.Pump();
            Settle(gui, panels);
            if (done())
            {
                return;
            }

            Assert.True(DateTime.UtcNow < until, "what was waited for did not happen");
            Thread.Sleep(5);
        }
    }

    /// <summary>The website, as far as projects go: none at first, and one made as asked.</summary>
    private sealed class ProjectsWebsite : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string key = $"{request.Method} {request.RequestUri!.AbsolutePath}";
            return Task.FromResult(key switch
            {
                "GET /api/v1/account/tokens/current" => Json("""{"id":"7b2d0c3e-0000-0000-0000-000000000001","name":"Abyss Engine on ADA-PC","userName":"ada","scopes":["Read","Acquire","Projects"],"expiresAt":"2027-10-24T00:00:00+00:00"}"""),
                "GET /api/v1/projects" => Json("""[{"id":"01a1ecfa-0000-7000-8000-000000000001","name":"Rocket","owner":{"kind":"User","name":"ada","displayName":"ada"},"role":"Owner","createdAt":"2026-11-18T00:00:00+00:00"}]"""),
                "GET /api/v1/projects/teams" => Json("[]"),
                "POST /api/v1/projects" => Json("""{"id":"01a1ecfa-0000-7000-8000-000000000002","name":"Made","owner":{"kind":"User","name":"ada","displayName":"ada"},"role":"Owner","createdAt":"2026-11-18T00:00:00+00:00"}""", HttpStatusCode.Created),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound),
            });
        }

        private static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
            new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}
