using System.ComponentModel;
using System.Text;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// Marks a <c>static partial</c> method whose body the engine writes: on Android it calls the static
/// Java method of the same name, camel-cased, in the Java class named after its class in its
/// package's Android namespace (<c>Billing.PriceOf</c> in the package <c>acme.billing</c> calls
/// <c>acme.billing.Billing.priceOf</c>, kept in the package's <c>android/java</c>), and in the editor and
/// on other platforms the same method of its class's stand-in (<see cref="JavaStandInAttribute"/>).
/// </summary>
/// <remarks>
/// <para>
/// What crosses: <c>bool</c>, <c>int</c>, <c>long</c>, <c>float</c>, <c>double</c>, <c>string</c> and
/// <c>byte[]</c>, as Java's <c>boolean</c>, <c>int</c>, <c>long</c>, <c>float</c>, <c>double</c>,
/// <c>String</c> and <c>byte[]</c>; a string or an array may be null.
/// </para>
/// <para>
/// It runs on the thread that calls it, attached to Java for it. What Java throws, or a class or a
/// method that is not there, arrives as a <see cref="JavaException"/> with Java's message. Only a
/// package's methods call Java, as its <c>android</c> folder holds the Java they call.
/// </para>
/// </remarks>
/// <code>
/// // packages/acme.billing/scripts/Billing.cs
/// public static partial class Billing
/// {
///     [JavaImport]
///     public static partial string? PriceOf(string product);
/// }
///
/// // packages/acme.billing/android/java/acme/billing/Billing.java
/// public final class Billing {
///     public static String priceOf(String product) { ... }
/// }
/// </code>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class JavaImportAttribute : Attribute;

/// <summary>
/// Marks a class whose static methods answer the <see cref="JavaImportAttribute"/> methods of
/// <see cref="Of"/> in the editor and anywhere but on Android, where there is no Java: each the method
/// of the same name, parameters and result. A method it has none for gives its result's default there,
/// and says so once in the log.
/// </summary>
/// <code>
/// [JavaStandIn(typeof(Billing))]
/// static class BillingInEditor
/// {
///     public static string? PriceOf(string product) =&gt; "$0.99";
/// }
/// </code>
/// <param name="of">The class whose <c>[JavaImport]</c> methods it answers.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class JavaStandInAttribute(Type of) : Attribute
{
    /// <summary>The class whose <c>[JavaImport]</c> methods it answers.</summary>
    public Type Of { get; } = of;
}

/// <summary>What Java threw at a <see cref="JavaImportAttribute"/> method's call, or why it could not be called - its class or its method not there - as Java said it.</summary>
public sealed class JavaException(string message) : Exception(message);

/// <summary>One argument of a call into Java, as the bodies the engine's source generator writes for <see cref="JavaImportAttribute"/> methods give it. Not for a game's own code.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct JavaArgument
{
    private JavaArgument(uint kind, long integer, double real, object? reference)
    {
        Kind = kind;
        Integer = integer;
        Real = real;
        Reference = reference;
    }

    /// <summary>Its kind, as the engine's ABI numbers it: 0 a <c>boolean</c> to 6 a <c>byte[]</c>.</summary>
    internal uint Kind { get; }

    /// <summary>A <c>boolean</c>, 0 or 1, an <c>int</c> or a <c>long</c>.</summary>
    internal long Integer { get; }

    /// <summary>A <c>float</c> or a <c>double</c>.</summary>
    internal double Real { get; }

    /// <summary>A string or a byte array, or null.</summary>
    internal object? Reference { get; }

    /// <summary>A <c>boolean</c>.</summary>
    public static JavaArgument Of(bool value) => new(0, value ? 1 : 0, 0, null);

    /// <summary>An <c>int</c>.</summary>
    public static JavaArgument Of(int value) => new(1, value, 0, null);

    /// <summary>A <c>long</c>.</summary>
    public static JavaArgument Of(long value) => new(2, value, 0, null);

    /// <summary>A <c>float</c>.</summary>
    public static JavaArgument Of(float value) => new(3, 0, value, null);

    /// <summary>A <c>double</c>.</summary>
    public static JavaArgument Of(double value) => new(4, 0, value, null);

    /// <summary>A <c>String</c>, or null.</summary>
    public static JavaArgument Of(string? value) => new(5, 0, 0, value);

    /// <summary>A <c>byte[]</c>, or null.</summary>
    public static JavaArgument Of(byte[]? value) => new(6, 0, 0, value);
}

