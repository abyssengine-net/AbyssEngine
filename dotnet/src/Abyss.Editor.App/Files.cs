using Abyss.Core;
using Abyss.Tooling;
using NativeFileDialogNET;

namespace Abyss.Editor.App;

/// <summary>
/// Asking a person for a file, through the system's own dialog.
/// </summary>
/// <remarks>
/// <para>
/// Dear ImGui draws inside one window and cannot ask the system for a file, so an ImGui editor either
/// draws its own file browser, unlike every other application on the machine and without its places,
/// history or typing, or calls the system. This calls the system.
/// </para>
/// <para>
/// It runs off the engine thread. A native file dialog runs its own modal message loop until
/// answered; called inside the frame callback it would stop rendering, and Windows would show the
/// editor as not responding for as long as the person took. So each dialog gets a thread, the frame
/// loop keeps running, and the answer is posted back for the next frame.
/// </para>
/// <para>
/// The thread is single-threaded apartment on purpose: the library initializes COM as
/// apartment-threaded, which fails on a thread already in the multi-threaded apartment, as pool
/// threads are, and a new thread can only be set before it starts.
/// </para>
/// <para>
/// On a Mac the thread hands the dialog to the main thread and waits for its answer
/// (<see cref="MainQueue"/>): AppKit makes a panel's window on the main thread alone, and from any
/// other throws an exception nothing catches ("NSWindow should only be instantiated on the main
/// thread"), which ended the editor at every dialog.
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

    /// <summary>Asks for a file of heights another tool wrote, for a Terrain, and calls back with the path or with null.</summary>
    public static void AskForHeights(Action<string?> chosen) =>
        Ask(chosen, () => new NativeFileDialog().SelectFile().AddFilter("Heights", "png,raw,r16"), null, string.Empty);

    /// <summary>Asks where to write a Terrain's heights, suggesting <paramref name="suggested"/>, and calls back with the path or with null.</summary>
    public static void AskToSaveHeights(string suggested, Action<string?> chosen) =>
        Ask(chosen, () => new NativeFileDialog().SaveFile().AddFilter("Heights", "png,raw,r16"), null, suggested);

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
                answer = OperatingSystem.IsMacOS() ? MainQueue.Run(show) : show();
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
