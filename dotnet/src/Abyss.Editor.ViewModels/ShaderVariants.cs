using System.Collections.Concurrent;
using System.Diagnostics;
using Abyss.Core;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Collects the variants drawing asks the game's shaders for, compiles each to SPIR-V in the
/// background, and draws from them instead of the text while <see cref="UseCompiled"/> is on; see
/// <see cref="VariantCache"/> and <see cref="ShaderCompiler"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why variants.</b> Bevy composes a shader for each set of switches a draw asks for - the
/// mesh's attributes, the camera's settings, the lights, the pass - and a built game ships no WGSL,
/// only the SPIR-V compiled for each set. Which sets a game needs is Bevy's to decide as it draws,
/// so the editor writes down every one it draws (<see cref="World.DrawnVariants"/>), keeps them in
/// the game's list of them (<see cref="ShaderVariantList"/>), and compiles them into its cache.
/// </para>
/// <para>
/// <b>When.</b> A shader's variants are looked at the first time it is drawn in a session - by
/// then Bevy's shader library is loaded, which compiling one needs - whenever a new variant of it
/// is drawn, and whenever a shader file is saved (<see cref="Changed"/>), as any of them may import
/// the one saved. Each is compiled again only if what it is made from changed
/// (<see cref="ShaderCompiler.Stamp"/>). One compile at a time, on a thread of its own, every due
/// shader in turn; the status bar says how far along it is.
/// </para>
/// <para>
/// <b>Use Compiled Shaders</b>, in the Edit menu, draws the game's shaders as a built game does:
/// from these variants only, a variant nobody compiled magenta and said in the log. One collected
/// meanwhile is compiled and given to the world as it lands, so it is magenta only until then.
/// </para>
/// <para>Interface thread, but for the compiling itself; what it makes reaches the interface at <see cref="Pump"/>.</para>
/// </remarks>
public sealed class ShaderVariants
{
    private const string Source = "shader";

    private readonly IEngineGateway _engine;
    private readonly ConcurrentQueue<IReadOnlyList<DrawnVariant>> _drawn = new();
    private readonly ConcurrentQueue<Landed> _landed = new();
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly HashSet<string> _due = new(StringComparer.Ordinal);
    private readonly HashSet<string> _compiling = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _problems = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _versions = new(StringComparer.Ordinal);
    private Task _running = Task.CompletedTask;
    private int _asking;
    private int _total;
    private int _done;
    private string? _current;
    private string? _said;

    /// <param name="engine">Where the world is asked what was drawn, and told what was compiled.</param>
    public ShaderVariants(IEngineGateway engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        _engine = engine;
    }

    /// <summary>The cache the variants are kept in.</summary>
    public VariantCache Cache { get; } = new();

    /// <summary>Whether the game's shaders are drawn from their compiled variants, as a built game's are.</summary>
    public bool UseCompiled { get; private set; }

    /// <summary>
    /// What the status bar says while variants compile - <c>Compiling shaders 2 of 6 · glow.wesl</c> -
    /// and null when none are.
    /// </summary>
    public string? Status => _compiling.Count == 0
        ? null
        : $"Compiling shaders {Math.Min(Volatile.Read(ref _done) + 1, _total)} of {_total} · {Volatile.Read(ref _current) ?? _compiling.First()}";

    /// <summary>Whether any shader's variants are compiling.</summary>
    public bool Busy => _compiling.Count > 0;

    /// <summary>How far along the variants compiling now are, from nothing to all of them.</summary>
    public float Progress => _total == 0 ? 0f : (float)Volatile.Read(ref _done) / _total;

    /// <summary>Opens the variants a game lists and its cache holds.</summary>
    /// <param name="root">The cache folder's whole path, as <see cref="TextureCache.Root"/> has it; empty for none, which keeps nothing.</param>
    /// <param name="game">The game's folder, whose settings list its variants.</param>
    public void Open(string root, string game)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(game);

