using System.Reflection;

namespace Abyss.Core;

/// <summary>A part of a game: what it adds to a schedule when the game plays.</summary>
/// <remarks>
/// <para>
/// <b>Bevy's shape, for the game's C# half:</b> as a Bevy <c>Plugin</c>'s <c>build</c> adds systems to an
/// app, this adds C# systems to a <see cref="Schedule"/>. Built each time the game starts playing (in its
/// <c>Program</c>, and in the editor at every Play), so what it keeps starts fresh each time. One marked
/// <see cref="ExecuteAlwaysAttribute"/> runs while the game is edited too, one marked
/// <see cref="EditorOnlyAttribute"/> only in the editor; the editor builds those as it opens the game and
/// again at every Play.
/// </para>
/// <para>
/// Its components are registered already: reach them with <see cref="World.Component{T}"/> on
/// <c>schedule.World</c>; registering again declares a second component nothing carries.
/// </para>
/// <example>
/// <code>
/// [assembly: AbyssPlugin&lt;OrbitGame&gt;]
///
/// internal sealed class OrbitGame : IPlugin
/// {
///     public void Build(Schedule schedule) =&gt;
///         Wobbling.Add(schedule, schedule.World.Transform(), schedule.World.Component&lt;Wobble&gt;());
/// }
/// </code>
/// </example>
/// <para>
/// <b>Code that is no system's</b> has three optional places, each run between frames on the engine
/// thread: <see cref="BeforeFirstScene"/>, which may await and choose the first scene; <see cref="Started"/>,
/// once it is open; and <see cref="Stopping"/>. What it keeps outside the ECS goes in
/// <see cref="World.Services"/>, and what runs over frames in a flow, <see cref="Schedule.AddFlow"/>.
/// </para>
/// </remarks>
public interface IPlugin
{
    /// <summary>Adds the plugin's systems to a schedule the game is about to play.</summary>
    void Build(Schedule schedule);

    /// <summary>
    /// Runs before the game's first scene is read, every plugin's in turn, the scene waiting until
    /// each is over: to read a save, sign in, fetch what the game is set up with, and say which
    /// scene it opens (<see cref="GameStart.FirstScene"/>). It may await; what follows an await
    /// comes back to the engine thread. In the editor it runs at Play, the open scene playing.
    /// </summary>
    /// <param name="start">The game starting: the world, the scene it opens, and what to wait with.</param>
    Task BeforeFirstScene(GameStart start) => Task.CompletedTask;

    /// <summary>Runs once the game has started, its first scene active, before its flows start.</summary>
    /// <param name="world">The world, the plugin's own until it returns.</param>
    void Started(World world)
    {
    }

    /// <summary>
    /// Runs as the game stops — Stop in the editor, quitting, the game's scripts built again — before
    /// its async code is stopped: to save, to sign out, to close what it opened.
    /// </summary>
    /// <param name="world">The world, as the game left it.</param>
    void Stopping(World world)
    {
    }
}

/// <summary>A plugin an assembly names as its game's; see <see cref="AbyssPluginAttribute{T}"/>.</summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true, Inherited = false)]
public abstract class AbyssPluginAttribute : Attribute
{
    private protected AbyssPluginAttribute()
    {
    }

    /// <summary>The plugin's type.</summary>
    public abstract Type Plugin { get; }

    /// <summary>
    /// Whether the plugin runs while its game is edited, as well as while it plays: whether its type
    /// is marked <see cref="ExecuteAlwaysAttribute"/>.
    /// </summary>
    public bool ExecutesAlways => Plugin.IsDefined(typeof(ExecuteAlwaysAttribute), inherit: false);

    /// <summary>
    /// Whether the plugin is the editor's alone, and never built by the game on its own: whether its
    /// type is marked <see cref="EditorOnlyAttribute"/>.
    /// </summary>
    public bool IsEditorOnly => Plugin.IsDefined(typeof(EditorOnlyAttribute), inherit: false);

    /// <summary>
    /// Every plugin an assembly names: the ones that run always first and the editor's own last, as
    /// the editor has them, and otherwise in no particular order.
    /// </summary>
    public static IReadOnlyList<AbyssPluginAttribute> In(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        return [
            .. assembly.GetCustomAttributes<AbyssPluginAttribute>()
                .OrderBy(named => named.IsEditorOnly ? 2 : named.ExecutesAlways ? 0 : 1)
                .ThenBy(named => named.Plugin.FullName, StringComparer.Ordinal),
        ];
    }

    /// <summary>Makes a fresh one.</summary>
    public abstract IPlugin Create();
}

