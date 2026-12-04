namespace Abyss.Core;

/// <summary>A game on Android, as the engine needs to know it.</summary>
internal static class Android
{
    /// <summary>Whether this is a game on Android: built for it, whose runtime .NET's Android's is (<c>android-arm64</c>).</summary>
    public static bool IsHost { get; } = OperatingSystem.IsAndroid();
}
