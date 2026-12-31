using System.Reflection;
using System.Reflection.Emit;
using System.Text.RegularExpressions;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// What a game's code can call works in its built game: no public member of the engine reaches an entry
/// point <c>abyss-ffi</c> marks <c>#[editor_only]</c>, which a game's executable is built without and
/// refuses (<see cref="AbyssStatus.NotInBuiltGame"/>). What only the editor calls is internal to it.
/// </summary>
public sealed partial class BuiltGameApiTests
{
    /// <summary>The one-byte opcodes, by their byte.</summary>
    private static readonly OpCode[] OneByte = Opcodes(two: false);

    /// <summary>The opcodes after 0xFE, by their second byte.</summary>
    private static readonly OpCode[] TwoByte = Opcodes(two: true);

    /// <summary>An editor-only entry point's name, on the line after its attributes.</summary>
    [GeneratedRegex(@"\bfn\s+(abyss_\w+)\s*\(")]
    private static partial Regex EntryPoint();

    /// <summary>
    /// Handed to a game's code only inside the editor: an importer's context exists while the editor
    /// imports a file, and a built game imports none.
    /// </summary>
    private static readonly Type[] EditorHandsOut = [typeof(ImportContext)];

    /// <summary>Each public member of the engine's C#, through the internal code it calls, reaches no entry point a built game refuses; each found says which.</summary>
    [Fact]
    public void NoPublicMemberReachesWhatABuiltGameLeavesOut()
    {
        HashSet<string> refused = EditorOnlyEntryPoints();
        Assert.NotEmpty(refused);

        var found = new List<string>();
        foreach (Type type in typeof(World).Assembly.GetTypes().Where(static type => type.IsVisible && !EditorHandsOut.Contains(type)))
        {
            foreach (MethodBase member in Members(type).Where(GameReaches))
            {
                var reached = new SortedSet<string>(StringComparer.Ordinal);
                Walk(member, refused, reached, []);
                if (reached.Count > 0)
                {
                    found.Add($"{type.FullName}.{member.Name} reaches {string.Join(", ", reached)}");
                }
            }
        }

        Assert.True(found.Count == 0, string.Join(Environment.NewLine, found.Order(StringComparer.Ordinal)));
    }

    /// <summary>The entry points <c>abyss-ffi</c>'s sources mark <c>#[editor_only]</c>, by name.</summary>
    private static HashSet<string> EditorOnlyEntryPoints()
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        string sources = Path.Combine(Root(), "rust", "crates", "abyss-ffi", "src");
        foreach (string file in Directory.EnumerateFiles(sources, "*.rs", SearchOption.AllDirectories))
        {
            string[] lines = File.ReadAllLines(file);
            for (int at = 0; at < lines.Length; at++)
            {
                if (lines[at].Trim() != "#[editor_only]")
                {
                    continue;
                }

                // The attributes after it, then the signature.
                Match name = lines.Skip(at + 1).Take(8).Select(static line => EntryPoint().Match(line)).FirstOrDefault(static match => match.Success)
                    ?? throw new InvalidDataException($"{file}:{at + 1}: #[editor_only] on no entry point");
                names.Add(name.Groups[1].Value);
            }
        }

        return names;
    }

    /// <summary>The methods, accessors and constructors <paramref name="type"/> declares.</summary>
    private static IEnumerable<MethodBase> Members(Type type) =>
        type.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .OfType<MethodBase>();

    /// <summary>Whether a game's code can call <paramref name="method"/>: public or protected, of a public type.</summary>
    private static bool GameReaches(MethodBase method) =>
        method.DeclaringType is { IsVisible: true } && (method.IsPublic || method.IsFamily || method.IsFamilyOrAssembly);

    /// <summary>
    /// Adds to <paramref name="reached"/> each refused entry point <paramref name="method"/> calls, and
    /// those the engine's internal code it calls reaches: what a game calls is checked on its own.
    /// </summary>
    private static void Walk(MethodBase method, HashSet<string> refused, SortedSet<string> reached, HashSet<(Module, int)> seen)
    {
        if (!seen.Add((method.Module, method.MetadataToken)) || method.GetMethodBody()?.GetILAsByteArray() is not { } il)
        {
            return;
        }

        foreach (MethodBase called in Calls(method, il))
        {
            if (called.DeclaringType == typeof(AbyssFfi))
            {
                if (refused.Contains(called.Name))
                {
                    reached.Add(called.Name);
                }
            }
            else if (called.Module == method.Module && !GameReaches(called))
            {
                Walk(called, refused, reached, seen);
            }
        }
    }

    /// <summary>The methods <paramref name="il"/> calls, makes delegates of or constructs with.</summary>
    private static IEnumerable<MethodBase> Calls(MethodBase method, byte[] il)
    {
        Type[]? typeArguments = method.DeclaringType is { IsGenericType: true } declaring ? declaring.GetGenericArguments() : null;
        Type[]? methodArguments = method.IsGenericMethod ? method.GetGenericArguments() : null;
        int at = 0;
        while (at < il.Length)
        {
            OpCode op = il[at] == 0xFE ? TwoByte[il[at + 1]] : OneByte[il[at]];
            at += op.Size;
            if (op.OperandType == OperandType.InlineMethod)
            {
                MethodBase? called = null;
                try
                {
                    called = method.Module.ResolveMethod(BitConverter.ToInt32(il, at), typeArguments, methodArguments);
                }
                catch (ArgumentException)
                {
                    // A method of a type the tests do not load; it is not the engine's.
                }

                if (called is not null)
                {
                    yield return called;
                }
            }

            at += op.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + (4 * BitConverter.ToInt32(il, at)),
                _ => 4,
            };
        }
    }

    private static OpCode[] Opcodes(bool two)
    {
        var table = new OpCode[256];
        foreach (FieldInfo field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            if (field.GetValue(null) is OpCode op && (op.Size == 2) == two)
            {
                table[(ushort)op.Value & 0xFF] = op;
            }
        }

        return table;
    }

    private static string Root()
    {
        string? at = AppContext.BaseDirectory;
        while (at is not null && !File.Exists(Path.Combine(at, "AGENTS.md")))
        {
            at = Path.GetDirectoryName(at);
        }

        return at ?? throw new DirectoryNotFoundException("The repository's AGENTS.md is above none of the tests' folders.");
    }
}
