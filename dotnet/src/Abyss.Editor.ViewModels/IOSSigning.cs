using System.Globalization;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml.Linq;

namespace Abyss.Editor.ViewModels;

/// <summary>An Apple Development identity in this Mac's keychain: its certificate's SHA-1, which <c>codesign</c> signs by, its name, and the team it is for.</summary>
/// <param name="Sha1">Its certificate's SHA-1, forty hexadecimal digits in capitals.</param>
/// <param name="Name">What the keychain calls it: <c>Apple Development: Jane Doe (A1B2C3D4E5)</c>.</param>
/// <param name="Team">The team its certificate is for, its subject's organizational unit.</param>
public sealed record SigningIdentity(string Sha1, string Name, string Team)
{
    /// <summary>
    /// Whether it is a Developer ID Application identity, which signs a macOS app given to players outside the App
    /// Store: the only kind Apple's notary service takes an app signed by.
    /// </summary>
    public bool IsDeveloperId => Name.StartsWith("Developer ID Application:", StringComparison.Ordinal);
}

/// <summary>A development provisioning profile, as its file says it.</summary>
/// <param name="Path">Its file, its whole path.</param>
/// <param name="Name">What it is called.</param>
/// <param name="Team">The team it is for.</param>
/// <param name="AppId">The app it lets run: <c>TEAM.net.example.game</c>, or <c>TEAM.*</c> for any of the team's.</param>
/// <param name="Devices">The devices it lets the app run on, by their UDIDs.</param>
/// <param name="Expires">When it stops letting it.</param>
/// <param name="Certificates">The SHA-1 of each certificate it lets sign the app.</param>
/// <param name="Entitlements">What it grants the app, as its plist's <c>dict</c> holds it.</param>
public sealed record ProvisioningProfile(string Path, string Name, string Team, string AppId, IReadOnlyList<string> Devices, DateTime Expires, IReadOnlyList<string> Certificates, XElement Entitlements)
{
    /// <summary>Whether it lets the app <paramref name="identifier"/> of its team run: its own, or any where it names <c>TEAM.*</c>, or those under a prefix, <c>TEAM.net.example.*</c>.</summary>
    public bool Lets(string identifier)
    {
        ArgumentNullException.ThrowIfNull(identifier);
        string prefix = Team + ".";
        if (!AppId.StartsWith(prefix, StringComparison.Ordinal))
        {
            return false;
        }

        string named = AppId[prefix.Length..];
        return named == identifier || (named.EndsWith('*') && identifier.StartsWith(named[..^1], StringComparison.Ordinal));
    }

    /// <summary>Whether it grants every entitlement <paramref name="asked"/> names, whatever the value.</summary>
    public bool Grants(XElement asked)
    {
        ArgumentNullException.ThrowIfNull(asked);
        return asked.Elements("key").All(key => Entitlements.Elements("key").Any(granted => granted.Value == key.Value));
    }
}

/// <summary>What an iOS app for a device is signed with: the identity, the profile, and the device the profile lets it run on.</summary>
/// <param name="Identity">The identity it is signed by.</param>
/// <param name="Profile">The profile it carries, as <c>embedded.mobileprovision</c>.</param>
/// <param name="Device">The UDID of the device it was signed for; empty where none is known.</param>
public sealed record IOSSigned(SigningIdentity Identity, ProvisioningProfile Profile, string Device);

/// <summary>
/// What an iOS app for an iPhone or iPad is signed with: the team's Apple Development identity in this
/// Mac's keychain, and a development provisioning profile that lets it run on the device, made by
/// Xcode when there is none (<see cref="MakeProfile"/>).
/// </summary>
/// <remarks>
/// <para>
/// The identity is one <c>security find-identity</c> reports valid whose certificate subject names the
/// team as its organizational unit. Xcode makes one under Settings &gt; Accounts &gt; Manage
/// Certificates, and its automatic signing makes one when there is none.
/// </para>
/// <para>
/// The profile is one Xcode keeps (<see cref="ProfileFolders"/>), read with <c>security cms -D</c>,
/// which unwraps Apple's signed plist. It must be the team's, for the app's identifier or a wildcard
/// covering it, list the device, not be expired, and allow the identity's certificate; one for the
/// app itself beats a wildcard, then the longest-lasting wins.
/// </para>
/// <para>
/// When there is none, Xcode's automatic signing makes one: an empty app project with the app's
/// identifier and team is built for the device with <c>-allowProvisioningUpdates</c> and
/// <c>-allowProvisioningDeviceRegistration</c>, which registers the device with the team and makes
/// the app identifier, a profile, and a certificate if the team has none on this Mac, with Apple's
/// intermediate certificates. Xcode needs the developer's Apple Account signed in under Settings &gt;
/// Accounts.
/// </para>
/// </remarks>
public static class IOSSigning
{
    /// <summary>
    /// What of a profile's grants the app is signed with: Xcode signs an app that asks for no
    /// capability with these alone, where the team's wildcard profile grants keychain groups too,
    /// one of them a wildcard, which no app of its own is signed into.
    /// </summary>
    private static readonly string[] SignedEntitlements = ["application-identifier", "com.apple.developer.team-identifier", "get-task-allow"];

