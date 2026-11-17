using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// One entity of what was copied or cut in the hierarchy, to paste, and everything under it; see
/// <see cref="HierarchyViewModel.Clipboard"/>, which holds one of these for each.
/// </summary>
/// <remarks>
/// <para>
/// <b>A copy is kept as it was when it was copied.</b> The engine keeps the entity and what is under
/// it under <see cref="Token"/>, every value whole, and leaves them where they are
/// (<see cref="World.KeepEntities"/>); each paste puts what it kept back as new entities, so it is
/// pasted as often as it is asked for, each a copy of it as it was.
/// </para>
/// <para>
/// <b>What is cut is kept nowhere.</b> It stays where it is, marked, until a paste moves it; it is
/// pasted once.
/// </para>
/// </remarks>
public sealed class Clipboard
{
    private ComponentId[] _components = [];

    internal Clipboard(ulong entity, string title, string? name, ulong token, bool cut)
    {
        Entity = entity;
        Title = title;
        Name = name;
        Token = token;
        IsCut = cut;
    }

    /// <summary>The entity copied or cut.</summary>
    public ulong Entity { get; }

    /// <summary>What its row read, which a menu names a paste of it by.</summary>
    public string Title { get; }

    /// <summary>Its name, which a copy pasted is given, or null for an entity with none.</summary>
    public string? Name { get; }

    /// <summary>What the engine keeps a copy under; zero for what was cut, which is kept nowhere.</summary>
    public ulong Token { get; }

    /// <summary>Whether it was cut, so a paste moves it, rather than copied.</summary>
    public bool IsCut { get; }

    /// <summary>Where the entity copied was when it was copied, learned as the engine keeps it. Engine thread.</summary>
    public Placement Was { get; private set; }

    /// <summary>Every component what was copied carried, once the engine has kept it.</summary>
    public IReadOnlyList<ComponentId> Components => Volatile.Read(ref _components);

    /// <summary>Records where it was and what it carried as the engine keeps it. Engine thread.</summary>
    internal void Record(Placement was, IReadOnlyList<ComponentId> components)
    {
        Was = was;
        Volatile.Write(ref _components, [.. components]);
    }
}
