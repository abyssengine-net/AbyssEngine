using Abyss.Core;

namespace Abyss.Steam;

/// <summary>
/// The field being typed into as Steam's floating keyboard takes it: <see cref="UiTyping"/>, its place in whole pixels of
/// the game's window.
/// </summary>
/// <param name="Field">The field's entity.</param>
/// <param name="Keys">The keys it takes.</param>
/// <param name="Asked">The number that changes each time a keyboard is asked for: <see cref="UiTyping.Asked"/>.</param>
/// <param name="X">Its left, from the window's.</param>
/// <param name="Y">Its top, from the window's.</param>
/// <param name="Width">Its width.</param>
/// <param name="Height">Its height.</param>
internal readonly record struct SteamTyping(ulong Field, UiKeys Keys, int Asked, int X, int Y, int Width, int Height)
{
    /// <summary>
    /// The keys Steam's keyboard shows for it (<see cref="SteamKeyboardMode"/>): an email address's for one, digits for what
    /// takes digits alone, and letters for the rest, whose minus, decimal separator or phone number's marks a pad of digits
    /// may not have: isteamutils.h says no more of it than "numeric".
    /// </summary>
    public int Mode => Keys switch
    {
        UiKeys.Email => SteamKeyboardMode.Email,
        UiKeys.Digits or UiKeys.Pin => SteamKeyboardMode.Numeric,
        _ => SteamKeyboardMode.SingleLine,
    };

    /// <summary>What <paramref name="typing"/> is to Steam; null for none.</summary>
    public static SteamTyping? Of(UiTyping? typing) =>
        typing is { } field
            ? new SteamTyping(
                field.Element.Entity,
                field.Keys,
                field.Asked,
                (int)MathF.Round(field.X),
                (int)MathF.Round(field.Y),
                (int)MathF.Round(field.Width),
                (int)MathF.Round(field.Height))
            : null;
}
