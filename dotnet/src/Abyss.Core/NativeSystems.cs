using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// A body of engine work written in Rust, which a <see cref="Schedule"/> can run as a system
/// alongside C# ones.
/// </summary>
/// <remarks>
/// <para>
/// Hot per-frame work (propagation, physics, culling) belongs in Rust, but a separate schedule before
/// or after the C# one would serialize against it wholesale or need a second overlap rule: a frame
/// is one dependency graph.
/// </para>
/// <para>
/// So a native system is an ordinary member of the schedule: the same terms, registry and conflict
/// analysis; only the body called differs.
/// </para>
/// <para>
/// A body receives what a C# system receives, its resolved chunks and the delta time, and no world
/// handle, so it touches nothing shared and runs on a worker thread with no lock.
/// </para>
/// </remarks>
public readonly record struct NativeBody
{
    private NativeBody(uint value) => Value = value;

    /// <summary>The native body id.</summary>
    internal uint Value { get; }

    private static NativeBody? _integrate;

    /// <summary>
    /// The engine's reference body: <c>a += b * deltaTime</c> over two three-<c>float</c> columns.
    /// </summary>
    /// <remarks>
    /// The benchmarks' workload, kept so the native and managed paths compare under the same chunks,
    /// schedule and frame.
    /// </remarks>
    public static NativeBody Integrate => _integrate ??= Lookup("integrate");

    /// <summary>Finds a registered native body by name.</summary>
    /// <exception cref="AbyssException">Nothing is registered under that name.</exception>
    public static unsafe NativeBody Lookup(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        uint body;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_native_body_lookup(name, &body),
            nameof(AbyssFfi.abyss_native_body_lookup));

        return new NativeBody(body);
    }

    /// <summary>The columns this body expects, in term order.</summary>
    internal unsafe NativeColumn[] Columns()
    {
        uint count;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_native_body_columns(Value, null, 0, &count),
            nameof(AbyssFfi.abyss_native_body_columns));

        if (count == 0)
        {
            return [];
        }

        var columns = new NativeColumn[count];
        fixed (NativeColumn* pointer = columns)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_native_body_columns(Value, pointer, count, &count),
                nameof(AbyssFfi.abyss_native_body_columns));
        }

        return columns;
    }

    /// <summary>
    /// Checks that <paramref name="terms"/> are the columns this body expects.
    /// </summary>
    /// <remarks>
    /// The only place they can be compared: a chunk carries base pointers and a row count, no element
    /// sizes, so a body given the wrong columns would reinterpret memory. Exact both ways: a declared write
    /// the body does not make is refused too, as over-declaring costs parallelism.
    /// </remarks>
    internal void ValidateTerms(ReadOnlySpan<QueryTerm> terms, string parameterName)
    {
        NativeColumn[] columns = Columns();

        if (terms.Length != columns.Length)
        {
            throw new ArgumentException(
                $"This native body takes {columns.Length} component term(s), but {terms.Length} " +
                "were given.",
                parameterName);
        }

        for (int i = 0; i < columns.Length; i++)
        {
            if (terms[i].ElementSize != columns[i].Size)
            {
                throw new ArgumentException(
                    $"Term {i} of this native body must be a {columns[i].Size}-byte component, " +
                    $"but the one given is {terms[i].ElementSize} bytes.",
                    parameterName);
            }

            bool wantsWrite = columns[i].Write != 0;
            bool declaresWrite = terms[i].Access == ComponentAccess.Write;

            if (wantsWrite != declaresWrite)
            {
                throw new ArgumentException(
                    $"Term {i} of this native body must be declared as " +
                    $"{(wantsWrite ? "a write" : "a read")}, but it was declared as " +
                    $"{(declaresWrite ? "a write" : "a read")}.",
                    parameterName);
            }
        }
    }
}
