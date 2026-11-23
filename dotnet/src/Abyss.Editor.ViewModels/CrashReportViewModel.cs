using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>Where the report of a session that never ended is.</summary>
public enum CrashReportState
{
    /// <summary>Shown, nothing sent.</summary>
    Asking,

    /// <summary>Being sent to the website.</summary>
    Sending,

    /// <summary>The website has it.</summary>
    Sent,

    /// <summary>The website refused it or could not be reached, as <see cref="CrashReportViewModel.Problem"/> says.</summary>
    Failed,
}

/// <summary>
/// The dialog the editor opens with when its last session never ended — it crashed, froze, or was killed — which
/// sends the website a report of it or nothing; and Help ▸ Report a Bug and Show Log Folder.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is sent is what is shown</b>: <see cref="Facts"/> and <see cref="Log"/>, and the note where one is typed.
/// The log has the home folder written <c>~</c>, so a path names no one; signed in, the report is the account's, and
/// Facts says so.
/// </para>
/// <para>
/// <b>A long log</b> is sent as its first <see cref="HeadLimit"/> and its last lines, <see cref="LogLimit"/> in all,
/// with a line saying how many were left out between: what began the session and what ended it.
/// </para>
/// </remarks>
public sealed class CrashReportViewModel : ObservableObject
{
    /// <summary>What the editor's logs are called, before when their session began: <c>editor-2026-11-22-09-12-55.log</c>.</summary>
    public const string LogName = "editor";

    /// <summary>How many characters of a log a report sends at most.</summary>
    public const int LogLimit = 4 * 1024 * 1024;

    /// <summary>How many characters of a long log's beginning a report keeps, the rest its end.</summary>
    public const int HeadLimit = 64 * 1024;

    /// <summary>How many characters a note may have, as the website takes them.</summary>
    public const int NoteLimit = 2000;

    /// <summary>What the file remembering a report not yet answered is called in <see cref="LogFolder"/>.</summary>
    public const string UnansweredName = "unanswered-report";

    /// <summary>Where the editor's issues are filed: Help ▸ Report a Bug.</summary>
    public static readonly Uri Issues = new("https://github.com/abyssengine-net/AbyssEngine/issues/new");

    private const string Source = "editor";
    private const string Prefix = "AbyssEngine ";

    private readonly Func<AccountViewModel> _account;
    private readonly ConcurrentQueue<Action> _landed = new();
    private bool _isOpen;
    private EndedSession? _session;
    private string _log = string.Empty;
    private IReadOnlyList<string> _lines = [];
    private string _note = string.Empty;
    private CrashReportState _state;
    private string? _problem;
    private EngineAbout? _engine;

    /// <param name="account">The account a report is sent as, when it is signed in.</param>
    public CrashReportViewModel(Func<AccountViewModel> account)
    {
        ArgumentNullException.ThrowIfNull(account);
        _account = account;
    }

