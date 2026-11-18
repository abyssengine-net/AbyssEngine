using Abyss.Core;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// A prefab the open scene's instances were built of that can no longer be read is said in Logs: once,
/// and again only once what is wrong with it changes, or after it was read again and broke again.
/// </summary>
public sealed class UnreadPrefabTests
{
    /// <summary>Each unread prefab is said the first time, not the second, again when its reason changes, and again once it broke anew.</summary>
    [Fact]
    public void AnUnreadPrefabIsSaidOnceUntilWhatIsWrongChanges()
    {
        var said = new Dictionary<AssetGuid, string>();
        var lamp = new AssetGuid(Guid.NewGuid());
        var chair = new AssetGuid(Guid.NewGuid());

        List<string> first = Scene.Newly(said, [(lamp, "'prefabs/lamp.prefab' could not be read: bad")]);
        Assert.Equal(["instances of a prefab keep what they were built of: 'prefabs/lamp.prefab' could not be read: bad"], first);
        Assert.Empty(Scene.Newly(said, [(lamp, "'prefabs/lamp.prefab' could not be read: bad")]));

        List<string> both = Scene.Newly(said, [(lamp, "'prefabs/lamp.prefab' could not be read: worse"), (chair, "'prefabs/chair.prefab' could not be read: bad")]);
        Assert.Equal(2, both.Count);
        Assert.Contains("worse", both[0], StringComparison.Ordinal);

        // Read again, then broken the same way: said again.
        Assert.Empty(Scene.Newly(said, []));
        Assert.Single(Scene.Newly(said, [(lamp, "'prefabs/lamp.prefab' could not be read: worse")]));
    }
}
