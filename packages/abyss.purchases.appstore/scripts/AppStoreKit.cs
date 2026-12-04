using Abyss.Core;
using Abyss.Purchases;
using Abyss.Purchases.AppStore;

// Built after Purchases' plugin, which the package needs, so the service is there to add the store to.
[assembly: AbyssPlugin<AppStorePlugin>]

namespace Abyss.Purchases.AppStore;

/// <summary>
/// The App Store as a store of Purchases: added as the game's plugins build, and picked where the game
/// runs on an iPhone or an iPad. In the editor the Test Store sells.
/// </summary>
public sealed class AppStorePlugin : IPlugin
{
    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        var store = new AppStoreStore(new StoreKitInSwift(), OperatingSystem.IsIOS());
        AppStoreKit.Store = store;
        schedule.World.Services.Get<Purchases>().AddStore(store);
    }
}

/// <summary>
/// The package's Swift, <c>ios/swift/AppStoreKit.swift</c>, which reaches StoreKit 2: each call
/// answered with JSON, read as the records of <c>AppStoreData.cs</c>.
/// </summary>
internal static partial class AppStoreKit
{
    /// <summary>The store transactions StoreKit tells of later go to: the one the game plays with.</summary>
    internal static AppStoreStore? Store { get; set; }

    [SwiftImport]
    internal static partial Task<AppStoreTransactions> Connect();

    [SwiftImport]
    internal static partial Task<AppStoreProducts> Products(List<string> ids);

    [SwiftImport]
    internal static partial Task<AppStoreBuying> Buy(string id, string? account);

    [SwiftImport]
    internal static partial Task<AppStoreFinished> Finish(string id);

    [SwiftImport]
    internal static partial Task<AppStoreTransactions> Owned();

    [SwiftImport]
    internal static partial Task<AppStoreTransactions> Restore();

    /// <summary>A transaction StoreKit told of outside a purchase the game started, which Swift calls from its thread; run at the next frame.</summary>
    [SwiftExport]
    internal static void Updated(AppStoreTransaction update) => Store?.Updated(update);
}

/// <summary>StoreKit 2 through the package's Swift.</summary>
internal sealed class StoreKitInSwift : IStoreKit
{
    /// <inheritdoc/>
    public Task<AppStoreTransactions> Connect() => AppStoreKit.Connect();

    /// <inheritdoc/>
    public Task<AppStoreProducts> Products(List<string> ids) => AppStoreKit.Products(ids);

    /// <inheritdoc/>
    public Task<AppStoreBuying> Buy(string id, string? account) => AppStoreKit.Buy(id, account);

    /// <inheritdoc/>
    public Task<AppStoreFinished> Finish(string id) => AppStoreKit.Finish(id);

    /// <inheritdoc/>
    public Task<AppStoreTransactions> Owned() => AppStoreKit.Owned();

    /// <inheritdoc/>
    public Task<AppStoreTransactions> Restore() => AppStoreKit.Restore();
}
