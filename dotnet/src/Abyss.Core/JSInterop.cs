using System.Buffers;
using System.ComponentModel;
using System.Text;
using System.Text.Json;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// Marks a <c>static partial</c> method whose body the engine writes: in a game playing in a browser
/// it calls the function of the same name, camel-cased, that the game's <c>web/&lt;Class&gt;.js</c>
/// exports — <c>Ads.ShowRewarded</c> calls <c>showRewarded</c> in <c>web/Ads.js</c> — and in the
/// editor and a desktop build the same method of its class's stand-in
/// (<see cref="JSStandInAttribute"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>What crosses</b>: <c>bool</c>, numbers, <c>string</c>, enums as their names camel-cased,
/// classes, records and structs as plain objects of their public members, camel-cased, arrays and
/// lists, and null. A <c>long</c> beyond 2^53 loses its last digits, as every number in JavaScript.
/// </para>
/// <para>
/// <b>A promise is a <see cref="Task"/></b>: a method returning <see cref="Task{TResult}"/> waits for
/// what the function's promise gives, and goes on on the engine thread at the start of a frame, as
/// the rest of a game's async code does. One returning a value takes the function's at once; a
/// promise it is given fails it.
/// </para>
/// <para>
/// <b>What the page throws</b> arrives as a <see cref="JSException"/> with its message. The build
/// warns of a method whose function its script does not export (ABYSS035).
/// </para>
/// </remarks>
/// <code>
/// // scripts/Ads.cs
/// public static partial class Ads
/// {
///     [JSImport]
///     public static partial Task&lt;AdResult&gt; ShowRewarded(AdRequest request);
/// }
///
/// // web/Ads.js
/// export async function showRewarded(request) { ...; return "completed"; }
/// </code>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class JSImportAttribute : Attribute;

/// <summary>
/// Marks a static method the page calls: the build's <c>game.js</c> gives it to the game's scripts as
/// its class's, camel-cased — <c>Game.Pause</c> as <c>Game.pause()</c> — a promise of what it gives,
/// since it runs at the start of the game's next frame, on the engine thread, where the world is the
/// game's to change. What crosses is what crosses for <see cref="JSImportAttribute"/>; what it throws
/// breaks the promise with its message.
/// </summary>
/// <code>
/// public static partial class Game
/// {
///     [JSExport]
///     public static void Pause() => s_world!.Time.Scale = 0f;
/// }
///
/// // web/Ads.js, beside the page in a web build, as game.js is
/// import { Game } from "./game.js";
/// await Game.pause();
/// </code>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class JSExportAttribute : Attribute;

/// <summary>
/// Marks a class whose static methods answer the <see cref="JSImportAttribute"/> methods of
/// <see cref="Of"/> in the editor and in a desktop build, where there is no page: each the method of
/// the same name, parameters and result. A method it has none for gives its result's default there,
/// and says so once in the log.
/// </summary>
/// <code>
/// [JSStandIn(typeof(Ads))]
/// static class AdsInEditor
/// {
///     public static Task&lt;AdResult&gt; ShowRewarded(AdRequest request) =&gt; Task.FromResult(AdResult.Completed);
/// }
/// </code>
/// <param name="of">The class whose <c>[JSImport]</c> methods it answers.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class JSStandInAttribute(Type of) : Attribute
{
    /// <summary>The class whose <c>[JSImport]</c> methods it answers.</summary>
    public Type Of { get; } = of;
}

/// <summary>
/// What a package's <see cref="JSExportAttribute"/> methods are to the page, written into the package by
/// the engine's source generator for the game's to name in its <c>game.js</c>: their classes and
/// methods, <c>Class.method</c> a line each, and the script and types written for them. Not for a
/// game's own code.
/// </summary>
/// <param name="names">Each method as the page calls it, <c>Class.method</c>, a line each.</param>
/// <param name="script">What <c>game.js</c> holds of them.</param>
/// <param name="types">What <c>game.d.ts</c> holds of them.</param>
[EditorBrowsable(EditorBrowsableState.Never)]
[AttributeUsage(AttributeTargets.Assembly, Inherited = false)]
public sealed class JSExportsAttribute(string names, string script, string types) : Attribute
{
    /// <summary>Each method as the page calls it, <c>Class.method</c>, a line each.</summary>
    public string Names { get; } = names;

