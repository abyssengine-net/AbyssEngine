using Abyss.Core;
using NativeFileDialogNET;

namespace Abyss.Editor.App;

/// <summary>
/// Asking somebody for a file, through the operating system's own dialog.
/// </summary>
/// <remarks>
/// <para>
/// <b>This is the one thing the interface library deliberately does not do.</b> Dear ImGui draws
/// inside one window and has no way to ask the platform for a file, so an ImGui editor either
/// draws its own file browser - which is a different file browser from every other application on
/// the machine, with none of the places, history or typing a person already knows - or it calls
/// the platform. This calls the platform.
/// </para>
/// <para>
/// <b>Off the engine's thread, and that is the whole design.</b> A native file dialog runs a modal
/// message loop of its own until somebody answers it. Called from inside the frame callback it
/// would stop the loop, so the editor would stop rendering, and Windows would paint it over as a
/// window that has stopped responding - for as long as somebody took to find a folder. So each
/// dialog gets a thread, the frame loop keeps running behind it, and the answer arrives as work
/// posted back for the next frame to drain.
/// </para>
/// <para>
/// <b>The thread is single-apartment on purpose.</b> The library initializes COM as
/// apartment-threaded, which fails outright on a thread that already joined the multi-threaded
/// apartment - and the pool's threads have. A thread created for this can be told what to be
/// before it starts, which is the only moment it can be told.
/// </para>
/// </remarks>
internal static class Files
{
    /// <summary>What a scene file is called, and what it is offered as.</summary>
    private const string SceneKind = "Abyss scene";

    /// <summary>The extensions, as the dialog wants them: no dots, comma separated.</summary>
    private const string SceneExtensions = "scene";

    /// <summary>What a new scene is called until somebody names it, as its heading in the hierarchy is.</summary>
    private const string Untitled = "Untitled.scene";

    /// <summary>Whether a dialog is already up. One at a time, from anywhere.</summary>
    private static int _open;

    /// <summary>Whether a dialog is on screen right now.</summary>
    /// <remarks>
    /// Read by the editor so a menu item that would open a second one can be disabled rather than
    /// quietly doing nothing - the two are the same behavior and only one of them says so.
    /// </remarks>
    public static bool Busy => Volatile.Read(ref _open) != 0;

    /// <summary>Asks for a scene to open, and calls back with the path or with null.</summary>
    /// <param name="startIn">Where to start looking, or null for wherever the platform chooses.</param>
    /// <param name="chosen">
    /// Called on the dialog's own thread with the answer, or with null if it was canceled or
    /// another dialog was already open. Whatever it does has to be safe to do from there.
    /// </param>
    public static void AskToOpen(string? startIn, Action<string?> chosen) =>
        Ask(chosen, () => new NativeFileDialog().SelectFile().AddFilter(SceneKind, SceneExtensions), startIn, Untitled);

    /// <summary>Asks where to write a scene, and calls back with the path or with null.</summary>
    public static void AskToSave(string? startIn, string? suggested, Action<string?> chosen) =>
        Ask(
            chosen,
            () => new NativeFileDialog().SaveFile().AddFilter(SceneKind, SceneExtensions),
            startIn,
            suggested is { Length: > 0 } name ? name : Untitled);

    /// <summary>Asks for a package's file to add to the registry, and calls back with the path or with null.</summary>
    public static void AskForPackage(Action<string?> chosen) =>
        Ask(chosen, () => new NativeFileDialog().SelectFile().AddFilter("Abyss package", PackageArchive.Extension.TrimStart('.')), null, string.Empty);

    /// <summary>Asks for a folder, starting in <paramref name="startIn"/>, and calls back with the path or with null.</summary>
    public static void AskForFolder(string? startIn, Action<string?> chosen) =>
        Ask(chosen, () => new NativeFileDialog().SelectFolder(), startIn is not null && Directory.Exists(startIn) ? startIn : null, string.Empty);

    /// <summary>The extensions a keystore has: Java's own, and PKCS #12's.</summary>
    private const string Keystores = "keystore,jks,p12";

