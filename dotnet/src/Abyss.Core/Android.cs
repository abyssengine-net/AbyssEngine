namespace Abyss.Core;

/// <summary>A game on Android, as the engine needs to know it.</summary>
/// <remarks>
/// <b>Its C# is compiled for Linux with Android's C library</b>, bionic (the runtime
/// <c>linux-bionic-arm64</c>), as NativeAOT builds for Android: <see cref="OperatingSystem.IsAndroid"/>
/// says so where .NET knows it, and the runtime's name where it does not.
/// </remarks>
internal static class Android
{
    /// <summary>Whether this is a game on Android.</summary>
    public static bool IsHost { get; } = OperatingSystem.IsAndroid()
        || System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier.Contains("bionic", StringComparison.Ordinal);
}