/// <summary>Names a plugin the game plays with, as <c>abyss_ffi::plugin!</c> names a Rust one.</summary>
/// <remarks>
/// <para>
/// <b>Named, not found:</b> finding every <see cref="IPlugin"/> would build a second time, in no order, the
/// plugins another builds in the order it needs. A plugin that needs others builds them itself. Named
/// plugins are built in no promised order, as Rust ones are.
/// </para>
/// <para>
/// Generic so the compiler checks it: a type that is not a plugin, or cannot be made without
/// arguments, does not build.
/// </para>
/// </remarks>
/// <typeparam name="T">The plugin.</typeparam>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true, Inherited = false)]
public sealed class AbyssPluginAttribute<T> : AbyssPluginAttribute
    where T : IPlugin, new()
{
    /// <inheritdoc/>
    public override Type Plugin => typeof(T);

    /// <inheritdoc/>
    public override IPlugin Create() => new T();
}

/// <summary>Marks a plugin that runs while its game is edited, as well as while it plays.</summary>
/// <remarks>
/// <para>
/// <b>For what the editor should show as the game is edited</b>: something placed from numbers the
/// Inspector edits, a trajectory drawn for a level designer. A Rust plugin is marked
/// <c>plugin!(#[execute_always] Placing)</c>. It is part of the game and runs in the built game too; what
/// only the editor needs goes in a plugin marked <see cref="EditorOnlyAttribute"/>.
/// </para>
/// <para>
/// Built as the editor opens the game and again at every Play from freshly loaded C#, so its statics
/// start as initialized. Its systems run every frame the editor draws, not only when the scene changes.
/// In play they run before the game's other systems, as <see cref="Schedule.AddPlugins(Assembly)"/> builds
/// them first; a pause holds them with the rest.
/// </para>
/// <para>
/// What its systems change while editing stays changed and is saved with the scene; one that should act
/// only in play reads <see cref="World.GameMode"/>. What they change during Play is put back at Stop.
/// </para>
/// <para>
/// Not inherited, so marking one never makes another run while editing unannounced.
/// </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class ExecuteAlwaysAttribute : Attribute
{
}

/// <summary>
/// Marks a plugin that is the editor's alone: built and run by the editor, and never by the game on
/// its own.
/// </summary>
/// <remarks>
/// <para>
/// <b>For what helps whoever edits the game</b>, above all what is drawn over the Scene panel with
/// <see cref="SystemContext.Gizmos"/>: reach, heading, more for what is picked
/// (<see cref="SystemContext.Selection"/>). Its systems are ordinary systems reading the game's
/// components, which stay data.
/// </para>
/// <para>
/// <b>Always running, in the editor:</b> built as it opens the game, at every Play, and as a rebuilt
/// game loads; its systems run every frame after the game's own, while editing, playing and paused.
/// <see cref="Schedule.AddPlugins(Assembly)"/>, which a game's <c>Program</c> uses, passes it over.
/// </para>
/// <para>
/// Marked <see cref="ExecuteAlwaysAttribute"/> as well, it is still the editor's alone. Not inherited.
/// </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class EditorOnlyAttribute : Attribute
{
}

/// <remarks>Adding a game's plugins; see <see cref="IPlugin"/>.</remarks>
public sealed partial class Schedule
{
    /// <summary>Builds a plugin into this schedule; given to a schedule's <see cref="Fixed"/> systems, into the schedule they are of, which starts and stops it.</summary>
    /// <returns>The schedule it was built into, for chaining.</returns>
    public Schedule AddPlugin(IPlugin plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        if (_fixedOf is not null)
        {
            return _fixedOf.AddPlugin(plugin);
        }

        // Each system it adds kept as its, for a profiler to say whose it is; see Timings.
        Type? outer = _building;
        _building = plugin.GetType();
        try
        {
            plugin.Build(this);
        }
        finally
        {
            _building = outer;
        }

        _plugins.Add(plugin);
        return this;
    }

    /// <summary>
    /// Builds every plugin an assembly names with <see cref="AbyssPluginAttribute{T}"/> into this
    /// schedule, but those marked <see cref="EditorOnlyAttribute"/>: what a game's <c>Program</c> plays
    /// with, and so exactly what the editor plays. The ones marked
    /// <see cref="ExecuteAlwaysAttribute"/> are built first, so their systems come first where two
    /// touch the same thing, as they do in the editor.
    /// </summary>
    /// <returns>This schedule, for chaining.</returns>
    public Schedule AddPlugins(Assembly assembly)
    {
        foreach (AbyssPluginAttribute named in AbyssPluginAttribute.In(assembly))
        {
            if (!named.IsEditorOnly)
            {
                AddPlugin(named.Create());
            }
        }

        return this;
    }

    /// <summary>
    /// Builds every plugin a game and its packages name into this schedule (see
    /// <see cref="AddPlugins(Assembly)"/>): each package's first, after the packages it needs, as
    /// <paramref name="packages"/> has them, so a game's plugins build on its packages'.
    /// </summary>
    /// <param name="game">The game's assembly.</param>
    /// <param name="packages">Its packages' assemblies, each after the packages it needs.</param>
    /// <returns>This schedule, for chaining.</returns>
    public Schedule AddPlugins(Assembly game, IReadOnlyList<Assembly> packages)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(packages);

        foreach (Assembly package in packages)
        {
            AddPlugins(package);
        }

        return AddPlugins(game);
    }
}