    /// <summary>The kinds of certificate a macOS app is signed with, the one preferred first.</summary>
    private static readonly string[] MacKinds = ["Developer ID Application", "Apple Development"];

    /// <summary>The entitlements every signature has of its own, which no package asks for.</summary>
    public static IReadOnlyList<string> SignaturesOwn => SignedEntitlements;

    /// <summary>Where Xcode keeps the profiles it makes and downloads: its own folder from Xcode 16, and the one before it.</summary>
    public static IReadOnlyList<string> ProfileFolders { get; } =
    [
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Developer", "Xcode", "UserData", "Provisioning Profiles"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "MobileDevice", "Provisioning Profiles"),
    ];

    /// <summary>The Apple Development identities of <paramref name="team"/> this Mac's keychain signs with, as <c>security</c> says them; none where it has none.</summary>
    /// <exception cref="IOException"><c>security</c> could not be run.</exception>
    public static IReadOnlyList<SigningIdentity> Identities(string team)
    {
        ArgumentException.ThrowIfNullOrEmpty(team);
        IReadOnlyList<(string Sha1, string Name)> valid = ValidIdentities(Run("/usr/bin/security", ["find-identity", "-v", "-p", "codesigning"]).Output);
        Dictionary<string, string> teams = CertificateTeams(Run("/usr/bin/security", ["find-certificate", "-a", "-c", "Apple Development", "-p"]).Output);
        return [.. valid
            .Where(identity => identity.Name.StartsWith("Apple Development:", StringComparison.Ordinal))
            .Where(identity => teams.TryGetValue(identity.Sha1, out string? of) && of == team)
            .Select(identity => new SigningIdentity(identity.Sha1, identity.Name, team))];
    }

    /// <summary>
    /// The identity a macOS app of <paramref name="team"/> is signed with, of those this Mac's
    /// keychain signs with: the team's Developer ID Application one, made to give apps to players
    /// outside the App Store, else its Apple Development one; null where it has neither.
    /// </summary>
    /// <remarks>
    /// The Keychain trusts the app that kept an item by the app's designated requirement: for one
    /// signed ad hoc, its code's hash, which another build has not, so each new version asks the
    /// player for their login password before it reads the item. A team's signature keeps the
    /// requirement from one version to the next.
    /// </remarks>
    /// <exception cref="IOException"><c>security</c> could not be run.</exception>
    public static SigningIdentity? MacIdentity(string team)
    {
        ArgumentException.ThrowIfNullOrEmpty(team);
        IReadOnlyList<(string Sha1, string Name)> valid = ValidIdentities(Run("/usr/bin/security", ["find-identity", "-v", "-p", "codesigning"]).Output);
        var teams = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string kind in MacKinds)
        {
            foreach ((string sha1, string of) in CertificateTeams(Run("/usr/bin/security", ["find-certificate", "-a", "-c", kind, "-p"]).Output))
            {
                teams[sha1] = of;
            }
        }

