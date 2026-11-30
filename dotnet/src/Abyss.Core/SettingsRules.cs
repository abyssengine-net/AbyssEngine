using System.ComponentModel;

namespace Abyss.Core;

/// <summary>
/// Checks project settings that are a class past what their attributes ask: what depends on more than
/// one member, or on the game. The editor runs it each time their file changes, and shows each problem
/// it says beside its member; Play and Build wait until there are none. A game that is built does not run it.
/// </summary>
/// <remarks>
/// It is found beside the settings it checks, in the same game or package, and made with a constructor
/// that takes nothing.
/// </remarks>
/// <code>
/// public sealed class ShopRules : SettingsRules&lt;ShopSettings&gt;
/// {
///     public override void Check(ShopSettings settings, SettingsProblems problems)
///     {
///         foreach (ShopItem item in settings.Items.Where(item => item.Price &gt; 1000))
///         {
///             problems.Add(item, nameof(ShopItem.Price), "No item costs more than 1000.");
///         }
///     }
/// }
/// </code>
/// <typeparam name="T">The settings it checks.</typeparam>
public abstract class SettingsRules<T> : ISettingsRules
    where T : class, ISettingsData, new()
{
    /// <summary>Says what is wrong with <paramref name="settings"/> into <paramref name="problems"/>: nothing where nothing is.</summary>
    /// <param name="settings">The settings as their file says them, made for this check alone.</param>
    /// <param name="problems">Where each problem is said, beside the member it is of.</param>
    public abstract void Check(T settings, SettingsProblems problems);

    void ISettingsRules.Check(ISettingsData settings, SettingsProblems problems) => Check((T)settings, problems);
}

/// <summary>What <see cref="SettingsRules{T}"/> says is wrong, each problem beside the member it is of.</summary>
public sealed class SettingsProblems
{
    private readonly Dictionary<object, string> _paths;

    internal SettingsProblems(Dictionary<object, string> paths) => _paths = paths;

    internal List<SettingsProblem> Said { get; } = [];

    /// <summary>A problem with the settings as a whole, said at the top of their page.</summary>
    public void Add(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        Said.Add(new SettingsProblem(string.Empty, message));
    }

    /// <summary>A problem with one member: of the settings themselves, or of a class they hold, an item of a list among them.</summary>
    /// <param name="holder">The settings, or the class held, whose member it is.</param>
    /// <param name="member">The member's name: <c>nameof(ShopItem.Price)</c>.</param>
    /// <param name="message">What is wrong.</param>
    public void Add(object holder, string member, string message)
    {
        ArgumentNullException.ThrowIfNull(holder);
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(message);
        string path = _paths.TryGetValue(holder, out string? at) && at.Length > 0 ? at + "/" + member : member;
        Said.Add(new SettingsProblem(path, message));
    }
}

/// <summary>
/// What the source generator gives settings that are a class, and each class they hold: how it is
/// read and written, and how each class within it is found by its path. Not for a game's own code.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface ISettingsData : IPreferencesData
{
    /// <summary>Tells <paramref name="visit"/> this and each class it holds, with its path: members by name, items by number, joined by slashes.</summary>
    void VisitSettings(string path, Action<object, string> visit);
}

/// <summary>A <see cref="SettingsRules{T}"/> whose settings are not named: what the world runs.</summary>
internal interface ISettingsRules
{
    void Check(ISettingsData settings, SettingsProblems problems);
}
