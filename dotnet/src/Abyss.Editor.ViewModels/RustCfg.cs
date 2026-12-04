using System.Diagnostics;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A Rust target as <c>rustc --print cfg --target</c> says it: its triple and the conditions that hold
/// for it, such as <c>unix</c> and <c>target_os="android"</c>; and whether a dependency Cargo names for a
/// target, by a <c>cfg(...)</c> or a triple, is built for it.
/// </summary>
/// <remarks>
/// <c>cargo metadata --filter-platform</c> keeps a dependency built for another target where it is
/// also wanted in a way that holds for every target, such as by a test, and lists every way it is
/// wanted: so whether one way holds is this type's to say.
/// </remarks>
public sealed class RustCfg
{
    private readonly HashSet<string> _holds;

    /// <summary>The target <paramref name="triple"/>, with what <c>rustc --print cfg</c> printed of it, a condition a line.</summary>
    public RustCfg(string triple, string printed)
    {
        ArgumentException.ThrowIfNullOrEmpty(triple);
        ArgumentNullException.ThrowIfNull(printed);
        Triple = triple;
        _holds = printed.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Its triple: <c>aarch64-linux-android</c>.</summary>
    public string Triple { get; }

    /// <summary>
    /// What <paramref name="rustc"/> says of <paramref name="triple"/>, run in <paramref name="folder"/>,
    /// whose toolchain file picks the toolchain; the target need not be installed.
    /// </summary>
    /// <exception cref="InvalidOperationException">rustc could not say, saying why.</exception>
    public static RustCfg Of(string triple, string rustc, string? folder = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(rustc);
        var start = new ProcessStartInfo(rustc)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        if (folder is not null)
        {
            start.WorkingDirectory = folder;
        }

        foreach (string argument in (string[])["--print", "cfg", "--target", triple])
        {
            start.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(start) ?? throw new InvalidOperationException($"{rustc} could not be started");
        Task<string> errors = process.StandardError.ReadToEndAsync();
        string printed = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0
            ? new RustCfg(triple, printed)
            : throw new InvalidOperationException($"rustc --print cfg --target {triple} failed: {errors.Result.Trim()}");
    }

    /// <summary>
    /// Whether what Cargo wants for <paramref name="target"/> is built for this target: always for none,
    /// by its triple, or where its <c>cfg(...)</c> holds; also for one that cannot be read, so nothing
    /// built is left out.
    /// </summary>
    public bool Holds(string? target)
    {
        if (target is null)
        {
            return true;
        }

        if (!target.StartsWith("cfg(", StringComparison.Ordinal))
        {
            return string.Equals(target, Triple, StringComparison.Ordinal);
        }

        try
        {
            int at = 0;
            bool holds = Predicate(target, ref at);
            Skip(target, ref at);
            return at != target.Length || holds;
        }
        catch (FormatException)
        {
            return true;
        }
    }

    /// <summary>One predicate: <c>name</c>, <c>name = "value"</c>, or <c>all(...)</c>, <c>any(...)</c>, <c>not(...)</c>, <c>cfg(...)</c> of others.</summary>
    private bool Predicate(string text, ref int at)
    {
        Skip(text, ref at);
        int start = at;
        while (at < text.Length && (char.IsAsciiLetterOrDigit(text[at]) || text[at] == '_'))
        {
            at++;
        }

        if (at == start)
        {
            throw new FormatException($"no name at {start} of {text}");
        }

        string name = text[start..at];
        Skip(text, ref at);
        if (at < text.Length && text[at] == '(')
        {
            at++;
            var inner = new List<bool>();
            Skip(text, ref at);
            while (at < text.Length && text[at] != ')')
            {
                inner.Add(Predicate(text, ref at));
                Skip(text, ref at);
                if (at < text.Length && text[at] == ',')
                {
                    at++;
                    Skip(text, ref at);
                }
            }

            if (at == text.Length)
            {
                throw new FormatException($"{text} is not closed");
            }

            at++;
            return name switch
            {
                "cfg" or "all" => inner.All(holds => holds),
                "any" => inner.Any(holds => holds),
                "not" when inner.Count == 1 => !inner[0],
                _ => throw new FormatException($"{name}(...) is no predicate of {text}"),
            };
        }

        if (at < text.Length && text[at] == '=')
        {
            at++;
            Skip(text, ref at);
            if (at == text.Length || text[at] != '"')
            {
                throw new FormatException($"no value after {name} = in {text}");
            }

            int end = text.IndexOf('"', at + 1);
            if (end < 0)
            {
                throw new FormatException($"{text} has a value not closed");
            }

            string value = text[(at + 1)..end];
            at = end + 1;
            return _holds.Contains($"{name}=\"{value}\"");
        }

        return _holds.Contains(name);
    }

    private static void Skip(string text, ref int at)
    {
        while (at < text.Length && char.IsWhiteSpace(text[at]))
        {
            at++;
        }
    }
}
