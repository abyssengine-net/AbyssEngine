using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net;
using System.Text;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The report the editor offers after a session that never ended: its log read with the home folder written <c>~</c>,
/// a long one shortened to its beginning and its end, what is sent shown as it is sent, and sent to the website as
/// the account or as no one; and Help > Report a Bug and Show Log Folder.
/// </summary>
public sealed class CrashReportViewModelTests : IDisposable
{
    private static readonly DateTimeOffset Began = new(2026, 11, 22, 9, 12, 55, TimeSpan.Zero);

    private readonly string _folder = Directory.CreateTempSubdirectory("abyss-crash-report-").FullName;
    private readonly Website _website = new();

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// The home folder is <c>~</c> wherever a path begins with it: as written, with forward slashes, and with its
    /// backslashes doubled as a Rust path's debug form has them; a longer name beginning with it is someone else's.
    /// </summary>
    [Fact]
    public void TheHomeFolderIsATilde()
    {
        const string home = @"C:\Users\Ada";
        string said = string.Join('\n',
            @"opened C:\Users\Ada\Games\Rocket\scenes\main.scene",
            "built C:/Users/Ada/Games/Rocket in 3 s",
            @"panicked at ""C:\\Users\\Ada\\.cargo\\registry\\bevy\\src\\lib.rs""",
            @"C:\Users\Adam\notes.txt is Adam's",
            @"C:\Users\Ada");

        Assert.Equal(
            string.Join('\n',
                @"opened ~\Games\Rocket\scenes\main.scene",
                "built ~/Games/Rocket in 3 s",
                @"panicked at ""~\\.cargo\\registry\\bevy\\src\\lib.rs""",
                @"C:\Users\Adam\notes.txt is Adam's",
                "~"),
            CrashReportViewModel.Scrubbed(said, home));

        Assert.Equal("~/Library/Logs and /Users/adam", CrashReportViewModel.Scrubbed("/Users/ada/Library/Logs and /Users/adam", "/Users/ada/"));
        Assert.Equal(
            OperatingSystem.IsWindows() ? @"~\Games" : @"c:\users\ada\Games",
            CrashReportViewModel.Scrubbed(@"c:\users\ada\Games", home));
        Assert.Equal("nothing of / is taken", CrashReportViewModel.Scrubbed("nothing of / is taken", "/"));
    }

    /// <summary>A log within the limit is sent whole; a longer one as its first lines and its last, saying how many were left out.</summary>
    [Fact]
    public void ALongLogIsItsBeginningAndItsEnd()
    {
        Assert.Equal("one\ntwo\n", CrashReportViewModel.Shortened("one\ntwo\n", 8, 4));

        string log = string.Concat(Enumerable.Range(1, 100).Select(line => $"line {line:D3}\n"));
        string shortened = CrashReportViewModel.Shortened(log, 50, 20);
        Assert.Equal("line 001\nline 002\n(95 lines are left out here)\nline 098\nline 099\nline 100\n", shortened);
    }

    /// <summary>A session's version is the engine's without its name, as the website takes it.</summary>
    [Fact]
    public void TheVersionSentIsTheEngines()
    {
        Assert.Equal("0.6.1", CrashReportViewModel.VersionOf("AbyssEngine 0.6.1"));
        Assert.Equal("0.7.0-preview.1", CrashReportViewModel.VersionOf("0.7.0-preview.1"));
        Assert.Equal(32, CrashReportViewModel.VersionOf(new string('9', 40)).Length);
    }

    /// <summary>Report a Bug opens the repository's bug report form with the version and the platform filled in.</summary>
    [Fact]
    public void ReportABugOpensTheFormFilledIn()
    {
        CrashReportViewModel report = Report(signedIn: false);
        List<Uri> browsed = [];
        report.Browse += browsed.Add;
        report.ReportBug();

        Uri page = Assert.Single(browsed);
        Assert.Equal("https://github.com/abyssengine-net/AbyssEngine/issues/new", page.GetLeftPart(UriPartial.Path));
        Assert.Contains("template=bug_report.yml", page.Query, StringComparison.Ordinal);
        Assert.Contains($"version={Uri.EscapeDataString(EngineVersion.Current)}", page.Query, StringComparison.Ordinal);
        Assert.Contains(OperatingSystem.IsWindows() ? "platform=Windows" : OperatingSystem.IsMacOS() ? "platform=macOS" : "platform=Linux", page.Query, StringComparison.Ordinal);
    }

