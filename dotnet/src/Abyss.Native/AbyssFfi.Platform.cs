using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Abyss.Native;

public static unsafe partial class AbyssFfi
{
    /// <summary>Says something into the engine's log. Both strings are UTF-8 of the given length.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_log_write(
        uint severity,
        byte* target,
        uint targetLength,
        byte* message,
        uint messageLength);

    /// <summary>
    /// Moves a file or a folder, and everything in it, to the platform's trash. The path is UTF-8 of
    /// the given length, and whole.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_trash_put(byte* path, uint pathLength);

    /// <summary>
    /// Reads the text on the platform's clipboard into <paramref name="text"/>, as null-terminated
    /// UTF-8, when <paramref name="capacity"/> holds it; <paramref name="outWritten"/> always gets the
    /// bytes it needs, and <paramref name="outFound"/> zero when there is no text.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_clipboard_text(byte* text, uint capacity, uint* outWritten, uint* outFound);

    /// <summary>Puts UTF-8 text of the given length on the platform's clipboard.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_clipboard_set_text(byte* text, uint textLength);

    /// <summary>Lets go of the platform's clipboard, handing what was copied on where the platform needs it to be.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_clipboard_release();

    /// <summary>Opens a web page's link: in the system's browser, or in a new tab where the game plays in a browser.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_open_link(string url);

    /// <summary>Says whether the browser asks before the game's page is left, nonzero for yes; nothing outside a browser.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_hold_leave(uint held);

    /// <summary>
    /// Calls <paramref name="function"/> of the game's <c>web/&lt;script&gt;.js</c> with <paramref name="args"/>,
    /// UTF-8 holding a JSON array, as call <paramref name="call"/>. <paramref name="outKind"/> gets what the
    /// page said: 0 a value, its JSON text 0 of <see cref="abyss_page_text"/>; 1 a promise, settled later
    /// (<see cref="abyss_page_take_settled"/>); 2 an error, its message text 0.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_page_call(string script, string function, byte* args, uint argsLength, uint call, int* outKind);

    /// <summary>
    /// Calls the static method <paramref name="method"/> of the app's Java class <paramref name="javaClass"/>,
    /// its binary name, with <paramref name="count"/> arguments, for a result of the kind
    /// <paramref name="returns"/> (see <see cref="NativeJavaArgument"/>): a <c>boolean</c>, an <c>int</c>
    /// or a <c>long</c> into <paramref name="outInteger"/>, a <c>float</c> or a <c>double</c> into
    /// <paramref name="outReal"/>, and a <c>String</c>'s UTF-8 or a <c>byte[]</c>'s length into
    /// <paramref name="outLength"/>, -1 for null, its bytes kept for <see cref="abyss_java_result"/>.
    /// Fails with <see cref="AbyssStatus.NoJava"/> anywhere but on Android, and <see cref="AbyssStatus.JavaException"/> with what Java threw.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_java_call(string javaClass, string method, NativeJavaArgument* arguments, uint count, uint returns, long* outInteger, double* outReal, int* outLength);

    /// <summary>Copies what the last call into Java on this thread returned as a <c>String</c>'s UTF-8 or a <c>byte[]</c>, as much as <paramref name="capacity"/> holds; its whole length goes to <paramref name="outWritten"/>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_java_result(byte* output, uint capacity, uint* outWritten);

    /// <summary>
    /// Calls the static method <paramref name="method"/> of the app's Java class <paramref name="javaClass"/>
    /// with <paramref name="count"/> arguments and a <c>net.abyssengine.Reply</c> numbered
    /// <paramref name="call"/>, which Java settles later (<see cref="abyss_java_take_settled"/>). Fails
    /// as <see cref="abyss_java_call"/> does where the call made now does.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_java_call_later(string javaClass, string method, NativeJavaArgument* arguments, uint count, ulong call);

    /// <summary>
    /// Takes the oldest answer Java gave a call made with <see cref="abyss_java_call_later"/>: its number,
    /// 1 into <paramref name="outOk"/> for a value of the kind <paramref name="outKind"/> (as in
    /// <see cref="NativeJavaArgument"/>) or 0 for a failure, its parts as <see cref="abyss_java_call"/>
    /// gives a result's, a failure's message kept as a <c>String</c>'s; <paramref name="outTaken"/> is
    /// zero where Java has answered nothing since.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_java_take_settled(ulong* outCall, int* outOk, uint* outKind, long* outInteger, double* outReal, int* outLength, int* outTaken);

    /// <summary>Binds the static native method <paramref name="method"/> of the app's Java class <paramref name="javaClass"/>, of the JNI signature <paramref name="signature"/>, to <paramref name="function"/>, which takes what the signature says after JNI's environment and the class.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_java_register(string javaClass, string method, string signature, nint function);

    /// <summary>Reads a <c>String</c>, or a <c>byte[]</c> where <paramref name="bytes"/> is not 0, a native method was given with <paramref name="env"/>: its length into <paramref name="outLength"/>, -1 for null, its bytes kept for <see cref="abyss_java_result"/> on this thread.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_java_read(nint env, nint value, uint bytes, int* outLength);

    /// <summary>Takes the oldest settled call to the page: its number, whether it was kept, its text 0 of <see cref="abyss_page_text"/>; <paramref name="outTaken"/> is zero when none has settled.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_page_take_settled(uint* outCall, int* outOk, int* outTaken);

    /// <summary>Takes the oldest call from the page to a <c>[JSExport]</c> method: its number, and its arguments, class and method as texts 0, 1 and 2 of <see cref="abyss_page_text"/>; <paramref name="outTaken"/> is zero when there is none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_page_take_call(uint* outCall, int* outTaken);

    /// <summary>Reads the page's text <paramref name="which"/> of the last call, settled call or call taken, as null-terminated UTF-8, in the two-call shape.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_page_text(uint which, byte* text, uint capacity, uint* outWritten);

    /// <summary>Answers the page's call <paramref name="call"/> to a <c>[JSExport]</c> method: UTF-8 JSON of what it gave where <paramref name="ok"/> is not zero, or why it failed.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_page_resolve(uint call, int ok, byte* text, uint textLength);

    /// <summary>Reads the sequence number of the newest entry in the log, or zero.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_log_latest(ulong* outSequence);

    /// <summary>
    /// Reads the first entry after <paramref name="after"/>, copying its target and message into
    /// <paramref name="text"/> when <paramref name="capacity"/> holds both.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_log_read(
        ulong after,
        NativeLogEntry* outEntry,
        byte* text,
        uint capacity,
        uint* outFound);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_display_apply(nint world, void* settings);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_display(nint world, void* outSettings);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_display_frame_rate(nint world, float* outRate);

    /// <summary>The part of the screen nothing covers, as how far in from each edge it starts, in logical pixels, laid out as <c>abyss_core::display::SafeArea</c>: an iPhone's notch, rounded corners and home bar outside it, and what the game's own views over it cover; none on a desktop.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_display_safe_area(nint world, void* outSafe);

    /// <summary>The part of the screen the device itself leaves, laid out as <c>abyss_core::display::SafeArea</c>: none of the game's own views over it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_display_device_safe_area(nint world, void* outSafe);

    /// <summary>Tells what a view of the game's own over the screen, called by the UTF-8 name at <paramref name="by"/>, covers of it, in logical pixels from each edge; all none once it covers nothing.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_display_set_covered(nint world, byte* by, uint byLen, float top, float right, float bottom, float left);

    /// <summary>How far up from the bottom of the screen a phone's on-screen keyboard reaches, in logical pixels: none while none is shown, and on a desktop.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_display_keyboard(nint world, float* outBottom);

    /// <summary>The refresh rates the game's display shows, highest first: as many as <paramref name="capacity"/> to <paramref name="outRates"/>, how many there are, which may be more, and the one it shows now, 0 where it is not known.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_display_refresh_rates(nint world, float* outRates, uint capacity, uint* outCount, float* outNow);

    /// <summary>The ways the game's screen can be shown, largest first: as many as <paramref name="capacity"/> to <paramref name="outModes"/>, a <c>ScreenModeRecord</c> each, and how many there are, which may be more.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_display_screen_modes(nint world, void* outModes, uint capacity, uint* outCount);

    /// <summary>The screens the game can be shown on, the primary first: as many as <paramref name="capacity"/> to <paramref name="outScreens"/>, a <c>ScreenRecord</c> each, and how many there are; their names one after another to <paramref name="outNames"/> where all fit; and the place of the one it is on now, -1 for none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_display_screens(nint world, void* outScreens, uint capacity, uint* outCount, byte* outNames, uint namesCapacity, uint* outNamesLength, int* outNow);

    /// <summary>Keeps the player's data in a folder, or nowhere where it is null.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_preferences_use_folder(nint world, string? folder);

    /// <summary>Keeps the player's data where a game of this company and product keeps it on this platform.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_preferences_use_game(nint world, string company, string product);

    /// <summary>The player's folder as UTF-8, copied where <paramref name="capacity"/> holds it; its length, and whether there is one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_preferences_folder(nint world, byte* outText, uint capacity, uint* outWritten, uint* outHas);

    /// <summary>Begins the process's session on disk in a folder: its log file, named by <paramref name="name"/>, and its marker.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_session_begin(string folder, string name, string version, uint keep);

    /// <summary>The sessions the begun one found had never ended, a line each, as UTF-8, copied where <paramref name="capacity"/> holds them; their length.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_session_ended(byte* outText, uint capacity, uint* outWritten);

    /// <summary>The session's log file as UTF-8, copied where <paramref name="capacity"/> holds it; its length, none while no session is begun.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_session_log(byte* outText, uint capacity, uint* outWritten);

    /// <summary>Writes what the session's log holds unwritten to its file now.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_session_flush();

    /// <summary>Ends the process's session well: its marker deleted.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_session_end();

    /// <summary>When a file was made, in nanoseconds since the Unix epoch, as its file system keeps it; found zero where it keeps none.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_file_made(string path, out long unixNanoseconds, out byte found);

    /// <summary>Writes bytes as a player's file, whole or not at all.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_preferences_write(nint world, string name, byte* bytes, uint length);

    /// <summary>Reads a player's file: its bytes, kept by the world until the next read, or found zero.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_preferences_read(nint world, string name, byte** outBytes, uint* outLength, uint* outFound);

    /// <summary>Deletes a player's file, saying whether there was one.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_preferences_delete(nint world, string name, uint* outExisted);

    /// <summary>Writes a player's protected file, encrypted with the key the platform keeps safe where it can.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_preferences_write_protected(nint world, string name, byte* bytes, uint length);

    /// <summary>Reads a player's protected file, decrypted: its bytes, kept by the world until the next read, or found zero where there is none or it cannot be opened.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_preferences_read_protected(nint world, string name, byte** outBytes, uint* outLength, uint* outFound);

    /// <summary>Whether the platform keeps the key of the player's protected files safe: one, or zero where it is kept in their folder.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_preferences_protected(nint world, uint* outProtected);

    /// <summary>Encrypts data with a key into a place as long as the data and the format's overhead.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_encrypt(byte* key, uint keyLength, byte* data, uint length, byte* output, uint outputLength);

    /// <summary>Decrypts data with a key into a place as long as the data less the format's overhead, saying whether it could.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_decrypt(byte* key, uint keyLength, byte* data, uint length, byte* output, uint outputLength, uint* outOpened);

    /// <summary>Fills a place with random bytes from the platform.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_random_fill(byte* output, uint length);

    /// <summary>
    /// Asks for a screenshot of the game as the Game view draws it, at a size (the view's own where either is zero),
    /// supersampled, saved as a PNG at <paramref name="path"/> where it is not null and put on the clipboard where
    /// <paramref name="copy"/> is not zero; its number to <paramref name="outId"/>.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_screenshot_take(nint world, uint width, uint height, uint supersample, string? path, uint copy, uint* outId);

    /// <summary>Takes the oldest screenshot taken: its number and whether it was kept; <paramref name="outTaken"/> is zero when none has been.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_screenshot_finished(nint world, uint* outId, int* outKept, int* outTaken);

    /// <summary>
    /// Starts recording a video of the game as the Game view draws it into the MP4 at <paramref name="path"/>: so many pictures a
    /// second, of a quality (0 Low, 1 Medium, 2 High), its clock stepped where <paramref name="steady"/> is not zero, its sound kept
    /// where <paramref name="sound"/> is not zero, the mouse cursor drawn into it where <paramref name="cursor"/> is not zero; its
    /// number to <paramref name="outId"/>.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_record_start(nint world, string path, uint fps, uint quality, uint steady, uint sound, uint cursor, uint* outId);

    /// <summary>Stops the video being recorded, which is finished once its last pictures are in.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_record_stop(nint world);

    /// <summary>Whether a video is being recorded (0 none, 1 recording, 2 being finished), and how many seconds of it are kept.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_record_state(nint world, uint* outState, double* outSeconds);

    /// <summary>Takes the oldest video finished: its number, its pictures, whether it was written and its path; <paramref name="outTaken"/> is zero when none has been, or when its path needs more than <paramref name="capacity"/> bytes.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_record_finished(nint world, uint* outId, ulong* outPictures, int* outWritten, byte* outPath, uint capacity, uint* outPathWritten, int* outTaken);

    /// <summary>A game's icon at one size, as a PNG.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_icon_png(string path, uint size, byte* output, uint capacity, uint* outWritten);

    /// <summary>A game's icon at one size, as four bytes a pixel.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_icon_pixels(string path, uint size, byte* output, uint capacity);

    /// <summary>A Mac app's icon at one size, its layers on Apple's plate, as a PNG: <c>background</c> null for <c>color</c>, <c>0xRRGGBBAA</c>.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_icon_mac_png(string? background, uint color, string? foreground, uint size, byte* output, uint capacity, uint* outWritten);

    /// <summary>A Mac app's icon at one size, as four bytes a pixel.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_icon_mac_pixels(string? background, uint color, string? foreground, uint size, byte* output, uint capacity);

    /// <summary>An iOS app's icon at one size, its layers filling an opaque square, as a PNG: <c>background</c> null for <c>color</c>, <c>0xRRGGBBAA</c>.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_icon_ios_png(string? background, uint color, string? foreground, uint size, byte* output, uint capacity, uint* outWritten);

    /// <summary>An iOS app's icon at one size, cut as a home screen shows it, as four bytes a pixel.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_icon_ios_pixels(string? background, uint color, string? foreground, uint size, byte* output, uint capacity);

    /// <summary>One layer of a Mac app's icon of Apple's newer layers, as a PNG, the image filling it, or <c>foreground</c> not 0 fitted in it.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_icon_mac_layer_png(string path, uint size, uint foreground, byte* output, uint capacity, uint* outWritten);

    /// <summary>One layer of an Android app's adaptive icon at one density's size, as a PNG, <c>inset</c> not 0 to fill its middle 72 dp.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_icon_android_layer_png(string path, uint size, uint inset, byte* output, uint capacity, uint* outWritten);

    /// <summary>An Android app's adaptive icon as a launcher shows it, cut by a circle, as four bytes a pixel.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_icon_android_pixels(string? background, uint color, uint inset, string? foreground, uint size, byte* output, uint capacity);

    /// <summary>Starts recording the engine's side of each frame's time, or stops it; see <c>abyss_core::profile</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_profile_record(nint world, uint recording);

    /// <summary>Has the GPU's time recorded with the rest, by camera and by pass, or not; see <c>abyss_core::profile::gpu</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_profile_gpu(nint world, uint wanted);

    /// <summary>The number of the frame being timed, the session it is in, and whether one is.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_profile_frame(nint world, ulong* outFrame, uint* outSession, uint* outFound);

    /// <summary>Takes the profile's records not taken yet, oldest first, as many whole ones as fit, and how long the next one left is.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_profile_take(nint world, byte* buffer, uint capacity, uint* outWritten, uint* outNext);

    /// <summary>Passes on the host's own records of its side of the frames, written for a session.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_profile_push(nint world, uint session, byte* records, uint length);
}
