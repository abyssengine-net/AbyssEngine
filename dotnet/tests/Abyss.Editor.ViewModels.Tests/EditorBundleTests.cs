using System.IO.Compression;
using System.Text;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The editor made a Mac app: its program alone in <c>Contents/MacOS</c>, bound to its assembly in
/// <c>Contents/Resources</c> with the rest of it, its <c>Info.plist</c>, which files in it are signed
/// as code, and what it may do under the hardened runtime.
/// </summary>
public sealed class EditorBundleTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"abyss-editor-bundle-{Guid.NewGuid():N}");

    public EditorBundleTests() => Directory.CreateDirectory(_folder);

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

    // A program as .NET binds one: its code, then the path it runs in the room its host keeps, zeros after.
    private static byte[] Program(string boundTo)
    {
        byte[] path = Encoding.UTF8.GetBytes(boundTo);
        byte[] program = new byte[4096];
        program.AsSpan(0, 4).Fill(0xCF);
        path.CopyTo(program, 1000);
        program.AsSpan(3000).Fill(0x7A);
        return program;
    }

    /// <summary>
    /// Everything the editor was built with is copied into <c>Contents/Resources</c>, folders and all, but
    /// its program, which alone is in <c>Contents/MacOS</c>, bound there to the assembly beside the rest;
    /// the icon is with them, <c>Info.plist</c> and <c>PkgInfo</c> beside; the editor's folder is left as
    /// it was, and an app made before is made again in its place.
    /// </summary>
    [Fact]
    public void TheEditorIsCopiedIntoTheAppItsProgramAloneItsCode()
    {
        string editor = Path.Combine(_folder, "editor");
        Directory.CreateDirectory(Path.Combine(editor, "assets", "fonts"));
        File.WriteAllBytes(Path.Combine(editor, EditorBundle.Program), Program("AbyssEditor.dll"));
        File.WriteAllText(Path.Combine(editor, "AbyssEditor.dll"), "the editor");
        File.WriteAllText(Path.Combine(editor, "libcoreclr.dylib"), "the runtime");
        File.WriteAllText(Path.Combine(editor, "assets", "fonts", "Roboto.ttf"), "a font");
        File.WriteAllText(Path.Combine(editor, ThirdPartyNotices.FileName), "licenses");
        string[] built = [.. Directory.EnumerateFileSystemEntries(editor, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];

        string stale = Path.Combine(_folder, EditorBundle.Folder, "Contents", "MacOS", "stale");
        Directory.CreateDirectory(Path.GetDirectoryName(stale)!);
        File.WriteAllText(stale, "from before");

        var icons = new Dictionary<int, byte[]> { [16] = [1, 2, 3] };
        string app = EditorBundle.Make(editor, _folder, "0.8.0", icons);

        Assert.Equal(Path.Combine(_folder, "Abyss Engine.app"), app);
        string code = Path.Combine(app, "Contents", "MacOS");
        string resources = Path.Combine(app, "Contents", "Resources");
        Assert.Equal([EditorBundle.Program], Directory.EnumerateFileSystemEntries(code).Select(Path.GetFileName));
        Assert.Equal(EditorBundle.Rebound(Program("AbyssEditor.dll"), "AbyssEditor.dll", "../Resources/AbyssEditor.dll"), File.ReadAllBytes(Path.Combine(code, EditorBundle.Program)));
        Assert.Equal(
            ["AbyssEditor.dll", EditorBundle.Icon, ThirdPartyNotices.FileName, Path.Combine("assets", "fonts", "Roboto.ttf"), "libcoreclr.dylib"],
            Directory.EnumerateFiles(resources, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(resources, file)).Order(StringComparer.Ordinal));
        Assert.Equal("the editor", File.ReadAllText(Path.Combine(resources, "AbyssEditor.dll")));
        Assert.Equal(MacBundle.Icns(icons), File.ReadAllBytes(Path.Combine(resources, EditorBundle.Icon)));
        Assert.Equal(EditorBundle.InfoPlist("0.8.0", EditorBundle.Icon), File.ReadAllText(Path.Combine(app, "Contents", "Info.plist")));
        Assert.Equal("APPL????", File.ReadAllText(Path.Combine(app, "Contents", "PkgInfo")));
        Assert.Equal(built, Directory.EnumerateFileSystemEntries(editor, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal));

        // With no icon, macOS's own: no .icns, and none named.
        app = EditorBundle.Make(editor, _folder, "0.8.0", new Dictionary<int, byte[]>());
        Assert.False(File.Exists(Path.Combine(app, "Contents", "Resources", EditorBundle.Icon)));
        Assert.DoesNotContain("CFBundleIconFile", File.ReadAllText(Path.Combine(app, "Contents", "Info.plist")), StringComparison.Ordinal);
    }

    /// <summary>
    /// No app is made of a folder with no program, nor inside the editor it is made of, where it would be
    /// copied into itself.
    /// </summary>
    [Fact]
    public void NoAppIsMadeWithoutTheProgramOrInsideTheEditor()
    {
        string editor = Path.Combine(_folder, "editor");
        Directory.CreateDirectory(editor);
        Assert.Throws<IOException>(() => EditorBundle.Make(editor, _folder, "0.8.0", new Dictionary<int, byte[]>()));

        File.WriteAllBytes(Path.Combine(editor, EditorBundle.Program), Program("AbyssEditor.dll"));
        Assert.Throws<IOException>(() => EditorBundle.Make(editor, Path.Combine(editor, "out"), "0.8.0", new Dictionary<int, byte[]>()));
        Assert.False(Directory.Exists(Path.Combine(editor, "out")));
    }

    /// <summary>
    /// The program is bound to the new path where the build bound it, ended by a zero with zeros after it
    /// to where the old path ended, the rest of it as it was; one bound to the old path nowhere or twice,
    /// or with no room after it, is not bound.
    /// </summary>
    [Fact]
    public void TheProgramIsBoundWhereTheBuildBoundIt()
    {
        byte[] program = Program("AbyssEditor.dll");
        byte[] bound = EditorBundle.Rebound(program, "AbyssEditor.dll", "../Resources/AbyssEditor.dll");
        Assert.Equal(program.Length, bound.Length);
        Assert.Equal("../Resources/AbyssEditor.dll\0", Encoding.UTF8.GetString(bound, 1000, 29));
        Assert.Equal(program[..1000], bound[..1000]);
        Assert.Equal(program[1029..], bound[1029..]);

        // Shorter than it was, the rest of the old path cleared.
        byte[] back = EditorBundle.Rebound(bound, "../Resources/AbyssEditor.dll", "A.dll");
        Assert.Equal("A.dll", Encoding.UTF8.GetString(back, 1000, 5));
        Assert.All(back[1005..3000], b => Assert.Equal(0, b));

        Assert.Throws<IOException>(() => EditorBundle.Rebound(Program("Other.dll"), "AbyssEditor.dll", "../Resources/AbyssEditor.dll"));

        byte[] twice = Program("AbyssEditor.dll");
        Encoding.UTF8.GetBytes("AbyssEditor.dll").CopyTo(twice, 2000);
        Assert.Throws<IOException>(() => EditorBundle.Rebound(twice, "AbyssEditor.dll", "../Resources/AbyssEditor.dll"));

        byte[] crowded = Program("AbyssEditor.dll");
        crowded[1020] = 1;
        Assert.Throws<IOException>(() => EditorBundle.Rebound(crowded, "AbyssEditor.dll", "../Resources/AbyssEditor.dll"));
        Assert.Throws<IOException>(() => EditorBundle.Rebound(Program("AbyssEditor.dll"), "AbyssEditor.dll", new string('a', 1025)));
    }

    /// <summary>
    /// Its <c>Info.plist</c> says it is Abyss Engine, the editor's program and icon, its identifier, the
    /// engine's version as three numbers, that it is a developer's tool, the oldest macOS it runs on, and
    /// the copyright the editor's assemblies carry.
    /// </summary>
    [Fact]
    public void ItsInfoPlistSaysWhatTheEditorIs()
    {
        string plist = EditorBundle.InfoPlist("0.8.0-preview+abc", EditorBundle.Icon);

        string Said(string key)
        {
            int at = plist.IndexOf($"<key>{key}</key>", StringComparison.Ordinal);
            Assert.True(at >= 0, key);
            int start = plist.IndexOf("<string>", at, StringComparison.Ordinal) + "<string>".Length;
            return plist[start..plist.IndexOf("</string>", start, StringComparison.Ordinal)];
        }

        Assert.Equal(("Abyss Engine", "Abyss Engine"), (Said("CFBundleName"), Said("CFBundleDisplayName")));
        Assert.Equal("AbyssEditor", Said("CFBundleExecutable"));
        Assert.Equal("AbyssEditor.icns", Said("CFBundleIconFile"));
        Assert.Equal("net.nullsoftware.AbyssEditor", Said("CFBundleIdentifier"));
        Assert.Equal(("0.8.0", "0.8.0"), (Said("CFBundleShortVersionString"), Said("CFBundleVersion")));
        Assert.Equal("APPL", Said("CFBundlePackageType"));
        Assert.Equal("public.app-category.developer-tools", Said("LSApplicationCategoryType"));
        Assert.Equal(MacBundle.MinimumSystem, Said("LSMinimumSystemVersion"));
        Assert.Equal(AboutViewModel.Copyright, Said("NSHumanReadableCopyright"));
        Assert.Contains("<key>NSHighResolutionCapable</key>\n\t<true/>", plist, StringComparison.Ordinal);
    }

    /// <summary>
    /// What is signed as code before the app is every Mach-O file in <c>Contents/Resources</c>, however deep,
    /// of one architecture in either byte order or of several, and nothing else — an assembly, a static
    /// library, a text — nor the program, which is signed with the app.
    /// </summary>
    [Fact]
    public void EveryMachOFileInsideIsCode()
    {
        string app = Path.Combine(_folder, EditorBundle.Folder);
        string resources = Path.Combine(app, "Contents", "Resources");
        Directory.CreateDirectory(Path.Combine(resources, "packages", "abyss.physics2d", "native", "osx-arm64"));
        Directory.CreateDirectory(Path.Combine(app, "Contents", "MacOS"));
        File.WriteAllBytes(Path.Combine(app, "Contents", "MacOS", EditorBundle.Program), [0xCF, 0xFA, 0xED, 0xFE, 0]);
        File.WriteAllBytes(Path.Combine(resources, "libcoreclr.dylib"), [0xCF, 0xFA, 0xED, 0xFE, 0x0C, 0, 0, 1]);
        File.WriteAllBytes(Path.Combine(resources, "createdump"), [0xFE, 0xED, 0xFA, 0xCF, 0]);
        File.WriteAllBytes(Path.Combine(resources, "packages", "abyss.physics2d", "native", "osx-arm64", "libbox2d.dylib"), [0xCA, 0xFE, 0xBA, 0xBE, 0, 0, 0, 2]);
        File.WriteAllBytes(Path.Combine(resources, "AbyssEditor.dll"), [0x4D, 0x5A, 0x90, 0]);
        File.WriteAllBytes(Path.Combine(resources, "librecast.a"), Encoding.ASCII.GetBytes("!<arch>\n"));
        File.WriteAllText(Path.Combine(resources, "notes.txt"), "text");
        File.WriteAllBytes(Path.Combine(resources, "short"), [0xCF, 0xFA]);

        Assert.Equal(
            ["createdump", "libcoreclr.dylib", Path.Combine("packages", "abyss.physics2d", "native", "osx-arm64", "libbox2d.dylib")],
            EditorBundle.Code(app).Select(file => Path.GetRelativePath(resources, file)));
    }

    /// <summary>
    /// The code inside a package is signed and put back under its name and its date, the rest of the
    /// package as it was; a package with no code is not written, and one whose code cannot be signed is
    /// left untouched.
    /// </summary>
    [Fact]
    public void TheCodeInsideAPackageIsSignedInItsPlace()
    {
        DateTimeOffset built = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);
        string Package(string name, params (string Name, byte[] Bytes)[] entries)
        {
            string path = Path.Combine(_folder, name);
            using ZipArchive zip = ZipFile.Open(path, ZipArchiveMode.Create);
            foreach ((string entryName, byte[] bytes) in entries)
            {
                ZipArchiveEntry entry = zip.CreateEntry(entryName);
                entry.LastWriteTime = built;
                using Stream write = entry.Open();
                write.Write(bytes);
            }

            return path;
        }

        byte[] nuspec = Encoding.UTF8.GetBytes("<package/>");
        byte[] library = [0xCF, 0xFA, 0xED, 0xFE, 7, 7];
        string package = Package("AbyssEngine.Sdk.Native.osx-arm64.0.8.0.nupkg", ("AbyssEngine.Sdk.Native.osx-arm64.nuspec", nuspec), ("native/libabyss_ffi.dylib", library), ("native/notes.txt", [1, 2]));
        byte[] before = File.ReadAllBytes(package);
        DateTimeOffset dated;
        using (ZipArchive was = ZipFile.OpenRead(package))
        {
            dated = was.GetEntry("native/libabyss_ffi.dylib")!.LastWriteTime;
        }

        Assert.Throws<IOException>(() => EditorBundle.SignInside(package, _ => false));
        Assert.Equal(before, File.ReadAllBytes(package));

        var asked = new List<string>();
        IReadOnlyList<string> signed = EditorBundle.SignInside(package, file =>
        {
            asked.Add(file);
            File.AppendAllText(file, "signed");
            return true;
        });

        Assert.Equal(["native/libabyss_ffi.dylib"], signed);
        Assert.Single(asked);
        Assert.False(File.Exists(asked[0]));
        using (ZipArchive read = ZipFile.OpenRead(package))
        {
            byte[] Bytes(string name)
            {
                using var bytes = new MemoryStream();
                using Stream entry = read.GetEntry(name)!.Open();
                entry.CopyTo(bytes);
                return bytes.ToArray();
            }

            Assert.Equal(3, read.Entries.Count);
            Assert.Equal([.. library, .. Encoding.ASCII.GetBytes("signed")], Bytes("native/libabyss_ffi.dylib"));
            Assert.Equal(nuspec, Bytes("AbyssEngine.Sdk.Native.osx-arm64.nuspec"));
            Assert.Equal([1, 2], Bytes("native/notes.txt"));
            Assert.Equal(dated, read.GetEntry("native/libabyss_ffi.dylib")!.LastWriteTime);
        }

        string plain = Package("AbyssEngine.Sdk.0.8.0.nupkg", ("AbyssEngine.Sdk.nuspec", nuspec));
        byte[] unsigned = File.ReadAllBytes(plain);
        Assert.Empty(EditorBundle.SignInside(plain, _ => throw new InvalidOperationException("nothing is code")));
        Assert.Equal(unsigned, File.ReadAllBytes(plain));
    }

    /// <summary>
    /// The windows' layout, which the editor writes as it runs, is kept with the person's preferences,
    /// never in the editor's folder, which in an app is sealed.
    /// </summary>
    [Fact]
    public void TheLayoutIsKeptWithThePersonsPreferences()
    {
        Assert.Equal("layout.ini", Path.GetFileName(EditorPreferences.LayoutFile));
        Assert.Equal(Path.GetDirectoryName(EditorPreferences.DefaultFile), Path.GetDirectoryName(EditorPreferences.LayoutFile));
        Assert.False(Path.GetFullPath(EditorPreferences.LayoutFile).StartsWith(Path.GetFullPath(AppContext.BaseDirectory), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A program runs from an app where it is in the app's <c>Contents/MacOS</c>, and from none elsewhere.</summary>
    [Theory]
    [InlineData("/Users/me/Editors/0.8.0/Abyss Engine.app/Contents/MacOS/AbyssEditor", true)]
    [InlineData("/Applications/Other.APP/Contents/MacOS/AbyssEditor", true)]
    [InlineData("/Users/me/AbyssEngine/dotnet/src/Abyss.Editor.App/bin/Release/net10.0/AbyssEditor", false)]
    [InlineData("/Users/me/Abyss Engine.app/Contents/Resources/AbyssEditor", false)]
    [InlineData("/Users/me/Abyss Engine/Contents/MacOS/AbyssEditor", false)]
    [InlineData("/Users/me/Abyss Engine.app/MacOS/AbyssEditor", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void AProgramRunsFromAnAppInItsMacOSFolder(string? program, bool inApp) =>
        Assert.Equal(inApp, EditorBundle.RunsFromApp(program));

    /// <summary>
    /// Under the hardened runtime the app may compile code as it runs and load libraries others signed,
    /// a game's and its packages'; nothing more, and never be debugged, which notarizing refuses.
    /// </summary>
    [Fact]
    public void TheAppMayRunWhatDotNetCompilesAndLoadOthersLibraries()
    {
        string entitlements = EditorBundle.Entitlements;
        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"UTF-8\"?>", entitlements, StringComparison.Ordinal);
        string[] keys = [.. entitlements.Split('\n').Where(line => line.Contains("<key>", StringComparison.Ordinal)).Select(line => line.Trim())];
        Assert.Equal(
            [
                "<key>com.apple.security.cs.allow-jit</key>",
                "<key>com.apple.security.cs.allow-unsigned-executable-memory</key>",
                "<key>com.apple.security.cs.disable-library-validation</key>",
            ],
            keys);
        Assert.Equal(3, entitlements.Split("<true/>").Length - 1);
    }
}
