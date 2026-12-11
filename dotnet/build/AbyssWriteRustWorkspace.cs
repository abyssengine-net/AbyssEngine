#nullable enable

// What Abyss.Native.targets runs before a game's Rust is built: finds the game's own crate and its
// packages', and writes the Cargo workspace they are members of, at the game's root, and the crate
// whose library is the engine with every one of them in it. Compiled by MSBuild's
// RoslynCodeTaskFactory as the build starts, against .NET Standard, so it reads a crate's manifest
// and the engine's workspace with the few lines of TOML reading below rather than a library a
// build may not have.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

public sealed class AbyssWriteRustWorkspace : Task
{
    /// <summary>The first line of a workspace this writes, by which one is known to be its own.</summary>
    public const string Header = "# The workspace of the game's Rust, written by the engine's build each time the game builds.";

    /// <summary>The first line of a toolchain this names, by which one is known to be its own.</summary>
    public const string ToolchainHeader = "# The Rust toolchain the game's Rust is built with, the engine's, named by the engine's build each time the game builds.";

    /// <summary>The game's folder: the one its rust and packages folders are in.</summary>
    [Required]
    public string Game { get; set; } = "";

    /// <summary>The engine's Rust: the folder of its Cargo workspace, the repository's or the SDK's.</summary>
    [Required]
    public string Engine { get; set; } = "";

    /// <summary>The library's name, as cargo names its file: abyss_game_abyss_orbit.</summary>
    [Required]
    public string Library { get; set; } = "";

    /// <summary>The folder the build writes its crates in, the player's among them: the game's obj.</summary>
    [Required]
    public string Generated { get; set; } = "";

    /// <summary>The engine's toolchain, its rust-toolchain.toml's channel: stable; none named where empty.</summary>
    public string Toolchain { get; set; } = "";

    /// <summary>The ids of the packages the build leaves out, a semicolon between each, whose Rust it has none of (Abyss.Packages.targets).</summary>
    public string LeftOut { get; set; } = "";

    /// <summary>Whether the game or one of its packages has Rust, and so a library of its own.</summary>
    [Output]
    public bool Rust { get; set; }

    /// <summary>The library's crate, its folder, when there is one.</summary>
    [Output]
    public string Crate { get; set; } = "";

    public override bool Execute()
    {
        string game = Path.GetFullPath(Game).TrimEnd('\\', '/');
        string engine = Path.GetFullPath(Engine).TrimEnd('\\', '/');
        string root = Path.Combine(game, "Cargo.toml");
        string toolchain = Path.Combine(game, "rust-toolchain.toml");

        // rustup picks a toolchain by the folder cargo runs in, and for the crates the build writes
        // there, the player's, its web module's and Android's, that is in this one.
        if (Toolchain.Length > 0)
        {
            Directory.CreateDirectory(Generated);
            Write(Path.Combine(Generated, "rust-toolchain.toml"), ToolchainText());
        }

        var crates = new List<RustCrate>();
        string own = Path.Combine(game, "rust", "Cargo.toml");
        if (File.Exists(own))
        {
            crates.Add(new RustCrate("game", "rust", NameOf(own)));
        }

        string packages = Path.Combine(game, "packages");
        if (Directory.Exists(packages))
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            var leftOut = new HashSet<string>(LeftOut.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
            foreach (string folder in Directory.GetDirectories(packages).OrderBy(folder => folder, StringComparer.Ordinal))
            {
                string manifest = Path.Combine(folder, "rust", "Cargo.toml");
                if (!File.Exists(Path.Combine(folder, "package.json")) || !File.Exists(manifest) || leftOut.Contains(Path.GetFileName(folder)))
                {
                    continue;
                }

                // Named by its id, acme.physics as package_acme_physics, as the library's lib.rs names it.
                string id = Path.GetFileName(folder);
                string spelled = "package_" + Regex.Replace(id.ToLowerInvariant(), "[^a-z0-9]+", "_").Trim('_');
                string key = spelled;
                for (int more = 2; !keys.Add(key); more++)
                {
                    key = spelled + "_" + more;
                }

                crates.Add(new RustCrate(key, "packages/" + id + "/rust", NameOf(manifest)));
            }
        }

        if (crates.Any(crate => crate.Name is null))
        {
            foreach (RustCrate crate in crates.Where(crate => crate.Name is null))
            {
                Log.LogError($"{Path.Combine(game, crate.Folder, "Cargo.toml")} names no crate: its [package] has no name.");
            }

            return false;
        }

        bool ours = !File.Exists(root) || File.ReadLines(root).FirstOrDefault() == Header;
        if (crates.Count == 0)
        {
            // A game whose Rust is gone has the engine's library again, and no workspace of the build's.
            if (File.Exists(root) && ours)
            {
                File.Delete(root);
            }

            if (File.Exists(toolchain) && File.ReadLines(toolchain).FirstOrDefault() == ToolchainHeader)
            {
                File.Delete(toolchain);
            }

            Rust = false;
            return true;
        }

        if (!ours)
        {
            Log.LogError(
                $"{root} is not the engine's: the build writes the workspace of a game's Rust there, the game's crate in rust " +
                "and each package's in its own rust as its members, and would write over this one. " +
                "Move what it says into the crates, or the file elsewhere.");
            return false;
        }

        string? workspace = Read(Path.Combine(engine, "Cargo.toml"));
        if (workspace is null)
        {
            return false;
        }

        string crateFolder = Path.Combine(game, "obj", "abyss", "rust");
        Directory.CreateDirectory(crateFolder);
        Write(root, Workspace(workspace, engine, crates));

        // The game's own, or one in its old name, which rustup reads before this one, is the game's choice.
        bool chosen = File.Exists(Path.Combine(game, "rust-toolchain"))
            || (File.Exists(toolchain) && File.ReadLines(toolchain).FirstOrDefault() != ToolchainHeader);
        if (Toolchain.Length > 0 && !chosen)
        {
            Write(toolchain, ToolchainText());
        }

        Write(Path.Combine(crateFolder, "Cargo.toml"), Manifest(crates));
        Write(Path.Combine(crateFolder, "lib.rs"), Source(crates));
        Lock(Path.Combine(engine, "Cargo.lock"), Path.Combine(game, "Cargo.lock"), Path.Combine(game, "obj", "abyss", "engine.lock"));

        Rust = true;
        Crate = crateFolder + Path.DirectorySeparatorChar;
        return true;
    }

