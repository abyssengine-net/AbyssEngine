using Abyss.Core;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A Build Profile's Publishing as Build Settings edits it: the keys its Android and iOS builds are signed and
/// published with, each the shown profile's own, typed as the platforms take them, and written once changed.
/// </summary>
public sealed class PublishingViewModelTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-publishing-{Guid.NewGuid():N}", "Orbit");
    private readonly BuildProfile _play = new("android", "Google Play", "Android");
    private readonly BuildProfile _rustore = new("android-rustore", "RuStore", "Android");
    private readonly BuildProfile _phone = new("ios", "iOS", "iOS");
    private readonly AndroidSigning _signing = new(() => null, static _ => null);
    private BuildProfile _shown;
    private int _saved;

    public PublishingViewModelTests()
    {
        Directory.CreateDirectory(_game);
        _shown = _play;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path.GetDirectoryName(_game)!, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private PublishingViewModel Publishing() => new(() => _game, () => _shown, () => _saved++)
    {
        Signing = () => _signing,
        Java = static () => null,
    };

    /// <summary>
    /// A Mac's Team ID is typed in capitals and said under it where it is not one Apple gives; emptied, it is none, and
    /// the app is signed ad hoc. Each change is written once.
    /// </summary>
    [Fact]
    public void AMacsTeamIsTypedAsAppleGivesIt()
    {
        var mac = new BuildProfile("macos", "macOS", "macOS");
        _shown = mac;
        PublishingViewModel publishing = Publishing();
        Assert.Equal((string.Empty, null), (publishing.MacTeam, publishing.MacTeamProblem));

        publishing.SetMacTeam(" 5kp73jjqph ");
        Assert.Equal(("5KP73JJQPH", "5KP73JJQPH", null, 1), (mac.MacTeam, publishing.MacTeam, publishing.MacTeamProblem, _saved));
        publishing.SetMacTeam("5KP73");
        Assert.Equal("A Team ID is ten capital letters and digits", publishing.MacTeamProblem);
        publishing.SetMacTeam(" ");
        Assert.Equal((null, 3), (mac.MacTeam, _saved));
    }

    /// <summary>
    /// A Mac's notarizing is ticked on and off, and its API key typed as iOS's is: the Key ID in capitals, the Issuer ID
    /// in small letters, each said under it where it is not one Apple gives, a file under the game's folder named by its
    /// path there and said where it is not there; emptied, each is none. Each change is written once.
    /// </summary>
    [Fact]
    public void AMacsNotarizingKeyIsTypedAsAppleGivesIt()
    {
        var mac = new BuildProfile("macos", "macOS", "macOS");
        _shown = mac;
        PublishingViewModel publishing = Publishing();
        Assert.Equal((false, string.Empty, string.Empty, string.Empty), (publishing.MacNotarize, publishing.MacApiKey, publishing.MacApiKeyId, publishing.MacApiIssuer));

        publishing.MacNotarize = true;
        publishing.MacNotarize = true;
        Assert.Equal((true, 1), (mac.MacNotarize, _saved));

        publishing.SetMacApiKey(Path.Combine(_game, "keys", "AuthKey_2X9R4HXF34.p8"));
        Assert.Equal(("keys/AuthKey_2X9R4HXF34.p8", "The file is not there", 2), (publishing.MacApiKey, publishing.MacApiKeyProblem, _saved));
        Directory.CreateDirectory(Path.Combine(_game, "keys"));
        File.WriteAllText(Path.Combine(_game, "keys", "AuthKey_2X9R4HXF34.p8"), "key");
        Assert.Null(publishing.MacApiKeyProblem);

        publishing.SetMacApiKeyId(" 2x9r4hxf34 ");
        Assert.Equal(("2X9R4HXF34", null, 3), (mac.MacApiKeyId, publishing.MacApiKeyIdProblem, _saved));
        publishing.SetMacApiKeyId("2X9");
        Assert.Equal("A Key ID is ten capital letters and digits", publishing.MacApiKeyIdProblem);

        publishing.SetMacApiIssuer(" 57246542-96FE-1A63-E053-0824D011072A ");
        Assert.Equal(("57246542-96fe-1a63-e053-0824d011072a", null), (mac.MacApiIssuer, publishing.MacApiIssuerProblem));
        publishing.SetMacApiIssuer("5KP73JJQPH");
        Assert.Equal("An Issuer ID is a UUID, as App Store Connect shows it", publishing.MacApiIssuerProblem);

        publishing.SetMacApiKey(" ");
        publishing.SetMacApiKeyId(string.Empty);
        publishing.SetMacApiIssuer(string.Empty);
        publishing.MacNotarize = false;
        Assert.Equal((false, null, null, null, 10), (mac.MacNotarize, mac.MacApiKey, mac.MacApiKeyId, mac.MacApiIssuer, _saved));
    }

    /// <summary>
    /// iOS's Team ID and Key ID are typed in capitals, the Issuer ID in small letters, each said under it where it is not
    /// one Apple gives; a file under the game's folder is named by its path there, one elsewhere whole; emptied, each is
    /// none. Every change is written once, and the same again is not written.
    /// </summary>
    [Fact]
    public void IOSKeysAreTypedAsAppleGivesThem()
    {
        _shown = _phone;
        PublishingViewModel publishing = Publishing();
        Assert.Equal((string.Empty, null), (publishing.IOSTeam, publishing.IOSTeamProblem));

        publishing.SetIOSTeam(" 5kp73jjqph ");
        Assert.Equal(("5KP73JJQPH", null, 1), (_phone.IOSTeam, publishing.IOSTeamProblem, _saved));
        publishing.SetIOSTeam("5KP73JJQPH");
        Assert.Equal(1, _saved);
        publishing.SetIOSTeam("5KP73");
        Assert.Equal("A Team ID is ten capital letters and digits", publishing.IOSTeamProblem);

        publishing.SetIOSApiKeyId("2x9r4hxf34");
        publishing.SetIOSApiIssuer(" 57246542-96FE-1A63-E053-0824D011072A ");
        Assert.Equal(("2X9R4HXF34", "57246542-96fe-1a63-e053-0824d011072a"), (_phone.IOSApiKeyId, _phone.IOSApiIssuer));
        Assert.Equal((null, null), (publishing.IOSApiKeyIdProblem, publishing.IOSApiIssuerProblem));
        publishing.SetIOSApiIssuer("not a uuid");
        Assert.Equal("An Issuer ID is a UUID, as App Store Connect shows it", publishing.IOSApiIssuerProblem);

        publishing.SetIOSApiKey(Path.Combine(_game, "keys", "AuthKey_2X9R4HXF34.p8"));
        Assert.Equal(("keys/AuthKey_2X9R4HXF34.p8", "The file is not there"), (publishing.IOSApiKey, publishing.IOSApiKeyProblem));
        string elsewhere = Path.Combine(Path.GetTempPath(), "AuthKey_ELSEWHERE.p8");
        publishing.SetIOSApiKey(elsewhere);
        Assert.Equal(elsewhere, _phone.IOSApiKey);

        publishing.SetIOSTeam(" ");
        Assert.Null(_phone.IOSTeam);
        Assert.Equal(8, _saved);
    }

    /// <summary>
    /// Android's release key, keystore, alias and Google Play key are the shown profile's: another profile shown has its
    /// own, and why a keystore could not be opened is said under the profile it was asked for alone.
    /// </summary>
    [Fact]
    public void AndroidsKeysAreTheShownProfiles()
    {
        PublishingViewModel publishing = Publishing();
        publishing.AndroidReleaseKey = true;
        publishing.SetAndroidKeystore(Path.Combine(_game, "keys", "play.keystore"));
        publishing.SetAndroidKeyAlias(" play ");
        publishing.SetAndroidGooglePlayKey("keys/play.json");
        Assert.Equal((true, "keys/play.keystore", "play", "keys/play.json"), (_play.AndroidReleaseKey, _play.AndroidKeystore, _play.AndroidKeyAlias, _play.AndroidGooglePlayKey));
        Assert.Equal(4, _saved);
        Assert.Equal($"The Google Play key {Path.Combine(_game, "keys", "play.json")} is not there", publishing.AndroidGooglePlayKeyProblem);

        // The keystore's password typed: it is opened, and is not there.
        publishing.SetKeystorePassword("hunter22", remember: false);
        Assert.True(publishing.KeystorePasswordHeld);
        Assert.Equal($"{Path.Combine(_game, "keys", "play.keystore")} is not there", publishing.KeystoreProblem);

        _shown = _rustore;
        Assert.Equal((false, string.Empty, string.Empty, string.Empty), (publishing.AndroidReleaseKey, publishing.AndroidKeystore, publishing.AndroidKeyAlias, publishing.AndroidGooglePlayKey));
        Assert.Null(publishing.KeystoreProblem);
        Assert.False(publishing.KeystorePasswordHeld);
        Assert.Empty(publishing.KeyAliases);

        // A keystore of its own needs Java to open, which is not found here.
        publishing.SetAndroidKeystore("keys/rustore.keystore");
        File.WriteAllText(Path.Combine(_game, "rustore.keystore"), "a keystore");
        publishing.SetAndroidKeystore("rustore.keystore");
        publishing.SetKeystorePassword("correct horse", remember: false);
        Assert.Equal("Java is not found, whose keytool opens a keystore: Android Studio installs it", publishing.KeystoreProblem);
        Assert.Equal("keys/play.keystore", _play.AndroidKeystore);

        _shown = _play;
        Assert.Null(publishing.KeystoreProblem);
        Assert.Equal("Java is not found, whose keytool makes a keystore: Android Studio installs it", publishing.MakeKeystore(Path.Combine(_game, "new.keystore"), "new", "pw", "Null Software", remember: false));
    }
}
