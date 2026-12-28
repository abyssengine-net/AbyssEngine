using System.Collections.Concurrent;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Abyss.Core;

/// <summary>
/// Marks a <c>static partial</c> method whose body the engine writes: on iOS it calls the static Swift
/// function of the same name, camel-cased, of the Swift type named after its class in its package's Swift
/// (<c>Billing.PriceOf(string product)</c> in the package <c>acme.billing</c> calls
/// <c>Billing.priceOf(product:)</c>, kept in the package's <c>ios/swift</c>), and in the editor and on
/// other platforms the same method of its class's stand-in (<see cref="SwiftStandInAttribute"/>).
/// </summary>
/// <remarks>
/// <para>
/// Its parameters are the Swift function's, labeled with their names: <c>bool</c>, <c>int</c>,
/// <c>long</c>, <c>float</c>, <c>double</c>, <c>string</c> and <c>byte[]</c> cross as Swift's
/// <c>Bool</c>, <c>Int32</c>, <c>Int64</c>, <c>Float</c>, <c>Double</c>, <c>String</c> and <c>Data</c>,
/// a nullable string or array as an optional. A class, record, struct, array or list crosses as JSON in
/// a <c>String</c>, written and read as for <see cref="JSImportAttribute"/>: member and enum names
/// camel-cased, as Swift's <c>JSONEncoder</c> and <c>JSONDecoder</c> name a <c>Codable</c> type's. Its
/// result may be Swift's optional either way: a result that is not nullable refuses Swift's nil.
/// </para>
/// <para>
/// The engine writes the Swift that calls the function too, and compiles it with the package's Swift:
/// a function that is not there, or takes or gives another type, stops the build, by swiftc's error.
/// The call runs on the thread that makes it. What the function throws arrives as a
/// <see cref="SwiftException"/> with its message. Only a package's methods call Swift, as its
/// <c>ios</c> folder holds the Swift they call.
/// </para>
/// <para>
/// A method returning <see cref="Task"/> or <see cref="Task{TResult}"/> calls a Swift
/// <c>async throws</c> function, in a Swift task of its own, and returns at once: the task finishes
/// at the start of the game's next frame, on the engine thread, with what the function returned, or
/// failed with a <see cref="SwiftException"/> with what it threw.
/// </para>
/// </remarks>
/// <code>
/// // packages/acme.billing/scripts/Billing.cs
/// public static partial class Billing
/// {
///     [SwiftImport]
///     public static partial string? PriceOf(string product);
///
///     [SwiftImport]
///     public static partial Task&lt;bool&gt; Buy(string product);
/// }
///
/// // packages/acme.billing/ios/swift/Billing.swift
/// enum Billing {
///     static func priceOf(product: String) throws -> String? { ... }
///     static func buy(product: String) async throws -> Bool { ... }
/// }
/// </code>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class SwiftImportAttribute : Attribute;

/// <summary>
/// Marks a static method of a package's that its Swift calls: the engine writes the Swift static
/// function of the same name, camel-cased, of the Swift type named after its class, its parameters
/// labeled with their names (<c>Billing.Bought(string purchase)</c> in the package <c>acme.billing</c>
/// is Swift's <c>Billing.bought(purchase:)</c>, which the package's Swift declares the type of). Swift
/// may call it from any thread, and it returns at once: the method runs at the start of the game's
/// next frame, on the engine thread, where the game may change the world, in the order Swift called.
/// The same types cross as for <see cref="SwiftImportAttribute"/>; it returns nothing, and what it
/// throws is said in the log.
/// </summary>
/// <code>
/// public static partial class Billing
/// {
///     [SwiftExport]
///     internal static void Bought(string purchase) =&gt; s_store!.Bought(purchase);
/// }
///
/// // ios/swift/Billing.swift
/// Billing.bought(purchase: transaction.productID)
/// </code>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class SwiftExportAttribute : Attribute;

/// <summary>
/// Marks a class whose static methods answer the <see cref="SwiftImportAttribute"/> methods of
/// <see cref="Of"/> in the editor and anywhere but on iOS, where there is no Swift: each the method of
/// the same name, parameters and result. A method it has none for gives its result's default there,
/// and says so once in the log.
/// </summary>
/// <code>
/// [SwiftStandIn(typeof(Billing))]
/// static class BillingInEditor
/// {
///     public static string? PriceOf(string product) =&gt; "$0.99";
/// }
/// </code>
/// <param name="of">The class whose <c>[SwiftImport]</c> methods it answers.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class SwiftStandInAttribute(Type of) : Attribute
{
    /// <summary>The class whose <c>[SwiftImport]</c> methods it answers.</summary>
    public Type Of { get; } = of;
}

/// <summary>What Swift threw at a <see cref="SwiftImportAttribute"/> method's call, as Swift describes it, or the nil a result that is not nullable refused.</summary>
public sealed class SwiftException(string message) : Exception(message);

