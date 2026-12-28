using System.Collections.Concurrent;
using System.ComponentModel;
using System.Text;
using System.Text.Json;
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
/// <c>String</c> and <c>byte[]</c>; a string or an array may be null. A class, record, struct, array or
/// list crosses as JSON in a <c>String</c>, written and read as for <see cref="JSImportAttribute"/>:
/// member and enum names camel-cased; Java reads it with <c>org.json</c>. Java's null is a null
/// one, and a result that is not nullable refuses it.
/// </para>
/// <para>
/// A method returning a value calls on the thread that calls it, attached to Java for it. A method
/// returning <see cref="Task"/> or <see cref="Task{TResult}"/> gives the Java method a
/// <c>net.abyssengine.Reply</c> as its last argument, which Java settles later, from any thread, with
/// <c>done</c> or <c>fail</c>; the task finishes at the start of the game's next frame, on the engine
/// thread. What Java throws, a Reply failed, or a class or a method that is not there, arrives as a
/// <see cref="JavaException"/> with Java's message. Only a package's methods call Java, as its
/// <c>android</c> folder holds the Java they call.
/// </para>
/// </remarks>
/// <code>
/// // packages/acme.billing/scripts/Billing.cs
/// public static partial class Billing
/// {
///     [JavaImport]
///     public static partial string? PriceOf(string product);
///
///     [JavaImport]
///     public static partial Task&lt;string&gt; Query(string products);
/// }
///
/// // packages/acme.billing/android/java/acme/billing/Billing.java
/// public final class Billing {
///     public static String priceOf(String product) { ... }
///     public static void query(String products, Reply reply) { ...; reply.done(json); }
/// }
/// </code>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class JavaImportAttribute : Attribute;

/// <summary>
/// Marks a static method of a package's that its Java calls: the static <c>native</c> method of the
/// same name, camel-cased, that the Java class named after its class declares
/// (<c>Billing.Bought</c> in the package <c>acme.billing</c> answers
/// <c>static native void bought(String purchase)</c> of <c>acme.billing.Billing</c>). Java may call it
/// from any thread, and it returns at once: the method runs at the start of the game's next frame, on
/// the engine thread, where the game may change the world, in the order Java called. The same types
/// cross as for <see cref="JavaImportAttribute"/>; it returns nothing, and what it throws is said in
/// the log.
/// </summary>
/// <code>
/// public static partial class Billing
/// {
///     [JavaExport]
///     internal static void Bought(string purchase) =&gt; s_store!.Bought(purchase);
/// }
///
/// // acme/billing/Billing.java
/// static native void bought(String purchase);
/// </code>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class JavaExportAttribute : Attribute;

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