    /// <summary>Show Log Folder opens the editor's log folder, made where it is not there; Show Log File shows the session's log.</summary>
    [Fact]
    public void TheLogsAreShown()
    {
        CrashReportViewModel report = Report(signedIn: false);
        List<string> opened = [];
        List<string> revealed = [];
        report.OpenFolderRequested += opened.Add;
        report.RevealRequested += revealed.Add;

        report.ShowLogFolder();
        Assert.Equal([CrashReportViewModel.LogFolder], opened);
        Assert.True(Directory.Exists(CrashReportViewModel.LogFolder));

        report.ShowLog();
        Assert.Empty(revealed);
        report.Offer(Ended("a line\n", froze: false));
        report.ShowLog();
        Assert.Equal([Path.Combine(_folder, "editor.log")], revealed);
    }

    /// <summary>
    /// Offered a session, the dialog opens with what is sent: the facts, signed out as no account, and the log with the
    /// home folder <c>~</c>; Send sends that, its log compressed, the note trimmed, with no account, and once sent it
    /// sends nothing more.
    /// </summary>
    [Fact]
    public void WhatIsShownIsWhatIsSent()
    {
        CrashReportViewModel report = Report(signedIn: false);
        report.AskEngine = () => new EngineAbout("0.20.1", "NVIDIA GeForce RTX 3060", "Vulkan");
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        report.Offer(Ended($"AbyssEngine 0.6.1 on windows x86_64\nopened {Path.Combine(home, "Games", "Rocket")}\npanicked at the end\n", froze: false));

        Assert.True(report.IsOpen);
        Assert.False(report.Froze);
        Assert.Equal(CrashReportState.Asking, report.State);
        Assert.Equal(["AbyssEngine 0.6.1 on windows x86_64", $"opened {Path.Combine("~", "Games", "Rocket")}", "panicked at the end"], report.Lines);
        Assert.Equal(
            [
                ("Version", "AbyssEngine 0.6.1"),
                ("Began", "2026-11-22 09:12:55 UTC"),
                ("System", $"{System.Runtime.InteropServices.RuntimeInformation.OSDescription} {System.Runtime.InteropServices.RuntimeInformation.OSArchitecture}"),
                ("Graphics", "NVIDIA GeForce RTX 3060, Vulkan"),
                ("Account", "none"),
            ],
            report.Facts);

        report.Note = "  Pressed Play twice.  ";
        report.Send();
        Assert.Equal(CrashReportState.Sending, report.State);
        Until(report, () => report.State == CrashReportState.Sent);

        Sent sent = Assert.Single(_website.Sent);
        Assert.Null(sent.Authorization);
        Assert.Equal(report.Log, sent.Log);
        Assert.Equal("Crashed", sent.Fields["kind"]);
        Assert.Equal("0.6.1", sent.Fields["engineVersion"]);
        Assert.Equal(report.Facts[2].Value, sent.Fields["os"]);
        Assert.Equal("NVIDIA GeForce RTX 3060", sent.Fields["adapter"]);
        Assert.Equal("Vulkan", sent.Fields["backend"]);
        Assert.Equal(Began, DateTimeOffset.Parse(sent.Fields["startedAt"], System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal("Pressed Play twice.", sent.Fields["note"]);

        report.Send();
        Thread.Sleep(50);
        report.Pump();
        Assert.Single(_website.Sent);

        report.Close();
        Assert.False(report.IsOpen);
    }

    /// <summary>Signed in, the report is the account's, as its facts say; a frozen session is sent as one that froze, with no note where none was typed.</summary>
    [Fact]
    public void SignedInTheReportIsTheAccounts()
    {
        CrashReportViewModel report = Report(signedIn: true);
        report.Offer(Ended("the engine thread has not finished a frame for 10 s\n", froze: true));
        Assert.True(report.Froze);
        Assert.Equal(("Account", "ada"), report.Facts[^1]);
        Assert.Equal(("Graphics", "none"), report.Facts[3]);

        report.Send();
        Until(report, () => report.State == CrashReportState.Sent);
        Sent sent = Assert.Single(_website.Sent);
        Assert.Equal("Bearer abyss_pat_ada", sent.Authorization);
        Assert.Equal("Froze", sent.Fields["kind"]);
        Assert.False(sent.Fields.ContainsKey("note"));
        Assert.False(sent.Fields.ContainsKey("adapter"));
    }

    /// <summary>
    /// The engine is asked again until it names its graphics adapter, which its renderer picks in the editor's first
    /// frames, after the report is offered; once named, it is asked no more.
    /// </summary>
    [Fact]
    public void TheGraphicsAdapterIsAskedForUntilTheEngineHasOne()
    {
        CrashReportViewModel report = Report(signedIn: false);
        int asked = 0;
        report.AskEngine = () => ++asked < 3 ? new EngineAbout("0.20.1", null, null) : new EngineAbout("0.20.1", "NVIDIA GeForce RTX 3060", "Vulkan");
        report.Offer(Ended("a line\n", froze: false));

        Assert.Equal(("Graphics", "none"), report.Facts[3]);
        Assert.Equal(("Graphics", "none"), report.Facts[3]);
        Assert.Equal(("Graphics", "NVIDIA GeForce RTX 3060, Vulkan"), report.Facts[3]);
        Assert.Equal(("Graphics", "NVIDIA GeForce RTX 3060, Vulkan"), report.Facts[3]);
        Assert.Equal(3, asked);

        report.Send();
        Until(report, () => report.State == CrashReportState.Sent);
        Assert.Equal("NVIDIA GeForce RTX 3060", Assert.Single(_website.Sent).Fields["adapter"]);
    }

    /// <summary>A sign-in the website no longer takes is refused even where none is needed, so the report is sent as no one's.</summary>
    [Fact]
    public void ASignInNoLongerTakenSendsAsNoOne()
    {
        CrashReportViewModel report = Report(signedIn: true);
        report.Offer(Ended("a line\n", froze: false));
        _website.Revoked = true;

        report.Send();
        Until(report, () => report.State is CrashReportState.Sent or CrashReportState.Failed);
        Assert.Equal(CrashReportState.Sent, report.State);
        Assert.Null(Assert.Single(_website.Sent).Authorization);
    }

    /// <summary>A refusal says why, and Send sends again; the note cannot be longer than the website takes.</summary>
    [Fact]
    public void ARefusalSaysWhyAndCanBeSentAgain()
    {
        CrashReportViewModel report = Report(signedIn: false);
        report.Offer(Ended("a line\n", froze: false));
        report.Note = new string('n', CrashReportViewModel.NoteLimit + 10);
        Assert.Equal(CrashReportViewModel.NoteLimit, report.Note.Length);

        _website.Refuse = true;
        report.Send();
        Until(report, () => report.State == CrashReportState.Failed);
        Assert.Equal("This computer sent too many reports. Try again in a minute.", report.Problem);
        Assert.Empty(_website.Sent);

        _website.Refuse = false;
        report.Send();
        Until(report, () => report.State == CrashReportState.Sent);
        Assert.Null(report.Problem);
        Assert.Single(_website.Sent);
    }

    /// <summary>
    /// A report the editor closed over is offered again as it next opens, until Don't Send or Send answers it; the
    /// newest of it and the sessions that never ended since is the one offered, and remembered in its place; one whose
    /// log went with the old logs is not offered.
    /// </summary>
    [Fact]
    public void AReportNotAnsweredIsOfferedAgain()
    {
        string unanswered = Path.Combine(_folder, CrashReportViewModel.UnansweredName);
        EndedSession froze = Ended("the engine thread has not finished a frame for 10 s\n", froze: true);
        CrashReportViewModel Opening(params EndedSession[] ended)
        {
            CrashReportViewModel report = Report(signedIn: false);
            report.UnansweredFile = unanswered;
            report.OfferNewest(ended);
            return report;
        }

        Assert.True(Opening(froze).IsOpen);
        CrashReportViewModel again = Opening();
        Assert.True(again.IsOpen);
        Assert.Equal(froze, again.Session);
        again.Close();
        Assert.False(Opening().IsOpen);
        Assert.False(File.Exists(unanswered));

        Opening(froze);
        string later = Path.Combine(_folder, "editor-later.log");
        File.WriteAllText(later, "a crash\n");
        var crashed = new EndedSession(later, "AbyssEngine 0.7.0", Began.AddHours(1), Froze: false);
        CrashReportViewModel newer = Opening(crashed);
        Assert.Equal(crashed, newer.Session);
        Assert.Equal(crashed, Opening().Session);
        newer.Send();
        Until(newer, () => newer.State == CrashReportState.Sent);
        Assert.False(File.Exists(unanswered));

        Opening(froze);
        File.Delete(froze.Log);
        Assert.False(Opening().IsOpen);
        Assert.False(File.Exists(unanswered));
    }

    /// <summary>A session whose log cannot be read is not offered.</summary>
    [Fact]
    public void ALogThatCannotBeReadIsNotOffered()
    {
        CrashReportViewModel report = Report(signedIn: false);
        report.Offer(new EndedSession(Path.Combine(_folder, "gone.log"), "AbyssEngine 0.6.1", Began, Froze: false));
        Assert.False(report.IsOpen);
        Assert.Null(report.Session);
        Assert.Empty(report.Facts);
    }

    private EndedSession Ended(string log, bool froze)
    {
        string path = Path.Combine(_folder, "editor.log");
        File.WriteAllText(path, log);
        return new EndedSession(path, "AbyssEngine 0.6.1", Began, froze);
    }

    private CrashReportViewModel Report(bool signedIn)
    {
        var site = new AbyssSite(new Uri("https://abyss.test"), _website);
        var kept = new Kept();
        if (signedIn)
        {
            kept.Write(site.CredentialName, "abyss_pat_ada");
        }

        var account = new AccountViewModel(site, kept, "ADA-PC");
        account.Begin();
        DateTime until = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (signedIn && account.UserName is null)
        {
            account.Pump();
            Assert.True(DateTime.UtcNow < until, "the account did not sign in");
            Thread.Sleep(5);
        }

        return new CrashReportViewModel(() => account);
    }

    private static void Until(CrashReportViewModel report, Func<bool> done)
    {
        DateTime until = DateTime.UtcNow + TimeSpan.FromSeconds(20);
        while (true)
        {
            report.Pump();
            if (done())
            {
                return;
            }

            Assert.True(DateTime.UtcNow < until, $"what was waited for did not happen; the report is {report.State}, {report.Problem}");
            Thread.Sleep(5);
        }
    }

    /// <summary>A report as the website was sent it: its account, its fields and its log uncompressed.</summary>
    private sealed record Sent(string? Authorization, Dictionary<string, string> Fields, string Log);

    private sealed class Kept : ISecretStore
    {
        private readonly ConcurrentDictionary<string, string> _kept = new();

        public string? Read(string name) => _kept.GetValueOrDefault(name);

        public void Write(string name, string secret) => _kept[name] = secret;

        public void Delete(string name) => _kept.TryRemove(name, out _);
    }

    /// <summary>The website's crash reports, as far as the editor goes, answering as the real one does.</summary>
    private sealed class Website : HttpMessageHandler
    {
        public ConcurrentQueue<Sent> Sent { get; } = new();

        /// <summary>Whether a report is refused, as the website refuses a computer that sent too many.</summary>
        public bool Refuse { get; set; }

        /// <summary>Whether the account's token was revoked since it signed in.</summary>
        public bool Revoked { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;
            if (path == "/api/v1/account/tokens/current")
            {
                return Json(HttpStatusCode.OK, """{"id":"7b2d0c3e-0000-0000-0000-000000000001","name":"Abyss Engine on ADA-PC","userName":"ada","scopes":["Read"],"expiresAt":"2027-10-24T00:00:00+00:00"}""");
            }

            if (request.Method != HttpMethod.Post || path != "/api/v1/crash-reports" || request.Content is not MultipartFormDataContent form)
            {
                return Json(HttpStatusCode.NotFound, """{"status":404,"title":"Not found"}""");
            }

            // As every endpoint does with a token revoked or expired, though this one takes none.
            if (Revoked && request.Headers.Authorization is not null)
            {
                return Json(HttpStatusCode.Unauthorized, """{"status":401,"title":"Unauthorized"}""");
            }

            if (Refuse)
            {
                HttpResponseMessage refused = Json(HttpStatusCode.TooManyRequests, """{"status":429,"title":"Too many requests","detail":"This computer sent too many reports. Try again in a minute."}""");
                refused.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(60));
                return refused;
            }

            Dictionary<string, string> fields = new(StringComparer.Ordinal);
            string? log = null;
            foreach (HttpContent part in form)
            {
                string name = part.Headers.ContentDisposition!.Name!.Trim('"');
                if (name == "log")
                {
                    Assert.Equal("application/gzip", part.Headers.ContentType?.MediaType);
                    using var gzip = new GZipStream(await part.ReadAsStreamAsync(cancellationToken), CompressionMode.Decompress);
                    using var reader = new StreamReader(gzip, Encoding.UTF8);
                    log = await reader.ReadToEndAsync(cancellationToken);
                }
                else
                {
                    fields[name] = await part.ReadAsStringAsync(cancellationToken);
                }
            }

            Sent.Enqueue(new Sent(request.Headers.Authorization?.ToString(), fields, log ?? throw new InvalidOperationException("no log was sent")));
            return Json(HttpStatusCode.Created, """{"id":"0193a1b2-0000-7000-8000-000000000001"}""");
        }

        private static HttpResponseMessage Json(HttpStatusCode status, string json) => new(status) { Content = new StringContent(json, Encoding.UTF8, status == HttpStatusCode.Created || status == HttpStatusCode.OK ? "application/json" : "application/problem+json") };
    }
}
