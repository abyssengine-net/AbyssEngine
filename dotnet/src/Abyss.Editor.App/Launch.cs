using System.CommandLine;
using System.CommandLine.Parsing;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App;

/// <summary>What the editor was started with.</summary>
/// <param name="Project">The game to open: its folder, or its C# project file.</param>
/// <param name="Scene">A scene to open after it, relative to the game's assets or not.</param>
/// <param name="Problems">What could not be understood, to report once there is a log.</param>
/// <param name="Build">
/// A folder to build the game into and then quit; empty for its own <c>builds/&lt;profile&gt;</c>; null to
/// open it for editing.
/// </param>
/// <param name="Document">A UI document to open on its own after the editor opens, relative to the game's assets.</param>
/// <param name="Profile">The id of the Build Profile <c>--build</c> builds: <c>android-play</c>; null for the one the editor would pick.</param>
/// <remarks>
/// <para>
/// <c>--project</c> is the game's folder, <c>--scene</c> a scene to open at startup, and <c>--document</c>
/// a UI document to open on its own over it: what the Hub, a shortcut or a script starts an editor
/// with. <c>--build</c> is a folder to build the game into (pack and executable), after which the
/// editor quits with an exit code saying whether it worked: for scripts and build machines. Alone it
/// builds into the game's <c>builds/&lt;profile&gt;</c>, as Build Settings does, and <c>--profile</c>
/// names the Build Profile by its id (<c>web</c> for a browser page, while the game has the profiles of
/// one that never changed them).
/// </para>
/// <para>
/// It is parsed by System.CommandLine, each switch declared once with its argument, so
/// <c>--project=games/orbit</c> equals <c>--project games/orbit</c>; without its help and its
/// <c>--version</c> (here the build's), directives and response files, so a path starting with
/// <c>@</c> is a path. Nothing here throws: the editor is a windowed program with no console, and
/// cannot log until it has chosen which engine to load, so problems are kept and shown in the Logs
/// panel later.
/// </para>
/// </remarks>
internal sealed record Launch(string? Project, string? Scene, IReadOnlyList<string> Problems, string? Build = null, string? Document = null, string? Profile = null)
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
        var profile = Switch("--profile", "a Build Profile's id");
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
        foreach (Option option in (Option[])[project, scene, document, build, profile, version, versionCode, buildNumber, upload, play])
        {
            root.Options.Add(option);
        }

        ParseResult read = root.Parse(args, new ParserConfiguration { ResponseFileTokenReplacer = null, EnablePosixBundling = false });

        List<string> problems = [];
        foreach (Option<string> needing in (Option<string>[])[project, scene, document, profile, version, versionCode, buildNumber])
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
                "it takes --project <a game's folder>, --scene <a scene in it>, --document <a UI document in it>, --build [a folder to build it into], --profile <the Build Profile to build>, " +
                "--version <the build's version>, --android-version-code <the build's version code>, --ios-build-number <the build's build number>, --ios-upload and --google-play-upload [a track].");
        }

        BuildOverrides overrides = BuildOverrides.Of(read.GetValue(version), read.GetValue(versionCode), BuildOverrides.VersionSwitch, BuildOverrides.AndroidVersionCodeSwitch, out string? refused, read.GetValue(buildNumber));
        if (refused is not null)
        {
            problems.Add(refused + ".");
        }

        string? folder = read.GetResult(build) is { } asked ? asked.Tokens is [{ } given] ? given.Value : string.Empty : null;
        return new Launch(read.GetValue(project), read.GetValue(scene), problems, folder, read.GetValue(document), read.GetValue(profile))
        {
            Overrides = overrides with { IOSUpload = read.GetResult(upload) is not null, GooglePlayTrack = track },
        };

        static Option<string> Switch(string name, string takes) => new(name) { Arity = ArgumentArity.ZeroOrOne, Description = takes };
    }

    /// <summary>
    /// How to start the editor again on <paramref name="project"/> and <paramref name="scene"/>, as a
    /// restart does: <paramref name="program"/> - the process's own - with what <see cref="Read"/>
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
