namespace Abyss.Editor.ViewModels;

/// <summary>
/// What the Project panel makes a new script from, and the top-level folder it makes one in; see
/// <see cref="ProjectMaking.NewScript"/>.
/// </summary>
/// <param name="Folder">The top-level folder a game's C# is in, and a package's in its folder: <c>scripts</c>.</param>
/// <param name="Text">
/// What a script of the name it is given holds, as <see cref="EditorPreferences.NewScripts"/> says, in the namespace it is given:
/// the game's, or a package's, as the Project panel says where it is made
/// (<see cref="ProjectViewModel.NamespaceOf"/>).
/// </param>
public sealed record ScriptTemplate(string Folder, Func<string, string, string> Text)
{
    /// <summary>The game's namespace, as its build last said it: what a script of the game's own is written in.</summary>
    public Func<string> Namespace { get; init; } = static () => string.Empty;

    /// <summary>
    /// What a copy of a script holds, given what the script holds, the name of its file without
    /// <c>.cs</c>, and the copy's, which the editor works out knowing C#; null to copy a script as
    /// any file is copied.
    /// </summary>
    /// <remarks>
    /// Two structs of one name in one namespace are a build that fails, so a copy's component has
    /// to be given the copy's name; see <see cref="ProjectViewModel.Duplicate()"/>.
    /// </remarks>
    public Func<string, string, string, ScriptCopy>? Copy { get; init; }

    /// <summary>
    /// What the script holding a UI document's half of its class holds, given the namespace it is
    /// in - the game's, or the document's package's - the class's name, the document's path under
    /// the asset folder and the handlers it can implement; null where no such script can be made.
    /// </summary>
    public Func<string, string, string, IReadOnlyList<string>, string>? Document { get; init; }
}

/// <summary>What a script made in the Project panel holds; see <see cref="EditorPreferences.NewScripts"/>.</summary>
public enum NewScriptKind
{
    /// <summary>A component, a system that moves what carries it, and a plugin adding the system: something to see at Play.</summary>
    ComponentSystemAndPlugin,

    /// <summary>A component alone, for a system of the game's to read.</summary>
    Component,

    /// <summary>A class with nothing in it.</summary>
    EmptyClass,
}

/// <summary>What a copy of a script holds, and why it stops the game building, if it does.</summary>
/// <param name="Text">The copy's text: the script's, with its component under the copy's name where it has one to rename.</param>
/// <param name="Why">
/// Why the copy stops the game building, in words: a type it declares as the script does. Null when
/// it does not.
/// </param>
public sealed record ScriptCopy(string Text, string? Why);