    /// <summary>A crate of the game's or a package's: what the library names it, its folder from the game's, and its package's name.</summary>
    private sealed class RustCrate
    {
        public RustCrate(string key, string folder, string? name)
        {
            Key = key;
            Folder = folder;
            Name = name;
        }

        public string Key { get; }

        public string Folder { get; }

        public string? Name { get; }
    }

    /// <summary>The name a crate's Cargo.toml gives its package, from its [package] table.</summary>
    private static string? NameOf(string manifest)
    {
        bool inPackage = false;
        foreach (string raw in File.ReadLines(manifest))
        {
            string line = raw.Trim();
            if (line.StartsWith("[", StringComparison.Ordinal))
            {
                inPackage = line.StartsWith("[package]", StringComparison.Ordinal);
                continue;
            }

            Match name = Regex.Match(line, "^name\\s*=\\s*[\"']([^\"']+)[\"']");
            if (inPackage && name.Success)
            {
                return name.Groups[1].Value;
            }
        }

        return null;
    }

    private string? Read(string path)
    {
        if (!File.Exists(path))
        {
            Log.LogError($"The engine's Rust has no workspace at {path}, which a game's Rust is built against.");
            return null;
        }

        return File.ReadAllText(path).Replace("\r\n", "\n");
    }

    /// <summary>
    /// The workspace: the engine's resolver, the edition and Rust version its crates are written for,
    /// every dependency it names - its own crates where they are on this machine - and how it is
    /// compiled; then the game's crates as its members and the packages' as dependencies a crate can
    /// name too.
    /// </summary>
    private static string Workspace(string engine, string engineFolder, List<RustCrate> crates)
    {
        Dictionary<string, List<string>> tables = Tables(engine);
        var text = new StringBuilder();
        text.Append(Header).Append('\n');
        text.Append("# From the engine's own, ").Append(Toml(Path.Combine(engineFolder, "Cargo.toml"))).Append(", so the game's crate and every package's\n");
        text.Append("# name the engine and Bevy as `bevy_ecs = { workspace = true }` and are built with its versions, its\n");
        text.Append("# features and its profile: Bevy once, for the engine and all of them. It names where the engine is\n");
        text.Append("# on this machine, so it is not kept with the game; nor is what the build writes beside it.\n");
        text.Append("[workspace]\n");
        string resolver = Value(tables, "workspace", "resolver") ?? "\"3\"";
        text.Append("resolver = ").Append(resolver).Append('\n');
        text.Append("members = [\"obj/abyss/rust\"");
        foreach (RustCrate crate in crates)
        {
            text.Append(", \"").Append(crate.Folder).Append('"');
        }

        text.Append("]\n\n[workspace.package]\n");
        foreach (string key in new[] { "edition", "rust-version" })
        {
            if (Value(tables, "workspace.package", key) is string value)
            {
                text.Append(key).Append(" = ").Append(value).Append('\n');
            }
        }

        text.Append("\n[workspace.dependencies]\n");
        if (tables.TryGetValue("workspace.dependencies", out List<string>? dependencies))
        {
            foreach (string line in dependencies)
            {
                text.Append(Located(line, engineFolder)).Append('\n');
            }
        }

        RustCrate[] offered = crates.Where(crate => crate.Key != "game").ToArray();
        if (offered.Length > 0)
        {
            text.Append("# The game's packages' crates, by their names, for the game's crate or another package's to name.\n");
            foreach (RustCrate crate in offered)
            {
                text.Append(crate.Name).Append(" = { path = \"").Append(crate.Folder).Append("\" }\n");
            }
        }

        // Every dependency is offered and most are named by no crate, which cargo warns of one by one
        // (cargo 1.100, `unused_workspace_dependencies`). A workspace's lints make cargo warn of each
        // member that does not inherit them (`missing_lints_inheritance`, a member's own lint), and of
        // each crate outside it that a member names by path, so the crates the build and the editor
        // write inherit them and the engine's crates a game's crate can name allow that lint.
        text.Append("\n[workspace.lints.cargo]\n");
        text.Append("# Every dependency of the engine's is offered, for a crate to name the ones it uses.\n");
        text.Append("unused_workspace_dependencies = \"allow\"\n");

        // The engine's own crates it does not offer - the native libraries packages wrap, the editor's -
        // are in no game's build, and cargo warns of a profile naming a crate its build does not have.
        var named = new HashSet<string>(StringComparer.Ordinal);
        foreach (string line in dependencies ?? new List<string>())
        {
            Match key = Regex.Match(line, "^([A-Za-z0-9_\\-]+)\\s*=");
            if (key.Success)
            {
                named.Add(key.Groups[1].Value);
            }
        }

        var unreachable = new HashSet<string>(
            Regex.Matches(Value(tables, "workspace", "members") ?? string.Empty, "\"crates/([^\"/]+)\"").Cast<Match>()
                .Select(member => member.Groups[1].Value)
                .Where(crate => !named.Contains(crate)),
            StringComparer.Ordinal);
        List<KeyValuePair<string, List<string>>> profiles = tables.Where(table => table.Key.StartsWith("profile.", StringComparison.Ordinal)).ToList();
        for (int at = 0; at < profiles.Count; at++)
        {
            if (!Reached(profiles[at].Key, unreachable))
            {
                continue;
            }

            // The comment ending a table is the next one's, and goes where that one is left out.
            IEnumerable<string> lines = at + 1 < profiles.Count && !Reached(profiles[at + 1].Key, unreachable)
                ? WithoutTrailingComment(profiles[at].Value)
                : profiles[at].Value;
            text.Append("\n[").Append(profiles[at].Key).Append("]\n");
            foreach (string line in lines)
            {
                text.Append(line).Append('\n');
            }
        }

        return text.ToString().Replace("\n\n\n", "\n\n");
    }

