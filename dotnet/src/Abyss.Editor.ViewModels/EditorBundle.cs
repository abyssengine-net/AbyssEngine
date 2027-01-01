using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The editor as a Mac app, <c>Abyss Engine.app</c>, which the Finder, the Dock and the menu bar show
/// by its name and icon; made from the editor's build folder, as <c>tools/mac-editor.cs</c> makes it
/// for the Hub.
/// </summary>
/// <remarks>
/// <para>
/// Only the program is in <c>Contents/MacOS</c>; the rest (assemblies, .NET runtime, libraries,
/// assets, SDK and packages) is in <c>Contents/Resources</c>, with the program bound to its assembly
/// there (<see cref="BoundTo"/>). .NET's host runs the assembly at the path written into it, relative
/// to itself, and finds the runtime beside that assembly (dotnet/runtime,
/// src/native/corehost/corehost.cpp, <c>exe_start</c>). Code signing treats every file in a code
/// folder as code, and an assembly is not a Mach-O file, so in <c>Contents/MacOS</c> it would carry
/// its signature in extended attributes, which a zip loses; in <c>Contents/Resources</c> each is
/// sealed by its hash in the app's own files.
/// </para>
/// <para>
/// Each Mach-O file in it (<see cref="Code"/>) and then the app are signed with the company's
/// Developer ID under the hardened runtime with <see cref="Entitlements"/>, and notarized; without
/// an identity they are signed ad hoc without the hardened runtime, as a game built on a Mac is. The
/// code inside the NuGet packages it carries is signed first, in the editor's folder
/// (<see cref="SignInside"/>), so the SDK published from there matches.
/// </para>
/// <para>
/// Nothing is written inside it while it runs, which would break its seal: the window layout is the
/// person's own (<see cref="EditorPreferences.LayoutFile"/>).
/// </para>
/// </remarks>
public static class EditorBundle
{
    /// <summary>What the Finder, the Dock and the menu bar call the editor.</summary>
    public const string Name = "Abyss Engine";

    /// <summary>The app's folder.</summary>
    public const string Folder = Name + MacBundle.Extension;

    /// <summary>The editor's program, as .NET made it.</summary>
    public const string Program = "AbyssEditor";

    /// <summary>The app's bundle identifier, the name of the editor's desktop entry on Linux.</summary>
    public const string Identifier = "net.nullsoftware.AbyssEditor";

    /// <summary>The program in the app, from the folder the app is in: what the Hub runs.</summary>
    public const string Executable = Folder + "/Contents/MacOS/" + Program;

    /// <summary>The assembly the program in the app runs, from where the program is.</summary>
    public const string BoundTo = "../Resources/" + Program + ".dll";

    /// <summary>The app's icon, in <c>Contents/Resources</c>.</summary>
    public const string Icon = Program + ".icns";

    // The room .NET's host keeps in its program for the path it runs, the zero that ends it included
    // (corehost.cpp, is_exe_enabled_for_execution: EMBED_MAX).
    private const int Room = 1025;

    /// <summary>
    /// What the app may do under the hardened runtime: .NET compiles code as it runs, into memory it
    /// writes and then runs; and the editor loads libraries signed by nobody or by others - a game's
    /// Rust, built on the Mac, and its packages'.
    /// </summary>
    public static string Entitlements { get; } = MacBundle.Plist(
    [
        ("com.apple.security.cs.allow-jit", true),
        ("com.apple.security.cs.allow-unsigned-executable-memory", true),
        ("com.apple.security.cs.disable-library-validation", true),
    ]);

    /// <summary>
    /// Makes <see cref="Folder"/> in <paramref name="into"/> of the editor built in
    /// <paramref name="editor"/>, copied into it, its program bound to its assembly in
    /// <c>Contents/Resources</c>, with its <c>Info.plist</c> and its icon; an app made there before goes
    /// first. The editor's folder is left as it was.
    /// </summary>
    /// <param name="editor">The folder the editor was built into.</param>
    /// <param name="into">Where the app goes: not inside the editor's folder.</param>
    /// <param name="version">The engine's version, <c>0.8.0</c>, the app's.</param>
    /// <param name="icons">Its icon as a PNG at each of <see cref="MacBundle.IconSizes"/>; none for macOS's own.</param>
    /// <returns>The app, its whole path.</returns>
    /// <exception cref="IOException">The program is not there or cannot be bound, the app would be inside the editor, or a file could not be copied or written.</exception>
    public static string Make(string editor, string into, string version, IReadOnlyDictionary<int, byte[]> icons)
    {
        ArgumentException.ThrowIfNullOrEmpty(editor);
        ArgumentException.ThrowIfNullOrEmpty(into);
        ArgumentException.ThrowIfNullOrEmpty(version);
        ArgumentNullException.ThrowIfNull(icons);

        editor = Path.GetFullPath(editor);
        string program = Path.Combine(editor, Program);
        if (!File.Exists(program))
        {
            throw new IOException($"{program}, the editor's program, is not there to make an app of");
        }

        string app = Path.GetFullPath(Path.Combine(into, Folder));
        if (app.StartsWith(editor + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new IOException($"{app} would be inside the editor it is made of, {editor}");
        }

        if (Directory.Exists(app))
        {
            Directory.Delete(app, recursive: true);
        }

        string contents = Path.Combine(app, "Contents");
        string code = Path.Combine(contents, "MacOS");
        string resources = Path.Combine(contents, "Resources");
        Directory.CreateDirectory(code);
        Directory.CreateDirectory(resources);

        string bound = Path.Combine(code, Program);
        File.WriteAllBytes(bound, Rebound(File.ReadAllBytes(program), Program + ".dll", BoundTo));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(bound, File.GetUnixFileMode(program));
        }

        Copy(editor, resources, program);

        string? icon = null;
        if (icons.Count > 0)
        {
            icon = Icon;
            File.WriteAllBytes(Path.Combine(resources, icon), MacBundle.Icns(icons));
        }

        File.WriteAllText(Path.Combine(contents, "Info.plist"), InfoPlist(version, icon), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(contents, "PkgInfo"), "APPL????");
        return app;
    }

