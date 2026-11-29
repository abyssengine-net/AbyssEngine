using Abyss.Native;

namespace Abyss.Core;

/// <summary>Whether an entity is drawn, as Bevy's <c>Visibility</c> on it says; see <see cref="World.SetVisibility"/>.</summary>
public enum EntityVisibility
{
    /// <summary>Drawn where what is above it is; drawn at the top of the hierarchy.</summary>
    Inherited,

    /// <summary>Not drawn, nor anything under it set to Inherited. Its systems still see it.</summary>
    Hidden,

    /// <summary>Drawn even under a hidden parent.</summary>
    Visible,
}

public sealed unsafe partial class World
{
    /// <summary>
    /// Switches an entity on or off, and everything under it with it: off is Bevy's <c>Disabled</c>, which
    /// no query sees unless it asks, so nothing updates or draws it, and <c>DisabledByParent</c> on each
    /// descendant. Structural.
    /// </summary>
    /// <param name="entity">The entity to switch.</param>
    /// <param name="active">On, or off.</param>
    /// <returns>Whether that changed anything: false when it was already so.</returns>
    /// <exception cref="AbyssException">The entity is gone.</exception>
    public bool SetActive(ulong entity, bool active) =>
        active ? RemoveComponent(entity, Disabled) : AddComponent(entity, Disabled);

    /// <summary>
    /// Whether the entity itself is switched on, whatever is above it. What its checkbox shows.
    /// </summary>
    /// <exception cref="AbyssException">The entity is gone.</exception>
    public bool IsActiveSelf(ulong entity) => !ComponentsOf(entity).Contains(Disabled);

    /// <summary>
    /// Whether the entity is switched on and so is everything above it. Whether it is updated and
    /// drawn.
    /// </summary>
    /// <exception cref="AbyssException">The entity is gone.</exception>
    public bool IsActiveInHierarchy(ulong entity)
    {
        ComponentId[] carried = ComponentsOf(entity);
        return !carried.Contains(Disabled) && !carried.Contains(DisabledByParent);
    }

    /// <summary>
    /// Whether an entity is drawn, as Bevy's <c>Visibility</c> on it says: Inherited, Hidden or
    /// Visible; null for one that carries none, which Bevy draws as Inherited.
    /// </summary>
    /// <exception cref="AbyssException">The entity is gone.</exception>
    public EntityVisibility? VisibilityOf(ulong entity)
    {
        if (!ComponentsOf(entity).Contains(Visibility))
        {
            return null;
        }

        return ChoicesIn(entity, Visibility).TryGetValue(string.Empty, out string? value)
            && ComponentChoice.VariantOf(value) is { } variant
            && Enum.TryParse(variant, out EntityVisibility state)
                ? state
                : EntityVisibility.Inherited;
    }

    /// <summary>
    /// Sets whether an entity is drawn: Bevy's <c>Visibility</c>, given it where it has none, or taken off
    /// for null. Hidden hides it and what under it is Inherited; Visible draws it under a hidden parent.
    /// Its systems still update it, unlike one switched off (<see cref="SetActive"/>).
    /// </summary>
    /// <param name="entity">The entity.</param>
    /// <param name="visibility">Whether it is drawn, or null to take its <c>Visibility</c> off.</param>
    /// <returns>Whether that changed anything: false when it was already so.</returns>
    /// <exception cref="AbyssException">The entity is gone.</exception>
    public bool SetVisibility(ulong entity, EntityVisibility? visibility)
    {
        if (VisibilityOf(entity) == visibility)
        {
            return false;
        }

        if (visibility is not { } state)
        {
            return RemoveComponent(entity, Visibility);
        }

        AddComponent(entity, Visibility);
        SetChoice(entity, Visibility, string.Empty, $"\"{state}\"");
        return true;
    }

    /// <summary>
    /// What above an entity hides it: the nearest set Hidden, unless one set Visible comes first;
    /// null where nothing above it does. Whatever the entity itself is set to.
    /// </summary>
    /// <exception cref="AbyssException">The entity is gone.</exception>
    public ulong? HiddenBy(ulong entity)
    {
        for (ulong? above = ParentOf(entity); above is ulong at; above = ParentOf(at))
        {
            switch (VisibilityOf(at))
            {
                case EntityVisibility.Hidden:
                    return at;
                case EntityVisibility.Visible:
                    return null;
            }
        }

        return null;
    }
}
