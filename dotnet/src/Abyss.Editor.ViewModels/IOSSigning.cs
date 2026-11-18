using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml.Linq;

namespace Abyss.Editor.ViewModels;

/// <summary>An Apple Development identity in this Mac's keychain: its certificate's SHA-1, which <c>codesign</c> signs by, its name, and the team it is for.</summary>
/// <param name="Sha1">Its certificate's SHA-1, forty hexadecimal digits in capitals.</param>
/// <param name="Name">What the keychain calls it: <c>Apple Development: Jane Doe (A1B2C3D4E5)</c>.</param>
/// <param name="Team">The team its certificate is for, its subject's organizational unit.</param>
public sealed record SigningIdentity(string Sha1, string Name, string Team);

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
}

/// <summary>What an iOS app for a device is signed with: the identity, the profile, and the device the profile lets it run on.</summary>
/// <param name="Identity">The identity it is signed by.</param>
/// <param name="Profile">The profile it carries, as <c>embedded.mobileprovision</c>.</param>
/// <param name="Device">The UDID of the device it was signed for; empty where none is known.</param>
public sealed record IOSSigned(SigningIdentity Identity, ProvisioningProfile Profile, string Device);

/// <summary>
/// What an iOS app for an iPhone or an iPad is signed with: the team's Apple Development identity in
/// this Mac's keychain, and a development provisioning profile that lets the app run on the device,
/// made by Xcode where there is none (<see cref="MakeProfile"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>The identity</b> is one <c>security find-identity</c> finds valid, its certificate's subject
/// naming the team as its organizational unit: Xcode makes one under Settings &gt; Accounts &gt;
/// Manage Certificates, and its automatic signing makes one where there is none.
/// </para>
/// <para>
/// <b>The profile</b> is one of those Xcode keeps (<see cref="ProfileFolders"/>), read with
/// <c>security cms -D</c>, which unwraps the plist Apple signed: the team's, for the app's
/// identifier or a wildcard taking it, with the device among its devices, not expired, and the
/// identity's certificate among those it lets sign; the one for the app itself before a wildcard,
/// then the one that lasts longest.
/// </para>
/// <para>
/// <b>Made where there is none</b>, by Xcode's automatic signing: a project of an empty app with
/// the app's identifier and team, built for the device with <c>-allowProvisioningUpdates</c> and
/// <c>-allowProvisioningDeviceRegistration</c>, which registers the device with the team, makes the
/// app's identifier and a profile for it, and a certificate where the team has none on this Mac,
/// with the intermediate certificates Apple issues it under. Xcode needs the developer's Apple
/// Account signed in under Settings &gt; Accounts.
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
    /// The identities <c>security find-identity -v -p codesigning</c> says are valid, each a line
    /// <c>  1) 0123…CDEF "Apple Development: Jane Doe (A1B2C3D4E5)"</c>.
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
    /// (<see cref="MakeProfile"/>, its project in <paramref name="work"/>). Off the interface
    /// thread: making them takes Xcode a while.
    /// </summary>
    /// <exception cref="IOException">It cannot be signed, saying why and what to do.</exception>
    public static IOSSigned Prepare(IOSTools tools, string team, string identifier, string work, CancellationToken stop)
    {
        ArgumentNullException.ThrowIfNull(tools);
        return Prepare(
            team,
            identifier,
            IOSRunner.Devices(tools),
            udid => Signed(team, identifier, udid),
            device => MakeProfile(tools, work, team, identifier, device.Udid, stop));
    }

    /// <summary>
    /// <see cref="Prepare(IOSTools, string, string, string, CancellationToken)"/> with what it asks
    /// of this Mac given: the <paramref name="devices"/> it knows, what <paramref name="signed"/> finds
    /// to sign for a device's UDID, or any device's for null, and what <paramref name="make"/> says
    /// went wrong having Xcode make it for a device, null where nothing did.
    /// </summary>
    internal static IOSSigned Prepare(string team, string identifier, IReadOnlyList<IOSDevice> devices, Func<string?, IOSSigned?> signed, Func<IOSDevice, string?> make)
    {
        ArgumentNullException.ThrowIfNull(devices);
        ArgumentNullException.ThrowIfNull(signed);
        ArgumentNullException.ThrowIfNull(make);
        IOSDevice? device = devices.FirstOrDefault(each => each.Connected) ?? devices.FirstOrDefault();
        if (signed(device?.Udid) is { } found)
        {
            return found;
        }

        if (device is not { Connected: true })
        {
            throw new IOException(device is null
                ? "no iPhone or iPad is known to this Mac to sign the app for: plug one in by USB, unlock it and trust this Mac, then build again"
                : $"there is no development profile for {identifier} on {device.Name}, and Xcode makes one only with it plugged in: plug it in by USB and unlock it, then build again");
        }

        // No certificate is no reason to stop: Xcode's automatic signing makes the team's where
        // this Mac has none, with the intermediate certificates Apple issues it under, which a
        // certificate made on another Mac and brought here lacks.
        if (make(device) is { } failed)
        {
            throw new IOException($"Xcode could not sign for {identifier} on {device.Name}: {failed}. Your Apple Account is signed in under Xcode > Settings > Accounts");
        }

        return signed(device.Udid)
            ?? throw new IOException($"Xcode built for {device.Name}, but this Mac has no Apple Development certificate of the team {team} with a development profile for {identifier} after it: make the certificate in Xcode > Settings > Accounts, the team's Manage Certificates, + and Apple Development");
    }

    /// <summary>The team's identity and the profile it signs for <paramref name="udid"/>, any device's for null; null where this Mac has either not.</summary>
    private static IOSSigned? Signed(string team, string identifier, string? udid)
    {
        IReadOnlyList<SigningIdentity> identities = Identities(team);
        if (identities.Count == 0)
        {
            return null;
        }

        ProvisioningProfile? profile = Chosen(Profiles(), team, identifier, udid, identities, DateTime.UtcNow);
        SigningIdentity? by = profile is null ? null : identities.FirstOrDefault(identity => profile.Certificates.Contains(identity.Sha1, StringComparer.OrdinalIgnoreCase));
        return profile is null || by is null ? null : new IOSSigned(by, profile, udid ?? string.Empty);
    }

    /// <summary>
    /// The profile an app <paramref name="identifier"/> of <paramref name="team"/> is signed for to run
    /// on <paramref name="udid"/>, or on any device where it is null, signed by one of
    /// <paramref name="identities"/>, among <paramref name="profiles"/>; null for none. See the remarks.
    /// </summary>
    public static ProvisioningProfile? Chosen(IEnumerable<ProvisioningProfile> profiles, string team, string identifier, string? udid, IReadOnlyList<SigningIdentity> identities, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(identities);
        return profiles
            .Where(profile => profile.Team == team && profile.Lets(identifier) && profile.Expires > now)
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
    /// own, the team, and the debugger's leave to attach, as the profile grants them.
    /// </summary>
    public static string Entitlements(ProvisioningProfile profile, string identifier)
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

        // codesign reads entitlements with AMFI's own XML parser, which takes an empty element only
        // as <true/>, refusing the <true /> .NET writes; no text in them holds " />" unescaped.
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
            + "<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n"
            + new XElement("plist", new XAttribute("version", "1.0"), entitlements).ToString().Replace(" />", "/>", StringComparison.Ordinal) + "\n";
    }

    /// <summary>
    /// Has Xcode make a development profile for the app <paramref name="identifier"/> of
    /// <paramref name="team"/> on <paramref name="udid"/>: a project of an empty app written into
    /// <paramref name="folder"/>, built for the device with automatic signing; see the remarks.
    /// </summary>
    /// <returns>What went wrong, in Xcode's words; null where it built.</returns>
    public static string? MakeProfile(IOSTools tools, string folder, string team, string identifier, string udid, CancellationToken stop)
    {
        ArgumentNullException.ThrowIfNull(tools);
        Directory.CreateDirectory(Path.Combine(folder, "Stub.xcodeproj"));
        Directory.CreateDirectory(Path.Combine(folder, "Stub"));
        File.WriteAllText(Path.Combine(folder, "Stub", "main.m"), "int main(void) { return 0; }\n");
        File.WriteAllText(Path.Combine(folder, "Stub.xcodeproj", "project.pbxproj"), StubProject(team, identifier));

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

    /// <summary>The <c>project.pbxproj</c> of an empty app <paramref name="identifier"/> of <paramref name="team"/>, signed automatically: one target, one source, iOS 18.</summary>
    internal static string StubProject(string team, string identifier)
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
            .AppendLine($"\t\t{Id(13)} = {{isa = XCBuildConfiguration; buildSettings = {{CODE_SIGN_STYLE = Automatic; DEVELOPMENT_TEAM = {team}; GENERATE_INFOPLIST_FILE = YES; INFOPLIST_KEY_UILaunchScreen_Generation = YES; PRODUCT_BUNDLE_IDENTIFIER = {quoted}; PRODUCT_NAME = Stub; TARGETED_DEVICE_FAMILY = \"1,2\"; }}; name = Debug; }};")
            .AppendLine($"\t\t{Id(7)} = {{isa = XCConfigurationList; buildConfigurations = ({Id(13)}); defaultConfigurationIsVisible = 0; defaultConfigurationName = Debug; }};")
            .AppendLine($"\t\t{Id(11)} = {{isa = XCConfigurationList; buildConfigurations = ({Id(12)}); defaultConfigurationIsVisible = 0; defaultConfigurationName = Debug; }};")
            .AppendLine("\t};")
            .AppendLine($"\trootObject = {Id(9)};")
            .AppendLine("}")
            .ToString();
    }

    /// <summary>Runs a tool to its end, both its outputs read, with <c>DEVELOPER_DIR</c> naming Xcode where <paramref name="developer"/> says.</summary>
    /// <exception cref="IOException">It could not be started.</exception>
    internal static (int ExitCode, string Output, string Errors) Run(string tool, string[] arguments, string? developer = null, CancellationToken stop = default)
    {
        var start = new ProcessStartInfo(tool)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        if (developer is not null)
        {
            start.Environment["DEVELOPER_DIR"] = developer;
        }

        try
        {
            using Process process = Process.Start(start) ?? throw new IOException($"{tool} could not be started");
            using CancellationTokenRegistration stopping = stop.Register(() =>
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (Exception gone) when (gone is InvalidOperationException or Win32Exception)
                {
                    // It ended on its own.
                }
            });
            Task<string> errors = process.StandardError.ReadToEndAsync(CancellationToken.None);
            string output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return (process.ExitCode, output, errors.Result);
        }
        catch (Win32Exception missing)
        {
            throw new IOException($"{tool} could not be started: {missing.Message}", missing);
        }
    }
}
