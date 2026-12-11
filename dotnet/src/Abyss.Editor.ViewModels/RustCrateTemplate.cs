using System.Text;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// What the Project panel's Rust Crate makes in a game's or a package's <c>rust</c> folder: a
/// manifest naming the engine and Bevy as the workspace the build writes at the game's root offers
/// them, and a library with one plugin in it, named for the engine to install into every world.
/// </summary>
public static class RustCrateTemplate
{
    /// <summary>
    /// A crate's name for a game's folder or a package's id: its words in lowercase, joined by
    /// hyphens, a letter first - Abyss.Orbit is <c>abyss-orbit</c>, acme.physics <c>acme-physics</c>.
    /// </summary>
    public static string NameFor(string spelled)
    {
        ArgumentNullException.ThrowIfNull(spelled);

        var name = new StringBuilder();
        foreach (char c in spelled.ToLowerInvariant())
        {
            if (c is (>= 'a' and <= 'z') or (>= '0' and <= '9'))
            {
                name.Append(c);
            }
            else if (name.Length > 0 && name[^1] != '-')
            {
                name.Append('-');
            }
        }

        string named = name.ToString().Trim('-');
        return named.Length == 0 ? "game" : named[0] is >= 'a' and <= 'z' ? named : "game-" + named;
    }

    /// <summary>The plugin's type for a crate's name: its words capitalized and joined, <c>Plugin</c> after - abyss-orbit's is <c>AbyssOrbitPlugin</c>.</summary>
    public static string PluginFor(string crate)
    {
        ArgumentNullException.ThrowIfNull(crate);
        return string.Concat(crate.Split('-', StringSplitOptions.RemoveEmptyEntries).Select(word => char.ToUpperInvariant(word[0]) + word[1..])) + "Plugin";
    }

    /// <summary>The crate's manifest: its name, and the engine and Bevy as the workspace offers them.</summary>
    public static string Manifest(string crate) =>
        $$"""
        [package]
        name = "{{crate}}"
        version = "0.1.0"
        edition.workspace = true
        publish = false

        [dependencies]
        # The engine and Bevy as the workspace the build writes at the game's root offers them, with the
        # engine's own versions and features, so Bevy is built once for the engine and this crate.
        abyss-ffi = { workspace = true }
        bevy_app = { workspace = true }
        bevy_ecs = { workspace = true }

        # The workspace's lints, by which it offers all of the engine's crates without a warning for
        # each one this crate does not name.
        [lints]
        workspace = true

        """;

    /// <summary>The crate's library: one plugin, installed into every world the engine makes, with a system of its own.</summary>
    public static string Library(string crate)
    {
        string plugin = PluginFor(crate);
        return $$"""
            //! {{crate}}: Rust the build links into the game's library with the engine.

            use bevy_app::{App, Plugin, Update};

            /// Installed into every world the engine makes, after its window, assets and renderer.
            pub struct {{plugin}};

            impl Plugin for {{plugin}} {
                fn build(&self, app: &mut App) {
                    app.add_systems(Update, update);
                }
            }

            abyss_ffi::plugin!({{plugin}});

            /// Runs on each of Bevy's frames while the game plays.
            fn update() {}

            """;
    }
}
