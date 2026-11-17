using System.Collections.Concurrent;
using System.Net.Sockets;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>Where the computer is with the website.</summary>
public enum AccountState
{
    /// <summary>Not yet known: the secret store is not read yet.</summary>
    Unknown,

    /// <summary>No sign-in is kept on the computer.</summary>
    SignedOut,

    /// <summary>The website's page is open in the browser, and the editor waits for it to send the browser back.</summary>
    SigningIn,

    /// <summary>A sign-in is kept, and the website took it when last asked, or has not been asked yet.</summary>
    SignedIn,
}

/// <summary>
/// The editor signed in to the Abyss Engine website, from the bar across the top: Sign In opens the website's page in
/// the browser, where the user says yes, and the access token it gives the computer is kept in the platform's secret
/// store, which the Hub and every editor version share.
/// </summary>
/// <remarks>
/// <para>
/// <b>One sign-in a computer</b>, under <see cref="AbyssSite.CredentialName"/>: signing in here signs the Hub and
/// every other editor version in, and signing out signs them all out. The token is the website's, named after the
/// computer, and it is revoked when the editor signs out, as on the website's Access tokens page.
/// </para>
/// <para>
/// <b>Read when the editor starts and when the menu opens</b>: another editor or the Hub may have signed in or out
/// meanwhile, and what the store holds is the answer. The website is then asked whom the sign-in is for; a computer
/// that cannot reach it stays signed in, unverified, and one whose sign-in the website no longer takes — revoked on
/// the website, expired — is signed out.
/// </para>
/// <para>
/// Interface thread, but for the website and the browser; what they say reaches the interface at <see cref="Pump"/>.
/// </para>
/// </remarks>
public sealed class AccountViewModel : ObservableObject
{
    private const string Source = "account";

    /// <summary>How long the website's page is given before the sign-in is given up.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(10);

    private readonly AbyssSite _site;
    private readonly ISecretStore _store;
    private readonly string _device;
    private readonly ConcurrentQueue<Action> _landed = new();
    private CancellationTokenSource? _signingIn;
    private bool _cancelled;
    private AccountState _state;
    private string? _token;
    private string? _userName;
    private bool _unverified;
    private string? _problem;
    private long _asked;

    /// <param name="site">The website signed in to.</param>
    /// <param name="store">Where the computer's sign-in is kept.</param>
    /// <param name="device">The computer's name, as the website names its token: see <see cref="DeviceName"/>.</param>
    public AccountViewModel(AbyssSite site, ISecretStore store, string device)
    {
        ArgumentNullException.ThrowIfNull(site);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentException.ThrowIfNullOrEmpty(device);
        _site = site;
        _store = store;
        _device = device;
        SignIn = new RelayCommand(StartSigningIn, () => _state is AccountState.SignedOut);
        CancelSignIn = new RelayCommand(GiveUpSigningIn, () => _state is AccountState.SigningIn);
        SignOut = new RelayCommand(EndSignIn, () => _state is AccountState.SignedIn);
    }

    /// <summary>Raised with the website's page to open in the browser, where the user says yes.</summary>
    public event Action<Uri>? BrowserRequested;

    /// <summary>Raised with something worth telling, for the status bar: signed in, canceled, why not.</summary>
    public event Action<string>? Said;

    /// <summary>Opens the website's page in the browser and waits for it; see <see cref="BrowserRequested"/>.</summary>
    public RelayCommand SignIn { get; }

    /// <summary>Gives up waiting for the website's page.</summary>
    public RelayCommand CancelSignIn { get; }

    /// <summary>Forgets the computer's sign-in, and revokes it on the website.</summary>
    public RelayCommand SignOut { get; }

    /// <summary>The website signed in to.</summary>
    public AbyssSite Site => _site;

    /// <summary>Where the computer is with the website.</summary>
    public AccountState State => _state;

    /// <summary>The account's user name, once the website said it; null signed out, and while it has not.</summary>
    public string? UserName => _userName;

    /// <summary>Whether the website has not said yet whom the sign-in is for: it could not be reached, or has not answered.</summary>
    public bool Unverified => _unverified;