    /// <summary>
    /// Where the editor's logs are: the platform's place for an application's logs, <c>~/Library/Logs/AbyssEngine</c>
    /// on a Mac and <c>AbyssEngine/Logs</c> in the local application data elsewhere.
    /// </summary>
    public static string LogFolder { get; } = OperatingSystem.IsMacOS()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Logs", "AbyssEngine")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AbyssEngine", "Logs");

    /// <summary>Asks the engine what it says of itself as a report is offered: the graphics adapter and API it reports.</summary>
    public Func<EngineAbout>? AskEngine { get; set; }

    /// <summary>
    /// Where a report offered and not yet answered is remembered, to be offered again as the editor next opens; null,
    /// as until the editor names <see cref="UnansweredName"/> in <see cref="LogFolder"/>, for nowhere.
    /// </summary>
    /// <remarks>
    /// A session's marker is gone once the next session begins, so a report the editor closed over, crashed over or
    /// hid behind another question would never be offered again without this.
    /// </remarks>
    public string? UnansweredFile { get; set; }

    /// <summary>Raised with a page to open in the browser: Report a Bug's.</summary>
    public event Action<Uri>? Browse;

    /// <summary>Raised with a file to show in its folder: the ended session's log.</summary>
    public event Action<string>? RevealRequested;

    /// <summary>Raised with a folder to open in the file manager: <see cref="LogFolder"/>.</summary>
    public event Action<string>? OpenFolderRequested;

    /// <summary>Whether the dialog is open.</summary>
    public bool IsOpen
    {
        get => _isOpen;
        private set => Set(ref _isOpen, value);
    }

    /// <summary>The session reported on; null before one is offered.</summary>
    public EndedSession? Session => _session;

    /// <summary>Whether the session's engine thread was frozen as it ended, rather than its process crashing.</summary>
    public bool Froze => _session?.Froze == true;

    /// <summary>The log as it is sent: its home folder <c>~</c>, a long one shortened.</summary>
    public string Log => _log;

    /// <summary><see cref="Log"/>, a line each, for the dialog to show.</summary>
    public IReadOnlyList<string> Lines => _lines;

    /// <summary>
    /// What is sent besides the log, a name and a value each: the version, when the session began, the system, the
    /// graphics adapter and API, and the account or none.
    /// </summary>
    public IReadOnlyList<(string Name, string Value)> Facts => _session is { } session ? FactsOf(session, Engine, AccountOf(_account())) : [];

    // What the engine says of itself, asked again until it names its graphics adapter: the renderer picks one in
    // the editor's first frames, after the report is offered.
    private EngineAbout? Engine
    {
        get
        {
            if (_engine?.Adapter is null && AskEngine is { } ask)
            {
                _engine = ask();
            }

            return _engine;
        }
    }

    /// <summary>What the person says they were doing, sent with the report; <see cref="NoteLimit"/> characters at most.</summary>
    public string Note
    {
        get => _note;
        set => Set(ref _note, value.Length > NoteLimit ? value[..NoteLimit] : value);
    }

    /// <summary>Where the report is.</summary>
    public CrashReportState State
    {
        get => _state;
        private set => Set(ref _state, value);
    }

    /// <summary>Why the last sending did not work; null where nothing went wrong.</summary>
    public string? Problem
    {
        get => _problem;
        private set => Set(ref _problem, value);
    }

    /// <summary>
    /// Offers the newest of <paramref name="ended"/>, the sessions that never ended, and the report left unanswered as
    /// the editor last closed; nothing where there is neither. An older one goes unasked, as it always has.
    /// </summary>
    public void OfferNewest(IReadOnlyList<EndedSession> ended)
    {
        ArgumentNullException.ThrowIfNull(ended);
        EndedSession? newest = Unanswered();
        foreach (EndedSession session in ended)
        {
            if (newest is null || session.Started >= newest.Started)
            {
                newest = session;
            }
        }

        if (newest is not null)
        {
            Offer(newest);
        }
    }

    /// <summary>
    /// Opens the dialog on <paramref name="session"/>, its log read and made ready to send, and remembers it until it
    /// is answered; said in the log instead where it cannot be read.
    /// </summary>
    public void Offer(EndedSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        string text;
        try
        {
            using var read = new FileStream(session.Log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(read, Encoding.UTF8);
            text = reader.ReadToEnd();
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            Abyss.Core.Log.Write(LogSeverity.Warning, Source, $"the log of the session that never ended could not be read: {unread.Message}");
            Forget();
            return;
        }

        Remember(session);
        _session = session;
        _log = Shortened(Scrubbed(text, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), LogLimit, HeadLimit);
        _lines = _log.TrimEnd('\n').Split('\n');
        _note = string.Empty;
        _problem = null;
        _state = CrashReportState.Asking;
        Notify(string.Empty);
        IsOpen = true;
    }

    /// <summary>Sends the report, as the account where it is signed in; once sent, nothing more.</summary>
    public void Send()
    {
        if (_session is not { } session || _state is CrashReportState.Sending or CrashReportState.Sent)
        {
            return;
        }

        AccountViewModel account = _account();
        string? token = account.Token;
        CrashReport report = ReportOf(session, Engine, Note.Trim() is { Length: > 0 } note ? note : null, _log);
        AbyssSite site = account.Site;
        Problem = null;
        State = CrashReportState.Sending;
        _ = Task.Run(async () =>
        {
            try
            {
                Guid id;
                try
                {
                    id = await site.SendCrashReportAsync(report, token, CancellationToken.None).ConfigureAwait(false);
                }
                catch (SiteException refused) when (token is not null && refused.Status == System.Net.HttpStatusCode.Unauthorized)
                {
                    // A sign-in the website no longer takes, revoked or expired, is refused even where none is
                    // needed: the report is sent as no one's instead.
                    id = await site.SendCrashReportAsync(report, null, CancellationToken.None).ConfigureAwait(false);
                }

                _landed.Enqueue(() =>
                {
                    Abyss.Core.Log.Write(LogSeverity.Info, Source, $"sent the report of the session that never ended, as {id:D}");
                    State = CrashReportState.Sent;
                    Forget();
                });
            }
            catch (SiteException refused)
            {
                _landed.Enqueue(() =>
                {
                    Problem = refused.Message;
                    State = CrashReportState.Failed;
                });
            }
        });
    }

    /// <summary>Closes the dialog, sending nothing more: Don't Send, or Close once sent. Either answers it.</summary>
    public void Close()
    {
        IsOpen = false;
        Forget();
    }

    /// <summary>The report offered and left unanswered as the editor last closed, while its log is still there.</summary>
    private EndedSession? Unanswered()
    {
        if (UnansweredFile is not { } file || !File.Exists(file))
        {
            return null;
        }

        try
        {
            // As SessionLog.Ended writes a session: whether it froze, when it began, its version, its log.
            if (File.ReadAllText(file).TrimEnd('\n').Split('\t', 4) is [string froze, string started, string version, string log]
                && long.TryParse(started, NumberStyles.Integer, CultureInfo.InvariantCulture, out long ms)
                && File.Exists(log))
            {
                return new EndedSession(log, version, DateTimeOffset.FromUnixTimeMilliseconds(ms), froze == "1");
            }
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            Abyss.Core.Log.Write(LogSeverity.Warning, Source, $"the report left unanswered could not be read: {unread.Message}");
            return null;
        }

        // Its log gone with the old logs, or the file not one this wrote: nothing left to offer.
        Forget();
        return null;
    }

    private void Remember(EndedSession session)
    {
        if (UnansweredFile is not { } file)
        {
            return;
        }

        try
        {
            File.WriteAllText(file, string.Create(CultureInfo.InvariantCulture, $"{(session.Froze ? 1 : 0)}\t{session.Started.ToUnixTimeMilliseconds()}\t{session.Version}\t{session.Log}\n"));
        }
        catch (Exception unwritten) when (unwritten is IOException or UnauthorizedAccessException)
        {
            Abyss.Core.Log.Write(LogSeverity.Warning, Source, $"the report could not be remembered until it is answered: {unwritten.Message}");
        }
    }

    private void Forget()
    {
        if (UnansweredFile is not { } file)
        {
            return;
        }

        try
        {
            File.Delete(file);
        }
        catch (Exception kept) when (kept is IOException or UnauthorizedAccessException)
        {
            Abyss.Core.Log.Write(LogSeverity.Warning, Source, $"the answered report could not be forgotten, so it is offered again: {kept.Message}");
        }
    }

    /// <summary>Shows the ended session's log in its folder.</summary>
    public void ShowLog()
    {
        if (_session is { } session)
        {
            RevealRequested?.Invoke(session.Log);
        }
    }

    /// <summary>Help ▸ Show Log Folder: <see cref="LogFolder"/> in the file manager, made where it is not there.</summary>
    public void ShowLogFolder()
    {
        try
        {
            Directory.CreateDirectory(LogFolder);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Abyss.Core.Log.Write(LogSeverity.Warning, Source, $"the log folder could not be made: {refused.Message}");
        }

        OpenFolderRequested?.Invoke(LogFolder);
    }

    /// <summary>Help ▸ Report a Bug: a new issue in the browser, its version and platform filled in.</summary>
    public void ReportBug() => Browse?.Invoke(BugPage(EngineVersion.Current));

    /// <summary>Takes in what the website said since the last time.</summary>
    public void Pump()
    {
        while (_landed.TryDequeue(out Action? landed))
        {
            landed();
        }
    }

    /// <summary>
    /// A new issue's page, as the repository's bug report form, the version and this computer's platform filled in.
    /// </summary>
    public static Uri BugPage(string version)
    {
        ArgumentNullException.ThrowIfNull(version);
        string platform = OperatingSystem.IsWindows() ? "Windows" : OperatingSystem.IsMacOS() ? "macOS" : "Linux";
        return new Uri($"{Issues.AbsoluteUri}?template=bug_report.yml&version={Uri.EscapeDataString(version)}&platform={platform}");
    }

    /// <summary>
    /// <paramref name="text"/> with <paramref name="home"/> written <c>~</c> wherever a path begins with it, as it is
    /// written, with forward slashes, and with its backslashes doubled as a Rust string's debug form has them; on
    /// Windows, in any case.
    /// </summary>
    public static string Scrubbed(string text, string home)
    {
        ArgumentNullException.ThrowIfNull(text);
        home = Path.TrimEndingDirectorySeparator(home ?? string.Empty);
        if (home.Length < 2)
        {
            return text;
        }

        // A longer name beginning with the home folder's, C:\Users\Ada beside C:\Users\Adam, is someone else's.
        string[] forms = [home.Replace("\\", "\\\\", StringComparison.Ordinal), home, home.Replace('\\', '/')];
        string pattern = $@"(?:{string.Join('|', forms.Distinct(StringComparer.Ordinal).Select(Regex.Escape))})(?![\w.-])";
        RegexOptions options = RegexOptions.CultureInvariant | (OperatingSystem.IsWindows() ? RegexOptions.IgnoreCase : RegexOptions.None);
        return Regex.Replace(text, pattern, "~", options, TimeSpan.FromSeconds(5));
    }

    /// <summary>
    /// <paramref name="text"/> where it has <paramref name="limit"/> characters at most; else its first lines up to
    /// <paramref name="head"/> characters and its last lines up to the rest, a line between saying how many were left out.
    /// </summary>
    public static string Shortened(string text, int limit, int head)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegative(head);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, head);
        if (text.Length <= limit)
        {
            return text;
        }

        // Whole lines either side: the beginning up to its last line's end, the end from its first line's beginning.
        int headEnd = text.LastIndexOf('\n', Math.Max(0, head - 1)) + 1;
        int tailStart = text.IndexOf('\n', text.Length - (limit - head));
        tailStart = tailStart < 0 ? text.Length : tailStart + 1;
        int left = 0;
        for (int at = headEnd; at < tailStart; at++)
        {
            left += text[at] == '\n' ? 1 : 0;
        }

        return string.Concat(text.AsSpan(0, headEnd), $"({left.ToString(CultureInfo.InvariantCulture)} lines are left out here)\n", text.AsSpan(tailStart));
    }

    /// <summary>The engine's version a session's says: <c>0.6.1</c> of <c>AbyssEngine 0.6.1</c>, 32 characters at most.</summary>
    public static string VersionOf(string version)
    {
        ArgumentNullException.ThrowIfNull(version);
        string bare = version.StartsWith(Prefix, StringComparison.Ordinal) ? version[Prefix.Length..] : version;
        bare = bare.Trim();
        return bare.Length > 32 ? bare[..32] : bare;
    }

    // As Send has it: signed in, the account's name, though the website may not have said it yet.
    private static string AccountOf(AccountViewModel account) => account.Token is null ? "none" : account.UserName ?? "signed in";

    private static string SystemOf() => $"{RuntimeInformation.OSDescription} {RuntimeInformation.OSArchitecture}";

    private static CrashReport ReportOf(EndedSession session, EngineAbout? engine, string? note, string log) =>
        new(session.Froze, VersionOf(session.Version), SystemOf(), engine?.Adapter, engine?.Backend, session.Started, note, log);

    private static IReadOnlyList<(string Name, string Value)> FactsOf(EndedSession session, EngineAbout? engine, string account) =>
    [
        ("Version", session.Version),
        ("Began", session.Started.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture)),
        ("System", SystemOf()),
        ("Graphics", engine?.Adapter is { } adapter ? (engine.Backend is { } backend ? $"{adapter}, {backend}" : adapter) : "none"),
        ("Account", account),
    ];
}