    /// <summary>
    /// The editor's icon as <see cref="Make"/> takes it, a PNG at each of <see cref="MacBundle.IconSizes"/>:
    /// its two layers on Apple's white plate, made as a game's Mac icon is.
    /// </summary>
    /// <param name="background">The background layer's image.</param>
    /// <param name="foreground">The foreground layer's image.</param>
    /// <exception cref="Native.AbyssException">An image cannot be read.</exception>
    public static IReadOnlyDictionary<int, byte[]> Icons(string background, string foreground)
    {
        ArgumentException.ThrowIfNullOrEmpty(background);
        ArgumentException.ThrowIfNullOrEmpty(foreground);

        var icons = new Dictionary<int, byte[]>();
        foreach (int size in MacBundle.IconSizes)
        {
            icons[size] = LayeredIcon.MacPng(background, 0xFFFFFFFF, foreground, size);
        }

        return icons;
    }

    /// <summary>
    /// What the app's <c>Info.plist</c> says of it: its name, identifier, program and icon, the engine's
    /// version as three numbers, that it is a developer's tool, the oldest macOS it runs on, and the
    /// copyright the editor's assemblies carry.
    /// </summary>
    /// <param name="version">The engine's version, <c>0.8.0</c>.</param>
    /// <param name="icon">Its icon's file in <c>Contents/Resources</c>; null for none.</param>
    public static string InfoPlist(string version, string? icon)
    {
        ArgumentException.ThrowIfNullOrEmpty(version);

        string numbers = version.Split('-', '+')[0];
        return MacBundle.Plist(
        [
            ("CFBundleDevelopmentRegion", "en"),
            ("CFBundleDisplayName", Name),
            ("CFBundleExecutable", Program),
            ("CFBundleIconFile", icon),
            ("CFBundleIdentifier", Identifier),
            ("CFBundleInfoDictionaryVersion", "6.0"),
            ("CFBundleName", Name),
            ("CFBundlePackageType", "APPL"),
            ("CFBundleShortVersionString", numbers),
            ("CFBundleVersion", numbers),
            ("LSApplicationCategoryType", "public.app-category.developer-tools"),
            ("LSMinimumSystemVersion", MacBundle.MinimumSystem),
            ("NSHighResolutionCapable", true),
            ("NSHumanReadableCopyright", AboutViewModel.Copyright is { Length: > 0 } copyright ? copyright : null),
        ]);
    }

    /// <summary>
    /// The program .NET made, bound to <paramref name="to"/> where it was bound to <paramref name="from"/>:
    /// the path it runs, relative to itself, written where the build wrote it and ended by a zero, in the
    /// room .NET's host keeps for it, zeros after the path it had.
    /// </summary>
    /// <param name="program">The program's bytes.</param>
    /// <param name="from">The assembly it is bound to, <c>AbyssEditor.dll</c>.</param>
    /// <param name="to">The path to bind it to.</param>
    /// <exception cref="IOException">It is bound to <paramref name="from"/> nowhere or more than once, or there is no room for <paramref name="to"/>.</exception>
    public static byte[] Rebound(byte[] program, string from, string to)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentException.ThrowIfNullOrEmpty(from);
        ArgumentException.ThrowIfNullOrEmpty(to);

        byte[] old = Encoding.UTF8.GetBytes(from + "\0");
        byte[] now = Encoding.UTF8.GetBytes(to + "\0");
        int at = program.AsSpan().IndexOf(old);
        if (at < 0 || program.AsSpan(at + 1).IndexOf(old) >= 0)
        {
            throw new IOException($"the program is not bound to {from} once, so it cannot be bound to {to}");
        }

        int span = Math.Max(old.Length, now.Length);
        if (now.Length > Room || at + span > program.Length || program.AsSpan(at + old.Length, span - old.Length).ContainsAnyExcept((byte)0))
        {
            throw new IOException($"the program has no room after {from} for {to}");
        }