/// <summary>What Swift settled an asynchronous call with, as the code the engine's source generator writes for a <see cref="SwiftImportAttribute"/> method reads it. Not for a game's own code.</summary>
/// <param name="Integer">A <c>Bool</c>, 0 or 1, an <c>Int32</c> or an <c>Int64</c>.</param>
/// <param name="Real">A <c>Float</c> or a <c>Double</c>.</param>
/// <param name="Bytes">A string's UTF-8 or the bytes of <c>Data</c>; null for nil.</param>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly record struct SwiftSettled(long Integer, double Real, byte[]? Bytes);

/// <summary>
/// What the code the engine's source generator writes for <see cref="SwiftImportAttribute"/> methods
/// calls: a string's or an array's bytes given to Swift, what Swift gave taken back and freed, and what
/// it threw thrown. Not for a game's own code.
/// </summary>
/// <remarks>
/// <para>
/// A string or an array crosses as a pointer and a length, -1 for nil; what Swift gives back it
/// allocated with <c>malloc</c>, for the caller to free, as its error's message is.
/// </para>
/// <para>
/// What Swift settled and what it called of the <see cref="SwiftExportAttribute"/> methods is taken
/// once a frame, at <see cref="World.StepAsync"/>, on iOS: a task finishes and an export runs on the
/// engine thread, before the game's interface and its async code move on.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class SwiftCalls
{
    private static readonly HashSet<string> s_unanswered = [];
    private static readonly Dictionary<long, Action<bool, SwiftSettled>> s_waiting = [];
    private static readonly ConcurrentQueue<(long Call, bool Ok, SwiftSettled Settled)> s_settled = new();
    private static readonly ConcurrentQueue<(string Method, Action Run)> s_called = new();
    private static long s_next;

    /// <summary>
    /// The C function Swift settles an asynchronous call with, from any thread: its number, whether it
    /// returned, and what it returned, or its error's message in the bytes. Its address, for an entry
    /// point.
    /// </summary>
    public static unsafe nint Settle => (nint)(delegate* unmanaged<long, byte, long, double, byte*, int, void>)&Settled;

    /// <summary>A string's UTF-8, for Swift; null for null.</summary>
    public static byte[]? Utf8(string? text) => text is null ? null : Encoding.UTF8.GetBytes(text);

    /// <summary>The length Swift is given of <paramref name="bytes"/>: -1 for nil.</summary>
    public static int LengthOf(byte[]? bytes) => bytes?.Length ?? -1;

    /// <summary>The string Swift gave, <paramref name="length"/> bytes of UTF-8 at <paramref name="data"/>, freed; null for nil, a length of -1.</summary>
    public static unsafe string? TakeString(byte* data, int length)
    {
        try
        {
            return length < 0 ? null : Encoding.UTF8.GetString(data, length);
        }
        finally
        {
            NativeMemory.Free(data);
        }
    }

    /// <summary>The bytes Swift gave, <paramref name="length"/> of them at <paramref name="data"/>, freed; null for nil, a length of -1.</summary>
    public static unsafe byte[]? TakeBytes(byte* data, int length)
    {
        try
        {
            return length < 0 ? null : new ReadOnlySpan<byte>(data, length).ToArray();
        }
        finally
        {
            NativeMemory.Free(data);
        }
    }

    /// <summary>Throws what Swift threw, its message at <paramref name="error"/>, freed; nothing where it threw nothing, a null message.</summary>
    /// <exception cref="SwiftException">Swift threw.</exception>
    public static unsafe void ThrowIfThrew(byte* error, int length)
    {
        if (error is not null)
        {
            throw new SwiftException(TakeString(error, length) ?? "Swift threw");
        }
    }

    /// <summary>Gives Swift's nil back as an exception, for a method that says it returns no null: <paramref name="method"/> named in it.</summary>
    /// <exception cref="SwiftException">Always.</exception>
    public static T ReturnedNull<T>(string method) =>
        throw new SwiftException($"{method} returned nil, where its [SwiftImport] method returns a {typeof(T).Name}: make its result nullable to take nil");

    /// <summary>
    /// A call that Swift settles later, numbered for <see cref="Settle"/>: its task, finished at the start
    /// of the next frame with what <paramref name="read"/> reads of what Swift returned, or failed with
    /// what it threw, or with what <paramref name="read"/> throws.
    /// </summary>
    /// <returns>The call's number, which its entry point gives Swift.</returns>
    public static long Later<T>(Func<SwiftSettled, T> read, out Task<T> task)
    {
        ArgumentNullException.ThrowIfNull(read);

        // Completed where its answer is taken, on the engine thread: what awaits it with no context of
        // its own goes on there.
        TaskCompletionSource<T> waiting = new();
        long call;
        lock (s_waiting)
        {
            call = ++s_next;
            s_waiting[call] = (ok, settled) =>
            {
                if (!ok)
                {
                    waiting.SetException(new SwiftException(Text(settled.Bytes) ?? "Swift threw"));
                    return;
                }

                // What it read refused, a nil where the method says none, fails the task, not the frame.
                try
                {
                    waiting.SetResult(read(settled));
                }
                catch (Exception refused)
                {
                    waiting.SetException(refused);
                }
            };
        }

        task = waiting.Task;
        return call;
    }

    /// <summary>
    /// The value the JSON <paramref name="json"/> Swift gave holds, read by <paramref name="read"/>: Swift's
    /// nil read as JSON's null, or refused as <see cref="ReturnedNull{T}"/> refuses it where
    /// <paramref name="refusing"/> names the function that gave it.
    /// </summary>
    /// <exception cref="SwiftException">It is no such value, or a nil refused.</exception>
    public static T ReadJson<T>(string? json, JSRead<T> read, string? refusing)
    {
        ArgumentNullException.ThrowIfNull(read);
        if (json is null && refusing is not null)
        {
            return ReturnedNull<T>(refusing);
        }

        json ??= "null";
        try
        {
            Utf8JsonReader reader = new(Encoding.UTF8.GetBytes(json));
            reader.Read();
            return read(ref reader);
        }
        catch (Exception wrong) when (wrong is JsonException or InvalidOperationException or FormatException)
        {
            string shown = json.Length <= 80 ? json : json[..77] + "...";
            throw new SwiftException($"Swift gave {shown}, which is no {typeof(T).Name}: {wrong.Message}");
        }
    }

    /// <summary>A string's UTF-8 Swift gave read; null for nil.</summary>
    public static string? Text(byte[]? bytes) => bytes is null ? null : Encoding.UTF8.GetString(bytes);

    /// <summary>The string Swift gave a <see cref="SwiftExportAttribute"/> method, <paramref name="length"/> bytes of UTF-8 at <paramref name="data"/>, which Swift keeps: null for nil, a length of -1.</summary>
    public static unsafe string? ReadString(byte* data, int length) => length < 0 ? null : Encoding.UTF8.GetString(data, length);

    /// <summary>The bytes Swift gave a <see cref="SwiftExportAttribute"/> method, which Swift keeps: null for nil, a length of -1.</summary>
    public static unsafe byte[]? ReadBytes(byte* data, int length) => length < 0 ? null : new ReadOnlySpan<byte>(data, length).ToArray();

    /// <summary>Runs <paramref name="run"/> at the start of the next frame, on the engine thread, after what was asked before it: a <see cref="SwiftExportAttribute"/> method called by Swift, <paramref name="method"/> its class's name and its own, as the Profiler names it.</summary>
    public static void Later(string method, Action run) => s_called.Enqueue((method, run));

    /// <summary>Says in the log that what Swift gave <paramref name="method"/> could not be read, so its <see cref="SwiftExportAttribute"/> method does not run.</summary>
    public static void Unread(string method, Exception failed) =>
        Log.Write(LogSeverity.Error, "game", $"{method} was called, and what Swift gave it could not be read: {failed.Message}");

    /// <summary>Says once in the log that <paramref name="method"/> has nothing to answer it anywhere but on iOS: no stand-in.</summary>
    public static void NotAnswered(string method)
    {
        lock (s_unanswered)
        {
            if (!s_unanswered.Add(method))
            {
                return;
            }
        }

        Log.Write(LogSeverity.Warning, "game", $"{method} is Swift's to answer, and nothing answers it anywhere but on iOS: it gave its default. A class marked [SwiftStandIn] answers it in the editor.");
    }

    /// <summary>What Swift settled taken, and what it called run: once a frame, by <see cref="World.StepAsync"/>, on iOS.</summary>
    internal static void Step()
    {
        while (s_settled.TryDequeue(out (long Call, bool Ok, SwiftSettled Settled) answer))
        {
            Action<bool, SwiftSettled>? waiting;
            lock (s_waiting)
            {
                s_waiting.Remove(answer.Call, out waiting);
            }

            // One settled twice, or a call let go of: passed over.
            waiting?.Invoke(answer.Ok, answer.Settled);
        }

        while (s_called.TryDequeue(out (string Method, Action Run) called))
        {
            try
            {
                using (HostProfile.Timing ? HostProfile.Call(HostProfile.CodeNamed(called.Method), ProfileRole.Export) : default)
                {
                    called.Run();
                }
            }
            catch (Exception failed)
            {
                Log.Write(LogSeverity.Error, "game", $"A [SwiftExport] method Swift called threw: {failed}");
            }
        }
    }

    /// <summary>What Swift settles a call with, on the thread Swift's task finished on: copied, and kept for the next frame.</summary>
    [UnmanagedCallersOnly]
    private static unsafe void Settled(long call, byte ok, long integer, double real, byte* data, int length) =>
        s_settled.Enqueue((call, ok != 0, new SwiftSettled(integer, real, length < 0 ? null : new ReadOnlySpan<byte>(data, length).ToArray())));
}
