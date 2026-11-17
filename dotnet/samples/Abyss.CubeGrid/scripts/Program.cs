namespace Abyss.CubeGrid;

/// <summary>A grid of cubes that turn as the game plays.</summary>
/// <remarks>
/// <code>
/// dotnet run --project dotnet/samples/Abyss.CubeGrid                         // play it
/// Abyss.Editor.App --project dotnet/samples/Abyss.CubeGrid --scene scenes/grid.scene
/// </code>
/// </remarks>
internal static class Program
{
    /// <summary>Plays the game.</summary>
    /// <remarks>Single-apartment for the window system.</remarks>
    [STAThread]
    private static int Main(string[] args) => AbyssGame.Run(args);
}