    /// <summary>Whether a profile table is one for every crate, or for one a game's build can have.</summary>
    private static bool Reached(string table, HashSet<string> unreachable)
    {
        Match package = Regex.Match(table, "^profile\\.[^.]+\\.package\\.(.+)$");
        return !package.Success || !unreachable.Contains(package.Groups[1].Value);
    }

    /// <summary>A table's lines up to its last that is neither blank nor a comment.</summary>
    private static IEnumerable<string> WithoutTrailingComment(List<string> lines)
    {
        int end = lines.Count;
        while (end > 0 && (lines[end - 1].Trim().Length == 0 || lines[end - 1].TrimStart().StartsWith("#", StringComparison.Ordinal)))
        {
            end--;
        }

        return lines.Take(end);
    }

    /// <summary>
    /// The engine's toolchain by its channel alone: its components, rustfmt and clippy, are the
    /// engine's own checks, which a machine building a game need not download.
    /// </summary>
    private string ToolchainText() => ToolchainHeader + "\n[toolchain]\nchannel = \"" + Toolchain + "\"\n";

    /// <summary>The library's crate: the engine and every crate of the game's and its packages'.</summary>
    private string Manifest(List<RustCrate> crates)
    {
        var text = new StringBuilder();
        text.Append("# The game's library: the engine, with the game's own Rust and each of its packages' in it, which the\n");
        text.Append("# editor and `dotnet run` load in place of the engine's own and a built game's executable links in.\n");
        text.Append("# Written by the engine's build each time the game builds.\n");
        text.Append("[package]\n");
        text.Append("name = \"").Append(Library.Replace('_', '-')).Append("\"\n");
        text.Append("version = \"0.0.0\"\n");
        text.Append("edition.workspace = true\n");
        text.Append("rust-version.workspace = true\n");
        text.Append("publish = false\n\n");
        text.Append("[lints]\n");
        text.Append("workspace = true\n\n");
        text.Append("[lib]\n");
        text.Append("name = \"").Append(Library).Append("\"\n");
        text.Append("path = \"lib.rs\"\n");
        text.Append("crate-type = [\"cdylib\", \"rlib\"]\n\n");
        text.Append("[dependencies]\n");
        text.Append("abyss-ffi = { workspace = true }\n");
        foreach (RustCrate crate in crates)
        {
            text.Append(crate.Key).Append(" = { path = \"../../../").Append(crate.Folder).Append("\", package = \"").Append(crate.Name).Append("\" }\n");
        }

        return text.ToString();
    }

