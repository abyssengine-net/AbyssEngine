using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml.Linq;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>What an iOS app for a device is signed with: the team's identity, and a profile that lets it run on the device.</summary>
public sealed class IOSSigningTests
{
    private const string Team = "5KP73JJQPH";

    /// <summary>The identities <c>security find-identity</c> says are valid, each by its SHA-1 and name; its count line and what is not one passed over.</summary>
    [Fact]
    public void SecuritysIdentitiesAreReadBySha1AndName()
    {
        const string Said = """
              1) 0123456789ABCDEF0123456789ABCDEF01234567 "Apple Development: Jane Doe (A1B2C3D4E5)"
              2) 89abcdef0123456789abcdef0123456789abcdef "Developer ID Application: Null Software (5KP73JJQPH)"
                 2 valid identities found
            """;

        Assert.Equal(
            [("0123456789ABCDEF0123456789ABCDEF01234567", "Apple Development: Jane Doe (A1B2C3D4E5)"), ("89ABCDEF0123456789ABCDEF0123456789ABCDEF", "Developer ID Application: Null Software (5KP73JJQPH)")],
            IOSSigning.ValidIdentities(Said));
        Assert.Empty(IOSSigning.ValidIdentities("     0 valid identities found"));
    }

    /// <summary>A certificate's team is its subject's organizational unit, by the certificate's SHA-1; what is no certificate passed over.</summary>
    [Fact]
    public void ACertificatesTeamIsItsOrganizationalUnit()
    {
        using X509Certificate2 certificate = Certificate(Team);
        string pems = "junk\n" + certificate.ExportCertificatePem() + "\n-----BEGIN CERTIFICATE-----\nnot one\n-----END CERTIFICATE-----\n";

        Dictionary<string, string> teams = IOSSigning.CertificateTeams(pems);

        Assert.Equal(Team, Assert.Single(teams, pair => pair.Key == certificate.Thumbprint.ToUpperInvariant()).Value);
    }

    /// <summary>
    /// A profile's plist is read for its name, team, app, devices, end and certificates, and what it
    /// grants; it lets its own app run, or any of its team's under a wildcard, and none of another
    /// team's; one that is no profile is none.
    /// </summary>
    [Fact]
    public void AProfilesPlistIsRead()
    {
        using X509Certificate2 certificate = Certificate(Team);
        ProvisioningProfile profile = Assert.IsType<ProvisioningProfile>(IOSSigning.Profile("/profiles/a.mobileprovision", Plist($"{Team}.*", certificate, "00008140-000271400A7B801C")));

        Assert.Equal(("iOS Team Provisioning Profile: *", Team, $"{Team}.*"), (profile.Name, profile.Team, profile.AppId));
        Assert.Equal(["00008140-000271400A7B801C"], profile.Devices);
        Assert.Equal(new DateTime(2027, 11, 17, 12, 0, 0, DateTimeKind.Utc), profile.Expires);
        Assert.Equal([Convert.ToHexString(SHA1.HashData(certificate.RawData))], profile.Certificates);
        Assert.True(profile.Lets("net.abyssengine.orbit"));
        Assert.True((profile with { AppId = $"{Team}.net.abyssengine.*" }).Lets("net.abyssengine.orbit"));
        Assert.False((profile with { AppId = $"{Team}.net.other.*" }).Lets("net.abyssengine.orbit"));
        Assert.False((profile with { AppId = "ABCDE12345.*" }).Lets("net.abyssengine.orbit"));
        Assert.Null(IOSSigning.Profile("/profiles/b.mobileprovision", "<plist><dict/></plist>"));
        Assert.Null(IOSSigning.Profile("/profiles/c.mobileprovision", "not a plist"));
    }

