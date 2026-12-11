using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>What the project browser was asked to do to the project's files.</summary>
public enum FileChangeKind
{
    /// <summary>A file or folder put in another folder.</summary>
    Moved,

    /// <summary>A file or folder given another name, in the folder it was in.</summary>
    Renamed,

    /// <summary>A folder made, or a script.</summary>
    Made,

    /// <summary>A file or folder put in the platform's trash.</summary>
    Deleted,

    /// <summary>A file or folder copied, beside itself or into another folder.</summary>
    Copied,
}

/// <summary>What the project browser did to the project's files, or why it did not.</summary>
/// <param name="Kind">What was asked.</param>
/// <param name="From">
/// What it was asked of, relative to the asset root with forward slashes: the file or folder moved,
/// renamed, deleted or copied, or the folder a new one was made in.
/// </param>
/// <param name="To">
/// Where that is now: the new path of what was moved or renamed, the folder made, the copy, or
/// empty for what was deleted - and empty when nothing was done.
/// </param>
/// <param name="Said">What happened, or why nothing did, in words for the log.</param>
/// <param name="Done">Whether it was done; when not, nothing on the disk changed.</param>
public sealed record FileChange(FileChangeKind Kind, string From, string To, string Said, bool Done)
{
    /// <summary>
    /// What else there is to say of what was done, each a warning for the log: a script copied as it
    /// was, and why.
    /// </summary>
    public IReadOnlyList<string> Notes { get; init; } = [];

    /// <summary>
    /// Where a path is after this change: the same path, moved along with a folder that held it,
    /// or null for one that was deleted.
    /// </summary>
    /// <param name="path">A path relative to the asset root, with forward slashes; empty for the root.</param>
    /// <remarks>
    /// What keeps the open scene's file, the open folder and the tree's open folders where they
    /// were, when what they are in moves.
    /// </remarks>
    public string? Follow(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        bool inside = From.Length > 0
            && (path.Equals(From, StringComparison.OrdinalIgnoreCase)
                || path.StartsWith(From + "/", StringComparison.OrdinalIgnoreCase));

        if (!Done || !inside)
        {
            return path;
        }

        return Kind switch
        {
            FileChangeKind.Moved or FileChangeKind.Renamed => To + path[From.Length..],
            FileChangeKind.Deleted => null,
            _ => path,
        };
    }
}

/// <summary>
/// Moves, renames, makes and deletes the project's files and folders, each file with its sidecar.
/// </summary>
/// <remarks>
/// <para>
/// A file always goes with its sidecar, since the sidecar holds its identity: a file parted from it
/// gets a new identity, and everything that referred to the old one breaks. A folder's sidecars are
/// inside it and go with it. A move whose sidecar cannot follow is undone.
/// </para>
/// <para>
/// Nothing is replaced: a name taken in the folder, ignoring case, is refused. So is the name of a
/// sidecar left by a deleted file, since a file given that name would take its identity.
/// </para>
/// <para>
/// Every method returns why it did nothing instead of throwing: a file another program has open is
/// something to tell the person, not a crash.
/// </para>
/// </remarks>
public static class AssetFiles
{
    /// <summary>What a folder is called when it is made, until somebody names it.</summary>
    public const string NewFolderName = "New Folder";

    /// <summary>
    /// What a script is called when it is made, until somebody names it: the name of the type it
    /// declares, too, and what its other types are named after, so the name typed renames them all.
    /// </summary>
    public const string NewScriptName = "NewScript";

    /// <summary>What a script of the game's page is called when it is made, until somebody names it after the class whose <c>[JSImport]</c> methods call it.</summary>
    public const string NewWebScriptName = "NewWebScript";

    /// <summary>What a lit shader is called when it is made, until somebody names it.</summary>
    public const string NewLitShaderName = "NewLitShader";

    /// <summary>What an unlit shader is called when it is made, until somebody names it.</summary>
    public const string NewUnlitShaderName = "NewUnlitShader";

    /// <summary>What a UI element's shader is called when it is made, until somebody names it.</summary>
    public const string NewUiShaderName = "NewUiShader";

