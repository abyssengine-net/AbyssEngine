using System.Collections.Concurrent;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// An Android app's release key: its passwords typed, remembered on this computer or given a build
/// server in its environment, which comes first; the key a build is signed with, or why none can be;
/// and a keystore made and opened by Java's keytool, where this computer has Java.
/// </summary>
public sealed class AndroidSigningTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-signing-{Guid.NewGuid():N}");
    private readonly MemoryStore _secrets = new();
    private readonly Dictionary<string, string> _environment = [];

    public AndroidSigningTests()
    {
        Directory.CreateDirectory(Path.Combine(_game, "keys"));
    }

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

    private AndroidSigning Signing() => new(() => _secrets, name => _environment.GetValueOrDefault(name));

    /// <summary>
    /// A password typed is held, and remembered on this computer only where Remember is ticked; one
    /// remembered is found by another editor; untick Remember and it is forgotten there and still
    /// held; and the environment's comes before both.
    /// </summary>
    [Fact]
    public void APasswordIsHeldRememberedAndGivenByTheEnvironmentFirst()
    {
        string keystore = Path.Combine(_game, "keys", "orbit.keystore");
        AndroidSigning signing = Signing();
        Assert.Null(signing.StorePassword(keystore));

        Assert.Null(signing.SetStorePassword(keystore, "hunter22", remember: false));
        Assert.Equal("hunter22", signing.StorePassword(keystore));
        Assert.False(signing.StoreRemembered(keystore));
        Assert.Null(Signing().StorePassword(keystore));

        Assert.Null(signing.RememberStorePassword(keystore, remember: true));
        Assert.True(signing.StoreRemembered(keystore));
        Assert.Equal("hunter22", Signing().StorePassword(keystore));
        Assert.Equal("hunter22", _secrets.Read(AndroidSigning.StoreSecret(keystore)));

        signing.RememberStorePassword(keystore, remember: false);
        Assert.False(signing.StoreRemembered(keystore));
        Assert.Equal("hunter22", signing.StorePassword(keystore));

        _environment[AndroidSigning.KeystorePasswordVariable] = "from-ci";
        Assert.True(signing.StorePasswordGiven);
        Assert.Equal("from-ci", signing.StorePassword(keystore));

        signing.SetKeyPassword(keystore, "orbit", "key-pass", remember: true);
        Assert.True(signing.KeyRemembered(keystore, "orbit"));
        Assert.Equal("key-pass", Signing().KeyPassword(keystore, "orbit"));
    }

    /// <summary>
    /// The store of secrets is read once for each password, however often Build Settings asks, as it does
    /// every frame it is shown; remembering or forgetting one is known without reading it again.
    /// </summary>
    [Fact]
    public void TheStoreOfSecretsIsReadOncePerPassword()
    {
        string keystore = Path.Combine(_game, "keys", "orbit.keystore");
        _secrets.Write(AndroidSigning.StoreSecret(keystore), "hunter22");
        AndroidSigning signing = Signing();
        for (int frame = 0; frame < 5; frame++)
        {
            Assert.Equal("hunter22", signing.StorePassword(keystore));
            Assert.True(signing.StoreRemembered(keystore));
            Assert.False(signing.KeyRemembered(keystore, "orbit"));
            Assert.Null(signing.KeyPassword(keystore, "orbit"));
        }

        Assert.Equal(2, _secrets.Reads);
        signing.RememberStorePassword(keystore, remember: false);
        signing.SetKeyPassword(keystore, "orbit", "key-pass", remember: true);
        Assert.False(signing.StoreRemembered(keystore));
        Assert.True(signing.KeyRemembered(keystore, "orbit"));
        Assert.Equal(("hunter22", "key-pass"), (signing.StorePassword(keystore), signing.KeyPassword(keystore, "orbit")));
        Assert.Equal(2, _secrets.Reads);
    }

    /// <summary>
    /// A build is signed with this computer's debug key until its Build Profile's release key is switched on;
    /// then with the keystore the profile names under the game's folder, its alias and password, the
    /// key's password the keystore's unless it has its own; the environment's keystore and alias
    /// come first; and a keystore not there, no alias, or no password is why none can be.
    /// </summary>
    [Fact]
    public void TheKeyABuildIsSignedWithIsItsProfilesOrTheEnvironments()
    {
        string keystore = Path.Combine(_game, "keys", "orbit.keystore");
        File.WriteAllText(keystore, "a keystore");
        AndroidSigning signing = Signing();
        var profile = new BuildProfile("android", "Google Play", "Android") { AndroidKeystore = "keys/orbit.keystore", AndroidKeyAlias = "orbit" };

        Assert.Null(signing.KeyFor(_game, profile, out string? problem));
        Assert.Null(problem);

        profile.AndroidReleaseKey = true;
        Assert.Null(signing.KeyFor(_game, profile, out problem));
        Assert.StartsWith("the password of ", problem, StringComparison.Ordinal);

        signing.SetStorePassword(keystore, "hunter22", remember: false);
        Assert.Equal(new AndroidKey(keystore, "orbit", "hunter22", "hunter22"), signing.KeyFor(_game, profile, out problem));
        Assert.Null(problem);
        Assert.Equal($"orbit in {keystore}", signing.KeyFor(_game, profile, out _)!.ToString());

        signing.SetKeyPassword(keystore, "orbit", "its-own", remember: false);
        Assert.Equal("its-own", signing.KeyFor(_game, profile, out _)?.KeyPassword);

        profile.AndroidKeyAlias = null;
        Assert.Null(signing.KeyFor(_game, profile, out problem));
        Assert.StartsWith("no key of ", problem, StringComparison.Ordinal);

        profile.AndroidKeystore = "keys/missing.keystore";
        Assert.Null(signing.KeyFor(_game, profile, out problem));
        Assert.EndsWith("missing.keystore is not there", problem, StringComparison.Ordinal);

        profile.AndroidKeystore = null;
        Assert.Null(signing.KeyFor(_game, profile, out problem));
        Assert.StartsWith("the release key is switched on and no keystore is chosen", problem, StringComparison.Ordinal);

        // A build server's: its keystore and alias, whatever the profile says, its release key off too.
        profile.AndroidReleaseKey = false;
        _environment[AndroidSigning.KeystoreVariable] = keystore;
        _environment[AndroidSigning.KeyAliasVariable] = "server";
        _environment[AndroidSigning.KeystorePasswordVariable] = "from-ci";
        Assert.Equal(new AndroidKey(keystore, "server", "from-ci", "from-ci"), signing.KeyFor(_game, profile, out problem));
    }

    /// <summary>A keystore under the game's folder is named by its path there, and one elsewhere whole.</summary>
    [Fact]
    public void AKeystoreIsNamedUnderTheGamesFolder()
    {
        Assert.Equal("keys/orbit.keystore", AndroidSigning.NameFor(_game, Path.Combine(_game, "keys", "orbit.keystore")));
        string elsewhere = Path.Combine(Path.GetTempPath(), "elsewhere.keystore");
        Assert.Equal(elsewhere, AndroidSigning.NameFor(_game, elsewhere));
        Assert.Equal(Path.Combine(_game, "keys", "orbit.keystore"), AndroidSigning.PathOf(_game, "keys/orbit.keystore"));
    }

    /// <summary>
    /// Java's keytool makes a keystore with one key in it and lists that key with its password; a
    /// wrong password is said, a keystore is never made over another, and a short password is refused.
    /// Where this computer has no Java, which Android Studio installs, there is nothing to run.
    /// </summary>
    [Fact]
    public void KeytoolMakesAKeystoreAndListsItsKey()
    {
        if (AndroidBuildSupport.Find(out _)?.JavaHome is not { } java)
        {
            return;
        }

        string keystore = Path.Combine(_game, "keys", "made.keystore");
        Assert.Equal("a keystore's password is six characters or more", AndroidSigning.MakeKeystore(java, keystore, "orbit", "short", "Null, Software"));
        Assert.Null(AndroidSigning.MakeKeystore(java, keystore, "orbit", "hunter22", "Null, Software"));
        Assert.True(File.Exists(keystore));

        Assert.Equal(["orbit"], AndroidSigning.Aliases(java, keystore, "hunter22", out string? problem));
        Assert.Null(problem);

        Assert.Empty(AndroidSigning.Aliases(java, keystore, "wrong-one", out problem));
        Assert.StartsWith($"{keystore} could not be opened with its password", problem, StringComparison.Ordinal);

        string? again = AndroidSigning.MakeKeystore(java, keystore, "other", "hunter22", "Null Software");
        Assert.StartsWith($"{keystore} is there already", again, StringComparison.Ordinal);
    }

    private sealed class MemoryStore : ISecretStore
    {
        private readonly ConcurrentDictionary<string, string> _kept = new();

        public int Reads { get; private set; }

        public string? Read(string name)
        {
            Reads++;
            return _kept.GetValueOrDefault(name);
        }

        public void Write(string name, string secret) => _kept[name] = secret;

        public void Delete(string name) => _kept.TryRemove(name, out _);
    }
}
