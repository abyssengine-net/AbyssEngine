namespace Abyss.Orbit;

/// <summary>
/// A game with its own Rust and its own C#: pyramids going round, bobbing as they go.
/// </summary>
/// <remarks>
/// <para>
/// The Rust is two plugins in the game's <c>rust</c> folder: its <c>Orbit</c> moves an entity round
/// a circle on Bevy's frames while the game plays, and puts it on its circle while the game is
/// edited too, through the plugin named to run always. The build links their crate into the game's
/// library, so the library this game loads is the engine with those plugins in it. The C# is
/// <see cref="Wobble"/>, a component this assembly declares, and the system that moves it, and
/// <see cref="Shimmer"/>,
/// which gives one pyramid a copy of the material they all share and runs its color round the
/// color wheel, and <see cref="Glow"/>, which draws one with the game's own shader,
/// <c>shaders/glow.wesl</c>; <see cref="OrbitGame"/> - the plugin this assembly names - adds their
/// systems when the game plays. The scenes they are in are files in this project's assets - the one
/// the game opens, and <c>scenes/moons.scene</c>, whose moons <see cref="Moons"/> brings in and takes
/// away as it plays - and nothing here says what is in them, the camera included, which looks down
/// at where everything goes round from where the scene put it, in a game on its own and in the
/// editor's Game panel alike. The C# is in <c>scripts</c> and the shader in <c>shaders</c>, beside
/// the assets, where the editor's Project panel shows them as folders of their own.
/// </para>
/// <para>
/// <b>The engine starts it.</b> <c>Main</c> is one line: <c>AbyssGame</c>, which the engine's source
/// generator writes into every game, registers the components the game declares and hands over to
/// the engine's player - the window, the pack beside the game or its folders, its plugins, and the
/// first scene its build names in <c>settings/build.json</c>. A built game starts the same way, from
/// Rust's <c>main</c>.
/// </para>
/// <code>
/// dotnet run --project dotnet/samples/Abyss.Orbit                         // play it
/// dotnet run --project dotnet/samples/Abyss.Orbit -- --pack C:\out\game.abypack  // play it from a pack
/// dotnet publish dotnet/samples/Abyss.Orbit -c Release -p:AbyssPlayer=true -p:AbyssPlayerOutput=C:\out
///     // build it into C:\out\Abyss.Orbit.exe, which plays the game.abypack put beside it
/// Abyss.Editor.App --project dotnet/samples/Abyss.Orbit                   // open it in the editor
/// Abyss.Editor.App --project dotnet/samples/Abyss.Orbit --scene scenes/orbit.scene
/// // and in the editor, Play (Ctrl+P) plays it, and Stop puts the scene back
/// </code>
/// </remarks>
internal static class Program
{
    /// <summary>Plays the game.</summary>
    /// <remarks>Single-apartment for the window system; see the engine's window demo.</remarks>
    /// <param name="args"><c>--pack</c> and a pack's path, to play from it.</param>
    [STAThread]
    private static int Main(string[] args) => AbyssGame.Run(args);
}