/// <summary>What Java threw at a <see cref="JavaImportAttribute"/> method's call, how it failed its Reply, or why it could not be called - its class or its method not there - as Java said it.</summary>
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
/// What the code the engine's source generator writes for <see cref="JavaImportAttribute"/> and
/// <see cref="JavaExportAttribute"/> methods calls: a static Java method called, by its class's binary
/// name and its own name, for a result now or later, and Java's calls to the game bound, read and run.
/// Not for a game's own code.
/// </summary>
/// <remarks>
/// What Java settled, the exports registered since and what Java called are taken once a frame, at
/// <see cref="World.StepAsync"/>, on Android: a task finishes and an export runs on the engine thread,
/// before the game's interface and its async code move on.
/// </remarks>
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
    private static readonly Dictionary<ulong, Action<Answer>> s_waiting = [];
    private static readonly List<(string JavaClass, string Method, string Signature, nint Function)> s_unbound = [];
    private static readonly ConcurrentQueue<(string Method, Action Run)> s_called = new();
    private static ulong s_next;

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

    /// <summary>Calls a Java method given a Reply that Java settles with nothing: finished as it does, failed with a <see cref="JavaException"/> where it fails, throws or is not there, or with a <see cref="PlatformNotSupportedException"/> off Android.</summary>
    public static Task CallVoidAsync(string javaClass, string method, ReadOnlySpan<JavaArgument> arguments) =>
        Later<object?>(javaClass, method, arguments, Nothing, static _ => null);

    /// <summary>Calls a Java method given a Reply that Java settles with a <c>boolean</c>, as <see cref="CallVoidAsync"/> does.</summary>
    public static Task<bool> CallBoolAsync(string javaClass, string method, ReadOnlySpan<JavaArgument> arguments) =>
        Later(javaClass, method, arguments, Bool, static answer => answer.Integer != 0);

    /// <summary>Calls a Java method given a Reply that Java settles with an <c>int</c>, as <see cref="CallVoidAsync"/> does.</summary>
    public static Task<int> CallIntAsync(string javaClass, string method, ReadOnlySpan<JavaArgument> arguments) =>
        Later(javaClass, method, arguments, Int, static answer => (int)answer.Integer);

    /// <summary>Calls a Java method given a Reply that Java settles with a <c>long</c>, as <see cref="CallVoidAsync"/> does.</summary>
    public static Task<long> CallLongAsync(string javaClass, string method, ReadOnlySpan<JavaArgument> arguments) =>
        Later(javaClass, method, arguments, Long, static answer => answer.Integer);

    /// <summary>Calls a Java method given a Reply that Java settles with a <c>float</c>, as <see cref="CallVoidAsync"/> does.</summary>
    public static Task<float> CallFloatAsync(string javaClass, string method, ReadOnlySpan<JavaArgument> arguments) =>
        Later(javaClass, method, arguments, Float, static answer => (float)answer.Real);

    /// <summary>Calls a Java method given a Reply that Java settles with a <c>double</c>, as <see cref="CallVoidAsync"/> does.</summary>
    public static Task<double> CallDoubleAsync(string javaClass, string method, ReadOnlySpan<JavaArgument> arguments) =>
        Later(javaClass, method, arguments, Double, static answer => answer.Real);

    /// <summary>Calls a Java method given a Reply that Java settles with a <c>String</c> or null, as <see cref="CallVoidAsync"/> does.</summary>
    public static Task<string?> CallStringAsync(string javaClass, string method, ReadOnlySpan<JavaArgument> arguments) =>
        Later(javaClass, method, arguments, String, static answer => answer.Bytes is { } bytes ? Encoding.UTF8.GetString(bytes) : null);

    /// <summary>Calls a Java method given a Reply that Java settles with a <c>byte[]</c> or null, as <see cref="CallVoidAsync"/> does.</summary>
    public static Task<byte[]?> CallBytesAsync(string javaClass, string method, ReadOnlySpan<JavaArgument> arguments) =>
        Later(javaClass, method, arguments, Bytes, static answer => answer.Bytes);

    /// <summary>Gives Java's null back as an exception, for a method that says it returns no null: <paramref name="method"/> named in it.</summary>
    /// <exception cref="JavaException">Always.</exception>
    public static T ReturnedNull<T>(string method) =>
        throw new JavaException($"{method} returned null, where its [JavaImport] method returns a {typeof(T).Name}: make its result nullable to take null");

    /// <summary>What a task of Java's gives, refused as <see cref="ReturnedNull{T}"/> refuses it where it is null.</summary>
    public static async Task<T> NotNull<T>(Task<T?> answer, string method)
        where T : class => await answer ?? ReturnedNull<T>(method);

    /// <summary>
    /// The value the JSON <paramref name="json"/> Java gave holds, read by <paramref name="read"/>: Java's
    /// null read as JSON's, or refused as <see cref="ReturnedNull{T}"/> refuses it where
    /// <paramref name="refusing"/> names the method that gave it.
    /// </summary>
    /// <exception cref="JavaException">It is no such value, or a null refused.</exception>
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
            throw new JavaException($"Java gave {shown}, which is no {typeof(T).Name}: {wrong.Message}");
        }
    }

    /// <summary>The value the JSON a task of Java's gives holds, as <see cref="ReadJson{T}"/> reads it.</summary>
    public static async Task<T> ReadJsonAsync<T>(Task<string?> json, JSRead<T> read, string? refusing) =>
        ReadJson(await json, read, refusing);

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

    /// <summary>
    /// Says that the static native method <paramref name="method"/> of <paramref name="javaClass"/>, of the
    /// JNI signature <paramref name="signature"/>, runs <paramref name="function"/>: a <see cref="JavaExportAttribute"/>
    /// method's entry point, bound at the start of the next frame on Android.
    /// </summary>
    public static void Export(string javaClass, string method, string signature, nint function)
    {
        lock (s_unbound)
        {
            s_unbound.Add((javaClass, method, signature, function));
        }
    }

    /// <summary>What a <c>String</c> a native method was given with <paramref name="env"/> says, null for null; on the thread Java called it on.</summary>
    public static string? ReadString(nint env, nint value) =>
        Read(env, value, bytes: false) is { } read ? Encoding.UTF8.GetString(read) : null;

    /// <summary>What a <c>byte[]</c> a native method was given with <paramref name="env"/> holds, null for null; on the thread Java called it on.</summary>
    public static byte[]? ReadBytes(nint env, nint value) => Read(env, value, bytes: true);

    /// <summary>Runs <paramref name="run"/> at the start of the next frame, on the engine thread, after what was asked before it: a <see cref="JavaExportAttribute"/> method called by Java, <paramref name="method"/> its class's name and its own, as the Profiler names it.</summary>
    public static void Later(string method, Action run) => s_called.Enqueue((method, run));

    /// <summary>Says in the log that what Java gave its native method <paramref name="method"/> could not be read, so its <see cref="JavaExportAttribute"/> method does not run.</summary>
    public static void Unread(string method, Exception failed) =>
        Log.Write(LogSeverity.Error, "game", $"{method} was called, and what Java gave it could not be read: {failed.Message}");

    /// <summary>What Java settled taken, the exports registered since bound, and what Java called run: once a frame, by <see cref="World.StepAsync"/>, on Android.</summary>
    internal static unsafe void Step()
    {
        while (true)
        {
            ulong call;
            int ok;
            uint kind;
            long integer;
            double real;
            int length;
            int taken;
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_java_take_settled(&call, &ok, &kind, &integer, &real, &length, &taken));
            if (taken == 0)
            {
                break;
            }

            var answer = new Answer(ok != 0, kind, integer, real, Returned(length));
            Action<Answer>? waiting;
            lock (s_waiting)
            {
                s_waiting.Remove(call, out waiting);
            }

            // A Reply settled twice, or a call whose waiting was let go of: passed over.
            waiting?.Invoke(answer);
        }

        (string JavaClass, string Method, string Signature, nint Function)[] unbound;
        lock (s_unbound)
        {
            unbound = [.. s_unbound];
            s_unbound.Clear();
        }

        foreach ((string javaClass, string method, string signature, nint function) in unbound)
        {
            int status = AbyssFfi.abyss_java_register(javaClass, method, signature, function);
            if (status != AbyssStatus.Ok)
            {
                Log.Write(LogSeverity.Error, "game", $"{javaClass}.{method} cannot call its [JavaExport] method: {AbyssFfi.LastErrorMessage()}");
            }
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
                Log.Write(LogSeverity.Error, "game", $"A [JavaExport] method Java called threw: {failed}");
            }
        }
    }

    private static Task<T> Later<T>(string javaClass, string method, ReadOnlySpan<JavaArgument> arguments, uint kind, Func<Answer, T> read)
    {
        // Completed where its answer is taken, on the engine thread: what awaits it with no context
        // of its own goes on there.
        TaskCompletionSource<T> waiting = new();
        ulong call;
        lock (s_waiting)
        {
            call = ++s_next;
            s_waiting[call] = answer =>
            {
                if (!answer.Ok)
                {
                    waiting.SetException(new JavaException(answer.Bytes is { } message ? Encoding.UTF8.GetString(message) : "the Reply was failed"));
                }
                else if (kind != Nothing && answer.Kind != kind)
                {
                    waiting.SetException(new JavaException($"{javaClass}.{method} settled its Reply with {Named(answer.Kind)}, where its [JavaImport] method waits for {Named(kind)}"));
                }
                else
                {
                    waiting.SetResult(read(answer));
                }
            };
        }

        try
        {
            CallLater(javaClass, method, arguments, call);
        }
        catch (Exception failed) when (failed is JavaException or PlatformNotSupportedException or AbyssException)
        {
            lock (s_waiting)
            {
                s_waiting.Remove(call);
            }

            return Task.FromException<T>(failed);
        }

        return waiting.Task;
    }

    /// <summary>A kind as Java names it.</summary>
    private static string Named(uint kind) => kind switch
    {
        Bool => "a boolean",
        Int => "an int",
        Long => "a long",
        Float => "a float",
        Double => "a double",
        String => "a String",
        Bytes => "a byte[]",
        _ => "nothing",
    };

    private static unsafe (long Integer, double Real, int Length) Call(string javaClass, string method, ReadOnlySpan<JavaArgument> arguments, uint returns)
    {
        byte[] buffer = BufferFor(arguments);
        Span<NativeJavaArgument> given = arguments.Length <= 8 ? stackalloc NativeJavaArgument[arguments.Length] : new NativeJavaArgument[arguments.Length];
        long integer;
        double real;
        int length;
        fixed (byte* start = buffer)
        {
            Fill(arguments, buffer, start, given);
            fixed (NativeJavaArgument* first = given)
            {
                Check(AbyssFfi.abyss_java_call(javaClass, method, first, (uint)given.Length, returns, &integer, &real, &length), javaClass, method);
            }
        }

        return (integer, real, length);
    }

    private static unsafe void CallLater(string javaClass, string method, ReadOnlySpan<JavaArgument> arguments, ulong call)
    {
        byte[] buffer = BufferFor(arguments);
        Span<NativeJavaArgument> given = arguments.Length <= 8 ? stackalloc NativeJavaArgument[arguments.Length] : new NativeJavaArgument[arguments.Length];
        fixed (byte* start = buffer)
        {
            Fill(arguments, buffer, start, given);
            fixed (NativeJavaArgument* first = given)
            {
                Check(AbyssFfi.abyss_java_call_later(javaClass, method, first, (uint)given.Length, call), javaClass, method);
            }
        }
    }

    /// <summary>A buffer for every string's UTF-8 and every array's bytes of a call, pinned once.</summary>
    private static byte[] BufferFor(ReadOnlySpan<JavaArgument> arguments)
    {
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

        return new byte[total];
    }

    /// <summary>The arguments as the ABI takes them, their strings and arrays in <paramref name="buffer"/>, pinned at <paramref name="start"/>.</summary>
    private static unsafe void Fill(ReadOnlySpan<JavaArgument> arguments, byte[] buffer, byte* start, Span<NativeJavaArgument> given)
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
    }

    /// <summary>A call's status, thrown as what it says: no Java, what Java threw, or the engine's own failure.</summary>
    private static void Check(int status, string javaClass, string method)
    {
        switch (status)
        {
            case AbyssStatus.Ok:
                return;
            case AbyssStatus.NoJava:
                throw new PlatformNotSupportedException($"{javaClass}.{method} is Java's, and there is no Java anywhere but on Android: a [JavaImport] method goes to its class's stand-in there.");
            case AbyssStatus.JavaException:
                throw new JavaException(AbyssFfi.LastErrorMessage());
            default:
                AbyssFfi.ThrowIfFailed(status, nameof(AbyssFfi.abyss_java_call));
                return;
        }
    }

    private static int Copy(byte[] bytes, Span<byte> into)
    {
        bytes.CopyTo(into);
        return bytes.Length;
    }

    private static unsafe byte[]? Read(nint env, nint value, bool bytes)
    {
        int length;
        Check(AbyssFfi.abyss_java_read(env, value, bytes ? 1u : 0u, &length), "a [JavaExport] method's argument", "read");
        return Returned(length);
    }

    /// <summary>What the call, answer or read just made on this thread kept as a string's UTF-8 or an array, <paramref name="length"/> bytes; null for -1.</summary>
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

    /// <summary>What Java settled a Reply with: a value of its kind, or a failure's message in its bytes.</summary>
    private readonly record struct Answer(bool Ok, uint Kind, long Integer, double Real, byte[]? Bytes);
}
