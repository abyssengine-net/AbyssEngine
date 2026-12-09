namespace Abyss.Core;

/// <summary>
/// What a project's settings declared in code are called on disk and in Project Settings, worked out
/// here once, for the source generator that checks them and for the world that registers them.
/// </summary>
/// <remarks>
/// A struct's title is its page's - <c>Physics 2D</c> - and its file is the title in small letters,
/// each run of anything but a letter or a digit one hyphen: <c>settings/physics-2d.json</c>. The
/// engine's own pages and files are not to be had.
/// </remarks>
internal static class ProjectSettingsNames
{
    /// <summary>The files the engine keeps in a game's <c>settings</c> folder itself, and one it will.</summary>
    internal static readonly string[] ReservedFiles =
    [
        "addons", "addressables", "audio", "build", "input", "layers", "localization", "multiplayer", "packages", "player", "project", "shader-variants", "sorting", "tags", "time", "ui",
    ];

    /// <summary>The engine's own pages of Project Settings.</summary>
    internal static readonly string[] ReservedTitles = ["Player", "Input", "Layers", "Time", "Multiplayer", "UI", "Localization", "Add-ons", "Shader Variants", "Version Control"];

    /// <summary>The file a title's settings are kept in, without <c>.json</c>: <c>Physics 2D</c> is <c>physics-2d</c>.</summary>
    internal static string FileOf(string title)
    {
        var kept = new System.Text.StringBuilder(title.Length);
        bool joined = false;
        foreach (char letter in title)
        {
            if (letter < 128 && char.IsLetterOrDigit(letter))
            {
                if (joined && kept.Length > 0)
                {
                    kept.Append('-');
                }

                kept.Append(char.ToLowerInvariant(letter));
                joined = false;
            }
            else
            {
                joined = true;
            }
        }

        return kept.ToString();
    }

    /// <summary>Why settings cannot be called <paramref name="title"/> and kept in <paramref name="name"/>; null where they can.</summary>
    internal static string? WhyNot(string title, string name)
    {
        if (title.Trim().Length == 0)
        {
            return "Project settings need a title, which their page is called";
        }

        if (System.Array.Exists(ReservedTitles, reserved => string.Equals(reserved, title.Trim(), System.StringComparison.OrdinalIgnoreCase)))
        {
            return $"\"{title}\" is a page of the engine's own in Project Settings";
        }

        if (name.Length == 0 || FileOf(name) != name)
        {
            return $"\"{name}\" is no file's name: small letters and digits, a hyphen between words";
        }

        if (System.Array.IndexOf(ReservedFiles, name) >= 0)
        {
            return $"settings/{name}.json is a file of the engine's own";
        }

        return null;
    }
}
