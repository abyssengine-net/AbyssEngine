using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The engine's modules - each left out of a game's executable that uses nothing of it, its crates and
/// systems with it (see <c>rust/crates/abyss-core/Cargo.toml</c>) - and which of them a build finds a game
/// uses in what it packs. The build adds those its compiled C# calls (<c>dotnet/build/AbyssEngineModulesOf.cs</c>).
/// </summary>
public static class EngineModules
{
    /// <summary>Sound: what plays the clips a game packs, or that its code plays.</summary>
    public const string Audio = "audio";

    /// <summary>Gamepads, read through gilrs: in every build, as a game binds them in code as well as in its input actions.</summary>
    public const string Gamepads = "gamepads";

    /// <summary>The interface: its documents, style sheets and fonts, laid out, styled, shaped and drawn.</summary>
    public const string Ui = "ui";

    /// <summary>
    /// The modules a game uses by what its packs hold, every pack an add-on too, in the build's order: audio
    /// where any holds a sound clip; gamepads always; the interface where any holds a UI document, a style
    /// sheet or a font, which only the interface draws text in.
    /// </summary>
    public static IReadOnlyList<string> Found(PackBuilt built)
    {
        ArgumentNullException.ThrowIfNull(built);
        List<string> found = [];
        if (built.Packs.Any(pack => pack.Held.Any(AudioImport.IsAudio)))
        {
            found.Add(Audio);
        }

        found.Add(Gamepads);
        if (built.Packs.Any(pack => pack.Held.Any(path => UiDocumentFiles.Is(path) || StyleSheetFiles.Is(path) || FontFiles.Is(path))))
        {
            found.Add(Ui);
        }

        return found;
    }
}
