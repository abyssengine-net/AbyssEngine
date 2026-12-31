using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>The App Store Connect API key an iOS build signs and uploads with, and a macOS build is notarized with: the environment's given whole, else the profile's.</summary>
public sealed class AppStoreConnectKeyTests : IDisposable
{
    private const string Issuer = "57246542-96fe-1a63-e053-0824d011072a";

    private readonly string _game = Directory.CreateTempSubdirectory("abyss-asc-key-").FullName;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// The Build Profile's key, its file a path of the game's folder; the environment's over it where it names a file; none where
    /// neither names one; a key missing a part, or whose file is not there, says so.
    /// </summary>
    [Fact]
    public void TheEnvironmentsKeyComesBeforeTheProfiles()
    {
        File.WriteAllText(Path.Combine(_game, "AuthKey_2X9R4HXF34.p8"), "key");
        var profile = new BuildProfile("ios", "iOS", "iOS") { IOSApiKey = "AuthKey_2X9R4HXF34.p8", IOSApiKeyId = "2X9R4HXF34", IOSApiIssuer = Issuer };
        Assert.Equal(new AppStoreConnectKey(Path.Combine(_game, "AuthKey_2X9R4HXF34.p8"), "2X9R4HXF34", Issuer), AppStoreConnectKey.For(_game, profile, out string? none, static _ => null));
        Assert.Null(none);

        string served = Path.Combine(_game, "secrets", "ABYSS_IOS_API_KEY");
        Directory.CreateDirectory(Path.GetDirectoryName(served)!);
        File.WriteAllText(served, "the server's");
        var environment = new Dictionary<string, string>
        {
            [AppStoreConnectKey.KeyVariable] = served,
            [AppStoreConnectKey.KeyIdVariable] = "ZY9R4HXF00",
            [AppStoreConnectKey.IssuerVariable] = "69a6de70-03db-47e3-e053-5b8c7c11a4d1",
        };
        Assert.Equal(new AppStoreConnectKey(served, "ZY9R4HXF00", "69a6de70-03db-47e3-e053-5b8c7c11a4d1"), AppStoreConnectKey.For(_game, profile, out _, environment.GetValueOrDefault));

        Assert.Null(AppStoreConnectKey.For(_game, new BuildProfile("ios", "iOS", "iOS"), out string? nothing, static _ => null));
        Assert.Null(nothing);

        Assert.Null(AppStoreConnectKey.For(_game, new BuildProfile("ios", "iOS", "iOS") { IOSApiKeyId = "2X9R4HXF34" }, out string? part, static _ => null));
        Assert.Equal("the App Store Connect API key needs its .p8 file, its Key ID and its Issuer ID", part);

        profile.IOSApiKey = "AuthKey_GONE.p8";
        Assert.Null(AppStoreConnectKey.For(_game, profile, out string? gone, static _ => null));
        Assert.Equal($"the App Store Connect API key {Path.Combine(_game, "AuthKey_GONE.p8")} is not there", gone);
    }

    /// <summary>
    /// A macOS app is notarized with its own key: the macOS profile's, the environment's macOS variables over it, and
    /// never iOS's, which a build server may give beside it for another key.
    /// </summary>
    [Fact]
    public void AMacAppIsNotarizedWithItsOwnKey()
    {
        File.WriteAllText(Path.Combine(_game, "AuthKey_2X9R4HXF34.p8"), "key");
        var profile = new BuildProfile("macos", "macOS", "macOS") { MacApiKey = "AuthKey_2X9R4HXF34.p8", MacApiKeyId = "2X9R4HXF34", MacApiIssuer = Issuer };
        string ios = Path.Combine(_game, "ios.p8");
        File.WriteAllText(ios, "iOS's");
        var environment = new Dictionary<string, string>
        {
            [AppStoreConnectKey.KeyVariable] = ios,
            [AppStoreConnectKey.KeyIdVariable] = "IOS4HXF000",
            [AppStoreConnectKey.IssuerVariable] = "69a6de70-03db-47e3-e053-5b8c7c11a4d1",
        };
        Assert.Equal(new AppStoreConnectKey(Path.Combine(_game, "AuthKey_2X9R4HXF34.p8"), "2X9R4HXF34", Issuer), AppStoreConnectKey.ForMac(_game, profile, out string? none, environment.GetValueOrDefault));
        Assert.Null(none);
        Assert.Null(AppStoreConnectKey.For(_game, profile, out _, static _ => null));

        string served = Path.Combine(_game, "mac.p8");
        File.WriteAllText(served, "the server's");
        environment[AppStoreConnectKey.MacKeyVariable] = served;
        environment[AppStoreConnectKey.MacKeyIdVariable] = "ZY9R4HXF00";
        environment[AppStoreConnectKey.MacIssuerVariable] = "69a6de70-03db-47e3-e053-5b8c7c11a4d1";
        Assert.Equal(new AppStoreConnectKey(served, "ZY9R4HXF00", "69a6de70-03db-47e3-e053-5b8c7c11a4d1"), AppStoreConnectKey.ForMac(_game, profile, out _, environment.GetValueOrDefault));

        Assert.Null(AppStoreConnectKey.ForMac(_game, new BuildProfile("macos", "macOS", "macOS") { MacApiIssuer = Issuer }, out string? part, static _ => null));
        Assert.Equal("the App Store Connect API key needs its .p8 file, its Key ID and its Issuer ID", part);
    }

    /// <summary>notarytool signs in to Apple's notary service with the key's three parts.</summary>
    [Fact]
    public void NotarytoolIsGivenTheKeysThreeParts() => Assert.Equal(
        ["--key", "/keys/AuthKey.p8", "--key-id", "2X9R4HXF34", "--issuer", Issuer],
        new AppStoreConnectKey("/keys/AuthKey.p8", "2X9R4HXF34", Issuer).NotaryArguments);

    /// <summary>xcodebuild signs in to App Store Connect with the key's three parts; a Key ID is ten capitals and digits, an Issuer ID a UUID.</summary>
    [Fact]
    public void XcodeIsGivenTheKeysThreeParts()
    {
        Assert.Equal(
            ["-authenticationKeyPath", "/keys/AuthKey.p8", "-authenticationKeyID", "2X9R4HXF34", "-authenticationKeyIssuerID", Issuer],
            new AppStoreConnectKey("/keys/AuthKey.p8", "2X9R4HXF34", Issuer).Arguments);
        Assert.True(AppStoreConnectKey.IsKeyId("2X9R4HXF34"));
        Assert.False(AppStoreConnectKey.IsKeyId("2x9r4hxf34"));
        Assert.True(AppStoreConnectKey.IsIssuerId(Issuer));
        Assert.False(AppStoreConnectKey.IsIssuerId("5KP73JJQPH"));
    }
}
