using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App;

/// <summary>
/// A build on the editor's launcher in a Linux dock, by Unity's launcher entry: an <c>Update</c> signal on the session
/// bus naming the editor's desktop file, which KDE Plasma's task manager, Ubuntu's dock and others draw as a bar over
/// its icon, and its <c>urgent</c> as asking for attention, for a failure unseen. Sent through GLib's GDBus, which a
/// desktop with such a dock has, built from GVariants made one by one rather than GLib's calls of many arguments,
/// which a call from .NET cannot make. Where GLib or the session bus is missing, there is none, and nothing is shown.
/// </summary>
/// <remarks>
/// The entry has no bar for a build that cannot say how far it is, so the bar stays where it was last told:
/// shown while the build is under way, as far as the pack got before the player is compiled.
/// </remarks>
[SupportedOSPlatform("linux")]
internal sealed unsafe partial class LinuxLauncher : ITaskbarPlatform, IDisposable
{
    private const string Gio = "libgio-2.0.so.0";
    private const string GLib = "libglib-2.0.so.0";
    private const string GObject = "libgobject-2.0.so.0";

    /// <summary><c>G_BUS_TYPE_SESSION</c>.</summary>
    private const int SessionBus = 2;

    private const string ObjectPath = "/net/nullsoftware/AbyssEditor";
    private const string Face = "com.canonical.Unity.LauncherEntry";

    private readonly string _application;
    private nint _connection;
    private double _fraction;

    private LinuxLauncher(nint connection, string application)
    {
        _connection = connection;
        _application = application;
    }

    /// <summary>
    /// The launcher of the editor's desktop file, <paramref name="desktopFile"/>, on the session bus; null where GLib
    /// or the bus is missing.
    /// </summary>
    public static LinuxLauncher? Open(string desktopFile)
    {
        try
        {
            nint error = 0;
            nint connection = BusGetSync(SessionBus, 0, &error);
            Free(error);
            return connection == 0 ? null : new LinuxLauncher(connection, $"application://{desktopFile}");
        }
        catch (Exception missing) when (missing is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    /// <inheritdoc/>
    public bool Show(TaskbarProgress progress)
    {
        if (_connection == 0)
        {
            return false;
        }

        if (progress.State is TaskbarState.Progress)
        {
            _fraction = progress.Fraction;
        }
        else if (progress.State is not TaskbarState.Working)
        {
            _fraction = 0;
        }

        nint* entries = stackalloc nint[3];
        entries[0] = Entry("progress", NewDouble(_fraction));
        entries[1] = Entry("progress-visible", NewBoolean(progress.State is TaskbarState.Working or TaskbarState.Progress ? 1 : 0));
        entries[2] = Entry("urgent", NewBoolean(progress.State is TaskbarState.Failed ? 1 : 0));

        // (sa{sv}): the application's address, then what changed. Each GVariant made here is floating, taken by what
        // holds it, and the whole by the signal.
        nint* both = stackalloc nint[2];
        both[0] = NewString(_application);
        both[1] = NewArray(0, entries, 3);
        nint error = 0;
        int sent = EmitSignal(_connection, null, ObjectPath, Face, "Update", NewTuple(both, 2), &error);
        Free(error);
        return sent != 0;
    }

    /// <inheritdoc/>
    public bool TakeLost() => false;

    /// <summary>Sends what is queued, the last word that takes the bar away among it, and lets go of the bus.</summary>
    public void Dispose()
    {
        if (_connection == 0)
        {
            return;
        }

        nint error = 0;
        _ = FlushSync(_connection, 0, &error);
        Free(error);
        Unref(_connection);
        _connection = 0;
    }

    private static nint Entry(string key, nint value) => NewDictEntry(NewString(key), NewVariant(value));

    private static void Free(nint error)
    {
        if (error != 0)
        {
            ErrorFree(error);
        }
    }

    [LibraryImport(Gio, EntryPoint = "g_bus_get_sync")]
    private static partial nint BusGetSync(int type, nint cancellable, nint* error);

    [LibraryImport(Gio, EntryPoint = "g_dbus_connection_emit_signal", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int EmitSignal(nint connection, string? destination, string path, string face, string signal, nint parameters, nint* error);

    [LibraryImport(Gio, EntryPoint = "g_dbus_connection_flush_sync")]
    private static partial int FlushSync(nint connection, nint cancellable, nint* error);

    [LibraryImport(GObject, EntryPoint = "g_object_unref")]
    private static partial void Unref(nint made);

    [LibraryImport(GLib, EntryPoint = "g_error_free")]
    private static partial void ErrorFree(nint error);

    [LibraryImport(GLib, EntryPoint = "g_variant_new_string", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint NewString(string text);

    [LibraryImport(GLib, EntryPoint = "g_variant_new_double")]
    private static partial nint NewDouble(double value);

    [LibraryImport(GLib, EntryPoint = "g_variant_new_boolean")]
    private static partial nint NewBoolean(int value);

    [LibraryImport(GLib, EntryPoint = "g_variant_new_variant")]
    private static partial nint NewVariant(nint value);

    [LibraryImport(GLib, EntryPoint = "g_variant_new_dict_entry")]
    private static partial nint NewDictEntry(nint key, nint value);

    [LibraryImport(GLib, EntryPoint = "g_variant_new_array")]
    private static partial nint NewArray(nint type, nint* children, nuint count);

    [LibraryImport(GLib, EntryPoint = "g_variant_new_tuple")]
    private static partial nint NewTuple(nint* children, nuint count);
}
