namespace Abyss.Editor.App.Tests;

/// <summary>
/// The tests that build with cargo - a game, its Rust, the SDK, a player - run one after another.
/// </summary>
/// <remarks>
/// Cargo's lock keeps two builds of the engine's workspace from running at once, but not one
/// test's copy of the engine's library from landing while another's build links it again: a
/// build of other packages beside it changes the features cargo builds the engine with, so the
/// library is made again and, for a moment, is not there. On Linux a game's build found it gone.
/// The rest of the tests still run beside these.
/// <para>
/// Each such class is marked <c>[Trait("Category", "Build")]</c> too: together they take most of this
/// project's time, and a run while working leaves them out with <c>--filter Category!=Build</c>
/// unless the change touches building (see AGENTS.md).
/// </para>
/// </remarks>
[CollectionDefinition(Name)]
public sealed class CargoCollection
{
    /// <summary>What to put in <c>[Collection]</c>.</summary>
    public const string Name = "cargo";
}