    /// <summary>Asks for a keystore, an Android app's release key's, and calls back with the path or with null.</summary>
    public static void AskForKeystore(string? startIn, Action<string?> chosen) =>
        Ask(chosen, () => new NativeFileDialog().SelectFile().AddFilter("Keystore", Keystores), startIn is not null && Directory.Exists(startIn) ? startIn : null, string.Empty);

    /// <summary>Asks for a Google Play service account's JSON key, and calls back with the path or with null.</summary>
    public static void AskForGooglePlayKey(string? startIn, Action<string?> chosen) =>
        Ask(chosen, () => new NativeFileDialog().SelectFile().AddFilter("Google Play key", "json"), startIn is not null && Directory.Exists(startIn) ? startIn : null, string.Empty);

    /// <summary>Asks for an App Store Connect API key, its <c>.p8</c> file, and calls back with the path or with null.</summary>
    public static void AskForApiKey(string? startIn, Action<string?> chosen) =>
        Ask(chosen, () => new NativeFileDialog().SelectFile().AddFilter("App Store Connect API key", "p8"), startIn is not null && Directory.Exists(startIn) ? startIn : null, string.Empty);

    /// <summary>Asks where to make a keystore, suggesting <paramref name="suggested"/>, and calls back with the path or with null.</summary>
    public static void AskToSaveKeystore(string? startIn, string suggested, Action<string?> chosen) =>
        Ask(chosen, () => new NativeFileDialog().SaveFile().AddFilter("Keystore", Keystores), startIn is not null && Directory.Exists(startIn) ? startIn : null, suggested);

    /// <summary>Asks where to write a spreadsheet, suggesting <paramref name="suggested"/>, <c>General.csv</c>, and calls back with the path or with null.</summary>
    public static void AskToSaveSheet(string suggested, Action<string?> chosen) =>
        Ask(chosen, () => new NativeFileDialog().SaveFile().AddFilter("Spreadsheet", Path.GetExtension(suggested).TrimStart('.')), null, suggested);

    /// <summary>Asks for spreadsheets to read, one or several, and calls back with their paths, none where it was canceled.</summary>
    public static void AskForSheets(Action<IReadOnlyList<string>> chosen)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        Run<string[]>(
            () =>
            {
                using NativeFileDialog dialog = new NativeFileDialog().SelectFile().AllowMultiple().AddFilter("Spreadsheet", "csv,tsv");
                return dialog.Open(out string[]? paths, null, string.Empty) == DialogResult.Okay ? paths : null;
            },
            paths => chosen(paths ?? []));
    }

    /// <summary>Runs one dialog on a thread of its own and reports what came back.</summary>
    private static void Ask(
        Action<string?> chosen,
        Func<NativeFileDialog> build,
        string? startIn,
        string suggested)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        Run(
            () =>
            {
                using NativeFileDialog dialog = build();
                return dialog.Open(out string? path, startIn, suggested) == DialogResult.Okay ? path : null;
            },
            chosen);
    }

    /// <summary>Shows a dialog on a thread of its own, one at a time, and reports what came back: null where it was canceled, failed or another was up.</summary>
    private static void Run<T>(Func<T?> show, Action<T?> chosen)
        where T : class
    {
        if (Interlocked.Exchange(ref _open, 1) == 1)
        {
            chosen(null);
            return;
        }

        var thread = new Thread(() =>
        {
            T? answer = null;

            try
            {
                answer = show();
            }
            catch (Exception error)
            {
                // A dialog that cannot open is not worth taking the editor down for, and there is
                // nowhere to throw to: this is the top of its own thread.
                Log.Write(LogSeverity.Error, Program.LogSource, $"the file dialog failed: {error}");
            }
            finally
            {
                Volatile.Write(ref _open, 0);
            }

            chosen(answer);
        })
        {
            IsBackground = true,
            Name = "file dialog",
        };

        // Before Start, because it cannot be said afterwards, and only where it means anything:
        // an apartment is a Windows idea and so is the failure it avoids. See the type's docs.
        if (OperatingSystem.IsWindows())
        {
            thread.SetApartmentState(ApartmentState.STA);
        }

        thread.Start();
    }
}