/// <summary>
/// What the bodies the engine's source generator writes for <see cref="JavaImportAttribute"/> methods
/// call: a static Java method called, by its class's binary name and its own name, for a result of
/// each kind that crosses. Not for a game's own code.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class JavaCalls
{
    private const uint Bool = 0;
    private const uint Int = 1;
    private const uint Long = 2;
    private const uint Float = 3;
    private const uint Double = 4;
    private const uint String = 5;
    private const uint Bytes = 6;
    private const uint Nothing = 7;

    private static readonly HashSet<string> s_unanswered = [];

    /// <summary>Calls a Java method that returns nothing.</summary>
    /// <exception cref="JavaException">Java threw, or the class or the method is not there.</exception>
    /// <exception cref="PlatformNotSupportedException">This is not Android, where there is no Java.</exception>
    public static void CallVoid(string javaClass, string method, ReadOnlySpan<JavaArgument> arguments) =>
        Call(javaClass, method, arguments, Nothing);

    /// <summary>Calls a Java method that returns a <c>boolean</c>.</summary>
    /// <exception cref="JavaException">Java threw, or the class or the method is not there.</exception>
    /// <exception cref="PlatformNotSupportedException">This is not Android, where there is no Java.</exception>
    public static bool CallBool(string javaClass, string method, ReadOnlySpan<JavaArgument> arguments) =>
        Call(javaClass, method, arguments, Bool).Integer != 0;

    /// <summary>Calls a Java method that returns an <c>int</c>.</summary>
    /// <exception cref="JavaException">Java threw, or the class or the method is not there.</exception>
    /// <exception cref="PlatformNotSupportedException">This is not Android, where there is no Java.</exception>
    public static int CallInt(string javaClass, string method, ReadOnlySpan<JavaArgument> arguments) =>
        (int)Call(javaClass, method, arguments, Int).Integer;

    /// <summary>Calls a Java method that returns a <c>long</c>.</summary>
    /// <exception cref="JavaException">Java threw, or the class or the method is not there.</exception>
    /// <exception cref="PlatformNotSupportedException">This is not Android, where there is no Java.</exception>
    public static long CallLong(string javaClass, string method, ReadOnlySpan<JavaArgument> arguments) =>
        Call(javaClass, method, arguments, Long).Integer;

    /// <summary>Calls a Java method that returns a <c>float</c>.</summary>
    /// <exception cref="JavaException">Java threw, or the class or the method is not there.</exception>
    /// <exception cref="PlatformNotSupportedException">This is not Android, where there is no Java.</exception>
    public static float CallFloat(string javaClass, string method, ReadOnlySpan<JavaArgument> arguments) =>
        (float)Call(javaClass, method, arguments, Float).Real;

    /// <summary>Calls a Java method that returns a <c>double</c>.</summary>
    /// <exception cref="JavaException">Java threw, or the class or the method is not there.</exception>
    /// <exception cref="PlatformNotSupportedException">This is not Android, where there is no Java.</exception>
    public static double CallDouble(string javaClass, string method, ReadOnlySpan<JavaArgument> arguments) =>
        Call(javaClass, method, arguments, Double).Real;

    /// <summary>Calls a Java method that returns a <c>String</c>: null where it returned null.</summary>
    /// <exception cref="JavaException">Java threw, or the class or the method is not there.</exception>
    /// <exception cref="PlatformNotSupportedException">This is not Android, where there is no Java.</exception>
    public static string? CallString(string javaClass, string method, ReadOnlySpan<JavaArgument> arguments) =>
        Returned(Call(javaClass, method, arguments, String).Length) is { } bytes ? Encoding.UTF8.GetString(bytes) : null;

    /// <summary>Calls a Java method that returns a <c>byte[]</c>: null where it returned null.</summary>
    /// <exception cref="JavaException">Java threw, or the class or the method is not there.</exception>
    /// <exception cref="PlatformNotSupportedException">This is not Android, where there is no Java.</exception>
    public static byte[]? CallBytes(string javaClass, string method, ReadOnlySpan<JavaArgument> arguments) =>
        Returned(Call(javaClass, method, arguments, Bytes).Length);

    /// <summary>Gives Java's null back as an exception, for a method that says it returns no null: <paramref name="method"/> named in it.</summary>
    /// <exception cref="JavaException">Always.</exception>
    public static T ReturnedNull<T>(string method) =>
        throw new JavaException($"{method} returned null, where its [JavaImport] method returns a {typeof(T).Name}: make its result nullable to take null");

    /// <summary>Says once in the log that <paramref name="method"/> has nothing to answer it anywhere but on Android: no stand-in.</summary>
    public static void NotAnswered(string method)
    {
        lock (s_unanswered)
        {
            if (!s_unanswered.Add(method))
            {
                return;
            }
        }

        Log.Write(LogSeverity.Warning, "game", $"{method} is Java's to answer, and nothing answers it anywhere but on Android: it gave its default. A class marked [JavaStandIn] answers it in the editor.");
    }

    private static unsafe (long Integer, double Real, int Length) Call(string javaClass, string method, ReadOnlySpan<JavaArgument> arguments, uint returns)
    {
        // Every string's UTF-8 and every array's bytes in one buffer, pinned once.
        int total = 0;
        foreach (JavaArgument argument in arguments)
        {
            total += argument.Reference switch
            {
                string text => Encoding.UTF8.GetByteCount(text),
                byte[] bytes => bytes.Length,
                _ => 0,
            };
        }

        byte[] buffer = new byte[total];
        Span<NativeJavaArgument> given = arguments.Length <= 8 ? stackalloc NativeJavaArgument[arguments.Length] : new NativeJavaArgument[arguments.Length];
        long integer;
        double real;
        int length;
        fixed (byte* start = buffer)
        {
            int at = 0;
            for (int i = 0; i < arguments.Length; i++)
            {
                JavaArgument argument = arguments[i];
                int size = argument.Reference switch
                {
                    string text => Encoding.UTF8.GetBytes(text, buffer.AsSpan(at)),
                    byte[] bytes => Copy(bytes, buffer.AsSpan(at)),
                    _ => 0,
                };
                given[i] = new NativeJavaArgument
                {
                    Kind = argument.Kind,
                    Null = argument.Kind >= String && argument.Reference is null ? 1u : 0u,
                    Integer = argument.Integer,
                    Real = argument.Real,
                    Data = start + at,
                    Length = (uint)size,
                };
                at += size;
            }

            fixed (NativeJavaArgument* first = given)
            {
                int status = AbyssFfi.abyss_java_call(javaClass, method, first, (uint)given.Length, returns, &integer, &real, &length);
                switch (status)
                {
                    case AbyssStatus.NoJava:
                        throw new PlatformNotSupportedException($"{javaClass}.{method} is Java's, and there is no Java anywhere but on Android: a [JavaImport] method goes to its class's stand-in there.");
                    case AbyssStatus.JavaException:
                        throw new JavaException(AbyssFfi.LastErrorMessage());
                    default:
                        AbyssFfi.ThrowIfFailed(status, nameof(AbyssFfi.abyss_java_call));
                        break;
                }
            }
        }

        return (integer, real, length);
    }

    private static int Copy(byte[] bytes, Span<byte> into)
    {
        bytes.CopyTo(into);
        return bytes.Length;
    }

    /// <summary>What the call just made returned as a string's UTF-8 or an array, <paramref name="length"/> bytes; null for -1.</summary>
    private static unsafe byte[]? Returned(int length)
    {
        if (length < 0)
        {
            return null;
        }

        byte[] bytes = new byte[length];
        uint written;
        fixed (byte* into = bytes)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_java_result(into, (uint)length, &written));
        }

        return bytes;
    }
}