    /// <summary>What a sprite's shader is called when it is made, until somebody names it.</summary>
    public const string NewSpriteShaderName = "NewSpriteShader";

    /// <summary>What a text's shader is called when it is made, until somebody names it.</summary>
    public const string NewTextShaderName = "NewTextShader";

    /// <summary>What a material is called when it is made, until somebody names it.</summary>
    public const string NewMaterialName = "NewMaterial";

    /// <summary>What a new noise texture is called before it is renamed, numbered where one is already.</summary>
    public const string NewNoiseName = "NewNoise";

    /// <summary>What a new packed texture is called before it is renamed, numbered where one is already.</summary>
    public const string NewPackedTextureName = "NewPackedTexture";

    /// <summary>What a new animator controller is called before it is renamed, numbered where one is already.</summary>
    public const string NewControllerName = "NewController";

    /// <summary>What a new render texture is called before it is renamed, numbered where one is already.</summary>
    public const string NewRenderTextureName = "NewRenderTexture";

    /// <summary>What a UI document made in the Project panel is called until somebody names it.</summary>
    public const string NewUiDocumentName = "NewUIDocument";

    /// <summary>What a stylesheet made in the Project panel is called until somebody names it.</summary>
    public const string NewStyleSheetName = "NewStyleSheet";

    /// <summary>The name a new string table is given before it is renamed.</summary>
    public const string NewStringTableName = "NewStringTable";

    /// <summary>What a clip file made in the Project panel is called until somebody names it.</summary>
    public const string NewAnimationClipName = "NewAnimation";

    /// <summary>What a scene is called when it is made, until somebody names it.</summary>
    public const string NewSceneName = "NewScene";

    /// <summary>The characters no name can have on Windows, where a project has to open too.</summary>
    /// <remarks>
    /// "&lt; (less than) &gt; (greater than) : (colon) " (double quote) / (forward slash) \
    /// (backslash) | (vertical bar or pipe) ? (question mark) * (asterisk)" (Microsoft Learn,
    /// <i>Naming Files, Paths, and Namespaces</i>, "Naming Conventions"). Refused on every platform:
    /// a texture called <c>a:b.png</c> made on Linux is a project that will not check out on Windows.
    /// </remarks>
    private static readonly char[] Forbidden = ['<', '>', ':', '"', '/', '\\', '|', '?', '*'];

