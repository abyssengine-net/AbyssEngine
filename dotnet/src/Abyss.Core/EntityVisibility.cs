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