    /// <summary>What <c>game.js</c> holds of them.</summary>
    public string Script { get; } = script;

    /// <summary>What <c>game.d.ts</c> holds of them.</summary>
    public string Types { get; } = types;
}

/// <summary>What the page threw at a <see cref="JSImportAttribute"/> method's call, or why it could not be called, as the page said it.</summary>
public sealed class JSException(string message) : Exception(message);

/// <summary>Reads a value from JSON, the way the engine's source generator writes one for each type that crosses to the page.</summary>
/// <typeparam name="T">What it reads.</typeparam>
[EditorBrowsable(EditorBrowsableState.Never)]
public delegate T JSRead<out T>(ref Utf8JsonReader reader);

/// <summary>
/// What the bodies the engine's source generator writes for <see cref="JSImportAttribute"/> and
/// <see cref="JSExportAttribute"/> methods call: the page's calls made and answered, the page's calls
/// to the game run, and JSON written and read. Not for a game's own code.
/// </summary>
/// <remarks>
/// A call to the page is answered at once, or, for a promise, at the start of a frame that follows it
/// settling (<c>abyss_core::page</c>); a call from the page waits for the start of the game's next
/// frame, where its method runs and the page is answered. Both at <see cref="World.StepAsync"/>,
/// before the game's interface and its async code move on.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class JSCalls
{
    private static readonly Dictionary<uint, TaskCompletionSource<string>> s_waiting = [];
    private static readonly Dictionary<(string Type, string Function), Func<string, Task<string>>> s_exports = [];
    private static readonly HashSet<string> s_unanswered = [];
    private static uint s_next;

    /// <summary>Calls <paramref name="function"/> of the game's <c>web/&lt;script&gt;.js</c> with <paramref name="args"/>, a JSON array, for what it gives at once, as JSON.</summary>
    /// <exception cref="JSException">The page threw, or gave a promise.</exception>
    public static string Call(string script, string function, string args)
    {
        (int kind, string text) = Send(script, function, args, Next());
        return kind switch
        {
            0 => text,
            1 => throw new JSException($"web/{script}.js's {function} gave a promise: its [JSImport] method returns a Task to wait for one"),
            _ => throw new JSException(text),
        };
    }

    /// <summary>Calls <paramref name="function"/> of the game's <c>web/&lt;script&gt;.js</c> with <paramref name="args"/>, a JSON array: a task of what it gives, as JSON, which waits for a promise.</summary>
    public static Task<string> CallAsync(string script, string function, string args)
    {
        uint call = Next();
        (int kind, string text) = Send(script, function, args, call);
        switch (kind)
        {
            case 0:
                return Task.FromResult(text);
            case 1:
                // Completed where the promise's answer is taken, on the engine thread: what awaits it
                // with no context of its own goes on there, never on a thread a browser does not have.
                TaskCompletionSource<string> waiting = new();
                s_waiting[call] = waiting;
                return waiting.Task;
            default:
                return Task.FromException<string>(new JSException(text));
        }
    }

    /// <summary>Makes <paramref name="run"/> what the page's call to <paramref name="type"/>'s <paramref name="function"/> runs: given its arguments, a JSON array, it gives what to answer, as JSON.</summary>
    public static void Export(string type, string function, Func<string, string> run)
    {
        ArgumentNullException.ThrowIfNull(run);
        s_exports[(type, function)] = args => Task.FromResult(run(args));
    }

    /// <summary>Makes <paramref name="run"/> what the page's call to <paramref name="type"/>'s <paramref name="function"/> runs, answered once its task finishes.</summary>
    public static void ExportAsync(string type, string function, Func<string, Task<string>> run)
    {
        ArgumentNullException.ThrowIfNull(run);
        s_exports[(type, function)] = run;
    }

    /// <summary>Says once in the log that <paramref name="method"/> has nothing to answer it outside a browser: no stand-in.</summary>
    public static void NotAnswered(string method)
    {
        if (s_unanswered.Add(method))
        {
            Log.Write(LogSeverity.Warning, "game", $"{method} is the page's to answer, and nothing answers it outside a browser: it gave its default. A class marked [JSStandIn] answers it in the editor.");
        }
    }

    /// <summary>JSON written by <paramref name="write"/>.</summary>
    public static string Write(Action<Utf8JsonWriter> write)
    {
        ArgumentNullException.ThrowIfNull(write);
        ArrayBufferWriter<byte> buffer = new();
        using (Utf8JsonWriter writer = new(buffer))
        {
            write(writer);
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>The value <paramref name="json"/> holds, read by <paramref name="read"/>.</summary>
    /// <exception cref="JSException">It holds no such value.</exception>
    public static T Read<T>(string json, JSRead<T> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        try
        {
            Utf8JsonReader reader = new(Encoding.UTF8.GetBytes(json));
            reader.Read();
            return read(ref reader);
        }
        catch (Exception wrong) when (wrong is JsonException or InvalidOperationException or FormatException)
        {
            throw new JSException($"the page gave {Shortened(json)}, which is no {typeof(T).Name}: {wrong.Message}");
        }
    }

    /// <summary>What <paramref name="json"/> will hold, read by <paramref name="read"/>.</summary>
    public static async Task<T> ReadAsync<T>(Task<string> json, JSRead<T> read) => Read(await json, read);

    /// <summary>Waits for <paramref name="json"/>, a call that gives nothing.</summary>
    public static async Task Done(Task<string> json) => await json;

    /// <summary>A reader on the first of the arguments <paramref name="json"/>, a JSON array, holds: on its end where it holds none.</summary>
    /// <exception cref="JSException"><paramref name="json"/> is no array.</exception>
    public static Utf8JsonReader Args(string json)
    {
        Utf8JsonReader reader = new(Encoding.UTF8.GetBytes(json));
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartArray)
        {
            throw new JSException($"the page's arguments are {Shortened(json)}, which is no array");
        }

        reader.Read();
        return reader;
    }

    /// <summary>Whether <paramref name="reader"/> is on an argument, not past the last.</summary>
    public static bool Present(ref Utf8JsonReader reader) => reader.TokenType is not (JsonTokenType.EndArray or JsonTokenType.None);

    /// <summary>Moves <paramref name="reader"/> from the argument just read to the next.</summary>
    public static void Next(ref Utf8JsonReader reader)
    {
        if (Present(ref reader))
        {
            reader.Read();
        }
    }

    /// <summary>What <paramref name="task"/> gives, written by <paramref name="write"/>, once it finishes.</summary>
    public static async Task<string> Then<T>(Task<T> task, Action<Utf8JsonWriter, T> write)
    {
        ArgumentNullException.ThrowIfNull(task);
        T value = await task;
        return Write(writer => write(writer, value));
    }

    /// <summary><c>null</c>, once <paramref name="task"/> finishes.</summary>
    public static async Task<string> Then(Task task)
    {
        ArgumentNullException.ThrowIfNull(task);
        await task;
        return "null";
    }

    /// <summary>Reads a <c>bool</c>.</summary>
    public static bool ReadBool(ref Utf8JsonReader reader) => reader.TokenType switch
    {
        JsonTokenType.True => true,
        JsonTokenType.False or JsonTokenType.Null => false,
        _ => throw new JsonException($"{reader.TokenType} is no bool"),
    };

    /// <summary>Reads an <c>int</c>.</summary>
    public static int ReadInt(ref Utf8JsonReader reader) => reader.TokenType == JsonTokenType.Null ? 0 : reader.TryGetInt32(out int value) ? value : (int)reader.GetDouble();

    /// <summary>Reads a <c>long</c>.</summary>
    public static long ReadLong(ref Utf8JsonReader reader) => reader.TokenType == JsonTokenType.Null ? 0 : reader.TryGetInt64(out long value) ? value : (long)reader.GetDouble();

    /// <summary>Reads a <c>float</c>.</summary>
    public static float ReadFloat(ref Utf8JsonReader reader) => reader.TokenType == JsonTokenType.Null ? 0f : reader.GetSingle();

    /// <summary>Reads a <c>double</c>.</summary>
    public static double ReadDouble(ref Utf8JsonReader reader) => reader.TokenType == JsonTokenType.Null ? 0d : reader.GetDouble();

    /// <summary>Reads a <c>string</c>, null for null.</summary>
    public static string? ReadString(ref Utf8JsonReader reader) => reader.TokenType == JsonTokenType.Null ? null : reader.GetString();

    /// <summary>The page's settled calls taken and its calls to the game run: once a frame, by <see cref="World.StepAsync"/>, in a browser.</summary>
    internal static unsafe void Step()
    {
        while (true)
        {
            uint call;
            int ok;
            int taken;
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_page_take_settled(&call, &ok, &taken), nameof(AbyssFfi.abyss_page_take_settled));
            if (taken == 0)
            {
                break;
            }

            string text = Text(0);
            if (s_waiting.Remove(call, out TaskCompletionSource<string>? waiting))
            {
                if (ok != 0)
                {
                    waiting.SetResult(text);
                }
                else
                {
                    waiting.SetException(new JSException(text));
                }
            }
        }

        while (true)
        {
            uint call;
            int taken;
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_page_take_call(&call, &taken), nameof(AbyssFfi.abyss_page_take_call));
            if (taken == 0)
            {
                break;
            }

            string args = Text(0);
            string type = Text(1);
            string function = Text(2);
            if (!s_exports.TryGetValue((type, function), out Func<string, Task<string>>? run))
            {
                Resolve(call, false, $"the game has no [JSExport] method {type}.{function}");
                continue;
            }

            Answer(call, run, args);
        }
    }

    // Runs the method and answers the page once its task finishes: at once for one that gives a
    // value, and on the engine thread for one that awaits.
    private static async void Answer(uint call, Func<string, Task<string>> run, string args)
    {
        try
        {
            Resolve(call, true, await run(args));
        }
        catch (Exception failed)
        {
            Resolve(call, false, failed.Message);
        }
    }

    private static uint Next() => s_next = s_next == uint.MaxValue ? 1 : s_next + 1;

    private static unsafe (int Kind, string Text) Send(string script, string function, string args, uint call)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(args);
        int kind;
        fixed (byte* start = bytes)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_page_call(script, function, start, (uint)bytes.Length, call, &kind), nameof(AbyssFfi.abyss_page_call));
        }

        return (kind, Text(0));
    }

    private static unsafe void Resolve(uint call, bool ok, string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        fixed (byte* start = bytes)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_page_resolve(call, ok ? 1 : 0, start, (uint)bytes.Length), nameof(AbyssFfi.abyss_page_resolve));
        }
    }

    // The page's text `which`, in the two-call shape: its length, then the text.
    private static unsafe string Text(uint which)
    {
        uint needed;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_page_text(which, null, 0, &needed), nameof(AbyssFfi.abyss_page_text));
        if (needed <= 1)
        {
            return string.Empty;
        }

        byte[] buffer = new byte[needed];
        fixed (byte* start = buffer)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_page_text(which, start, needed, &needed), nameof(AbyssFfi.abyss_page_text));
        }

        return Encoding.UTF8.GetString(buffer, 0, (int)needed - 1);
    }

    private static string Shortened(string json) => json.Length <= 80 ? json : json[..77] + "...";
}
