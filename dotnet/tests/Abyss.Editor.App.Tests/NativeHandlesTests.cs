namespace Abyss.Editor.App.Tests;

/// <summary>
/// A build's native libraries: each loaded once, and that one given every time it is asked for
/// again, whatever a rebuild wrote where it was since; one that did not load is asked for again.
/// </summary>
public sealed class NativeHandlesTests
{
    [Fact]
    public void ALibraryIsLoadedOnceAndGivenAgain()
    {
        var natives = new NativeHandles();
        int loads = 0;
        Assert.Equal(11, natives.Of("game/bin/jolt.dll", () => { loads++; return 11; }));
        Assert.Equal(11, natives.Of("GAME/bin/jolt.dll", () => { loads++; return 22; }));
        Assert.Equal(1, loads);

        Assert.Equal(0, natives.Of("game/bin/box2d.dll", () => 0));
        Assert.Equal(33, natives.Of("game/bin/box2d.dll", () => 33));
        Assert.Equal(33, natives.Of("game/bin/box2d.dll", () => 44));
    }
}