        return MacIdentityAmong(valid, teams, team);
    }

    /// <summary>Of <paramref name="valid"/> identities, whose certificates' teams <paramref name="teams"/> says by their SHA-1, the one a macOS app of <paramref name="team"/> is signed with (<see cref="MacIdentity"/>).</summary>
    internal static SigningIdentity? MacIdentityAmong(IReadOnlyList<(string Sha1, string Name)> valid, IReadOnlyDictionary<string, string> teams, string team)
    {
        foreach (string kind in MacKinds)
        {
            foreach ((string sha1, string name) in valid)
            {
                if (name.StartsWith(kind + ":", StringComparison.Ordinal) && teams.TryGetValue(sha1, out string? of) && of == team)
                {
                    return new SigningIdentity(sha1, name, team);
                }
            }
        }

        return null;
    }

    /// <summary>
    /// The identities <c>security find-identity -v -p codesigning</c> says are valid, each a line
    /// <c>  1) 0123...CDEF "Apple Development: Jane Doe (A1B2C3D4E5)"</c>.
    /// </summary>
    internal static IReadOnlyList<(string Sha1, string Name)> ValidIdentities(string said)
    {
        ArgumentNullException.ThrowIfNull(said);
        var identities = new List<(string, string)>();
        foreach (string line in said.Split('\n'))
        {
            string trimmed = line.Trim();
            int close = trimmed.IndexOf(") ", StringComparison.Ordinal);
            int quote = trimmed.IndexOf('"', StringComparison.Ordinal);
            if (close < 0 || quote < close || !trimmed.EndsWith('"'))
            {
                continue;
            }

            string sha1 = trimmed[(close + 2)..quote].Trim();
            if (sha1.Length == 40 && sha1.All(Uri.IsHexDigit))
            {
                identities.Add((sha1.ToUpperInvariant(), trimmed[(quote + 1)..^1]));
            }
        }

        return identities;
    }

    /// <summary>Each certificate of the PEMs <c>security find-certificate -p</c> wrote by its SHA-1, with the team its subject names; one that cannot be read is passed over.</summary>
    internal static Dictionary<string, string> CertificateTeams(string pems)
    {
        ArgumentNullException.ThrowIfNull(pems);
        var teams = new Dictionary<string, string>(StringComparer.Ordinal);
        const string Begin = "-----BEGIN CERTIFICATE-----";
        const string End = "-----END CERTIFICATE-----";
        int at = 0;
        while ((at = pems.IndexOf(Begin, at, StringComparison.Ordinal)) >= 0)
        {
            int end = pems.IndexOf(End, at, StringComparison.Ordinal);
            if (end < 0)
            {
                break;
            }

            try
            {
                using X509Certificate2 certificate = X509Certificate2.CreateFromPem(pems.AsSpan(at, end + End.Length - at));
                if (OrganizationalUnit(certificate.SubjectName) is { } team)
                {
                    teams[certificate.Thumbprint.ToUpperInvariant()] = team;
                }
            }
            catch (System.Security.Cryptography.CryptographicException)
            {
                // Not a certificate this reads: not one to sign with.
            }

            at = end + End.Length;
        }

        return teams;
    }

    private static string? OrganizationalUnit(X500DistinguishedName subject) =>
        subject.EnumerateRelativeDistinguishedNames()
            .FirstOrDefault(name => name.GetSingleElementType().Value == "2.5.4.11")?
            .GetSingleElementValue();

    /// <summary>
    /// What an app <paramref name="identifier"/> of <paramref name="team"/> is signed with for a
    /// device: the team's identity, and a profile for the device plugged in, or for the first one
    /// this Mac knows where none is, both made by Xcode where there are none yet
    /// (<see cref="MakeProfile"/>, its project in <paramref name="work"/>). The profile grants
    /// every entitlement <paramref name="asked"/> names, which the game's packages ask for: Xcode's
    /// project asks for them too, and Xcode turns each capability on for the app's identifier. Off
    /// the interface thread: making them takes Xcode a while.
    /// </summary>
    /// <exception cref="IOException">It cannot be signed, saying why and what to do.</exception>
    public static IOSSigned Prepare(IOSTools tools, string team, string identifier, XElement asked, string work, CancellationToken stop)
    {
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentNullException.ThrowIfNull(asked);
        return Prepare(
            team,
            identifier,
            IOSRunner.Devices(tools),
            udid => Signed(team, identifier, udid, asked),
            device => MakeProfile(tools, work, team, identifier, device.Udid, asked, stop),
            Granting(asked));
    }

    /// <summary>
    /// <see cref="Prepare(IOSTools, string, string, XElement, string, CancellationToken)"/> with what
    /// it asks of this Mac given: the <paramref name="devices"/> it knows, what
    /// <paramref name="signed"/> finds to sign for a device's UDID, or any device's for null, and what
    /// <paramref name="make"/> says went wrong having Xcode make it for a device, null where nothing
    /// did; <paramref name="granting"/> says what the profile must grant, as the messages say it.
    /// </summary>
    internal static IOSSigned Prepare(string team, string identifier, IReadOnlyList<IOSDevice> devices, Func<string?, IOSSigned?> signed, Func<IOSDevice, string?> make, string granting = "")
    {
        ArgumentNullException.ThrowIfNull(devices);
        ArgumentNullException.ThrowIfNull(signed);
        ArgumentNullException.ThrowIfNull(make);
        IOSDevice? device = devices.FirstOrDefault(each => each.Connected) ?? devices.FirstOrDefault(each => each.Wired) ?? devices.FirstOrDefault();
        if (signed(device?.Udid) is { } found)
        {
            return found;
        }

        if (device is not { Connected: true })
        {
            throw new IOException(device is null
                ? "no iPhone or iPad is known to this Mac to sign the app for: plug one in by USB, unlock it and trust this Mac, then build again"
                : $"there is no development profile for {identifier}{granting} on {device.Name}, and Xcode makes one only with it plugged in: plug it in by USB and unlock it, then build again");
        }

        // No certificate is no reason to stop: Xcode's automatic signing makes the team's where
        // this Mac has none, with the intermediate certificates Apple issues it under, which a
        // certificate made on another Mac and brought here lacks.
        if (make(device) is { } failed)
        {
            throw new IOException($"Xcode could not sign for {identifier} on {device.Name}: {failed}. Your Apple Account is signed in under Xcode > Settings > Accounts");
        }

        return signed(device.Udid)
            ?? throw new IOException(granting.Length > 0
                ? $"Xcode built for {device.Name}, but this Mac has no development profile for {identifier}{granting} after it: turn the capabilities on for {identifier} under Certificates, Identifiers & Profiles at developer.apple.com, then build again"
                : $"Xcode built for {device.Name}, but this Mac has no Apple Development certificate of the team {team} with a development profile for {identifier} after it: make the certificate in Xcode > Settings > Accounts, the team's Manage Certificates, + and Apple Development");
    }

    /// <summary>What a profile must grant of <paramref name="asked"/>, as a message says it: <c> that grants aps-environment</c>; empty for nothing.</summary>
    private static string Granting(XElement asked)
    {
        string[] keys = [.. asked.Elements("key").Select(key => key.Value)];
        return keys.Length == 0 ? string.Empty : $" that grants {string.Join(", ", keys)}";
    }

    /// <summary>The team's identity and the profile it signs for <paramref name="udid"/>, any device's for null; null where this Mac has either not.</summary>
    private static IOSSigned? Signed(string team, string identifier, string? udid, XElement asked)
    {
        IReadOnlyList<SigningIdentity> identities = Identities(team);
        if (identities.Count == 0)
        {
            return null;
        }

        ProvisioningProfile? profile = Chosen(Profiles(), team, identifier, udid, identities, DateTime.UtcNow, asked);
        SigningIdentity? by = profile is null ? null : identities.FirstOrDefault(identity => profile.Certificates.Contains(identity.Sha1, StringComparer.OrdinalIgnoreCase));
        return profile is null || by is null ? null : new IOSSigned(by, profile, udid ?? string.Empty);
    }

    /// <summary>
    /// The profile an app <paramref name="identifier"/> of <paramref name="team"/> is signed for to run
    /// on <paramref name="udid"/>, or on any device where it is null, signed by one of
    /// <paramref name="identities"/>, among <paramref name="profiles"/>, granting every entitlement
    /// <paramref name="asked"/> names; null for none. See the remarks.
    /// </summary>
    public static ProvisioningProfile? Chosen(IEnumerable<ProvisioningProfile> profiles, string team, string identifier, string? udid, IReadOnlyList<SigningIdentity> identities, DateTime now, XElement? asked = null)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(identities);
        return profiles
            .Where(profile => profile.Team == team && profile.Lets(identifier) && profile.Expires > now)
            .Where(profile => asked is null || profile.Grants(asked))
            .Where(profile => udid is null || profile.Devices.Contains(udid, StringComparer.OrdinalIgnoreCase))
            .Where(profile => identities.Any(identity => profile.Certificates.Contains(identity.Sha1, StringComparer.OrdinalIgnoreCase)))
            .OrderByDescending(profile => profile.AppId == team + "." + identifier)
            .ThenByDescending(profile => profile.Expires)
            .FirstOrDefault();
    }

    /// <summary>The profiles Xcode keeps on this Mac, each read with <c>security cms -D</c>; one that cannot be read is passed over.</summary>
    public static IReadOnlyList<ProvisioningProfile> Profiles()
    {
        var profiles = new List<ProvisioningProfile>();
        foreach (string folder in ProfileFolders.Where(Directory.Exists))
        {
            foreach (string file in Directory.EnumerateFiles(folder, "*.mobileprovision"))
            {
                try
                {
                    (int exit, string plist, _) = Run("/usr/bin/security", ["cms", "-D", "-i", file]);
                    if (exit == 0 && Profile(file, plist) is { } profile)
                    {
                        profiles.Add(profile);
                    }
                }
                catch (IOException)
                {
                    // Not read: not one to sign with.
                }
            }
        }

        return profiles;
    }

    /// <summary>A profile's plist as <c>security cms -D</c> unwraps it, read; null for one that is not a profile.</summary>
    /// <param name="path">Its file.</param>
    /// <param name="plist">The plist.</param>
    internal static ProvisioningProfile? Profile(string path, string plist)
    {
        ArgumentNullException.ThrowIfNull(plist);
        XElement? root;
        try
        {
            root = XDocument.Parse(plist).Root?.Element("dict");
        }
        catch (System.Xml.XmlException)
        {
            return null;
        }

        if (root is null || Value(root, "Entitlements") is not { Name.LocalName: "dict" } entitlements)
        {
            return null;
        }

        string? team = Value(root, "TeamIdentifier")?.Elements("string").FirstOrDefault()?.Value;
        string? appId = Value(entitlements, "application-identifier")?.Value;
        if (team is null || appId is null || !DateTime.TryParse(Value(root, "ExpirationDate")?.Value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime expires))
        {
            return null;
        }

        IReadOnlyList<string> devices = [.. Value(root, "ProvisionedDevices")?.Elements("string").Select(device => device.Value) ?? []];
        IReadOnlyList<string> certificates = [.. Value(root, "DeveloperCertificates")?.Elements("data").Select(Thumbprint).OfType<string>() ?? []];
        return new ProvisioningProfile(path, Value(root, "Name")?.Value ?? Path.GetFileName(path), team, appId, devices, expires, certificates, entitlements);

        static string? Thumbprint(XElement data)
        {
            try
            {
                return Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(Convert.FromBase64String(data.Value.Trim())));
            }
            catch (FormatException)
            {
                return null;
            }
        }
    }

    /// <summary>The value after the key <paramref name="key"/> in a plist's <c>dict</c>; null where it has no such key.</summary>
    private static XElement? Value(XElement dict, string key) =>
        dict.Elements("key").FirstOrDefault(element => element.Value == key)?.ElementsAfterSelf().FirstOrDefault();

    /// <summary>
    /// The entitlements an app <paramref name="identifier"/> is signed with under
    /// <paramref name="profile"/>, as a plist: its identifier under the team, a wildcard's the app's
    /// own, the team, and the debugger's leave to attach, as the profile grants them; then each of
    /// <paramref name="asked"/> the profile grants, which the game's packages ask for.
    /// </summary>
    public static string Entitlements(ProvisioningProfile profile, string identifier, XElement? asked = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var entitlements = new XElement("dict");
        foreach (string key in SignedEntitlements)
        {
            if (Value(profile.Entitlements, key) is { } granted)
            {
                entitlements.Add(new XElement("key", key), key == "application-identifier" ? new XElement("string", profile.Team + "." + identifier) : new XElement(granted));
            }
        }

        foreach (XElement key in asked?.Elements("key") ?? [])
        {
            if (!SignedEntitlements.Contains(key.Value, StringComparer.Ordinal)
                && Value(profile.Entitlements, key.Value) is { } granted
                && key.ElementsAfterSelf().FirstOrDefault() is { } wanted)
            {
                // A development profile grants aps-environment as development, which a package
                // asking for production is signed with here, as Xcode does; a wildcard or a list
                // the profile grants is narrowed to what was asked.
                bool profiles = granted.Name == "string" && wanted.Name == "string" && granted.Value != "*";
                entitlements.Add(new XElement("key", key.Value), new XElement(profiles ? granted : wanted));
            }
        }

        // codesign reads entitlements with AMFI's own XML parser, which takes an empty element only
        // as <true/>, refusing the <true /> .NET writes; no text in them holds " />" unescaped.
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
            + "<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n"
            + new XElement("plist", new XAttribute("version", "1.0"), entitlements).ToString().Replace(" />", "/>", StringComparison.Ordinal) + "\n";
    }

    /// <summary>
    /// The entitlements an app <paramref name="identifier"/> for the Simulator is linked with, as a
    /// plist: its identifier, under <paramref name="team"/> where there is one, and every one of
    /// <paramref name="asked"/>, which the game's packages ask for.
    /// </summary>
    /// <remarks>
    /// The Simulator reads an app's entitlements from its executable's <c>__TEXT,__entitlements</c>
    /// section, where Xcode links them, and launches no app whose ad hoc signature has any. Without
    /// an identifier there, its Keychain refuses the app (<c>errSecMissingEntitlement</c>, -34018),
    /// with or without a team; and iOS refuses a push token without <c>aps-environment</c>.
    /// </remarks>
    public static string SimulatorEntitlements(string? team, string identifier, XElement? asked = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(identifier);
        var entitlements = new XElement("dict", new XElement("key", "application-identifier"), new XElement("string", string.IsNullOrEmpty(team) ? identifier : team + "." + identifier));
        foreach (XElement key in asked?.Elements("key") ?? [])
        {
            if (key.Value != "application-identifier" && key.ElementsAfterSelf().FirstOrDefault() is { } wanted)
            {
                entitlements.Add(new XElement("key", key.Value), new XElement(wanted));
            }
        }

        return IOSPackagePlists.Write(entitlements);
    }

    /// <summary>
    /// Has Xcode make a development profile for the app <paramref name="identifier"/> of
    /// <paramref name="team"/> on <paramref name="udid"/>: a project of an empty app written into
    /// <paramref name="folder"/>, built for the device with automatic signing; see the remarks.
    /// </summary>
    /// <returns>What went wrong, in Xcode's words; null where it built.</returns>
    public static string? MakeProfile(IOSTools tools, string folder, string team, string identifier, string udid, XElement asked, CancellationToken stop)
    {
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentNullException.ThrowIfNull(asked);
        Directory.CreateDirectory(Path.Combine(folder, "Stub.xcodeproj"));
        Directory.CreateDirectory(Path.Combine(folder, "Stub"));
        File.WriteAllText(Path.Combine(folder, "Stub", "main.m"), "int main(void) { return 0; }\n");
        bool entitled = asked.HasElements;
        if (entitled)
        {
            File.WriteAllText(Path.Combine(folder, "Stub", StubEntitlements), IOSPackagePlists.Write(asked));
        }

        File.WriteAllText(Path.Combine(folder, "Stub.xcodeproj", "project.pbxproj"), StubProject(team, identifier, entitled));

        (int exit, string output, string errors) = Run(
            "/usr/bin/xcrun",
            ["xcodebuild", "-project", Path.Combine(folder, "Stub.xcodeproj"), "-scheme", "Stub", "-destination", $"id={udid}",
                "-derivedDataPath", Path.Combine(folder, "build"), "-allowProvisioningUpdates", "-allowProvisioningDeviceRegistration", "build"],
            tools.Developer,
            stop);
        if (exit == 0)
        {
            return null;
        }

        string said = string.Join(" ", (errors + "\n" + output).Split('\n')
            .Where(line => line.Contains("error:", StringComparison.Ordinal))
            .Select(line => line[(line.IndexOf("error:", StringComparison.Ordinal) + 6)..].Trim())
            .Distinct(StringComparer.Ordinal));
        return said.Length > 0 ? said : "xcodebuild failed";
    }

    /// <summary>What Xcode's project of an empty app asks the app to be signed with, beside its source.</summary>
    private const string StubEntitlements = "Stub.entitlements";

    /// <summary>
    /// The <c>project.pbxproj</c> of an empty app <paramref name="identifier"/> of
    /// <paramref name="team"/>, signed automatically: one target, one source, iOS 18; where
    /// <paramref name="entitled"/>, with the entitlements beside its source, whose capabilities
    /// Xcode turns on for the identifier as it signs.
    /// </summary>
    internal static string StubProject(string team, string identifier, bool entitled = false)
    {
        static string Id(int n) => n.ToString("X24", CultureInfo.InvariantCulture);
        string quoted = "\"" + identifier.Replace("\"", string.Empty, StringComparison.Ordinal) + "\"";
        return new StringBuilder()
            .AppendLine("// !$*UTF8*$!")
            .AppendLine("{")
            .AppendLine("\tarchiveVersion = 1;")
            .AppendLine("\tclasses = {\n\t};")
            .AppendLine("\tobjectVersion = 56;")
            .AppendLine("\tobjects = {")
            .AppendLine($"\t\t{Id(1)} = {{isa = PBXBuildFile; fileRef = {Id(2)}; }};")
            .AppendLine($"\t\t{Id(2)} = {{isa = PBXFileReference; lastKnownFileType = sourcecode.c.objc; path = main.m; sourceTree = \"<group>\"; }};")
            .AppendLine($"\t\t{Id(3)} = {{isa = PBXFileReference; explicitFileType = wrapper.application; includeInIndex = 0; path = Stub.app; sourceTree = BUILT_PRODUCTS_DIR; }};")
            .AppendLine($"\t\t{Id(4)} = {{isa = PBXGroup; children = ({Id(10)}, {Id(5)}); sourceTree = \"<group>\"; }};")
            .AppendLine($"\t\t{Id(5)} = {{isa = PBXGroup; children = ({Id(3)}); name = Products; sourceTree = \"<group>\"; }};")
            .AppendLine($"\t\t{Id(10)} = {{isa = PBXGroup; children = ({Id(2)}); path = Stub; sourceTree = \"<group>\"; }};")
            .AppendLine($"\t\t{Id(6)} = {{isa = PBXNativeTarget; buildConfigurationList = {Id(7)}; buildPhases = ({Id(8)}); buildRules = (); dependencies = (); name = Stub; productName = Stub; productReference = {Id(3)}; productType = \"com.apple.product-type.application\"; }};")
            .AppendLine($"\t\t{Id(9)} = {{isa = PBXProject; attributes = {{LastUpgradeCheck = 1600; TargetAttributes = {{{Id(6)} = {{DevelopmentTeam = {team}; ProvisioningStyle = Automatic; }}; }}; }}; buildConfigurationList = {Id(11)}; compatibilityVersion = \"Xcode 14.0\"; developmentRegion = en; hasScannedForEncodings = 0; knownRegions = (en, Base); mainGroup = {Id(4)}; productRefGroup = {Id(5)}; projectDirPath = \"\"; projectRoot = \"\"; targets = ({Id(6)}); }};")
            .AppendLine($"\t\t{Id(8)} = {{isa = PBXSourcesBuildPhase; buildActionMask = 2147483647; files = ({Id(1)}); runOnlyForDeploymentPostprocessing = 0; }};")
            .AppendLine($"\t\t{Id(12)} = {{isa = XCBuildConfiguration; buildSettings = {{SDKROOT = iphoneos; IPHONEOS_DEPLOYMENT_TARGET = {IOSBundle.MinimumSystem}; }}; name = Debug; }};")
            .AppendLine($"\t\t{Id(13)} = {{isa = XCBuildConfiguration; buildSettings = {{{(entitled ? $"CODE_SIGN_ENTITLEMENTS = Stub/{StubEntitlements}; " : string.Empty)}CODE_SIGN_STYLE = Automatic; DEVELOPMENT_TEAM = {team}; GENERATE_INFOPLIST_FILE = YES; INFOPLIST_KEY_UILaunchScreen_Generation = YES; PRODUCT_BUNDLE_IDENTIFIER = {quoted}; PRODUCT_NAME = Stub; TARGETED_DEVICE_FAMILY = \"1,2\"; }}; name = Debug; }};")
            .AppendLine($"\t\t{Id(7)} = {{isa = XCConfigurationList; buildConfigurations = ({Id(13)}); defaultConfigurationIsVisible = 0; defaultConfigurationName = Debug; }};")
            .AppendLine($"\t\t{Id(11)} = {{isa = XCConfigurationList; buildConfigurations = ({Id(12)}); defaultConfigurationIsVisible = 0; defaultConfigurationName = Debug; }};")
            .AppendLine("\t};")
            .AppendLine($"\trootObject = {Id(9)};")
            .AppendLine("}")
            .ToString();
    }

    /// <summary>Runs a tool to its end, both its outputs read, with <c>DEVELOPER_DIR</c> naming Xcode where <paramref name="developer"/> says.</summary>
    /// <exception cref="IOException">It could not be started.</exception>
    internal static (int ExitCode, string Output, string Errors) Run(string tool, string[] arguments, string? developer = null, CancellationToken stop = default) =>
        ToolProcess.Run(tool, arguments, developer is null ? null : new Dictionary<string, string> { ["DEVELOPER_DIR"] = developer }, stop);
}
