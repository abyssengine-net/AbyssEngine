using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A game's packages' Android manifests and resources that name the project's settings, written
/// filled for the build, which reads them in place of the package's own.
/// </summary>
public sealed class AndroidPackageFilesTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"abyss-android-files-{Guid.NewGuid():N}");

    public AndroidPackageFilesTests() => Directory.CreateDirectory(_folder);

    private string Into => AndroidPackageFiles.FolderIn(_folder);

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
    /// A package's manifest and resources naming the settings are written filled, in an attribute and
    /// in text, each value escaped as Android reads it back as it is; its other resources are written
    /// beside them as they are, as Gradle reads a module's from one folder. A package naming none has
    /// nothing written, and what an earlier build wrote is gone.
    /// </summary>
    [Fact]
    public void FilesNamingTheSettingsAreWrittenFilled()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "settings"));
        File.WriteAllText(Path.Combine(_folder, "settings", "games.json"), """{"abyssSettings": 1, "fields": {"ProjectId": "1234567890", "Title": "Rock's @home \"hits\"\\?"}}""");
        InstalledPackage games = Package("acme.games",
            ("android/AndroidManifest.xml", """
                <?xml version="1.0" encoding="utf-8"?>
                <manifest xmlns:android="http://schemas.android.com/apk/res/android">
                  <application>
                    <meta-data android:name="com.google.android.gms.games.APP_ID" android:value="@string/game_services_project_id" />
                    <meta-data android:name="acme.title" android:value="$(settings:games.Title)" />
                  </application>
                </manifest>
                """),
            ("android/res/values/games-ids.xml", """
                <?xml version="1.0" encoding="utf-8"?>
                <resources>
                  <string name="game_services_project_id" translatable="false">$(settings:games.ProjectId)</string>
                  <string name="acme_title">By $(settings:games.Title) &amp; more</string>
                </resources>
                """),
            ("android/res/values/colors.xml", "<resources><color name=\"acme\">#ff0000</color></resources>"),
            ("android/res/drawable/badge.png", "not really a picture"));
        InstalledPackage plain = Package("acme.plain",
            ("android/AndroidManifest.xml", "<manifest />"),
            ("android/res/values/plain.xml", "<resources />"));
        Directory.CreateDirectory(Path.Combine(Into, "acme.gone"));

        Assert.Empty(AndroidPackageFiles.Write(Into, [games, plain], new SettingsPlaceholders(_folder, [GamesSettings()])));

        Assert.Equal(["acme.games"], Directory.GetDirectories(Into).Select(Path.GetFileName));
        string manifest = File.ReadAllText(Path.Combine(Into, "acme.games", "AndroidManifest.xml"));
        Assert.Contains("android:value=\"@string/game_services_project_id\"", manifest, StringComparison.Ordinal);
        Assert.Contains("android:value=\"Rock\\'s \\@home \\&quot;hits\\&quot;\\\\\\?\"", manifest, StringComparison.Ordinal);
        string ids = File.ReadAllText(Path.Combine(Into, "acme.games", "res", "values", "games-ids.xml"));
        Assert.Contains("<string name=\"game_services_project_id\" translatable=\"false\">1234567890</string>", ids, StringComparison.Ordinal);
        Assert.Contains("<string name=\"acme_title\">By Rock\\'s \\@home \\\"hits\\\"\\\\\\? &amp; more</string>", ids, StringComparison.Ordinal);
        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>", ids, StringComparison.Ordinal);
        Assert.Contains("<resources>\n  <string", ids, StringComparison.Ordinal);
        Assert.Equal("<resources><color name=\"acme\">#ff0000</color></resources>", File.ReadAllText(Path.Combine(Into, "acme.games", "res", "values", "colors.xml")));
        Assert.Equal("not really a picture", File.ReadAllText(Path.Combine(Into, "acme.games", "res", "drawable", "badge.png")));
    }

    /// <summary>
    /// A package whose manifest alone names the settings has its manifest alone written, and one
    /// whose resources alone do has its resources alone: the build reads the other where it lies.
    /// </summary>
    [Fact]
    public void OnlyWhatNamesTheSettingsIsWritten()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "settings"));
        File.WriteAllText(Path.Combine(_folder, "settings", "games.json"), """{"abyssSettings": 1, "fields": {"ProjectId": "42"}}""");
        InstalledPackage manifest = Package("acme.manifest",
            ("android/AndroidManifest.xml", "<manifest><x a=\"$(settings:games.ProjectId)\" /></manifest>"),
            ("android/res/values/plain.xml", "<resources />"));
        InstalledPackage res = Package("acme.res",
            ("android/AndroidManifest.xml", "<manifest />"),
            ("android/res/values/ids.xml", "<resources><string name=\"id\">$(settings:games.ProjectId)</string></resources>"));

        Assert.Empty(AndroidPackageFiles.Write(Into, [manifest, res], new SettingsPlaceholders(_folder, [GamesSettings()])));

        Assert.Equal(["AndroidManifest.xml"], Directory.GetFileSystemEntries(Path.Combine(Into, "acme.manifest")).Select(Path.GetFileName));
        Assert.Contains("a=\"42\"", File.ReadAllText(Path.Combine(Into, "acme.manifest", "AndroidManifest.xml")), StringComparison.Ordinal);
        Assert.Equal(["res"], Directory.GetFileSystemEntries(Path.Combine(Into, "acme.res")).Select(Path.GetFileName));
    }

    /// <summary>
    /// Settings named with no value stop the build, each named with the file and why, and so does a
    /// file naming them that is not XML.
    /// </summary>
    [Fact]
    public void SettingsWithNoValueAndFilesNotXmlStopTheBuild()
    {
        InstalledPackage games = Package("acme.games",
            ("android/AndroidManifest.xml", "<manifest><x a=\"$(settings:shop.Id)\" /></manifest>"),
            ("android/res/values/ids.xml", "<resources><string name=\"id\">$(settings:games.ProjectId)</string></resources>"),
            ("android/res/values/broken.xml", "<resources>$(settings:games.ProjectId)"));

        string[] problems = [.. AndroidPackageFiles.Write(Into, [games], new SettingsPlaceholders(_folder, [GamesSettings()])).Order(StringComparer.Ordinal)];

        Assert.Equal(3, problems.Length);
        Assert.Equal("acme.games's android/AndroidManifest.xml names $(settings:shop.Id), and no settings of the game or its packages are kept in settings/shop.json", problems[0]);
        Assert.StartsWith("acme.games's android/res/values/broken.xml could not be read: ", problems[1], StringComparison.Ordinal);
        Assert.Equal("acme.games's android/res/values/ids.xml names $(settings:games.ProjectId), and ProjectId of Games is not set: give it in Project Settings > Games", problems[2]);
    }

    /// <summary>A value as Android reads it back as the text it is.</summary>
    [Theory]
    [InlineData("1234567890", "1234567890")]
    [InlineData("ca-app-pub-1~2", "ca-app-pub-1~2")]
    [InlineData("Rock's", "Rock\\'s")]
    [InlineData("@string/x", "\\@string/x")]
    [InlineData("?attr", "\\?attr")]
    [InlineData("a\"b\\c", "a\\\"b\\\\c")]
    [InlineData("one\ntwo\tthree", "one\\ntwo\\tthree")]
    public void AValueIsEscapedAsAndroidReadsItBack(string value, string escaped) =>
        Assert.Equal(escaped, AndroidPackageFiles.Escaped(value));

    /// <summary>A games package's settings, a class's: <c>settings/games.json</c>, its project id and a title.</summary>
    private static SettingsType GamesSettings()
    {
        var shape = new SettingsShape("Acme.Games.GamesSettings",
            [
                new SettingsMember("ProjectId", SettingsValueKind.Text, IsList: false, Nullable: false),
                new SettingsMember("Title", SettingsValueKind.Text, IsList: false, Nullable: false),
            ])
        {
            Start = """{"ProjectId": "", "Title": ""}""",
        };
        return new SettingsType("Games", "games", "Acme.Games.GamesSettings", [], [], []) { Shape = shape };
    }

    /// <summary>A package <paramref name="id"/> with <paramref name="files"/>, each by its path in the package.</summary>
    private InstalledPackage Package(string id, params (string Path, string Text)[] files)
    {
        string folder = Path.Combine(_folder, "packages", id);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, PackageManifest.FileName), $$"""{"abyssPackage": 1, "id": "{{id}}", "displayName": "{{id}}", "version": "1.0.0", "engine": "^0.13.0"}""");
        foreach ((string path, string text) in files)
        {
            string file = Path.Combine(folder, path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
        }

        return new InstalledPackage(folder, PackageManifest.Read(folder));
    }
}
