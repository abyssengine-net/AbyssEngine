using System.Reflection;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>Which of Help ▸ About's tabs is shown.</summary>
public enum AboutTab
{
    /// <summary>The versions of what the editor runs on, as Copy Version Info copies them.</summary>
    Version,

    /// <summary>The main things the editor is built on that are other people's, with their licenses.</summary>
    ThirdParty,

    /// <summary>The engine's own license.</summary>
    License,
}

/// <summary>One thing the editor is built on that is someone else's, as Help ▸ About lists it.</summary>
/// <param name="Name">What it is called.</param>
/// <param name="License">Its license, as its project says it: <c>MIT or Apache-2.0</c>.</param>
/// <param name="Page">Its project's page, where its license is in full.</param>
public sealed record AboutComponent(string Name, string License, Uri Page);

/// <summary>
/// Help ▸ About: the engine's name, the editor's version and the copyright, the website, and three
/// tabs — the versions of what it runs on, which Copy Version Info copies for a bug report; the
/// main things it is built on that are other people's, each with its license and its page; and the
/// engine's own license.
/// </summary>
/// <remarks>
/// <para>
/// <b>The copyright is the assembly's own</b>, which every assembly of the engine is given from one
/// place (<c>dotnet/Directory.Build.props</c>), so the window and the executable's details never
/// say two things.
/// </para>
/// <para>
/// <b>Not every crate and package</b>: the list is what a person would know the editor by, each
/// link the project's page with its license in full. Every one, with its license's text, is in the
/// editor's own <c>THIRD-PARTY-NOTICES.txt</c>, which a shipped editor carries and the tab opens
/// (<see cref="Notices"/>), as a built game carries its own.
/// </para>
/// </remarks>
public sealed class AboutViewModel : ObservableObject
{
    private bool _isOpen;
    private AboutTab _tab;

    /// <summary>Whether the window is open.</summary>
    public bool IsOpen
    {
        get => _isOpen;
        private set => Set(ref _isOpen, value);
    }

    /// <summary>The tab shown.</summary>
    public AboutTab Tab
    {
        get => _tab;
        set => Set(ref _tab, value);
    }

    /// <summary>What the engine says of itself, as it was asked last: when the window opened.</summary>
    public EngineAbout? Engine { get; set; }

    /// <summary>
    /// Asks the engine what it says of itself, each time the window opens: its graphics adapter is
    /// chosen as its renderer is made, which may be after the editor has its world. None, for no world.
    /// </summary>
    public Func<EngineAbout>? AskEngine { get; set; }

    /// <summary>Raised with a page to open in the browser: the website, or a project's page.</summary>
    public event Action<Uri>? Browse;

    /// <summary>The website.</summary>
    public static Uri Website { get; } = new("https://abyssengine.net");

    /// <summary>The copyright, as the editor's assemblies carry it: <c>© Null Software LLC, 2026</c>.</summary>
    public static string Copyright { get; } =
        typeof(AboutViewModel).Assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright ?? string.Empty;

    /// <summary>The engine's license, as its repository has it.</summary>
    public const string License = "MIT or Apache-2.0";

