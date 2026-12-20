using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using Abyss.Core;
using Abyss.Editor.ViewModels;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Abyss.Editor.Agents;

/// <remarks>
/// The tool that builds the game, as Build Settings' Build does: the profile asked for shown in the window and built
/// into its folder from the files as they are saved, answered once the build has ended; other calls are answered
/// meanwhile, as the editor goes on while it builds. A call cut short leaves the build going: an agent's client may
/// give up on a call within a minute, and a build compiles for minutes, which would be lost. editor_state says how
/// far it has come, and how it ended.
/// </remarks>
public sealed partial class EditorTools
{
    /// <summary>The most errors, and the most warnings, an answer about a build carries; <see cref="Logs"/> gives the rest.</summary>
    public const int SaidProblems = 20;

    /// <summary>How long <see cref="Build"/> waits for its build to end: the first after the engine changed compiles the engine too.</summary>
    public TimeSpan GameBuildPatience { get; init; } = TimeSpan.FromHours(1);

    /// <summary>How often <see cref="Build"/> tells the agent's client how far its build has come.</summary>
    public TimeSpan ProgressEvery { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>The <c>build</c> tool.</summary>
    [McpServerTool(Name = "build", Title = "Build the game", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Builds the game for a Build Profile into its folder, builds/<id>, as Build Settings' Build does, from its files as they are saved (save_scene first), and answers once it has ended: whether it built, what it made (an executable, a web page, an app), how long it took, and what went wrong as the compiler and the platform's tools wrote it. Says how far it has come as it goes. Never uploads to a store, whatever the profile says. Refused, with what is missing, where this editor cannot build the profile now. A call cut short leaves the build going: editor_state says how far it has come, and how it ended.")]
    public async Task<string> Build(
        [Description("The Build Profile, by its id or its name as settings/build.json gives them; none for the one Build Settings shows.")] string? profile = null,
        IProgress<ProgressNotificationValue>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var ended = new TaskCompletionSource<GameBuilt>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Landed(GameBuilt built) => ended.TrySetResult(built);

        try
        {
            BuildProfile building = await Call(nameof(Build), token => _engine.Ask(_ => Started(profile, Landed, ended.Task), token), cancellationToken).ConfigureAwait(false);
            GameBuilt built = await Waited(building, ended.Task, progress, cancellationToken).ConfigureAwait(false);
            return await Call(nameof(Build), token => _engine.Ask(_ => Ended(building, built).ToJsonString(Written), token), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            // Taking a handler off an event holds from any thread; a build that lands meanwhile sets what no one reads.
            _editor.Build.Built -= Landed;
        }
    }

    /// <summary>
    /// Waits for the build of <paramref name="profile"/> to end, saying how far it has come every <see cref="ProgressEvery"/>:
    /// told to the status line as a call, but holding up no other, as the editor goes on while it builds.
    /// </summary>
    private async Task<GameBuilt> Waited(BuildProfile profile, Task<GameBuilt> ended, IProgress<ProgressNotificationValue>? progress, CancellationToken cancellationToken)
    {
        _editor.Agents.Called(Named(nameof(Build)));
        try
        {
            using var giveUp = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            giveUp.CancelAfter(GameBuildPatience);
            var clock = Stopwatch.StartNew();
            while (!ended.IsCompleted)
            {
                await Task.WhenAny(ended, Task.Delay(ProgressEvery, giveUp.Token)).ConfigureAwait(false);
                if (ended.IsCompleted)
                {
                    break;
                }

                giveUp.Token.ThrowIfCancellationRequested();
                if (progress is not null && await _engine.Ask(_ => _editor.BuildSettings.Working, giveUp.Token).ConfigureAwait(false) is { } working)
                {
                    progress.Report(new ProgressNotificationValue { Progress = (float)clock.Elapsed.TotalSeconds, Message = working });
                }
            }

            return await ended.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new McpException(string.Create(
                CultureInfo.InvariantCulture,
                $"{profile.Name} is still being built after {GameBuildPatience.TotalMinutes:0} minutes: editor_state says how far it has come, and how it ended once it has"));
        }
        finally
        {
            _editor.Agents.Ended();
        }
    }

    /// <summary>
    /// Shows <paramref name="asked"/> in Build Settings and starts building it, <paramref name="landed"/> told once it
    /// has ended; refused, with why, where it cannot be built now, the window showing what it did.
    /// </summary>
    private BuildProfile Started(string? asked, Action<GameBuilt> landed, Task ended)
    {
        Unasked();
        if (_editor.Build.Busy)
        {
            throw new McpException($"{_editor.Build.Profile.Name} is being built: editor_state says how far it has come, and how it ended once it has");
        }

        // Read again, as the window reads them as it opens: the agent may have changed settings/build.json, or the
        // developer installed what a platform needs.
        BuildSettingsViewModel settings = _editor.BuildSettings;
        settings.Reload();
        if (settings.Problem is { } unread)
        {
            throw new McpException(unread);
        }

        BuildProfile before = settings.Shown;
        BuildProfile profile = asked is null ? before : ProfileNamed(settings, asked);
        settings.Show(profile);
        if (settings.CannotBuild is { } why)
        {
            settings.Show(before);
            throw new McpException(why);
        }

        _editor.Build.Built += landed;
        settings.Build(andRun: false, upload: false);

        // Not busy, as one the game's Player refused before anything was compiled has landed already.
        if (!_editor.Build.Busy && !ended.IsCompleted)
        {
            _editor.Build.Built -= landed;
            throw new McpException($"{profile.Name} was not built: the build did not start");
        }

        return profile;
    }

    /// <summary>The Build Profile <paramref name="asked"/> names, by its id or its name; refused, with the profiles there are, where none is.</summary>
    private static BuildProfile ProfileNamed(BuildSettingsViewModel settings, string asked)
    {
        string named = asked.Trim();
        return settings.Profiles.FirstOrDefault(profile => string.Equals(profile.Id, named, StringComparison.OrdinalIgnoreCase))
            ?? settings.Profiles.FirstOrDefault(profile => string.Equals(profile.Name, named, StringComparison.OrdinalIgnoreCase))
            ?? throw new McpException($"the game has no Build Profile {named}: its profiles are {string.Join(", ", settings.Profiles.Select(profile => $"{profile.Id} ({profile.Name})"))}");
    }

    /// <summary>The game's build under way and how far it has come, or how the last one ended, as editor_state says it; null before any.</summary>
    private JsonObject? GameBuild() =>
        _editor.Build.Busy
            ? new JsonObject { ["profile"] = _editor.Build.Profile.Id, ["working"] = _editor.BuildSettings.Working }
            : _editor.Build.Last is { } last ? Ended(_editor.Build.Profile, last) : null;

    /// <summary>How a build of <paramref name="profile"/> ended: what it made, or what went wrong, and what it warned of beside.</summary>
    private JsonObject Ended(BuildProfile profile, GameBuilt built)
    {
        // What the pack left out or could not take, then what the executable's build said beside it.
        List<string> warnings = [.. built.Pack is { Written: not null } pack ? pack.Notes : [], .. built.Notes];
        return new JsonObject
        {
            ["profile"] = profile.Id,
            ["platform"] = profile.Platform,
            ["built"] = built.Succeeded,
            ["output"] = built.Succeeded ? Relative(built.Executable!) : null,
            ["took"] = Math.Round(built.Took.TotalSeconds, 1),
            ["errors"] = new JsonArray([.. built.Errors.Take(SaidProblems).Select(error => (JsonNode?)error)]),
            ["warnings"] = new JsonArray([.. warnings.Take(SaidProblems).Select(warning => (JsonNode?)warning)]),
            ["more"] = Math.Max(0, built.Errors.Count - SaidProblems) + Math.Max(0, warnings.Count - SaidProblems),
        };
    }
}
