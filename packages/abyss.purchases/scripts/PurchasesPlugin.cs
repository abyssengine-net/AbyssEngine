using Abyss.Core;
using Abyss.Purchases;

// The package's C#, as plugins of every game that has it, built before the game's own.
[assembly: AbyssPlugin<PurchasesPlugin>]
[assembly: AbyssPlugin<TestStorePlugin>]

namespace Abyss.Purchases;

/// <summary>
/// Purchases as a plugin: the <see cref="Purchases"/> service, made each time the game plays from
/// Project Settings > Purchases, and its store picked as the game starts - the Test Store in the
/// editor, else the one a store's package added for where the game runs.
/// </summary>
/// <remarks>
/// It is built before the plugins of the packages that need it, a store's, and before the game's
/// own, so each finds the service as it builds: a store's package to add its store, the game to give
/// it what grants a purchase. Its <see cref="BeforeFirstScene"/> runs before theirs too, so the
/// store is picked by the time the game's own runs, and the game can ask Purchases from there.
/// </remarks>
public sealed class PurchasesPlugin : IPlugin
{
    private Purchases? _purchases;

    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        World world = schedule.World;

        PurchasesSettings settings = world.Settings<PurchasesSettings>();
        var purchases = new Purchases(Purchases.CatalogOf(settings), PurchaseLedger.In(world.Preferences), Purchases.GivesOf(settings));
        if (world.Services.TryGet(out Purchases? _))
        {
            world.Services.Remove<Purchases>();
        }

        world.Services.Add(purchases);
        _purchases = purchases;
    }

    /// <summary>
    /// Picks the store, once every plugin has built and given the stores it has, and starts reaching
    /// it. The game's start doesn't wait for the store: a call the game makes meanwhile waits for it
    /// instead.
    /// </summary>
    /// <param name="start">The game starting.</param>
    public Task BeforeFirstScene(GameStart start)
    {
        ArgumentNullException.ThrowIfNull(start);
        if (_purchases is not { } purchases)
        {
            return Task.CompletedTask;
        }

        // Not a flow: flows start only once every plugin's BeforeFirstScene is over, the game's own
        // included, which would wait forever on a call it made to Purchases.
        World world = start.World;
        IPurchaseStore? test = world.Services.TryGet(out TestStore? store) ? store : null;
        _ = purchases.Start(purchases.Pick(world.Application.InEditor, test), start.Stopping);
        return Task.CompletedTask;
    }
}

/// <summary>
/// The editor's Test Store, which the game buys in as it plays there, and its window, Window >
/// Purchases > Test Store: what it asks of each purchase, and what it keeps.
/// </summary>
/// <remarks>
/// Built as the editor opens the game, and kept while it plays, so the store's purchases, kept in the
/// project's cache, outlive each Play.
/// </remarks>
[EditorOnly]
public sealed class TestStorePlugin : IPlugin
{
    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        World world = schedule.World;

        var store = new TestStore(
            () => FileIn(world),
            () => SettingsOf(world),
            () => world.ShowEditorWindow(typeof(TestStorePlugin), TestStore.WindowPath));
        if (world.Services.TryGet(out TestStore? _))
        {
            world.Services.Remove<TestStore>();
        }

        world.Services.Add(store);
        schedule.EditorWindow(TestStore.WindowPath, (ui, _) => TestStoreWindow.Draw(ui, store));
    }

    /// <summary>The store's file: in the cache of the project whose assets the world reads; none before one is open.</summary>
    private static string? FileIn(World world) =>
        world.SceneLoader.Database.Root is { Length: > 0 } assets
        && Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(assets))) is { Length: > 0 } project
            ? Path.Combine(project, ModelImporter.CacheFolder, TestStore.FileName)
            : null;

    private static PurchasesSettings? SettingsOf(World world)
    {
        try
        {
            return world.Settings<PurchasesSettings>();
        }
        catch (InvalidOperationException)
        {
            // Not registered yet, as the game's scripts load.
            return null;
        }
    }
}
