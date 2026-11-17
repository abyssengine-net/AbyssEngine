using Abyss.Core;

namespace Abyss.Core.Tests;

/// <summary>
/// The platform's trash, as far as it can be tested without putting anything in it.
/// </summary>
/// <remarks>
/// <b>What goes in is tested in the engine</b>, which can find it in the platform's trash and take
/// it back out (<c>abyss_core::recycle</c> and <c>abyss_trash_put</c>'s tests). From here a test
/// would leave what it put in the person's Recycle Bin, so these are the refusals, which put
/// nothing anywhere.
/// </remarks>
public sealed class TrashTests
{
    /// <summary>Nothing there is refused as an I/O error saying so, and so is a path that is not whole.</summary>
    [Fact]
    public void WhatIsNotThereIsRefused()
    {
        string missing = Path.Combine(Path.GetTempPath(), $"abyss-trash-{Guid.NewGuid():N}.png");

        IOException gone = Assert.Throws<IOException>(() => Trash.Put(missing));
        Assert.Contains("is not there", gone.Message, StringComparison.Ordinal);

        IOException relative = Assert.Throws<IOException>(() => Trash.Put("rock.png"));
        Assert.Contains("not a whole path", relative.Message, StringComparison.Ordinal);

        Assert.Throws<ArgumentException>(() => Trash.Put(string.Empty));
    }

    /// <summary>The trash is called what the platform's file manager calls it.</summary>
    [Fact]
    public void TheTrashIsCalledWhatThePlatformCallsIt() =>
        Assert.Equal(OperatingSystem.IsWindows() ? "Recycle Bin" : "Trash", Trash.Name);
}