    /// <summary>The library's code: every crate named, so it is linked.</summary>
    private static string Source(List<RustCrate> crates)
    {
        var text = new StringBuilder();
        text.Append("//! The game's library: the engine, with the game's own Rust and each of its packages' in it.\n");
        text.Append("//! Written by the engine's build each time the game builds.\n\n");
        text.Append("// Each named, so it is linked: nothing calls into one, and its plugins are in lists the linker\n");
        text.Append("// assembles; the engine's for its entry points, which the library exports as its own.\n");
        text.Append("use abyss_ffi as _;\n");
        foreach (RustCrate crate in crates)
        {
            text.Append("use ").Append(crate.Key).Append(" as _;\n");
        }

        return text.ToString();
    }

    /// <summary>
    /// The engine's lock, for the game's to start from, so the game's Rust is built with the versions
    /// the engine is: copied when the game has none, or when the engine's has changed since it was -
    /// the game's own dependencies then resolved again by cargo.
    /// </summary>
    private static void Lock(string engine, string game, string copied)
    {
        if (!File.Exists(engine))
        {
            return;
        }

        string text = File.ReadAllText(engine);
        if (File.Exists(game) && File.Exists(copied) && File.ReadAllText(copied) == text)
        {
            return;
        }

        File.WriteAllText(game, text);
        File.WriteAllText(copied, text);
    }

    /// <summary>Writes a file only when what it says changes, so cargo sees nothing new where nothing is.</summary>
    private static void Write(string path, string text)
    {
        if (File.Exists(path) && File.ReadAllText(path).Replace("\r\n", "\n") == text)
        {
            return;
        }

        File.WriteAllText(path, text);
    }

    /// <summary>Each table of a TOML file by its name, with the lines in it; what comes before the first is no table's.</summary>
    private static Dictionary<string, List<string>> Tables(string toml)
    {
        var tables = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        List<string>? current = null;
        foreach (string line in toml.Split('\n'))
        {
            Match header = Regex.Match(line, "^\\[([A-Za-z0-9_.\\-]+)\\]\\s*(#.*)?$");
            if (header.Success)
            {
                current = new List<string>();
                tables[header.Groups[1].Value] = current;
                continue;
            }

            current?.Add(line);
        }

        foreach (List<string> lines in tables.Values)
        {
            while (lines.Count > 0 && lines[lines.Count - 1].Trim().Length == 0)
            {
                lines.RemoveAt(lines.Count - 1);
            }
        }

        return tables;
    }

    /// <summary>A key's value in a table, as written: "3", "2024".</summary>
    private static string? Value(Dictionary<string, List<string>> tables, string table, string key)
    {
        if (!tables.TryGetValue(table, out List<string>? lines))
        {
            return null;
        }

        foreach (string line in lines)
        {
            Match found = Regex.Match(line, "^" + Regex.Escape(key) + "\\s*=\\s*(.+?)\\s*(#.*)?$");
            if (found.Success)
            {
                return found.Groups[1].Value;
            }
        }

        return null;
    }

    /// <summary>A dependency's line with its path, relative to the engine's workspace, made the whole path to it.</summary>
    private static string Located(string line, string engine) =>
        Regex.Replace(line, "path\\s*=\\s*\"([^\"]+)\"", path =>
            Path.IsPathRooted(path.Groups[1].Value)
                ? path.Value
                : "path = " + Toml(Path.GetFullPath(Path.Combine(engine, path.Groups[1].Value))));

    /// <summary>A path as a TOML string, with forward slashes, which every platform's cargo reads.</summary>
    private static string Toml(string path) => "\"" + path.Replace('\\', '/').Replace("\"", "\\\"") + "\"";
}