    /// <summary>Why the last sign-in did not work, or the store could not be read; null when nothing went wrong.</summary>
    public string? Problem => _problem;

    /// <summary>The access token of the computer, to ask the website with, while signed in.</summary>
    public string? Token => _state is AccountState.SignedIn ? _token : null;

    /// <summary>
    /// The computer's name as the website takes it: letters of any script, digits, spaces, dots, dashes, underscores
    /// and apostrophes, beginning with a letter or digit, 40 characters at most; anything else a dash.
    /// </summary>
    public static string DeviceName(string machine)
    {
        var name = new System.Text.StringBuilder(machine.Length);
        foreach (char c in machine.Trim())
        {
            name.Append(char.IsLetterOrDigit(c) || c is ' ' or '.' or '_' or '\'' or '’' or '-' ? c : '-');
        }

        string kept = name.ToString().TrimStart(' ', '.', '_', '\'', '’', '-');
        kept = kept.Length > 40 ? kept[..40] : kept;
        return kept.Length > 0 ? kept : "Computer";
    }

    /// <summary>Reads the computer's sign-in, if one is kept, and asks the website whom it is for.</summary>
    public void Begin() => Read(quietly: false);

    /// <summary>
    /// Reads the store again, as the account menu opens: another editor or the Hub may have signed in or out since. A
    /// sign-in the editor waits for, or the one it holds still, is left as it is.
    /// </summary>
    public void Recheck()
    {
        if (_state is AccountState.SigningIn or AccountState.Unknown)
        {
            return;
        }

        string? kept;
        try
        {
            kept = _store.Read(_site.CredentialName);
        }
        catch (SecretStoreException)
        {
            return;
        }

        if (kept != _token)
        {
            Read(quietly: true);
        }
    }

    /// <summary>Opens a page of the website in the browser: My Assets, the account, its access tokens.</summary>
    public void OpenPage(string path) => BrowserRequested?.Invoke(_site.Page(path));

    /// <summary>Takes in what the website and the browser said since the last frame.</summary>
    public void Pump()
    {
        while (_landed.TryDequeue(out Action? landed))
        {
            landed();
        }
    }

    private void Read(bool quietly)
    {
        string? kept;
        try
        {
            kept = _store.Read(_site.CredentialName);
        }
        catch (SecretStoreException unread)
        {
            Log.Write(LogSeverity.Warning, Source, unread.Message);
            Become(AccountState.SignedOut, null, null, unverified: false, unread.Message);
            return;
        }

        if (kept is null)
        {
            Become(AccountState.SignedOut, null, null, unverified: false, null);
            return;
        }

        Become(AccountState.SignedIn, kept, null, unverified: true, null);
        Verify(kept, quietly);
    }

    /// <summary>Asks the website whom a kept token is for, in the background.</summary>
    private void Verify(string token, bool quietly)
    {
        long asked = Interlocked.Increment(ref _asked);
        _ = Task.Run(async () =>
        {
            try
            {
                SignedInAs? who = await _site.WhoAsync(token, CancellationToken.None).ConfigureAwait(false);
                Land(() =>
                {
                    if (asked != _asked || _token != token)
                    {
                        return;
                    }

                    if (who is not null)
                    {
                        Become(AccountState.SignedIn, token, who.UserName, unverified: false, null);
                        return;
                    }

                    // Revoked on the website, or expired: what the store keeps no longer signs anyone in.
                    Forget();
                    Become(AccountState.SignedOut, null, null, unverified: false, null);
                    Tell("The sign-in on this computer has ended: sign in again.", quietly);
                });
            }
            catch (SiteException unanswered)
            {
                // Offline, say: the sign-in is kept, and the name waits for the next time.
                Log.Write(LogSeverity.Info, Source, $"whom the sign-in is for is not known yet: {unanswered.Message}");
            }
        });
    }

