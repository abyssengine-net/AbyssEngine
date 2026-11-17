namespace Abyss.Editor.ViewModels;

/// <summary>
/// A file the inspector is showing, rather than an entity: how an asset says it should be read
/// (<see cref="ImportViewModel"/>), or a script (<see cref="ScriptViewModel"/>).
/// </summary>
/// <remarks>
/// One selection, whatever the file is. The Project panel says which file, and the inspector shows
/// whichever of these it is given: an asset's import settings, or a script's assembly and a preview
/// of what it says.
/// </remarks>
public abstract class InspectedFileViewModel : ObservableObject
{
    /// <summary>The file, as the panel that picked it names it.</summary>
    public abstract string Path { get; }

    /// <summary>The file's own name, without the folders above it.</summary>
    public string Name => System.IO.Path.GetFileName(Path);

    /// <summary>Its name as the editor shows it, without its extension, as the Project panel does.</summary>
    public string ShownName => System.IO.Path.GetFileNameWithoutExtension(Path) is { Length: > 0 } stem ? stem : Name;

    /// <summary>What the inspector's header reads while this is what is selected.</summary>
    /// <remarks>
    /// What kind of thing the panel is describing, not the file's name, which is on the row
    /// under it — the same job the header does when it counts an entity's components.
    /// </remarks>
    public abstract string Kind { get; }

    /// <summary>
    /// Whether the file is addressable, its address and its labels, for a file a pack holds; null for
    /// one a game cannot load by an address — a script, a shader, a file of no kind the engine reads.
    /// </summary>
    public AddressViewModel? Address { get; internal set; }
}
