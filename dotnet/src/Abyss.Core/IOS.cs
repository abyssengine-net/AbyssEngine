namespace Abyss.Core;

/// <summary>A game on an iPhone or an iPad, as the engine needs to know it.</summary>
/// <remarks>
/// <b>Its C# is compiled for iOS</b> by NativeAOT, <c>ios-arm64</c> on a device and
/// <c>iossimulator-arm64</c> in the Simulator, both of which <see cref="OperatingSystem.IsIOS"/> says.
/// </remarks>
internal static class IOS
{
    /// <summary>Whether this is a game on iOS: an iPhone's, an iPad's or the Simulator's.</summary>
    public static bool IsHost { get; } = OperatingSystem.IsIOS();
}