    private void StartSigningIn()
    {
        // Another editor or the Hub may have signed the computer in since: then that is the sign-in.
        Recheck();
        if (_state is not AccountState.SignedOut)
        {
            return;
        }

        LoopbackSignIn signIn;
        try
        {
            signIn = LoopbackSignIn.Start();
        }
        catch (SocketException refused)
        {
            Fail($"Signing in needs a port on this computer to be told at, and none could be listened on: {refused.Message}");
            return;
        }

        var giveUp = new CancellationTokenSource(Patience);
        _signingIn = giveUp;
        _cancelled = false;
        Become(AccountState.SigningIn, null, null, unverified: false, null);
        BrowserRequested?.Invoke(_site.AuthorizeAddress(signIn.RedirectUri, signIn.Challenge, signIn.State, _device));

        _ = Task.Run(async () =>
        {
            try
            {
                string code = await signIn.CodeAsync(giveUp.Token).ConfigureAwait(false);
                SiteToken made = await _site.ExchangeAsync(code, signIn.Verifier, signIn.RedirectUri, giveUp.Token).ConfigureAwait(false);
                _store.Write(_site.CredentialName, made.Token);
                Land(() =>
                {
                    Become(AccountState.SignedIn, made.Token, made.UserName, unverified: false, null);
                    Tell($"Signed in as {made.UserName}.", quietly: false);
                });
            }
            catch (SignInRefusedException refused)
            {
                Land(() =>
                {
                    Become(AccountState.SignedOut, null, null, unverified: false, null);
                    Tell(refused.Message, quietly: false);
                });
            }
            catch (OperationCanceledException)
            {
                Land(() =>
                {
                    Become(AccountState.SignedOut, null, null, unverified: false, null);
                    Tell(_cancelled ? "Signing in was cancelled." : "Signing in took too long and was given up: sign in again.", quietly: false);
                });
            }
            catch (Exception failed) when (failed is SiteException or SecretStoreException)
            {
                Land(() => Fail($"Signing in did not work: {failed.Message}"));
            }
            finally
            {
                signIn.Dispose();
                Land(() =>
                {
                    if (_signingIn == giveUp)
                    {
                        _signingIn = null;
                    }

                    giveUp.Dispose();
                });
            }
        });
    }

    private void GiveUpSigningIn()
    {
        if (_signingIn is { } signingIn)
        {
            _cancelled = true;
            signingIn.Cancel();
        }
    }

    private void EndSignIn()
    {
        if (_state is not AccountState.SignedIn || _token is not { } token)
        {
            return;
        }

        // Forgotten here first, so a website that cannot be reached still leaves the computer signed out.
        try
        {
            Forget();
        }
        catch (SecretStoreException unwritten)
        {
            Fail(unwritten.Message);
            return;
        }

        Become(AccountState.SignedOut, null, null, unverified: false, null);
        Tell("Signed out.", quietly: false);
        _ = Task.Run(async () =>
        {
            try
            {
                await _site.SignOutAsync(token, CancellationToken.None).ConfigureAwait(false);
            }
            catch (SiteException unrevoked)
            {
                Log.Write(LogSeverity.Warning, Source, $"signed out on this computer; the website has the sign-in still, until it is revoked on its Access tokens page: {unrevoked.Message}");
            }
        });
    }

    private void Forget() => _store.Delete(_site.CredentialName);

    private void Fail(string problem)
    {
        Log.Write(LogSeverity.Warning, Source, problem);
        Become(AccountState.SignedOut, null, null, unverified: false, problem);
        Said?.Invoke(problem);
    }

    private void Tell(string what, bool quietly)
    {
        Log.Write(LogSeverity.Info, Source, what);
        if (!quietly)
        {
            Said?.Invoke(what);
        }
    }

    private void Land(Action landed) => _landed.Enqueue(landed);

    private void Become(AccountState state, string? token, string? userName, bool unverified, string? problem)
    {
        _token = token;
        Set(ref _userName, userName, nameof(UserName));
        Set(ref _unverified, unverified, nameof(Unverified));
        Set(ref _problem, problem, nameof(Problem));
        if (Set(ref _state, state, nameof(State)))
        {
            SignIn.Revalidate();
            CancelSignIn.Revalidate();
            SignOut.Revalidate();
        }
    }
}
