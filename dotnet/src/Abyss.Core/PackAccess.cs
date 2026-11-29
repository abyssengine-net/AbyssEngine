namespace Abyss.Core;

/// <summary>A pack a game attached with <see cref="PackAccess.Attach"/>, by its whole path: what takes it away again.</summary>
/// <param name="Path">The pack, its whole path.</param>
public readonly record struct PackId(string Path);

/// <summary>
/// A game's packs as its own code manages them: an add-on its build made separately, or a pack it
/// received after shipping, attached over the others and detached again. Reached from a flow or a
/// plugin's hooks through <see cref="GameCode.Packs"/>, between frames.
/// </summary>
/// <remarks>
/// <para>
/// A built game mounts every pack beside it at startup, the main one first, plus every add-on it lists
/// that is on the computer (in <c>addons</c> beside it, where a store installs the player's purchases,
/// or in the player's own folder), so a game only attaches what it receives later. Once attached, a
/// pack's addresses and identities resolve like the others', and its catalog is read.
/// </para>
/// <para>
/// An add-on is a group built separately (<see cref="AddOns"/>): its pack does not ship with the game,
/// and the main pack lists it with its length and SHA-256, which a file is checked against
/// (<see cref="Check(AddOn, string)"/>). Loading something only an unattached add-on holds logs which
/// add-on it is.
/// </para>
/// <para>
/// A game with a content address downloads its add-ons (<see cref="AddOnSettings"/>): it reads the
/// list there at startup (<see cref="Checked"/>), which may name add-ons made after it shipped or
/// newer builds of them (<see cref="Updates"/>). <see cref="Download"/> fetches one into the player's
/// folder, resuming an interrupted download, checks it and attaches it, releasing an older build; and
/// <see cref="Remove"/> removes one. Downloads no list names any more are removed once the list has
/// been read.
/// </para>
/// <para>
/// After a pack is detached, what was loaded from it stays loaded; later loads look in the remaining
/// packs and the folders.
/// </para>
/// </remarks>
public readonly struct PackAccess
{
    private readonly World _world;

    internal PackAccess(World world) => _world = world;

    /// <summary>The packs attached, the first attached first, by their whole paths.</summary>
    public IReadOnlyList<string> Attached => [.. _world.Packs.Select(pack => pack.Path)];

    /// <summary>The add-ons the game's build made, in the order its groups are listed: packs that do not ship with it, which it attaches once it has them.</summary>
    public IReadOnlyList<AddOn> AddOns => _world.AddOns.AddOns;

    /// <summary>The folder a pack named by a relative path is looked for in: the main pack's, or the game's beside its assets.</summary>
    public string Folder =>
        _world.Packs.Count > 0 ? System.IO.Path.GetDirectoryName(_world.Packs[0].Path)!
        : _world.SceneLoader.Database.Root is { Length: > 0 } root ? System.IO.Path.GetDirectoryName(root)!
        : Environment.CurrentDirectory;

    /// <summary>Whether a build of an add-on is attached, as the game started or since.</summary>
    public bool IsAttached(AddOn addOn) => _world.IsAttached(addOn);

    /// <summary>
    /// Whether a file is the add-on its build made - as long, and of the same SHA-256 - read whole to
    /// say it: what a file downloaded or given is checked by before it is attached.
    /// </summary>
    /// <param name="addOn">The add-on, one of <see cref="AddOns"/>.</param>
    /// <param name="path">The file: relative to <see cref="Folder"/>, or whole.</param>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public bool Check(AddOn addOn, string path)
    {
        ArgumentNullException.ThrowIfNull(addOn);
        ArgumentException.ThrowIfNullOrEmpty(path);
        return AddOnList.Matches(addOn, System.IO.Path.GetFullPath(path, Folder));
    }

    /// <summary>
    /// The list at the content address, read in the background as the game starts, or by the last
    /// <see cref="CheckList"/>: true once the game goes by it, false where it could not be read - offline,
    /// another game's - or the game has no content address, and goes by the list it has.
    /// </summary>
    public Task<bool> Checked => _world.Downloads.Checked;

    /// <summary>The add-ons attached as another build than the list names: a newer one is there to <see cref="Download"/>.</summary>
    public IReadOnlyList<AddOn> Updates => _world.Downloads.Updates;

    /// <summary>Reads the list at the content address again, as <see cref="Checked"/> says; what a game's "look for new content" does.</summary>
    public Task<bool> CheckList() => _world.Downloads.Check();

    /// <summary>
    /// Downloads an add-on from the game's content address into the player's folder, or gives its
    /// download under way: going on from where an earlier one stopped, checked by its length and
    /// SHA-256, and attached in place of an older build of it. One attached as its list names it
    /// ends at once, and one in the player's folder as it names it is attached from there.
    /// </summary>
    /// <param name="addOn">The add-on, one of <see cref="AddOns"/> or <see cref="Updates"/>.</param>
    public AddOnDownload Download(AddOn addOn) => _world.Downloads.Download(addOn);

    /// <summary>
    /// Takes an add-on away: detached, and what the game downloaded of it deleted; one a store put
    /// beside the game is only detached. Says whether there was anything to take away.
    /// </summary>
    public bool Remove(AddOn addOn) => _world.Downloads.Remove(addOn);

    /// <summary>The bytes still to download of some add-ons, for "Download 34 MB?": none of one on the computer as its list names it, and less what an earlier download left of one.</summary>
    public long SizeToDownload(IEnumerable<AddOn> addOns) => _world.Downloads.SizeToDownload(addOns);

    /// <summary>The add-on not attached that holds what an address names, which loading it needs attached; null for none.</summary>
    public AddOn? AddOnOf(string address)
    {
        ArgumentException.ThrowIfNullOrEmpty(address);
        return _world.Unattached(AssetGuid.None, AssetDatabase.Source(address));
    }

    /// <summary>Attaches a pack over those attached, and gives what takes it away again: an add-on, or any pack of the game's.</summary>
    /// <param name="path">The pack: relative to <see cref="Folder"/>, or whole.</param>
    /// <exception cref="Abyss.Native.AbyssException">It is not a pack this build reads.</exception>
    /// <exception cref="InvalidOperationException">It is another game's pack, or no build of this game's made it.</exception>
    public PackId Attach(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        string whole = System.IO.Path.GetFullPath(path, Folder);
        if (_world.WhyNotAttached(whole) is { } why)
        {
            throw new InvalidOperationException($"{why}, so it is not attached.");
        }

        _world.MountPack(whole);
        return new PackId(whole);
    }

    /// <summary>Takes away a pack <see cref="Attach"/> attached, and says whether it was attached still.</summary>
    public bool Detach(PackId pack)
    {
        ArgumentException.ThrowIfNullOrEmpty(pack.Path);
        return _world.UnmountPack(pack.Path);
    }
}