    /// <summary>
    /// The profile chosen is the team's, for the app, the device among its devices, unexpired and
    /// letting the identity sign: the app's own before a wildcard, then the one that lasts longest;
    /// with no device known, any device's; none where none is.
    /// </summary>
    /// <summary>
    /// A macOS app of a team is signed by the team's Developer ID Application identity where this Mac has one, made to
    /// give apps to players, else its Apple Development one; another team's, or a kind no Mac app is signed with, is
    /// none.
    /// </summary>
    [Fact]
    public void AMacAppIsSignedByItsTeamsDeveloperIdElseItsDevelopmentIdentity()
    {
        string development = new('A', 40), distribution = new('B', 40), developerId = new('C', 40), other = new('D', 40);
        (string, string)[] valid =
        [
            (development, "Apple Development: Jane Doe (A1B2C3D4E5)"),
            (distribution, "Apple Distribution: Acme (5KP73JJQPH)"),
            (other, "Developer ID Application: Other (ABCDE12345)"),
        ];
        var teams = new Dictionary<string, string> { [development] = Team, [distribution] = Team, [developerId] = Team, [other] = "ABCDE12345" };

        Assert.Equal(new SigningIdentity(development, "Apple Development: Jane Doe (A1B2C3D4E5)", Team), IOSSigning.MacIdentityAmong(valid, teams, Team));
        Assert.Equal(
            new SigningIdentity(developerId, "Developer ID Application: Acme (5KP73JJQPH)", Team),
            IOSSigning.MacIdentityAmong([.. valid, (developerId, "Developer ID Application: Acme (5KP73JJQPH)")], teams, Team));
        Assert.Null(IOSSigning.MacIdentityAmong([valid[1]], teams, Team));
        Assert.Null(IOSSigning.MacIdentityAmong(valid, teams, "ZZZZZ99999"));
    }

    /// <summary>Only a Developer ID Application identity signs an app Apple's notary service takes.</summary>
    [Fact]
    public void OnlyADeveloperIdIdentityNotarizes()
    {
        Assert.True(new SigningIdentity(new('C', 40), "Developer ID Application: Acme (5KP73JJQPH)", Team).IsDeveloperId);
        Assert.False(new SigningIdentity(new('A', 40), "Apple Development: Jane Doe (A1B2C3D4E5)", Team).IsDeveloperId);
        Assert.False(new SigningIdentity(new('B', 40), "Developer ID Installer: Acme (5KP73JJQPH)", Team).IsDeveloperId);
    }

    /// <summary>
    /// A Simulator build's entitlements, which its executable is linked with: its identifier,
    /// under the team where there is one, and each the packages ask for, as they ask; an identifier
    /// a package gives is not the app's.
    /// </summary>
    [Fact]
    public void TheSimulatorsEntitlementsAreTheAppsIdentifierAndWhatPackagesAsk()
    {
        var asked = XElement.Parse("<dict><key>aps-environment</key><string>development</string><key>application-identifier</key><string>X.other</string><key>com.apple.developer.associated-domains</key><array><string>applinks:example.com</string></array></dict>");

        XElement alone = XDocument.Parse(IOSSigning.SimulatorEntitlements(null, "net.abyssengine.orbit")).Root!.Element("dict")!;
        XElement teamed = XDocument.Parse(IOSSigning.SimulatorEntitlements(Team, "net.abyssengine.orbit", asked)).Root!.Element("dict")!;

        Assert.Equal(["application-identifier"], alone.Elements("key").Select(key => key.Value));
        Assert.Equal("net.abyssengine.orbit", alone.Elements("string").Single().Value);
        Assert.Equal(["application-identifier", "aps-environment", "com.apple.developer.associated-domains"], teamed.Elements("key").Select(key => key.Value));
        Assert.Equal([Team + ".net.abyssengine.orbit", "development"], teamed.Elements("string").Select(value => value.Value));
        Assert.Equal("applinks:example.com", teamed.Element("array")!.Element("string")!.Value);
    }

    [Fact]
    public void TheProfileChosenLetsTheAppRunOnTheDevice()
    {
        using X509Certificate2 certificate = Certificate(Team);
        string sha1 = certificate.Thumbprint.ToUpperInvariant();
        IReadOnlyList<SigningIdentity> identities = [new SigningIdentity(sha1, "Apple Development: Jane Doe (A1B2C3D4E5)", Team)];
        var now = new DateTime(2026, 11, 17, 0, 0, 0, DateTimeKind.Utc);
        ProvisioningProfile Made(string appId, string device, DateTime expires) =>
            IOSSigning.Profile($"/profiles/{appId}-{device}.mobileprovision", Plist(appId, certificate, device))! with { Expires = expires };

        ProvisioningProfile wildcard = Made($"{Team}.*", "PHONE", now.AddDays(300));
        ProvisioningProfile own = Made($"{Team}.net.abyssengine.orbit", "PHONE", now.AddDays(100));
        ProvisioningProfile otherPhone = Made($"{Team}.net.abyssengine.orbit", "OTHER", now.AddDays(365));
        ProvisioningProfile expired = Made($"{Team}.net.abyssengine.orbit", "PHONE", now.AddDays(-1));

        Assert.Same(own, IOSSigning.Chosen([wildcard, own, otherPhone, expired], Team, "net.abyssengine.orbit", "PHONE", identities, now));
        Assert.Same(wildcard, IOSSigning.Chosen([wildcard, otherPhone, expired], Team, "net.abyssengine.orbit", "PHONE", identities, now));
        Assert.Same(otherPhone, IOSSigning.Chosen([wildcard, own, otherPhone], Team, "net.abyssengine.orbit", null, identities, now));
        Assert.Null(IOSSigning.Chosen([wildcard, own], Team, "net.abyssengine.orbit", "PHONE", [identities[0] with { Sha1 = new string('0', 40) }], now));
        Assert.Null(IOSSigning.Chosen([otherPhone, expired], Team, "net.abyssengine.orbit", "PHONE", identities, now));
    }

