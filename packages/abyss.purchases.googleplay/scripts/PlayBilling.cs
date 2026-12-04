using Abyss.Core;
using Abyss.Purchases;
using Abyss.Purchases.GooglePlay;

// Built after Purchases' plugin, which the package needs, so the service is there to add the store to.
[assembly: AbyssPlugin<GooglePlayPlugin>]

namespace Abyss.Purchases.GooglePlay;

/// <summary>
/// Google Play as a store of Purchases: added as the game's plugins build, and picked where the game
/// runs on Android. In the editor the Test Store sells.
/// </summary>
public sealed class GooglePlayPlugin : IPlugin
{
    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        World world = schedule.World;
        var store = new GooglePlayStore(new PlayBillingInJava(), () => world.Settings<GooglePlaySettings>(), OperatingSystem.IsAndroid());
        PlayBilling.Store = store;
        world.Services.Get<Purchases>().AddStore(store);
    }
}

/// <summary>
/// The package's Java, <c>android/java/abyss/purchases/googleplay/PlayBilling.java</c>, which reaches
/// Google Play Billing: each call answered with JSON, read as the records of <c>PlayData.cs</c>.
/// </summary>
internal static partial class PlayBilling
{
    /// <summary>The store purchases Java tells of outside a purchase go to: the one the game plays with.</summary>
    internal static GooglePlayStore? Store { get; set; }

    [JavaImport]
    internal static partial Task<PlayResult> Connect();

    [JavaImport]
    internal static partial Task<PlayProducts> Products(PlayQuery query);

    [JavaImport]
    internal static partial Task<PlayPurchases> Buy(string id, string type, string? basePlan, string? offer, string? account);

    [JavaImport]
    internal static partial Task<PlayResult> Finish(string token, bool consume);

    [JavaImport]
    internal static partial Task<PlayPurchases> Owned();

    /// <summary>Purchases Google Play told of outside a purchase flow, which Java calls from its thread; run at the next frame.</summary>
    [JavaExport]
    internal static void Updated(PlayPurchases purchases) => Store?.Updated(purchases);
}

/// <summary>Google Play Billing through the package's Java.</summary>
internal sealed class PlayBillingInJava : IPlayBilling
{
    /// <inheritdoc/>
    public Task<PlayResult> Connect() => PlayBilling.Connect();

    /// <inheritdoc/>
    public Task<PlayProducts> Products(PlayQuery query) => PlayBilling.Products(query);

    /// <inheritdoc/>
    public Task<PlayPurchases> Buy(string id, string type, string? basePlan, string? offer, string? account) =>
        PlayBilling.Buy(id, type, basePlan, offer, account);

    /// <inheritdoc/>
    public Task<PlayResult> Finish(string token, bool consume) => PlayBilling.Finish(token, consume);

    /// <inheritdoc/>
    public Task<PlayPurchases> Owned() => PlayBilling.Owned();
}
