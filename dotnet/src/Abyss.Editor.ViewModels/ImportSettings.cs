namespace Abyss.Editor.ViewModels;

/// <summary>
/// Import settings the inspector writes down with Apply and puts back with Revert: one file's, or
/// several files' at once.
/// </summary>
public interface IImportSettings
{
    /// <summary>
    /// Whether each file the settings are of is still where it was: one deleted, moved or renamed since
    /// is not asked about as it is left, as nothing it said could be written where it was.
    /// </summary>
    bool Present { get; }

    /// <summary>Whether the controls differ from what the files say.</summary>
    bool Changed { get; }

    /// <summary>Writes the settings down, for every file whose settings changed.</summary>
    RelayCommand Apply { get; }

    /// <summary>Puts the controls back to what the files say.</summary>
    RelayCommand Revert { get; }

    /// <summary>What there is to say beside Apply and Revert: why an Apply failed, or what Extract Materials wrote; empty otherwise, as their graying says a change is written.</summary>
    string Note { get; }
}
