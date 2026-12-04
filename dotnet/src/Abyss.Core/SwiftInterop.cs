using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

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
/// a nullable string or array as an optional. Its result may be Swift's optional either way: a result
/// that is not nullable refuses Swift's nil.
/// </para>
/// <para>
/// The engine writes the Swift that calls the function too, and compiles it with the package's Swift:
/// a function that is not there, or takes or gives another type, stops the build, by swiftc's error.
/// The call runs on the thread that makes it. What the function throws arrives as a
/// <see cref="SwiftException"/> with its message. Only a package's methods call Swift, as its
/// <c>ios</c> folder holds the Swift they call.
/// </para>
/// </remarks>
/// <code>
/// // packages/acme.billing/scripts/Billing.cs
/// public static partial class Billing
/// {
///     [SwiftImport]
///     public static partial string? PriceOf(string product);
/// }
///
/// // packages/acme.billing/ios/swift/Billing.swift
/// enum Billing {
///     static func priceOf(product: String) throws -> String? { ... }
/// }
/// </code>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class SwiftImportAttribute : Attribute;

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

/// <summary>
/// What the code the engine's source generator writes for <see cref="SwiftImportAttribute"/> methods
/// calls: a string's or an array's bytes given to Swift, what Swift gave taken back and freed, and what
/// it threw thrown. Not for a game's own code.
/// </summary>
/// <remarks>
/// A string or an array crosses as a pointer and a length, -1 for nil; what Swift gives back it
/// allocated with <c>malloc</c>, for the caller to free, as its error's message is.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class SwiftCalls
{
    private static readonly HashSet<string> s_unanswered = [];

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
}