    /// <summary>
    /// The entitlements an app is signed with are its identifier under the team, a wildcard's the
    /// app's own, the team, and the debugger's leave, as its profile grants them; the keychain
    /// groups a team's wildcard profile grants too are left out, as Xcode leaves them. An empty
    /// element is written <c>&lt;true/&gt;</c>, the one way codesign reads it.
    /// </summary>
    [Fact]
    public void TheEntitlementsAreTheAppsIdentifierTeamAndDebuggersLeave()
    {
        using X509Certificate2 certificate = Certificate(Team);
        ProvisioningProfile profile = IOSSigning.Profile("/profiles/a.mobileprovision", Plist($"{Team}.*", certificate, "PHONE"))!;

        string plist = IOSSigning.Entitlements(profile, "net.abyssengine.orbit");
        Assert.Contains("<key>get-task-allow</key>\n    <true/>\n", plist.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.DoesNotContain(" />", plist, StringComparison.Ordinal);
        XElement written = XDocument.Parse(plist).Root!.Element("dict")!;

        string[] said = [.. written.Elements().Select(element => element.Name.LocalName == "key" ? element.Value : element.Name.LocalName == "string" ? element.Value : element.Name.LocalName)];
        Assert.Equal(["application-identifier", $"{Team}.net.abyssengine.orbit", "com.apple.developer.team-identifier", Team, "get-task-allow", "true"], said);
        Assert.Equal($"{Team}.*", profile.AppId);
        Assert.Contains(profile.Entitlements.Elements("key"), key => key.Value == "keychain-access-groups");
    }

    /// <summary>
    /// What is found to sign with for the device plugged in is signed with; where nothing is, for
    /// want of a certificate or a profile, Xcode is had make them for that device, and what it made
    /// is signed with. Unplugged, none is made, and what Xcode says went wrong, or nothing found
    /// after it, stops the build saying so.
    /// </summary>
    [Fact]
    public void WhereThereIsNothingToSignWithXcodeMakesItForTheDevicePluggedIn()
    {
        var unplugged = new IOSDevice("CD4C", "Jane's iPhone", "PHONE", "iPhone 16e", Connected: false, DeveloperMode: true);
        var plugged = unplugged with { Identifier = "AB12", Name = "Jane's iPad", Udid = "PAD" };
        var identity = new SigningIdentity(new string('A', 40), "Apple Development: Jane Doe (A1B2C3D4E5)", Team);
        IOSSigned For(string udid) =>
            new(identity, new ProvisioningProfile("/profiles/a.mobileprovision", "iOS Team Provisioning Profile: *", Team, $"{Team}.*", [udid], DateTime.MaxValue, [identity.Sha1], new XElement("dict")), udid);

        var madeFor = new List<string>();
        IOSSigned signed = IOSSigning.Prepare(Team, "net.abyssengine.orbit", [unplugged, plugged with { Connected = true }], udid => madeFor.Count > 0 ? For(udid!) : null, device =>
        {
            madeFor.Add(device.Udid);
            return null;
        });
        Assert.Equal("PAD", signed.Device);
        Assert.Equal(["PAD"], madeFor);

        Assert.Equal("PHONE", IOSSigning.Prepare(Team, "net.abyssengine.orbit", [unplugged], udid => For(udid!), device => throw new InvalidOperationException("nothing is made")).Device);

        // Reached by none, the one plugged in is signed for, locked as it may be, before one known elsewhere.
        var locked = unplugged with { Identifier = "EF34", Name = "Red iPhone", Udid = "RED", Wired = true };
        Assert.Equal("RED", IOSSigning.Prepare(Team, "net.abyssengine.orbit", [unplugged, locked], udid => For(udid!), device => throw new InvalidOperationException("nothing is made")).Device);
        IOException lockedAway = Assert.Throws<IOException>(() => IOSSigning.Prepare(Team, "net.abyssengine.orbit", [unplugged, locked], _ => null, device => throw new InvalidOperationException("nothing is made")));
        Assert.Contains("on Red iPhone", lockedAway.Message, StringComparison.Ordinal);

        IOException away = Assert.Throws<IOException>(() => IOSSigning.Prepare(Team, "net.abyssengine.orbit", [unplugged], _ => null, device => throw new InvalidOperationException("nothing is made")));
        Assert.Contains("plug it in", away.Message, StringComparison.Ordinal);
        Assert.Contains("no iPhone or iPad", Assert.Throws<IOException>(() => IOSSigning.Prepare(Team, "net.abyssengine.orbit", [], _ => null, _ => null)).Message, StringComparison.Ordinal);

        IOException refused = Assert.Throws<IOException>(() => IOSSigning.Prepare(Team, "net.abyssengine.orbit", [plugged with { Connected = true }], _ => null, _ => "No Account for Team \"5KP73JJQPH\""));
        Assert.Contains("No Account for Team", refused.Message, StringComparison.Ordinal);
        IOException nothing = Assert.Throws<IOException>(() => IOSSigning.Prepare(Team, "net.abyssengine.orbit", [plugged with { Connected = true }], _ => null, _ => null));
        Assert.Contains("Manage Certificates", nothing.Message, StringComparison.Ordinal);

        // What the game's packages ask for, said where no profile grants it.
        const string Push = " that grants aps-environment";
        IOException unpushed = Assert.Throws<IOException>(() => IOSSigning.Prepare(Team, "net.abyssengine.orbit", [unplugged], _ => null, _ => throw new InvalidOperationException("nothing is made"), Push));
        Assert.Contains("no development profile for net.abyssengine.orbit that grants aps-environment on Jane's iPhone", unpushed.Message, StringComparison.Ordinal);
        IOException ungranted = Assert.Throws<IOException>(() => IOSSigning.Prepare(Team, "net.abyssengine.orbit", [plugged with { Connected = true }], _ => null, _ => null, Push));
        Assert.Contains("no development profile for net.abyssengine.orbit that grants aps-environment after it: turn the capabilities on", ungranted.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// What a game's packages ask to be signed with picks the profile: one that grants all of it over
    /// one that does not, which is chosen otherwise; and the app is signed with each as the profile
    /// grants it - a development profile's aps-environment over a package's production, as Xcode
    /// signs, and what a profile grants as a wildcard narrowed to what was asked.
    /// </summary>
    [Fact]
    public void PackagesEntitlementsChooseTheProfileAndAreSignedAsItGrantsThem()
    {
        using X509Certificate2 certificate = Certificate(Team);
        IReadOnlyList<SigningIdentity> identities = [new SigningIdentity(certificate.Thumbprint.ToUpperInvariant(), "Apple Development: Jane Doe (A1B2C3D4E5)", Team)];
        var now = new DateTime(2026, 11, 17, 0, 0, 0, DateTimeKind.Utc);
        ProvisioningProfile own = IOSSigning.Profile("/profiles/own.mobileprovision", Plist($"{Team}.net.abyssengine.orbit", certificate, "PHONE"))! with { Expires = now.AddDays(300) };
        ProvisioningProfile push = IOSSigning.Profile("/profiles/push.mobileprovision", Plist($"{Team}.net.abyssengine.orbit", certificate, "PHONE", """
            <key>aps-environment</key><string>development</string>
            <key>com.apple.developer.associated-domains</key><string>*</string>
            """))! with { Expires = now.AddDays(100) };
        XElement asked = XElement.Parse("""
            <dict>
              <key>aps-environment</key><string>production</string>
              <key>com.apple.developer.associated-domains</key><array><string>applinks:example.com</string></array>
            </dict>
            """);

        Assert.True(push.Grants(asked));
        Assert.False(own.Grants(asked));
        Assert.Same(push, IOSSigning.Chosen([own, push], Team, "net.abyssengine.orbit", "PHONE", identities, now, asked));
        Assert.Same(own, IOSSigning.Chosen([own, push], Team, "net.abyssengine.orbit", "PHONE", identities, now));
        Assert.Null(IOSSigning.Chosen([own], Team, "net.abyssengine.orbit", "PHONE", identities, now, asked));

        XElement signed = XDocument.Parse(IOSSigning.Entitlements(push, "net.abyssengine.orbit", asked)).Root!.Element("dict")!;
        Assert.Equal(
            ["application-identifier", "com.apple.developer.team-identifier", "get-task-allow", "aps-environment", "com.apple.developer.associated-domains"],
            signed.Elements("key").Select(key => key.Value));
        XElement Of(string key) => signed.Elements("key").Single(each => each.Value == key).ElementsAfterSelf().First();
        Assert.Equal("development", Of("aps-environment").Value);
        Assert.Equal(["applinks:example.com"], Of("com.apple.developer.associated-domains").Elements("string").Select(domain => domain.Value));
    }

    /// <summary>Xcode's project of an empty app names the app's identifier and the team, signed automatically for iOS 18.</summary>
    [Fact]
    public void XcodesProjectNamesTheAppAndTheTeam()
    {
        string project = IOSSigning.StubProject(Team, "net.abyssengine.orbit");

        Assert.StartsWith("// !$*UTF8*$!", project, StringComparison.Ordinal);
        Assert.Contains($"DEVELOPMENT_TEAM = {Team};", project, StringComparison.Ordinal);
        Assert.Contains("PRODUCT_BUNDLE_IDENTIFIER = \"net.abyssengine.orbit\";", project, StringComparison.Ordinal);
        Assert.Contains("CODE_SIGN_STYLE = Automatic;", project, StringComparison.Ordinal);
        Assert.Contains($"IPHONEOS_DEPLOYMENT_TARGET = {IOSBundle.MinimumSystem};", project, StringComparison.Ordinal);
        Assert.Equal(project.Count(letter => letter == '{'), project.Count(letter => letter == '}'));
        Assert.DoesNotContain("CODE_SIGN_ENTITLEMENTS", project, StringComparison.Ordinal);

        // Asked to sign with entitlements, which Xcode turns the capabilities of on for the identifier.
        string entitled = IOSSigning.StubProject(Team, "net.abyssengine.orbit", entitled: true);
        Assert.Contains("buildSettings = {CODE_SIGN_ENTITLEMENTS = Stub/Stub.entitlements; CODE_SIGN_STYLE = Automatic;", entitled, StringComparison.Ordinal);
        Assert.Equal(entitled.Count(letter => letter == '{'), entitled.Count(letter => letter == '}'));
    }

    /// <summary>A certificate made here whose subject names <paramref name="team"/> as Apple's do.</summary>
    private static X509Certificate2 Certificate(string team)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest($"CN=Apple Development: Jane Doe (A1B2C3D4E5), OU={team}, O=Jane Doe, C=US", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(365));
    }

    /// <summary>A profile's plist as <c>security cms -D</c> unwraps one: for <paramref name="appId"/>, the certificate's, on <paramref name="device"/>.</summary>
    private static string Plist(string appId, X509Certificate2 certificate, string device, string granted = "") => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
        <plist version="1.0">
        <dict>
            <key>AppIDName</key>
            <string>XC Wildcard</string>
            <key>DeveloperCertificates</key>
            <array>
                <data>{Convert.ToBase64String(certificate.RawData)}</data>
            </array>
            <key>Entitlements</key>
            <dict>
                <key>application-identifier</key>
                <string>{appId}</string>
                <key>com.apple.developer.team-identifier</key>
                <string>{Team}</string>
                <key>get-task-allow</key>
                <true/>
                <key>keychain-access-groups</key>
                <array>
                    <string>{Team}.*</string>
                    <string>com.apple.token</string>
                </array>
                {granted}
            </dict>
            <key>ExpirationDate</key>
            <date>2027-11-17T12:00:00Z</date>
            <key>Name</key>
            <string>iOS Team Provisioning Profile: *</string>
            <key>ProvisionedDevices</key>
            <array>
                <string>{device}</string>
            </array>
            <key>TeamIdentifier</key>
            <array>
                <string>{Team}</string>
            </array>
        </dict>
        </plist>
        """;
}
