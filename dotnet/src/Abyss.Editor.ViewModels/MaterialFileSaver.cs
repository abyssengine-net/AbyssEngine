using System.Collections.Concurrent;
using Abyss.Core;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Writes a material file's material back to the file when it is edited, and remembers what it
/// wrote, so the file heard saved is not taken for somebody else's change.
/// </summary>
/// <remarks>
/// <para>
/// <b>An edit is saved as it is made</b>, as the inspector writes a component as it is typed: the
/// file is the material, and a material that says one thing in the world and another on the disk
/// would be lost the moment the editor closed. A drag writes the file once a frame it changes it,
/// which for a file of a few hundred bytes is nothing a disk notices; one whose text would not
/// change is not written at all.
/// </para>
/// <para>
/// <b>Any thread.</b> The engine thread saves after it writes the material; the interface asks
/// <see cref="Wrote"/> when the platform says the file changed.
/// </para>
/// </remarks>
public sealed class MaterialFileSaver
{
    private const string Source = "material";

    private readonly ConcurrentDictionary<string, string> _written = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The asset root on disk, which a material's path is under; empty where nothing is written.</summary>
    public string Root { get; set; } = string.Empty;

    /// <summary>Writes a material to its file, if it was read out of one. Engine thread.</summary>
    /// <returns>Whether the file was written: false for a material with no file, or one whose file says it already.</returns>
    public bool Save(World world, MaterialId material)
    {
        ArgumentNullException.ThrowIfNull(world);

        string path;
        string text;
        try
        {
            path = world.PathOf(material);
            if (!MaterialFiles.Is(path) || Root.Length == 0)
            {
                return false;
            }

            text = world.MaterialFileText(material);
        }
        catch (AbyssException)
        {
            // Gone, or let go of: there is nothing to say of it.
            return false;
        }

        return Write(path, text);
    }

    /// <summary>Writes a material file's text, unless the file says it already.</summary>
    /// <param name="path">The file, by its path under the asset root.</param>
    /// <param name="text">What it should say.</param>
    /// <returns>Whether the file was written.</returns>
    public bool Write(string path, string text)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(text);

        if (Root.Length == 0)
        {
            return false;
        }

        string disk = OnDisk(path);
        try
        {
            if (File.Exists(disk) && File.ReadAllText(disk) == text)
            {
                _written[path] = text;
                return false;
            }

            _written[path] = text;
            File.WriteAllText(disk, text);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, Source, $"{path} could not be saved: {error.Message}");
            return false;
        }
    }

    /// <summary>Whether a material file says what this wrote to it last, so hearing it changed is hearing this.</summary>
    public bool Wrote(string path, string text) =>
        _written.TryGetValue(path, out string? last) && string.Equals(last, text, StringComparison.Ordinal);

    /// <summary>What a material file says on disk now, or null where it cannot be read.</summary>
    public string? Read(string path)
    {
        try
        {
            return Root.Length == 0 ? null : File.ReadAllText(OnDisk(path));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Each package's folder, by id, which a package's material is under: a new one given as packages
    /// come and go, so a thread reading it reads one or the other whole.
    /// </summary>
    public IReadOnlyDictionary<string, string> Packages { get; set; } = new Dictionary<string, string>();

    /// <summary>The whole path of a file under the asset root, or under its package's <c>assets</c>.</summary>
    public string OnDisk(string path)
    {
        (string? package, string inside) = PackagePath.Split(path);
        string root = package is not null && Packages.TryGetValue(package, out string? folder) ? Path.Combine(folder, "assets") : Root;
        return Path.Combine(root, inside.Replace('/', Path.DirectorySeparatorChar));
    }
}
