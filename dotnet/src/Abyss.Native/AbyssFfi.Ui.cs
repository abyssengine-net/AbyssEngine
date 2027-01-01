using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Abyss.Native;

public static unsafe partial class AbyssFfi
{
    /// <summary>Makes an element's text a table's entry, the table by its identity's sixteen bytes as a <c>Guid</c> writes them, filled in with its arguments: now, and again as the language changes; nothing done where it says that already.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_localize(nint world, ulong entity, byte* table, uint entry, string name, byte* arguments, ulong argumentsLength);

    /// <summary>Stops filling an element's text from the game's strings: it says what it was written as again.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_unlocalize(nint world, ulong entity);

    /// <summary>The sizes of the event and the wanted document a game's interface crosses in, so mirrors can be checked.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_layout(uint* outEventSize, uint* outWantedSize);

    /// <summary>Shows the tree under a root as the UI document an entity's UI Document shows.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_show(nint world, ulong root, ulong owner);

    /// <summary>Every UI Document and the root of the document shown for it; kept by the world until the next call.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_wanted(nint world, void** outWanted, uint* outCount);

    /// <summary>Draws a draft scene on the canvas: into a paint texture of a size, laid out as a screen of a size.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_canvas_show(nint world, ulong scene, uint texture, uint width, uint height, float screenWidth, float screenHeight);

    /// <summary>Stops drawing the canvas, its copy taken away.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_canvas_hide(nint world);

    /// <summary>The elements of the draft drawn under a point of the canvas's picture, as shares of its size, the one on top first; a null buffer asks how many.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_canvas_pick(nint world, float x, float y, ulong* outElements, uint capacity, uint* outWritten, uint* outTotal);

    /// <summary>Where an element of the draft is drawn on the canvas: its four corners as shares of the picture's size, and whether it is drawn.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_canvas_corners(nint world, ulong element, float* outCorners, uint* outDrawn);

    /// <summary>Each field of an element of the draft a stylesheet's rule sets as it is drawn on the canvas, with the rule, as JSON.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_canvas_rules(nint world, ulong element, byte* output, uint capacity, uint* written);

    /// <summary>Takes a template's instance built under an element into the document that element is part of, writing that document's root.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_show_template(nint world, ulong root, ulong* host);

    /// <summary>Every rule of the document's sheets applying to an element drawn on the canvas, with the elements of the draft it applies to, as JSON.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_canvas_matched(nint world, byte* output, uint capacity, uint* written);

    /// <summary>What a selector can name an element of the draft by on the canvas - its kind, its name, its classes - as JSON, or <c>null</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_canvas_named(nint world, ulong element, byte* output, uint capacity, uint* written);

    /// <summary>Holds an element of the draft in states on the canvas, a bit each, or lets it go with none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_canvas_hold(nint world, ulong element, uint states);

    /// <summary>How an element of the draft is laid out on the canvas, in the document's pixels: seven numbers, and the element drawn for it, zero where none is.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_canvas_laid(nint world, ulong element, float* outLaid, ulong* outDrawn);

    /// <summary>The entities of the UI document shown under a root, the root first; kept by the world until the next call.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_parts(nint world, ulong root, ulong** outParts, uint* outCount);

    /// <summary>What the shown UI documents' elements did since the last call; kept by the world until the next call.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_events(nint world, void** outEvents, uint* outCount);

    /// <summary>An element's text as UTF-8, copied where <paramref name="capacity"/> holds it; its length, and whether it has text.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_text(nint world, ulong entity, byte* outText, uint capacity, uint* outWritten, uint* outHas);

    /// <summary>Shows an instance asked for as a UI document in the frame it is built; owner zero forgets it, root zero forgets all.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_expect(nint world, ulong root, ulong owner);

    /// <summary>Gives an element the interface's focus (zero only asks), and says which has it now.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_focus(nint world, ulong entity, ulong* outFocused);

    /// <summary>The text or number field being typed into, zero for none: its keys, how many times a keyboard was asked for, and its rect in four floats.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_ui_typing(nint world, ulong* outField, uint* outKeys, uint* outAsked, float* outRect);

    /// <summary>Engages a panel in the world (zero only asks), and says which is engaged now.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_engage(nint world, ulong panel, ulong* outEngaged);

    /// <summary>Lets go of the panel in the world engaged; one where one was.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_release(nint world, uint* outReleased);

    /// <summary>The panel in the world in front of the player, which Submit engages; zero for none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_panel_in_front(nint world, ulong* outPanel);

    /// <summary>A stylesheet's rules, as JSON, each with where it and its declarations are written. Needs no world.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_sheet_outline(byte* text, uint length, byte* output, uint capacity, uint* outWritten);

    /// <summary>Why a selector is none flair reads, nested in a rule or not; empty where it is one. Needs no world.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_selector_problem(byte* selector, uint length, uint nested, byte* output, uint capacity, uint* outWritten);

    /// <summary>Every property a stylesheet's rule can set, as JSON.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_sheet_properties(nint world, byte* output, uint capacity, uint* outWritten);

    /// <summary>What a rule of a stylesheet sets, as JSON.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_sheet_values(nint world, byte* text, uint length, uint rule, byte* output, uint capacity, uint* outWritten);

    /// <summary>A stylesheet's text with an edit done to it, and one; or why it cannot be, and zero.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_sheet_edit(nint world, byte* text, uint length, byte* edit, uint editLength, byte* output, uint capacity, uint* outWritten, uint* outDone);

    /// <summary>Why a value is none flair reads for a property; empty where it is one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_sheet_value_problem(nint world, byte* css, uint cssLength, byte* value, uint valueLength, byte* output, uint capacity, uint* outWritten);