    /// <summary>The names Windows keeps for devices, with or without an extension after them.</summary>
    private static readonly HashSet<string> Devices = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM¹", "COM²", "COM³",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT¹", "LPT²", "LPT³",
    };

    /// <summary>Why <paramref name="name"/> cannot name a file or folder in the project, or null if it can.</summary>
    /// <remarks>
    /// Windows' rules, on every platform, since a project is shared between them (Microsoft Learn,
    /// <i>Naming Files, Paths, and Namespaces</i>, "Naming Conventions"): none of
    /// <see cref="Forbidden"/>, nothing below a space, none of the device names "CON, PRN, AUX, NUL,
    /// COM1 ... LPT9" or COM and LPT with a superscript 1, 2 or 3, even "followed immediately by an
    /// extension", and not "end a file or directory name with a space or a period". Also not a name
    /// ending in <see cref="AssetDatabase.Sidecar"/>: the file would vanish from the browser and be read
    /// as another file's identity.
    /// </remarks>
    public static string? Unfit(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        if (name.Length == 0)
        {
            return "a name cannot be empty";
        }

        if (name is "." or "..")
        {
            return $"{name} means a folder of its own on every platform";
        }

        int forbidden = name.IndexOfAny(Forbidden);
        if (forbidden >= 0)
        {
            return $"a name cannot have {name[forbidden]} in it, which Windows keeps for itself";
        }

        if (name.Any(letter => letter < ' '))
        {
            return "a name cannot have a control character in it";
        }

        if (name.EndsWith(' ') || name.EndsWith('.'))
        {
            return "a name cannot end in a space or a dot, which Windows drops";
        }

        int dot = name.IndexOf('.');
        if (Devices.Contains(dot < 0 ? name : name[..dot]))
        {
            return $"Windows keeps {(dot < 0 ? name : name[..dot]).ToUpperInvariant()} for a device, with any extension";
        }

        if (name.EndsWith(AssetDatabase.Sidecar, StringComparison.OrdinalIgnoreCase))
        {
            return $"a name ending in {AssetDatabase.Sidecar} is a sidecar's, which says what a file is rather than being one";
        }

        return null;
    }

    /// <summary>Puts a file or a folder into another folder of the project, with its sidecar.</summary>
    /// <param name="root">The asset root.</param>
    /// <param name="path">What to move, relative to the root.</param>
    /// <param name="folder">Where to put it, relative to the root; empty for the root.</param>
    /// <param name="moved">Its new path, relative to the root; empty when nothing was moved.</param>
    /// <param name="numbered">
    /// Whether a name taken in the folder is given a number, as a copy's is (<see cref="AssetCopy.Unique"/>),
    /// rather than refused: what a paste does with what was cut, where its name is taken.
    /// </param>
    /// <returns>Why nothing was moved, or null when it was.</returns>
    public static string? Move(string root, string path, string folder, out string moved, bool numbered = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(folder);

        string name = path[(path.LastIndexOf('/') + 1)..];

        if (folder.Equals(path, StringComparison.OrdinalIgnoreCase)
            || folder.StartsWith(path + "/", StringComparison.OrdinalIgnoreCase))
        {
            moved = string.Empty;
            return $"{name} would be inside itself";
        }

        string into = Full(root, folder);
        if (numbered && !Full(root, path).Equals(Path.Combine(into, name), StringComparison.OrdinalIgnoreCase))
        {
            name = Path.GetFileName(AssetCopy.Unique(into, name));
        }

        return Put(root, path, folder, name, out moved);
    }

    /// <summary>
    /// Copies a project file into a project folder, with a sidecar of its own, or a folder with
    /// everything in it, under a name nothing there has.
    /// </summary>
    /// <param name="root">The asset root.</param>
    /// <param name="path">What to copy, relative to the root.</param>
    /// <param name="folder">Where to put the copy, relative to the root: the original's folder, for a duplicate.</param>
    /// <param name="scripts">
    /// What a script's copy is called and holds, with <see cref="ScriptTemplate.Folder"/> relative to the
    /// root; or null to copy a script like any other file.
    /// </param>
    /// <param name="copied">The copy's path, relative to the root; empty when nothing was copied.</param>
    /// <param name="notes">What to tell the person: why a script's copy will not build, and a sidecar not written.</param>
    /// <returns>Why nothing was copied, or null when it was.</returns>
    /// <remarks>
    /// <para>
    /// The copy takes the original's name, numbered if it is taken (<see cref="AssetCopy.Unique"/>). Each
    /// file copied gets a sidecar with the original's import settings and a new identity
    /// (<see cref="AssetDatabase.CopySidecar"/>); if that fails, the file is still copied and gets an
    /// identity when the project is next read.
    /// </para>
    /// <para>
    /// A script's copy declares a component of its own name, since two structs of one name in one
    /// namespace do not build. It is named without a space, as a new script is (<see cref="MakeScript"/>),
    /// numbered against every script of the game, and holds what <see cref="ScriptTemplate.Copy"/> makes
    /// of the original, which renames its component. Anything else that stops the copy building, such as
    /// another type it declares, is noted. A script whose copy would be unchanged is copied byte for
    /// byte. Scripts inside a copied folder are treated the same way.
    /// </para>
    /// <para>
    /// A folder is copied whole or not at all: one whose copy fails part way is removed again.
    /// </para>
    /// </remarks>
    public static string? Copy(string root, string path, string folder, ScriptTemplate? scripts, out string copied, out IReadOnlyList<string> notes)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(folder);

        copied = string.Empty;
        notes = [];

        string name = path[(path.LastIndexOf('/') + 1)..];
        string source = Full(root, path);
        string into = Full(root, folder);
        bool file = File.Exists(source);

        if (!file && !Directory.Exists(source))
        {
            return "it is not there";
        }

        if (!Directory.Exists(into))
        {
            return $"{Name(folder)} is not there";
        }

        if (!file && (folder.Equals(path, StringComparison.OrdinalIgnoreCase) || folder.StartsWith(path + "/", StringComparison.OrdinalIgnoreCase)))
        {
            return $"{name} would be copied into itself, so its copy would never end";
        }

        var copying = new Copying(root, scripts);

        try
        {
            string target = file ? copying.Target(into, name) : AssetCopy.Unique(into, name);

            if (file)
            {
                copying.File(source, target);
            }
            else
            {
                copying.Folder(source, target);
            }

            copied = Relative(root, target);
            notes = copying.Notes;
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return error.Message;
        }
    }

    /// <summary>Gives a file or a folder of the project another name, with its sidecar.</summary>
    /// <param name="root">The asset root.</param>
    /// <param name="path">What to rename, relative to the root.</param>
    /// <param name="name">Its new name, which <see cref="Unfit"/> has to find nothing wrong with.</param>
    /// <param name="renamed">Its new path, relative to the root; empty when nothing was renamed.</param>
    /// <returns>Why nothing was renamed, or null when it was.</returns>
    /// <remarks>
    /// A name changed only in case is a rename too, and goes through a name of its own on the way.
    /// On Windows .NET makes such a move in one step, file or folder, so the step is not needed
    /// there; it is for a disk that ignores case elsewhere, macOS's by default, where whether one
    /// step is enough is untried.
    /// </remarks>
    public static string? Rename(string root, string path, string name, out string renamed)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(name);

        if (Unfit(name) is { } why)
        {
            renamed = string.Empty;
            return why;
        }

        int slash = path.LastIndexOf('/');
        string folder = slash < 0 ? string.Empty : path[..slash];
        return Put(root, path, folder, name, out renamed);
    }

    /// <summary>Makes a folder called <see cref="NewFolderName"/> in a folder of the project, numbered if that is taken.</summary>
    /// <param name="root">The asset root.</param>
    /// <param name="folder">Where to make it, relative to the root; empty for the root.</param>
    /// <param name="made">Its path, relative to the root; empty when nothing was made.</param>
    /// <returns>Why nothing was made, or null when it was.</returns>
    public static string? MakeFolder(string root, string folder, out string made)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        ArgumentNullException.ThrowIfNull(folder);

        try
        {
            string target = AssetCopy.Unique(Full(root, folder), NewFolderName);
            Directory.CreateDirectory(target);
            made = Relative(root, target);
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            made = string.Empty;
            return error.Message;
        }
    }

    /// <summary>
    /// A file's name made of an entity's: what a path cannot hold made underscores, and
    /// <paramref name="otherwise"/> for a name that is nothing.
    /// </summary>
    public static string SafeName(string name, string otherwise)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentException.ThrowIfNullOrEmpty(otherwise);
        char[] refused = Path.GetInvalidFileNameChars();
        string safe = new([.. name.Trim().Select(letter => refused.Contains(letter) || letter is '/' or '\\' or '#' or '.' ? '_' : letter)]);
        return safe.Length > 0 ? safe : otherwise;
    }

    /// <summary>
    /// Makes a file called <paramref name="name"/> in a folder of the project, holding
    /// <paramref name="text"/>, and numbered with no space - <c>NewLitShader1</c> - where one of that
    /// name is there already.
    /// </summary>
    /// <param name="root">The asset root.</param>
    /// <param name="folder">Where to make it, relative to the root.</param>
    /// <param name="name">What it is called until somebody names it, without its extension.</param>
    /// <param name="extension">Its extension, with the dot.</param>
    /// <param name="text">What it holds.</param>
    /// <param name="made">Its path, relative to the root; empty when nothing was made.</param>
    /// <returns>Why nothing was made, or null when it was.</returns>
    public static string? MakeFile(string root, string folder, string name, string extension, string text, out string made)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentException.ThrowIfNullOrEmpty(extension);
        ArgumentNullException.ThrowIfNull(text);

        made = string.Empty;

        try
        {
            string into = Full(root, folder);
            string target = Path.Combine(into, name + extension);
            for (int number = 1; AssetCopy.Taken(target); number++)
            {
                target = Path.Combine(into, $"{name}{number}{extension}");
            }

            // Made new, so a file that appeared since the name was chosen is not written over.
            using (var stream = new FileStream(target, FileMode.CreateNew, FileAccess.Write))
            using (var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false)))
            {
                writer.Write(text);
            }

            made = Relative(root, target);
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return error.Message;
        }
    }

    /// <summary>
    /// Makes a C# file named <see cref="NewScriptName"/> in a project folder, holding what
    /// <paramref name="text"/> writes for that name, numbered (<c>NewScript1</c>) when a script under
    /// <paramref name="within"/> already has the name.
    /// </summary>
    /// <param name="root">The asset root.</param>
    /// <param name="folder">Where to make it, relative to the root.</param>
    /// <param name="within">The folder all of the game's scripts are in, relative to the root.</param>
    /// <param name="text">What a script declaring a component of the given name holds.</param>
    /// <param name="made">Its path, relative to the root; empty when nothing was made.</param>
    /// <returns>Why nothing was made, or null when it was.</returns>
    /// <remarks>
    /// Numbered without a space, unlike a folder or a copy, since the name is also the component's, and
    /// numbered against all of the game's scripts, since two structs of one name in one namespace do
    /// not build.
    /// </remarks>
    public static string? MakeScript(string root, string folder, string within, Func<string, string> text, out string made)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(within);
        ArgumentNullException.ThrowIfNull(text);

        made = string.Empty;

        try
        {
            string scripts = Full(root, within);
            HashSet<string> taken = Directory.Exists(scripts)
                ? new(Directory.EnumerateFiles(scripts, "*.cs", SearchOption.AllDirectories).Select(Path.GetFileNameWithoutExtension).OfType<string>(), StringComparer.OrdinalIgnoreCase)
                : new(StringComparer.OrdinalIgnoreCase);

            string name = NewScriptName;
            for (int number = 1; taken.Contains(name); number++)
            {
                name = $"{NewScriptName}{number}";
            }

            string target = Path.Combine(Full(root, folder), name + ".cs");
            string written = text(name);

            // Made new, so a file that appeared since the names were read is not written over.
            using (var stream = new FileStream(target, FileMode.CreateNew, FileAccess.Write))
            using (var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false)))
            {
                writer.Write(written);
            }

            made = Relative(root, target);
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return error.Message;
        }
    }

    /// <summary>Puts a file, with its sidecar, or a folder, with everything in it, in the platform's trash.</summary>
    /// <param name="root">The asset root.</param>
    /// <param name="path">What to delete, relative to the root.</param>
    /// <param name="trash">
    /// What puts one whole path in the trash, throwing <see cref="IOException"/> when it does not;
    /// see <see cref="Trash.Put"/>.
    /// </param>
    /// <returns>Why nothing was deleted, or null when it was.</returns>
    /// <remarks>
    /// The file first and then its sidecar, so a file the platform will not let go of - open in a
    /// paint program, say - keeps its identity. A sidecar that then will not go is left, with no
    /// file, and says so: the browser does not show one, and a file given its name again would be
    /// given its identity.
    /// </remarks>
    public static string? Delete(string root, string path, Action<string> trash)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(trash);

        string full = Full(root, path);
        bool file = File.Exists(full);

        if (!file && !Directory.Exists(full))
        {
            return "it is not there";
        }

        try
        {
            trash(full);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return error.Message;
        }

        // A folder's too, which an addressable one has beside it.
        string sidecar = AssetDatabase.SidecarFor(full);
        if (File.Exists(sidecar))
        {
            try
            {
                trash(sidecar);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return $"it went, and its sidecar did not: {error.Message}";
            }
        }

        return null;
    }

    /// <summary>Moves what is at <paramref name="path"/> to <paramref name="name"/> in <paramref name="folder"/>.</summary>
    private static string? Put(string root, string path, string folder, string name, out string put)
    {
        put = string.Empty;
        string source = Full(root, path);
        string into = Full(root, folder);
        string target = Path.Combine(into, name);
        bool file = File.Exists(source);

        if (!file && !Directory.Exists(source))
        {
            return "it is not there";
        }

        if (!Directory.Exists(into))
        {
            return $"{Name(folder)} is not there";
        }

        // Taken, ignoring case, by anything but itself: a name changed only in case is still its own.
        bool itself = string.Equals(Path.GetFullPath(source), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase);
        if (!itself && Taken(into, name))
        {
            return $"{name} is already in {Name(folder)}";
        }

        string sidecar = AssetDatabase.SidecarFor(source);
        string sidecarTarget = AssetDatabase.SidecarFor(target);
        bool carried = File.Exists(sidecar);

        // Whether or not this file or folder has a sidecar of its own: one would not fit, and without
        // one it would be given that sidecar's identity, or a folder that sidecar's address.
        if (!itself && File.Exists(sidecarTarget))
        {
            return $"a sidecar called {Path.GetFileName(sidecarTarget)} is already in {Name(folder)}, from a file or folder that has gone";
        }

        try
        {
            if (itself)
            {
                // Through a name nothing has, since a disk that ignores case calls the two names one.
                string step = Path.Combine(into, $".{name}.{Guid.NewGuid():N}");
                Shift(source, step, file, carried);
                Shift(step, target, file, carried);
            }
            else
            {
                Shift(source, target, file, carried);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return error.Message;
        }

        put = Relative(root, target);
        return null;
    }

    /// <summary>Moves a file or a folder and its sidecar, putting it back if its sidecar will not follow.</summary>
    private static void Shift(string source, string target, bool file, bool carried)
    {
        if (file)
        {
            File.Move(source, target);
        }
        else
        {
            Directory.Move(source, target);
        }

        if (!carried)
        {
            return;
        }

        try
        {
            File.Move(AssetDatabase.SidecarFor(source), AssetDatabase.SidecarFor(target));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Back where it was, with the sidecar it never left, rather than somewhere new as a
            // stranger.
            if (file)
            {
                File.Move(target, source);
            }
            else
            {
                Directory.Move(target, source);
            }

            throw;
        }
    }

    /// <summary>Whether anything in <paramref name="folder"/> is called <paramref name="name"/>, ignoring case.</summary>
    private static bool Taken(string folder, string name)
    {
        foreach (string entry in Directory.EnumerateFileSystemEntries(folder))
        {
            string there = Path.GetFileName(entry);
            if (there.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// A copy under way: where each file of it goes, what is written there, the names the game's
    /// scripts have - those made by the copy too - and what there is to say of it.
    /// </summary>
    private sealed class Copying(string root, ScriptTemplate? scripts)
    {
        private static readonly System.Text.UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: true);
        private HashSet<string>? _scripts;

        /// <summary>What there is to say of the copy, so far.</summary>
        public List<string> Notes { get; } = [];

        /// <summary>Where a copy of a file called <paramref name="name"/> goes in <paramref name="into"/>.</summary>
        public string Target(string into, string name)
        {
            if (scripts is null || AssetShelf.FlavorOf(name) != AssetFlavor.Script)
            {
                return AssetCopy.Unique(into, name);
            }

            // Every script's name, since the copy's is its component's, and two structs of one name
            // in one namespace are a build that fails.
            _scripts ??= Stems(Full(root, scripts.Folder));

            string extension = Path.GetExtension(name);
            (string stem, int number) = AssetCopy.Numbered(Path.GetFileNameWithoutExtension(name), string.Empty);

            for (int next = number + 1; ; next++)
            {
                string candidate = stem + next.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (!_scripts.Contains(candidate) && !Taken(into, candidate + extension))
                {
                    _scripts.Add(candidate);
                    return Path.Combine(into, candidate + extension);
                }
            }
        }

        /// <summary>Copies a file to <paramref name="target"/>, which nothing is at: a script as its copy is, anything else with a sidecar of its own.</summary>
        public void File(string source, string target)
        {
            if (scripts is { Copy: { } copy } && AssetShelf.FlavorOf(target) == AssetFlavor.Script)
            {
                byte[] bytes = System.IO.File.ReadAllBytes(source);
                (string text, System.Text.Encoding encoding) = Decoded(bytes);

                ScriptCopy made = copy(text, Path.GetFileNameWithoutExtension(source), Path.GetFileNameWithoutExtension(target));

                if (made.Why is { } stops)
                {
                    Notes.Add(stops);
                }

                if (made.Text != text)
                {
                    // Made new, so nothing that appeared since the name was chosen is written over;
                    // in the encoding it was read in, its byte order mark kept or left out.
                    using var stream = new FileStream(target, FileMode.CreateNew, FileAccess.Write);
                    stream.Write(encoding.GetPreamble());
                    stream.Write(encoding.GetBytes(made.Text));
                    return;
                }
            }

            System.IO.File.Copy(source, target);

            if (AssetDatabase.CopySidecar(source, target) is { } why)
            {
                Notes.Add(why);
            }
        }

        /// <summary>Copies a folder and everything in it to <paramref name="target"/>, or nothing if any of it fails.</summary>
        public void Folder(string source, string target)
        {
            try
            {
                Directory.CreateDirectory(target);

                foreach (string inner in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
                {
                    Directory.CreateDirectory(Path.Combine(target, Path.GetRelativePath(source, inner)));
                }

                // In order, so the scripts of a folder copied are numbered the same every time; a
                // sidecar goes with its file, as a sidecar of its own.
                foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase))
                {
                    if (!Path.GetExtension(file).Equals(AssetDatabase.Sidecar, StringComparison.OrdinalIgnoreCase))
                    {
                        string into = Path.GetDirectoryName(Path.Combine(target, Path.GetRelativePath(source, file)))!;
                        File(file, Target(into, Path.GetFileName(file)));
                    }
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                try
                {
                    Directory.Delete(target, recursive: true);
                }
                catch (Exception again) when (again is IOException or UnauthorizedAccessException)
                {
                    // What could not be taken out stays, and the copy is said to have failed.
                }

                throw;
            }
        }

        /// <summary>
        /// A script's text, and the encoding to write its copy in, as a component's rename reads one:
        /// UTF-8 or UTF-16 after a byte order mark, UTF-8 without one, and a byte a character where
        /// that is not UTF-8, which an eight-bit code page is carried through unchanged by.
        /// </summary>
        private static (string Text, System.Text.Encoding Encoding) Decoded(byte[] bytes)
        {
            if (bytes is [0xEF, 0xBB, 0xBF, ..])
            {
                return (Utf8.GetString(bytes, 3, bytes.Length - 3), Utf8);
            }

            if (bytes is [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..])
            {
                var wide = new System.Text.UnicodeEncoding(bigEndian: bytes[0] == 0xFE, byteOrderMark: true);
                return (wide.GetString(bytes, 2, bytes.Length - 2), wide);
            }

            try
            {
                var plain = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
                return (plain.GetString(bytes), plain);
            }
            catch (System.Text.DecoderFallbackException)
            {
                return (System.Text.Encoding.Latin1.GetString(bytes), System.Text.Encoding.Latin1);
            }
        }

        /// <summary>The names of the scripts under a folder, without <c>.cs</c>.</summary>
        private static HashSet<string> Stems(string folder) => Directory.Exists(folder)
            ? new(Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories).Select(Path.GetFileNameWithoutExtension).OfType<string>(), StringComparer.OrdinalIgnoreCase)
            : new(StringComparer.OrdinalIgnoreCase);

    }

    private static string Full(string root, string path) =>
        Path.GetFullPath(Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar)));

    private static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

    private static string Name(string folder) => folder.Length > 0 ? folder : "the top folder";
}