        byte[] bound = (byte[])program.Clone();
        bound.AsSpan(at, span).Clear();
        now.CopyTo(bound, at);
        return bound;
    }

    /// <summary>
    /// Every Mach-O file in the app but its program, which is signed with the app: the libraries, the
    /// runtime's own and the packages', and the runtime's tools, each signed by itself first.
    /// </summary>
    /// <param name="app">The app, its whole path.</param>
    public static IReadOnlyList<string> Code(string app)
    {
        ArgumentException.ThrowIfNullOrEmpty(app);

        var code = new List<string>();
        byte[] start = new byte[4];
        foreach (string file in Directory.EnumerateFiles(Path.Combine(app, "Contents", "Resources"), "*", SearchOption.AllDirectories))
        {
            using FileStream read = File.OpenRead(file);
            if (read.ReadAtLeast(start, start.Length, throwOnEndOfStream: false) == start.Length && IsMachO(start))
            {
                code.Add(file);
            }
        }

        code.Sort(StringComparer.Ordinal);
        return code;
    }

    /// <summary>
    /// Signs each Mach-O file inside a zip - a NuGet package the editor carries, the SDK's library for a
    /// Mac - with <paramref name="sign"/>, which signs a file where it is, and puts it back under its
    /// name, its date and what it may do: Apple's notary looks inside a package and refuses one holding
    /// code nobody signed. The rest of the zip is left as it was.
    /// </summary>
    /// <param name="archive">The zip, its whole path.</param>
    /// <param name="sign">Signs the file at the path it is given; false where it could not.</param>
    /// <returns>The files signed, by their names in the zip.</returns>
    /// <exception cref="IOException">One was not signed; the zip is left as it was.</exception>
    public static IReadOnlyList<string> SignInside(string archive, Func<string, bool> sign)
    {
        ArgumentException.ThrowIfNullOrEmpty(archive);
        ArgumentNullException.ThrowIfNull(sign);

        // Each signed first and the zip written after, so one that fails leaves it untouched.
        string folder = Path.Combine(Path.GetTempPath(), $"abyss-sign-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            var signed = new List<(string Name, string File, DateTimeOffset Date, int Mode)>();
            using (ZipArchive read = ZipFile.OpenRead(archive))
            {
                byte[] start = new byte[4];
                foreach (ZipArchiveEntry entry in read.Entries)
                {
                    using (Stream bytes = entry.Open())
                    {
                        if (bytes.ReadAtLeast(start, start.Length, throwOnEndOfStream: false) < start.Length || !IsMachO(start))
                        {
                            continue;
                        }
                    }

                    string file = Path.Combine(folder, signed.Count.ToString(CultureInfo.InvariantCulture));
                    entry.ExtractToFile(file);
                    if (!sign(file))
                    {
                        throw new IOException($"{entry.FullName} in {archive} was not signed");
                    }

                    signed.Add((entry.FullName, file, entry.LastWriteTime, entry.ExternalAttributes));
                }
            }

            if (signed.Count > 0)
            {
                using ZipArchive write = ZipFile.Open(archive, ZipArchiveMode.Update);
                foreach ((string name, string file, DateTimeOffset date, int mode) in signed)
                {
                    write.GetEntry(name)!.Delete();
                    ZipArchiveEntry again = write.CreateEntryFromFile(file, name, CompressionLevel.Optimal);
                    again.LastWriteTime = date;
                    again.ExternalAttributes = mode;
                }
            }

            return [.. signed.Select(each => each.Name)];
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Whether a file starting with <paramref name="start"/> is Mach-O: a library or program of one architecture, either byte order, or of several.</summary>
    public static bool IsMachO(ReadOnlySpan<byte> start) =>
        start.Length >= 4 && BinaryPrimitives.ReadUInt32BigEndian(start) is 0xFEEDFACE or 0xFEEDFACF or 0xCEFAEDFE or 0xCFFAEDFE or 0xCAFEBABE or 0xCAFEBABF;

    /// <summary>Whether <paramref name="program"/> runs from inside a Mac app: <c>Name.app/Contents/MacOS/program</c>.</summary>
    public static bool RunsFromApp(string? program)
    {
        if (program is not { Length: > 0 })
        {
            return false;
        }

        string? code = Path.GetDirectoryName(program);
        string? contents = Path.GetDirectoryName(code);
        string? app = Path.GetDirectoryName(contents);
        return Path.GetFileName(code) == "MacOS"
            && Path.GetFileName(contents) == "Contents"
            && app is not null && app.EndsWith(MacBundle.Extension, StringComparison.OrdinalIgnoreCase);
    }

    // The editor's folder copied, every file but its program, keeping what each may do.
    private static void Copy(string from, string to, string program)
    {
        foreach (string folder in Directory.EnumerateDirectories(from, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, folder)));
        }

        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            if (file != program)
            {
                File.Copy(file, Path.Combine(to, Path.GetRelativePath(from, file)));
            }
        }
    }
}
