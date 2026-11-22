using System.CommandLine;
using System.CommandLine.Parsing;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App;

/// <summary>What the editor was started with.</summary>
/// <param name="Project">The game to open: its folder, or its C# project file.</param>
/// <param name="Scene">A scene to open once it has, relative to the game's assets or not.</param>
/// <param name="Problems">What could not be understood, to be said once there is a log to say it in.</param>
/// <param name="Build">
/// A folder to build the game into, and then quit; empty for its own <c>builds/&lt;platform&gt;</c>; null to open
/// it to be edited.
/// </param>
/// <param name="Document">A UI document to open on its own once the editor has, relative to the game's assets.</param>
/// <param name="Platform">What <c>--build</c> builds for: <c>web</c>, or a desktop's folder or name; null for the one the editor runs on.</param>
/// <remarks>
/// <para>
/// <c>--project</c> is the folder a game is in, <c>--scene</c> a scene the editor opens as it
/// starts, and <c>--document</c> a UI document it opens on its own over that scene: what the Hub, a
/// shortcut or a script starts an editor with.
/// </para>
/// <para>
/// <c>--build</c> is a folder the game is built into — its pack and its executable — after which the
/// editor quits, saying in its exit code whether it was: what a script or a build machine runs. On
/// its own, it builds into the game's own <c>builds/&lt;platform&gt;</c>, as Build Settings does. <c>--platform</c>
/// says what for, as Build Settings' platforms are called — <c>web</c> for a page a browser plays.
/// </para>
/// <para>
/// Read by .NET's own parser, System.CommandLine, each switch declared once with what it takes, so
/// <c>--project=games/orbit</c> reads as <c>--project games/orbit</c> does. Without its help, its
/// <c>--version</c>, which is the build's here, its directives, and its response files, so a path
/// that starts with <c>@</c> is a path.
/// </para>
/// <para>
/// <b>Nothing here throws.</b> The editor is a windowed program with no console to print to, and
/// it cannot write to its log until it has chosen which engine to load — so a problem is kept, and
/// said in the Logs panel when there is one.
/// </para>
/// </remarks>
internal sealed record Launch(string? Project, string? Scene, IReadOnlyList<string> Problems, string? Build = null, string? Document = null, string? Platform = null)
{
    /// <summary>What a build is told past what the game's Player says, on the command line: <c>--version</c>, <c>--android-version-code</c> and <c>--ios-build-number</c>.</summary>
    public BuildOverrides Overrides { get; init; } = BuildOverrides.None;

    /// <summary>Reads the command line.</summary>
    public static Launch Read(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        // Each takes a value or none, so a switch is never taken for the value of the one before it,
        // as one that must have a value would take it; one without is said below. --build alone,
        // last or before another switch, is the game's own builds folder.
        var project = Switch("--project", "a path");
        var scene = Switch("--scene", "a path");
        var document = Switch("--document", "a path");
        var platform = Switch("--platform", "a platform");
        var version = Switch(BuildOverrides.VersionSwitch, "a version");
        var versionCode = Switch(BuildOverrides.AndroidVersionCodeSwitch, "a version code");
        var buildNumber = Switch(BuildOverrides.IOSBuildNumberSwitch, "a build number");
        var build = Switch("--build", "a folder");
        var upload = Switch(BuildOverrides.IOSUploadSwitch, "nothing");
        var play = Switch(BuildOverrides.GooglePlayUploadSwitch, "a track");

        // What is not one of these is kept, not refused, to be said as the editor says it.
        var root = new RootCommand { TreatUnmatchedTokensAsErrors = false };
        root.Options.Clear();
        root.Directives.Clear();
        foreach (Option option in (Option[])[project, scene, document, build, platform, version, versionCode, buildNumber, upload, play])
        {
            root.Options.Add(option);
        }

        ParseResult read = root.Parse(args, new ParserConfiguration { ResponseFileTokenReplacer = null, EnablePosixBundling = false });

        List<string> problems = [];
        foreach (Option<string> needing in (Option<string>[])[project, scene, document, platform, version, versionCode, buildNumber])
        {
            if (read.GetResult(needing) is { Tokens.Count: 0 })
            {
                problems.Add($"{needing.Name} needs {needing.Description} after it.");
            }
        }

        if (read.GetResult(upload) is { Tokens.Count: > 0 })
        {
            problems.Add($"{upload.Name} takes nothing after it.");
        }

        // A track named, or internal testing where none is.
        string? track = read.GetResult(play) is null ? null : read.GetValue(play) is { Length: > 0 } named ? named : BuildSettings.DefaultAndroidTrack;
        if (track is not null && !BuildSettings.AndroidTracks.Contains(track))
        {
            problems.Add($"{play.Name} takes a track of {string.Join(", ", BuildSettings.AndroidTracks)}, not '{track}'.");
            track = null;
        }

        problems.AddRange(read.Errors.Select(error => error.Message));

        foreach (string unknown in read.UnmatchedTokens)
        {
            problems.Add(
                $"'{unknown}' is not an argument the editor knows; " +
                "it takes --project <a game's folder>, --scene <a scene in it>, --document <a UI document in it>, --build [a folder to build it into], --platform <what to build it for>, " +
                "--version <the build's version>, --android-version-code <the build's version code>, --ios-build-number <the build's build number>, --ios-upload and --google-play-upload [a track].");
        }

        BuildOverrides overrides = BuildOverrides.Of(read.GetValue(version), read.GetValue(versionCode), BuildOverrides.VersionSwitch, BuildOverrides.AndroidVersionCodeSwitch, out string? refused, read.GetValue(buildNumber));
        if (refused is not null)
        {
            problems.Add(refused + ".");
        }

        string? folder = read.GetResult(build) is { } asked ? asked.Tokens is [{ } given] ? given.Value : string.Empty : null;
        return new Launch(read.GetValue(project), read.GetValue(scene), problems, folder, read.GetValue(document), read.GetValue(platform))
        {
            Overrides = overrides with { IOSUpload = read.GetResult(upload) is not null, GooglePlayTrack = track },
        };

        static Option<string> Switch(string name, string takes) => new(name) { Arity = ArgumentArity.ZeroOrOne, Description = takes };
    }

    /// <summary>
    /// How to start the editor again on <paramref name="project"/> and <paramref name="scene"/>, as a
    /// restart does: <paramref name="program"/> — the process's own — with what <see cref="Read"/>
    /// reads as them, and before them <paramref name="assembly"/>, the editor's own, where the
    /// program is the .NET host that runs it (<c>dotnet</c>) and not the editor's executable.
    /// </summary>
    /// <param name="program">The program this process is.</param>
    /// <param name="assembly">The editor's assembly.</param>
    /// <param name="project">The game open, or null for none.</param>
    /// <param name="scene">The scene open, as a file, or null for one never saved, which the game's starting scene stands in for.</param>
    public static System.Diagnostics.ProcessStartInfo Again(string program, string assembly, string? project, string? scene)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(assembly);

        var start = new System.Diagnostics.ProcessStartInfo(program) { UseShellExecute = false };
        if (Path.GetFileNameWithoutExtension(program).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            start.ArgumentList.Add(assembly);
        }

        if (project is { Length: > 0 })
        {
            start.ArgumentList.Add("--project");
            start.ArgumentList.Add(project);

            if (scene is { Length: > 0 })
            {
                start.ArgumentList.Add("--scene");
                start.ArgumentList.Add(scene);
            }
        }

        return start;
    }
}