        Cache.Open(root, game);
        _seen.Clear();
        _due.Clear();
        _problems.Clear();
        _said = null;
        SayProblem();
    }

    /// <summary>Whether a shader's variants are compiling.</summary>
    /// <param name="shader">The shader, by its path in the <c>shaders</c> folder.</param>
    public bool IsCompiling(string shader) => _compiling.Contains(shader) || _due.Contains(shader);

    /// <summary>What went wrong compiling a shader the last time it was tried, or null.</summary>
    /// <param name="shader">The shader, by its path in the <c>shaders</c> folder.</param>
    public string? ProblemOf(string shader) => _problems.GetValueOrDefault(shader);

    /// <summary>A number that changes whenever a shader's variants do, for a panel to see they have.</summary>
    /// <param name="shader">The shader, by its path in the <c>shaders</c> folder.</param>
    public int VersionOf(string shader) => _versions.GetValueOrDefault(shader);

    /// <summary>A number that changes whenever any shader's variants do, for a page of them all to see they have.</summary>
    public int Version => _versions.Values.Sum();

    /// <summary>
    /// Adds a variant to the game's list by hand, as Project Settings' Shader Variants does for one
    /// the editor never draws; compiled as a drawn one is, once its shader has been drawn this
    /// session, and by a build either way. Says whether it was not there already.
    /// </summary>
    /// <param name="shader">The shader, by its path in the <c>shaders</c> folder.</param>
    /// <param name="switches">Its switches, as the engine writes them.</param>
    public bool Add(string shader, string switches)
    {
        ArgumentException.ThrowIfNullOrEmpty(shader);
        ArgumentNullException.ThrowIfNull(switches);

        if (!Cache.Collect(shader, switches))
        {
            return false;
        }

        if (_seen.Contains(shader))
        {
            _due.Add(shader);
        }

        _versions[shader] = VersionOf(shader) + 1;
        SayProblem();
        return true;
    }

    /// <summary>
    /// Takes one variant out of the game's list and deletes what it compiled to; drawn again, it is
    /// collected again, as a shader cleared is.
    /// </summary>
    /// <param name="shader">The shader, by its path in the <c>shaders</c> folder.</param>
    /// <param name="switches">Its switches, as the engine writes them.</param>
    public void Remove(string shader, string switches)
    {
        ArgumentException.ThrowIfNullOrEmpty(shader);
        ArgumentNullException.ThrowIfNull(switches);

        if (!Cache.Remove(shader, switches))
        {
            return;
        }

        _versions[shader] = VersionOf(shader) + 1;
        bool used = UseCompiled;
        List<CompiledVariant> given = used ? Compiled(shader) : [];
        SayProblem();

        _engine.Post(world =>
        {
            try
            {
                world.ForgetVariants(shader);
                if (used)
                {
                    world.UseCompiledVariants(shader, given);
                }
            }
            catch (AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, Source, $"{shader}'s variant could not be forgotten: {Said(refused)}");
            }
        });
    }

    /// <summary>Draws the game's shaders from their compiled variants, as a built game does, or from their text again.</summary>
    /// <param name="on">Whether to draw from compiled variants.</param>
    public void SetUseCompiled(bool on)
    {
        if (on == UseCompiled)
        {
            return;
        }

        UseCompiled = on;
        List<(string Shader, IReadOnlyList<CompiledVariant> Variants)> given =
            on ? [.. Cache.Shaders.Select(shader => (shader, Compiled(shader)))] : [];

        _engine.Post(world =>
        {
            try
            {
                world.UseCompiledShaders(on);
                foreach ((string shader, IReadOnlyList<CompiledVariant> variants) in given)
                {
                    world.UseCompiledVariants(shader, variants);
                }
            }
            catch (AbyssException refused)
            {
                Log.Write(LogSeverity.Error, Source, $"the compiled shaders could not be used: {Said(refused)}");
            }
        });

        Log.Write(LogSeverity.Info, Source, on
            ? "the game's shaders are drawn from their compiled variants, as a built game draws them"
            : "the game's shaders are drawn from their text again");
    }

    /// <summary>
    /// Looks at every shader drawn this session again, as a shader file saved asks: any of them may
    /// import the one saved, and a variant out of date is compiled again.
    /// </summary>
    public void Changed()
    {
        foreach (string shader in _seen)
        {
            _due.Add(shader);
        }
    }

    /// <summary>
    /// Forgets a shader's variants and deletes their SPIR-V; each is collected again the next time it
    /// is drawn. While compiled variants are used, the shader draws magenta until then.
    /// </summary>
    /// <param name="shader">The shader, by its path in the <c>shaders</c> folder.</param>
    public void Clear(string shader)
    {
        ArgumentException.ThrowIfNullOrEmpty(shader);

        Cache.Forget(shader);
        _problems.Remove(shader);
        _due.Remove(shader);
        _versions[shader] = VersionOf(shader) + 1;
        bool used = UseCompiled;

        _engine.Post(world =>
        {
            try
            {
                world.ForgetVariants(shader);
                if (used)
                {
                    world.UseCompiledVariants(shader, []);
                }
            }
            catch (AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, Source, $"{shader}'s variants could not be forgotten: {Said(refused)}");
            }
        });
    }

    /// <summary>
    /// Forgets every shader's variants, empties the game's list of them, and deletes their SPIR-V:
    /// Project Settings' Shader Variants' Clear All, for a game to collect what it draws again from
    /// nothing. Each is collected again the next time it is drawn.
    /// </summary>
    public void ClearAll()
    {
        IReadOnlyList<string> had = Cache.ForgetAll();
        foreach (string shader in had)
        {
            _problems.Remove(shader);
            _due.Remove(shader);
            _versions[shader] = VersionOf(shader) + 1;
        }

        bool used = UseCompiled;
        _engine.Post(world =>
        {
            try
            {
                foreach (string shader in had)
                {
                    world.ForgetVariants(shader);
                    if (used)
                    {
                        world.UseCompiledVariants(shader, []);
                    }
                }
            }
            catch (AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, Source, $"the shaders' variants could not be forgotten: {Said(refused)}");
            }
        });

        SayProblem();
        Log.Write(LogSeverity.Info, Source, had.Count == 0
            ? "no shader had variants to clear"
            : $"the variants of {had.Count} shader{(had.Count == 1 ? "" : "s")} were cleared, each collected again as it is drawn");
    }

    /// <summary>
    /// Takes variants as the world's <see cref="World.DrawnVariants"/> would have told them, for the
    /// next <see cref="Pump"/>: what a test does, whose world has no renderer to draw with.
    /// </summary>
    internal void Drew(IReadOnlyList<DrawnVariant> drawn) => _drawn.Enqueue(drawn);

    /// <summary>
    /// Asks the world what was drawn, keeps each variant new to the cache, takes what compiling has
    /// made, and starts compiling what is due. Interface thread, every frame.
    /// </summary>
    public void Pump()
    {
        if (Cache.Root.Length == 0)
        {
            return;
        }

        if (Interlocked.CompareExchange(ref _asking, 1, 0) == 0)
        {
            _engine.Post(world =>
            {
                try
                {
                    _drawn.Enqueue(world.DrawnVariants());
                }
                catch (AbyssException)
                {
                    // A world with no assets has drawn nothing.
                }
                finally
                {
                    Volatile.Write(ref _asking, 0);
                }
            });
        }

        while (_drawn.TryDequeue(out IReadOnlyList<DrawnVariant>? drawn))
        {
            foreach (DrawnVariant variant in drawn)
            {
                bool collected = Cache.Collect(variant.Shader, variant.Variant);
                if (_seen.Add(variant.Shader) | collected)
                {
                    _due.Add(variant.Shader);
                    _versions[variant.Shader] = VersionOf(variant.Shader) + 1;
                }
            }

            SayProblem();
        }

        while (_landed.TryDequeue(out Landed? landed))
        {
            Take(landed);
        }

        if (_due.Count > 0 && _running.IsCompleted)
        {
            Start();
        }
    }

    /// <summary>
    /// Waits for every compile under way to land, for <see cref="Pump"/> to take: what the editor
    /// closing does, so no variant is left half-written, and what a test does.
    /// </summary>
    public void Finish() => _running.Wait();

    /// <summary>A shader's variants that have been compiled and are there, as the world is given them.</summary>
    private List<CompiledVariant> Compiled(string shader) =>
        [.. Cache.Of(shader)
            .Where(variant => variant.Compiled)
            .Select(variant => new CompiledVariant(variant.Switches, Cache.ArtifactOf(shader, variant.Switches)))
            .Where(variant => File.Exists(variant.Artifact))];

    /// <summary>Compiles every shader due, on a thread of its own, with a compiler the world makes.</summary>
    private void Start()
    {
        List<Job> jobs = [.. _due.Select(shader => new Job(
            shader,
            [.. Cache.Of(shader).Select(variant => new Wanted(variant.Switches, variant.Stamp, Cache.ArtifactOf(shader, variant.Switches)))]))];

        _due.Clear();
        _compiling.Clear();
        _compiling.UnionWith(jobs.Select(job => job.Shader));
        _total = jobs.Sum(job => job.Variants.Count);
        Volatile.Write(ref _done, 0);
        Volatile.Write(ref _current, null);

        var made = new TaskCompletionSource();
        _running = made.Task;

        _engine.Post(world =>
        {
            ShaderCompiler compiler;
            try
            {
                compiler = world.ShaderCompiler();
            }
            catch (AbyssException refused)
            {
                foreach (Job job in jobs)
                {
                    _landed.Enqueue(new Landed(job.Shader, string.Empty, [], Said(refused), 0));
                }

                made.SetResult();
                return;
            }

            Task.Run(() =>
            {
                try
                {
                    Run(compiler, jobs);
                }
                finally
                {
                    compiler.Dispose();
                    made.SetResult();
                }
            });
        });
    }

    /// <summary>Each shader's variants out of date compiled, on a thread of its own.</summary>
    private void Run(ShaderCompiler compiler, IReadOnlyList<Job> jobs)
    {
        foreach (Job job in jobs)
        {
            Volatile.Write(ref _current, job.Shader);
            var clock = Stopwatch.StartNew();

            string stamp;
            try
            {
                stamp = compiler.Stamp(job.Shader);
            }
            catch (AbyssException refused)
            {
                Interlocked.Add(ref _done, job.Variants.Count);
                _landed.Enqueue(new Landed(job.Shader, string.Empty, [], Said(refused), 0));
                continue;
            }

            List<(string Switches, CompiledShader Made)> made = [];
            string? problem = null;

            foreach (Wanted variant in job.Variants)
            {
                if (problem is null && (variant.Stamp != stamp || !File.Exists(variant.Artifact)))
                {
                    try
                    {
                        made.Add((variant.Switches, compiler.Compile(job.Shader, variant.Switches, variant.Artifact)));
                    }
                    catch (AbyssException refused)
                    {
                        // The same mistake is in every variant, so the rest are not tried.
                        problem = Said(refused);
                    }
                }

                Interlocked.Increment(ref _done);
            }

            _landed.Enqueue(new Landed(job.Shader, stamp, made, problem, clock.Elapsed.TotalMilliseconds));
        }
    }

    /// <summary>Keeps what compiling a shader made, says so, and gives the world its variants if it draws from them.</summary>
    private void Take(Landed landed)
    {
        string shader = landed.Shader;
        _compiling.Remove(shader);
        _versions[shader] = VersionOf(shader) + 1;

        foreach ((string switches, CompiledShader made) in landed.Made)
        {
            Cache.Record(shader, switches, landed.Stamp, made);
        }

        SayProblem();

        if (landed.Problem is { } problem)
        {
            _problems[shader] = problem;
            int kept = Cache.Of(shader).Count(variant => variant.Compiled);
            Log.Write(LogSeverity.Error, Source, kept == 0
                ? $"{shader} did not compile: {problem}"
                : $"{shader} did not compile, so the {kept} variant{(kept == 1 ? "" : "s")} compiled before {(kept == 1 ? "is" : "are")} kept: {problem}");
        }
        else
        {
            _problems.Remove(shader);
        }

        if (landed.Made.Count == 0)
        {
            return;
        }

        ulong bytes = 0;
        ulong packed = 0;
        foreach ((_, CompiledShader made) in landed.Made)
        {
            bytes += made.Bytes;
            packed += made.Packed;
        }

        int count = landed.Made.Count;
        Log.Write(LogSeverity.Info, Source,
            $"{shader}: {count} variant{(count == 1 ? "" : "s")} compiled in {landed.Milliseconds:0} ms — {ImportViewModel.Bytes(bytes)} of SPIR-V, {ImportViewModel.Bytes(packed)} packed");

        if (UseCompiled)
        {
            List<CompiledVariant> given = Compiled(shader);
            _engine.Post(world =>
            {
                try
                {
                    world.UseCompiledVariants(shader, given);
                }
                catch (AbyssException refused)
                {
                    Log.Write(LogSeverity.Error, Source, $"{shader}'s compiled variants could not be used: {Said(refused)}");
                }
            });
        }
    }

    /// <summary>What went wrong keeping the variants, in the log once each time it is something else.</summary>
    private void SayProblem()
    {
        if (Cache.Problem is { } problem && problem != _said)
        {
            Log.Write(LogSeverity.Warning, Source, problem);
        }

        _said = Cache.Problem;
    }

    /// <summary>
    /// What the engine said went wrong, without the call and its status, nor its own lead-in for
    /// a shader: <c>plain.wesl:10:31 - unexpected token `)`</c>.
    /// </summary>
    private static string Said(AbyssException refused)
    {
        const string LeadIn = "the shader cannot be used: ";
        return refused.Detail.StartsWith(LeadIn, StringComparison.Ordinal) ? refused.Detail[LeadIn.Length..] : refused.Detail;
    }

    private sealed record Wanted(string Switches, string Stamp, string Artifact);

    private sealed record Job(string Shader, IReadOnlyList<Wanted> Variants);

    private sealed record Landed(string Shader, string Stamp, IReadOnlyList<(string Switches, CompiledShader Made)> Made, string? Problem, double Milliseconds);
}
