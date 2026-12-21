using System.Runtime.CompilerServices;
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

    /// <summary>
    /// An element with <c>abyss:if</c> is kept while the yes or no of the settings it names is yes and
    /// dropped with all it holds, and the line it stood on, while it is no, whatever the dropped
    /// element names left unfilled; the build's attribute and its namespace reach Android in neither.
    /// A file naming the build's namespace alone is written too, as Android must not read it.
    /// </summary>
    [Fact]
    public void AnElementIsKeptWhileItsYesOrNoIsYes()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "settings"));
        File.WriteAllText(Path.Combine(_folder, "settings", "ads.json"), """{"abyssSettings": 1, "fields": {"ForChildren": true, "Personal": false}}""");
        InstalledPackage ads = Package("acme.ads",
            ("android/AndroidManifest.xml", """
                <manifest xmlns:android="http://schemas.android.com/apk/res/android" xmlns:tools="http://schemas.android.com/tools" xmlns:abyss="https://abyssengine.net/android">
                  <uses-permission android:name="acme.AD_ID" tools:node="remove" abyss:if="$(settings:ads.ForChildren)" />
                  <application abyss:if="$(settings:ads.Personal)">
                    <meta-data android:name="acme.unset" android:value="$(settings:ads.Unset)" />
                  </application>
                </manifest>
                """),
            ("android/res/values/ads.xml", """
                <resources xmlns:abyss="https://abyssengine.net/android">
                  <bool name="acme_children" abyss:if="true">true</bool>
                </resources>
                """));

        Assert.Empty(AndroidPackageFiles.Write(Into, [ads], new SettingsPlaceholders(_folder, [AdsSettings()])));

        string manifest = File.ReadAllText(Path.Combine(Into, "acme.ads", "AndroidManifest.xml"));
        Assert.Equal(
            """
            <manifest xmlns:android="http://schemas.android.com/apk/res/android" xmlns:tools="http://schemas.android.com/tools">
              <uses-permission android:name="acme.AD_ID" tools:node="remove" />
            </manifest>
            """.ReplaceLineEndings("\n"),
            Body(manifest));
        string values = File.ReadAllText(Path.Combine(Into, "acme.ads", "res", "values", "ads.xml"));
        Assert.Equal("<resources>\n  <bool name=\"acme_children\">true</bool>\n</resources>", Body(values));
    }

    /// <summary>
    /// What keeps an element that the build cannot read stops it, each named with the file and why:
    /// settings that are not a yes or no, settings no code declares, <c>abyss:if</c> on the element
    /// that holds the rest, and an attribute of the build's namespace that it does not know.
    /// </summary>
    [Fact]
    public void WhatKeepsAnElementThatTheBuildCannotReadStopsIt()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "settings"));
        File.WriteAllText(Path.Combine(_folder, "settings", "games.json"), """{"abyssSettings": 1, "fields": {"Title": "Rocks"}}""");
        InstalledPackage games = Package("acme.games",
            ("android/AndroidManifest.xml", """
                <manifest xmlns:abyss="https://abyssengine.net/android" abyss:if="true">
                  <a abyss:if="$(settings:games.Title)" />
                  <b abyss:if="$(settings:shop.Open)" />
                  <c abyss:iff="true" />
                </manifest>
                """));

        string[] problems = [.. AndroidPackageFiles.Write(Into, [games], new SettingsPlaceholders(_folder, [GamesSettings()]))];

        Assert.Equal(
            [
                "acme.games's android/AndroidManifest.xml has abyss:if on the element that holds the rest, which the file cannot be without: put it on the elements inside",
                "acme.games's android/AndroidManifest.xml has abyss:if=\"$(settings:games.Title)\", which is not a yes or no: abyss:if=\"$(settings:ads.MadeForChildren)\" keeps its element while that yes or no of the settings is yes",
                "acme.games's android/AndroidManifest.xml names $(settings:shop.Open), and no settings of the game or its packages are kept in settings/shop.json",
                "acme.games's android/AndroidManifest.xml has abyss:iff, which the build does not know: abyss:if=\"$(settings:ads.MadeForChildren)\" keeps its element while that yes or no of the settings is yes",
            ],
            problems);
    }

    /// <summary>
    /// The AdMob package, as the repository keeps it: a game made for children has Google's ads SDK's
    /// advertising ID taken out of its app's manifest, as Google Play's Families policy asks, and
    /// other games keep it; either way the app's AdMob ID is the one its settings give.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AdMobTakesTheAdvertisingIdAwayFromAGameMadeForChildren(bool forChildren)
    {
        Directory.CreateDirectory(Path.Combine(_folder, "settings"));
        File.WriteAllText(Path.Combine(_folder, "settings", "ads.json"), """{"abyssSettings": 1, "fields": {"MadeForChildren": """ + (forChildren ? "true" : "false") + "}}");
        string folder = Path.Combine(Repository(), "packages", "abyss.ads.admob");
        var admob = new InstalledPackage(folder, PackageManifest.Read(folder));
        SettingsType ads = Settings("Ads", "ads", """{"MadeForChildren": false}""", new SettingsMember("MadeForChildren", SettingsValueKind.Bool, IsList: false, Nullable: false));
        SettingsType ids = Settings("AdMob", "ads-admob", """{"AndroidAppId": "ca-app-pub-3940256099942544~3347511713"}""", new SettingsMember("AndroidAppId", SettingsValueKind.Text, IsList: false, Nullable: false));

        Assert.Empty(AndroidPackageFiles.Write(Into, [admob], new SettingsPlaceholders(_folder, [ads, ids])));

        string manifest = File.ReadAllText(Path.Combine(Into, "abyss.ads.admob", "AndroidManifest.xml"));
        Assert.Equal(forChildren, manifest.Contains("<uses-permission android:name=\"com.google.android.gms.permission.AD_ID\" tools:node=\"remove\" />", StringComparison.Ordinal));
        Assert.DoesNotContain("abyss:", manifest, StringComparison.Ordinal);
        Assert.DoesNotContain(AndroidPackageFiles.Namespace, manifest, StringComparison.Ordinal);
        Assert.Contains(">ca-app-pub-3940256099942544~3347511713<", File.ReadAllText(Path.Combine(Into, "abyss.ads.admob", "res", "values", "abyss_ads_admob.xml")), StringComparison.Ordinal);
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

    /// <summary>An ads package's settings: <c>settings/ads.json</c>, two yes or noes and text never set.</summary>
    private static SettingsType AdsSettings() =>
        Settings("Ads", "ads", """{"ForChildren": false, "Personal": false, "Unset": ""}""",
            new SettingsMember("ForChildren", SettingsValueKind.Bool, IsList: false, Nullable: false),
            new SettingsMember("Personal", SettingsValueKind.Bool, IsList: false, Nullable: false),
            new SettingsMember("Unset", SettingsValueKind.Text, IsList: false, Nullable: false));

    /// <summary>Settings that are a class, kept in <c>settings/&lt;file&gt;.json</c>, starting as <paramref name="start"/>.</summary>
    private static SettingsType Settings(string title, string file, string start, params SettingsMember[] members) =>
        new(title, file, $"Acme.{title}Settings", [], [], []) { Shape = new SettingsShape($"Acme.{title}Settings", members) { Start = start } };

    /// <summary>A written file's XML after any declaration, its lines ended as the test writes them.</summary>
    private static string Body(string xml) =>
        (xml.StartsWith("<?xml", StringComparison.Ordinal) ? xml[(xml.IndexOf("?>", StringComparison.Ordinal) + 2)..] : xml).TrimStart().ReplaceLineEndings("\n");

    private static string Repository([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", ".."));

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
