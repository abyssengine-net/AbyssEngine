using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The online project's store numbers as Player shows them: each app's latest build's number for a store, the website's,
/// kept known while Player shows a store's tab and set as a number typed there is saved. Nothing where the game has no
/// online project, nobody is signed in, or the website keeps no numbers for the account.
/// </summary>
/// <param name="account">The account signed in, whose token asks; read each time.</param>
/// <param name="project">The game's online project; null for none.</param>
public sealed class StoreNumbersViewModel(Func<AccountViewModel> account, Func<Guid?> project)
{
    private readonly ConcurrentQueue<Action> _landed = new();

    private readonly Stopwatch _sinceAsked = new();

    private Dictionary<(BuildStore Store, string App), int> _last = [];

    private Guid? _of;

    private bool _asking;

    /// <summary>How many numbers have been set from here: a list asked for before the latest is not taken.</summary>
    private int _changes;

    /// <summary>How many numbers set are on their way to the website, while which it is not asked: it would say the old.</summary>
    private int _setting;

    /// <summary>How long the numbers are taken as known before the website is asked again: a build elsewhere moves them.</summary>
    public TimeSpan AskEvery { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>What went wrong the last time the website was asked or told, for Player to say; null for nothing.</summary>
    public string? Problem { get; private set; }

    /// <summary>The website that keeps them, by its host: <c>abyssengine.net</c>.</summary>
    public string Host => account().Site.Address.Host;

    /// <summary>Keeps the numbers known while a store's tab is shown: the website asked where it was not lately.</summary>
    public void Watch()
    {
        if (project() is not { } online || account().Token is not { } token)
        {
            _last = [];
            _of = null;
            return;
        }

        if (_of != online)
        {
            _last = [];
            _of = online;
            _sinceAsked.Reset();
        }

        if (_asking || _setting > 0 || (_sinceAsked.IsRunning && _sinceAsked.Elapsed < AskEvery))
        {
            return;
        }

        _asking = true;
        _sinceAsked.Restart();
        int changes = _changes;
        AbyssSite site = account().Site;
        _ = Task.Run(async () =>
        {
            try
            {
                IReadOnlyList<SiteStoreNumber> listed = await site.StoreNumbersAsync(online, token, CancellationToken.None).ConfigureAwait(false);
                Land(online, () =>
                {
                    if (changes == _changes)
                    {
                        _last = listed.ToDictionary(number => (number.Store, number.AppId), number => number.Last);
                        Problem = null;
                    }
                });
            }
            catch (SiteException failed)
            {
                // Refused as cloud builds are, the website keeps none for the account: nothing to say.
                Land(online, () =>
                {
                    _last = [];
                    Problem = failed.Status == HttpStatusCode.Forbidden ? null : failed.Message;
                });
            }
            finally
            {
                _landed.Enqueue(() => _asking = false);
            }
        });
    }

    /// <summary>The number the website gave the latest build of <paramref name="appId"/> for <paramref name="store"/>; null where it keeps none.</summary>
    public int? LastOf(BuildStore store, string? appId) =>
        appId is { Length: > 0 } && _last.TryGetValue((store, appId), out int last) ? last : null;

    /// <summary>
    /// Makes <paramref name="next"/> the number the next build of <paramref name="appId"/> for <paramref name="store"/>
    /// is made with: the website's last one below it, lower or higher than it was. Nothing where nobody keeps numbers;
    /// what the website refuses, a member's change, is said in <see cref="Problem"/>.
    /// </summary>
    public void SetNext(BuildStore store, string appId, int next)
    {
        ArgumentException.ThrowIfNullOrEmpty(appId);
        if (project() is not { } online || account().Token is not { } token)
        {
            return;
        }

        if (next < 2)
        {
            Problem = $"{Host} keeps the number of each build for the store, the next above it: type 2 or more";
            return;
        }

        AbyssSite site = account().Site;
        _last[(store, appId)] = next - 1;
        Problem = null;
        _changes++;
        _setting++;
        _ = Task.Run(async () =>
        {
            try
            {
                await site.SetStoreNumberAsync(online, store, appId, next - 1, token, CancellationToken.None).ConfigureAwait(false);
            }
            catch (SiteException failed)
            {
                // A member's refused: only the project's managers set its numbers. Asked again, the website's stand.
                Land(online, () => Problem = failed.Message);
            }

            _landed.Enqueue(() =>
            {
                _setting--;
                _sinceAsked.Reset();
            });
        });
    }

    /// <summary>Asks the website again at the next <see cref="Watch"/>: a build has taken a number.</summary>
    public void AskAgain() => _sinceAsked.Reset();

    /// <summary>Takes in what the website has said since the last time; on the interface thread.</summary>
    public void Pump()
    {
        while (_landed.TryDequeue(out Action? landed))
        {
            landed();
        }
    }

    /// <summary>Lands what the website said of <paramref name="asked"/>, unless the game has another online project by then, or none.</summary>
    private void Land(Guid asked, Action landed) => _landed.Enqueue(() =>
    {
        if (_of == asked)
        {
            landed();
        }
    });
}
