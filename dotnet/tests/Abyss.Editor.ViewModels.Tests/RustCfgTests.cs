namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A Rust target's conditions, as rustc prints them, and whether what Cargo wants for a target is
/// built for it: for every target, by its triple, or where its <c>cfg(...)</c> holds; one that cannot
/// be read taken as built.
/// </summary>
public sealed class RustCfgTests
{
    private static readonly RustCfg Windows = new("x86_64-pc-windows-msvc", """
        panic="unwind"
        target_arch="x86_64"
        target_env="msvc"
        target_family="windows"
        target_os="windows"
        target_pointer_width="64"
        target_vendor="pc"
        windows
        """);

    /// <summary>Each kind of predicate, and the triple, says what holds for Windows.</summary>
    [Fact]
    public void ConditionsHoldAsTheTargetSays()
    {
        Assert.True(Windows.Holds(null));
        Assert.True(Windows.Holds("x86_64-pc-windows-msvc"));
        Assert.False(Windows.Holds("aarch64-linux-android"));
        Assert.True(Windows.Holds("cfg(windows)"));
        Assert.False(Windows.Holds("cfg(unix)"));
        Assert.False(Windows.Holds("cfg(target_os = \"android\")"));
        Assert.True(Windows.Holds("cfg(target_os=\"windows\")"));
        Assert.True(Windows.Holds("cfg(not(target_os = \"android\"))"));
        Assert.False(Windows.Holds("cfg(any(target_os = \"android\", target_os = \"ios\"))"));
        Assert.True(Windows.Holds("cfg(all(windows, target_pointer_width = \"64\"))"));
        Assert.False(Windows.Holds("cfg(all(windows, target_arch = \"aarch64\"))"));
        Assert.True(Windows.Holds("cfg( any ( unix , windows , ) )"));
    }

    /// <summary>What cannot be read is taken as built, so no crate a game carries is left out of its notices.</summary>
    [Fact]
    public void WhatCannotBeReadIsBuilt()
    {
        Assert.True(Windows.Holds("cfg(target_os = \"android\""));
        Assert.True(Windows.Holds("cfg(maybe(unix))"));
        Assert.True(Windows.Holds("cfg(target_os = android)"));
        Assert.True(Windows.Holds("cfg(unix) trailing"));
    }

    /// <summary>rustc says what holds for a target it has not installed: Android's, from any desktop.</summary>
    [Fact]
    public void RustcSaysWhatHolds()
    {
        RustCfg android = RustCfg.Of("aarch64-linux-android", "rustc");
        Assert.Equal("aarch64-linux-android", android.Triple);
        Assert.True(android.Holds("cfg(target_os = \"android\")"));
        Assert.True(android.Holds("cfg(unix)"));
        Assert.False(android.Holds("cfg(windows)"));
        Assert.Throws<InvalidOperationException>(() => RustCfg.Of("no-such-target", "rustc"));
    }
}