    /// <summary>
    /// The main things the editor and the engine are built on that are other people's, in the order
    /// a person would look for them, each with its license and its page.
    /// </summary>
    public static IReadOnlyList<AboutComponent> Components { get; } =
    [
        new("Bevy", "MIT or Apache-2.0", new Uri("https://bevyengine.org")),
        new("wgpu", "MIT or Apache-2.0", new Uri("https://wgpu.rs")),
        new("Dear ImGui", "MIT", new Uri("https://github.com/ocornut/imgui")),
        new("ImGui.NET", "MIT", new Uri("https://github.com/ImGuiNET/ImGui.NET")),
        new(".NET", "MIT", new Uri("https://github.com/dotnet/runtime")),
        new("Roslyn", "MIT", new Uri("https://github.com/dotnet/roslyn")),
        new("System.CommandLine", "MIT", new Uri("https://github.com/dotnet/command-line-api")),
        new("Kira", "MIT or Apache-2.0", new Uri("https://github.com/tesselode/kira")),
        new("Symphonia", "MPL-2.0", new Uri("https://github.com/pdeljanov/Symphonia")),
        new("Box2D", "MIT", new Uri("https://box2d.org")),
        new("Jolt Physics", "MIT", new Uri("https://github.com/jrouwe/JoltPhysics")),
        new("Arm ASTC Encoder", "Apache-2.0", new Uri("https://github.com/ARM-software/astc-encoder")),
        new("ufbx", "MIT or Unlicense", new Uri("https://github.com/ufbx/ufbx")),
        new("bevy_flair", "MIT or Apache-2.0", new Uri("https://github.com/eckz/bevy_flair")),
        new("Servo's cssparser", "MPL-2.0", new Uri("https://github.com/servo/rust-cssparser")),
        new("nativefiledialog-extended", "zlib", new Uri("https://github.com/btzy/nativefiledialog-extended")),
        new("Roboto", "SIL Open Font License 1.1", new Uri("https://github.com/googlefonts/roboto-classic")),
        new("Noto Sans", "SIL Open Font License 1.1", new Uri("https://notofonts.github.io")),
        new("Phosphor Icons", "MIT", new Uri("https://phosphoricons.com")),
        new("Unicode CLDR and Character Database", "Unicode License v3", new Uri("https://www.unicode.org")),
    ];

    /// <summary>
    /// What the editor runs on, a name and a value each: the editor's version, Bevy, .NET, the
    /// system, and the graphics adapter and API.
    /// </summary>
    public IReadOnlyList<(string Name, string Value)> Facts =>
    [
        ("Editor", EngineVersion.Current),
        ("Bevy", Engine?.Bevy is { Length: > 0 } bevy ? bevy : "unknown"),
        (".NET", RuntimeInformation.FrameworkDescription),
        ("System", $"{RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})"),
        ("Graphics", Engine?.Adapter is { } adapter ? (Engine.Backend is { } backend ? $"{adapter}, {backend}" : adapter) : "none"),
    ];

    /// <summary>What Copy Version Info copies: <see cref="Facts"/>, a line each, headed by the engine's name.</summary>
    public string VersionInfo =>
        string.Join('\n', Facts.Select(fact => $"{fact.Name}: {fact.Value}").Prepend($"AbyssEngine {EngineVersion.Current}"));

    /// <summary>Opens the window on its first tab.</summary>
    public void Open()
    {
        Engine = AskEngine?.Invoke() ?? Engine;
        Tab = AboutTab.Version;
        IsOpen = true;
    }

    /// <summary>Closes the window.</summary>
    public void Close() => IsOpen = false;

    /// <summary>Opens a page in the browser: the website, or a project's page.</summary>
    public void Visit(Uri page)
    {
        ArgumentNullException.ThrowIfNull(page);
        Browse?.Invoke(page);
    }

    /// <summary>
    /// The editor's own notices beside it, of everything it carries that is other people's
    /// (<see cref="ThirdPartyNotices.ComposeEditor"/>), which an editor shipped by the Hub has; null for
    /// one built where it is run, which has none.
    /// </summary>
    public string? Notices { get; init; } = Beside(ThirdPartyNotices.FileName);

    /// <summary>Raised with a file to open as the system opens one of its kind: the editor's notices.</summary>
    public event Action<string>? OpenFile;

    /// <summary>Opens the editor's notices, where it has them.</summary>
    public void OpenNotices()
    {
        if (Notices is { } file)
        {
            OpenFile?.Invoke(file);
        }
    }

    /// <summary>A file beside the editor, if it is there.</summary>
    private static string? Beside(string name) =>
        Path.Combine(AppContext.BaseDirectory, name) is { } path && File.Exists(path) ? path : null;
}