    /// <summary>Writes to <paramref name="outRevealed"/> whether an element's typewriter has shown its last letter: one if it has, or it has no typewriter, zero if not.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_text_revealed(nint world, ulong entity, uint* outRevealed);

    /// <summary>Shows all of an element's text at once where its typewriter is revealing it; it says it is revealed as it is next drawn.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_reveal_text(nint world, ulong entity);

    /// <summary>Presses an element as a click on it would: for a test of a game's interface.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_simulate_click(nint world, ulong entity);

    /// <summary>Gives an element the <paramref name="length"/> bytes of UTF-8 at <paramref name="text"/>, making it a text element where it was none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_set_text(nint world, ulong entity, byte* text, uint length);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_set_image(nint world, ulong entity, ulong image, float* region);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_move(nint world, ulong entity, float x, float y);

    /// <summary>Gives back to an element's stylesheets what the game's code set on it of the fields named, one to a line, as a tween names them.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_clear_style(nint world, ulong entity, string fields);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_pointer(nint world, float* outAt, uint* outOn);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_open(nint world, ulong first, ulong last, uint modal, int sortOrder, ulong* outOwner);

    /// <summary>Adds (1), takes away (2) or toggles (3) one of an element's classes, its name the <paramref name="length"/> bytes of UTF-8 at <paramref name="name"/>, or asks after it (0); whether it has it after.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_class(nint world, ulong entity, byte* name, uint length, uint change, uint* outHas);

    /// <summary>The value an element holds - a toggle's, one or zero, a slider's, a dropdown's picked option's place, a number field's number - and what holds it: zero none, one a toggle, two a slider, three a dropdown, four a number field.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_value(nint world, ulong entity, double* outValue, uint* outKind);

    /// <summary>Sets the value an element holds: a toggle on for anything but zero, a slider to it kept in its range, a number field to it kept as the field keeps one; its class is not told.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_set_value(nint world, ulong entity, double value);

    /// <summary>Whether a text field shows a bullet for each character: one if it does, zero if not.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_password(nint world, ulong entity, byte* outPassword);

    /// <summary>Has a text field show a bullet for each character where <paramref name="password"/> is not zero, or its text again; its class is not told.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_set_password(nint world, ulong entity, byte password);

    /// <summary>A dropdown's options' words, in order, each ended by U+001E, as UTF-8 where <paramref name="capacity"/> bytes hold them; <paramref name="outWritten"/> how many bytes they are.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_dropdown_options(nint world, ulong entity, byte* outText, uint capacity, uint* outWritten);

    /// <summary>Gives a dropdown the options whose words are the <paramref name="length"/> bytes of UTF-8 at <paramref name="words"/>, each ended by U+001E.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_dropdown_set_options(nint world, ulong entity, byte* words, uint length);

    /// <summary>Opens a dropdown's list for one, closes it for zero, or only asks above one; writes whether it is open after.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_dropdown_open(nint world, ulong entity, uint open, uint* outOpen);

    /// <summary>Mirrors a node the game spawned, and what is under it, while the game is shown right to left, for not zero; or no longer, for zero.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_mirror(nint world, ulong entity, uint mirrored);

    /// <summary>Says the game is on a touch screen for one, or not for zero, or only asks above one; writes whether it is taken to be after.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_touch(nint world, uint touch, uint* outTouch);

    /// <summary>Gives the project's interface a theme: the stylesheet the <paramref name="length"/> bytes of JSON at <paramref name="json"/> name, or none for <c>null</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_set_theme(nint world, byte* json, uint length);

    /// <summary>Reads the stylesheet at the path of the <paramref name="length"/> bytes of UTF-8 at <paramref name="path"/> again, and restyles what it styles.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_reload_style_sheet(nint world, byte* path, uint length);

    /// <summary>Lays a game's interface out for a reference resolution, scaled with the screen from there.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_set_reference(nint world, float width, float height, float matchHeight, uint on);

    /// <summary>Whether glass that shows everything behind it shows the interface under it, <paramref name="shows"/> not zero, or the scene alone.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_set_glass(nint world, uint shows);

    /// <summary>Holds the copy a UI document's canvas draws for a draft's animator a time into a clip.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_canvas_pose(nint world, ulong entity, ulong clip, float time, uint* outFound);

    /// <summary>Lets go of the copy held a time into a clip.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_canvas_pose_end(nint world, ulong entity, uint* outFound);

    /// <summary>Makes the font a bitmap font's importer describes - <c>spec</c>, JSON, its pages by their paths - and writes it to the file <c>output</c>, as an OpenType font. No world; any thread.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_image_font_build(string spec, string output);

    /// <summary>Writes the size of the picture file at <c>path</c>, read from what it says before its pixels. No world; any thread.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_picture_size(string path, uint* outWidth, uint* outHeight);

    /// <summary>Writes the picture file at <c>path</c> as its pixels, four bytes each, to <c>output</c>, which holds exactly as many as its size makes. No world; any thread.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_picture_pixels(string path, byte* output, ulong capacity);

    /// <summary>Writes <c>pixels</c>, <c>width</c> by <c>height</c>, four bytes each, to the file <c>path</c> as a PNG. No world; any thread.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_picture_write_png(string path, byte* pixels, ulong length, uint width, uint height);

    /// <summary>Says the font imported from the project's file <c>path</c> is kept at <c>kept</c>, so a sheet naming the file reads it, and has it read again where it has been read.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_font_imported(nint world, string path, string kept);

    /// <summary>Has an element's text drawn in the font at <c>path</c>, a path as the engine names one: a font file's, or one an importer made of a file.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_set_font(nint world, ulong entity, string path);
}
