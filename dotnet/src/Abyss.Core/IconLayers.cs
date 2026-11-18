using System.Globalization;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// A game's icon in layers on a platform that cuts it to a shape of its own: macOS, which puts it on
/// its rounded plate; Android, whose launcher masks it to its own shape; and iOS, which rounds the
/// corners of a square that it fills. A <see cref="Background"/>
/// image, or a <see cref="BackgroundColor"/>; a <see cref="Foreground"/> over it; and on Android a
/// <see cref="Monochrome"/> layer, which a themed launcher tints. Each image is a whole layer, as
/// each platform's own tools make them, a foreground keeping its own margin.
/// </summary>
/// <remarks>
/// Until any layer is set, the platform's icon is the game's Default Icon filling its shape: the
/// background, with nothing over it (<see cref="For"/>).
/// </remarks>
/// <param name="Background">The image under the rest, filling the shape; null for <see cref="BackgroundColor"/>.</param>
/// <param name="BackgroundColor">The color under the rest where there is no image, <c>#rrggbb</c>; null for white.</param>
/// <param name="Foreground">The image over the background; null for none.</param>
/// <param name="Monochrome">Android's layer a themed launcher tints, its alpha alone read; null for none.</param>
public sealed record IconLayers(SettingsImage? Background, string? BackgroundColor, SettingsImage? Foreground, SettingsImage? Monochrome = null)
{
    /// <summary>No layer set.</summary>
    public static IconLayers None { get; } = new(null, null, null);

    /// <summary>The color under the rest where nothing says one.</summary>
    public const string DefaultColor = "#ffffff";

    /// <summary>Whether no layer is set, so the platform's icon is the Default Icon.</summary>
    public bool SaysNothing => Background is null && BackgroundColor is null && Foreground is null && Monochrome is null;

    /// <summary>The background color as <c>0xRRGGBBAA</c>, opaque: <see cref="BackgroundColor"/>, or white.</summary>
    public uint ColorValue => Parse(BackgroundColor) ?? 0xFFFFFFFF;

    /// <summary>
    /// The layers a platform's icon is made of: these where any is set; otherwise the Default Icon
    /// as the background, filling the shape, with nothing over it; none with no Default Icon either.
    /// </summary>
    /// <param name="icon">The game's Default Icon; null for none.</param>
    /// <param name="inset">Whether the Default Icon is the background as it stands in for layers, which Android shows the middle of.</param>
    public IconLayers? For(SettingsImage? icon, out bool inset)
    {
        inset = SaysNothing;
        return !SaysNothing ? this : icon is null ? null : new IconLayers(icon, null, null);
    }

    /// <summary>A color as <c>#rrggbb</c> says it, <c>0xRRGGBBAA</c> and opaque; null for one that is not.</summary>
    public static uint? Parse(string? color) =>
        color is { Length: 7 } && color[0] == '#' && uint.TryParse(color.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint rgb)
            ? (rgb << 8) | 0xFF
            : null;
}

/// <summary>A game's icon in layers made as a platform takes it; see <see cref="IconLayers"/>.</summary>
public static class LayeredIcon
{
    /// <summary>The sizes an Android app's layers are written at, by density: 108 dp at each.</summary>
    public static IReadOnlyList<(string Density, int Size)> AndroidSizes { get; } =
        [("mdpi", 108), ("hdpi", 162), ("xhdpi", 216), ("xxhdpi", 324), ("xxxhdpi", 432)];

    /// <summary>
    /// A Mac app's icon <paramref name="size"/> pixels square, as a PNG: the background and the
    /// foreground on Apple's plate, its shadow under it.
    /// </summary>
    /// <param name="background">The background's image, its whole path; null for <paramref name="color"/>.</param>
    /// <param name="color">The background's color, <c>0xRRGGBBAA</c>, where there is no image.</param>
    /// <param name="foreground">The foreground's image, its whole path; null for none.</param>
    /// <param name="size">How many pixels square, 1 to 1024.</param>
    /// <exception cref="AbyssException">An image cannot be read, or the size is none an icon has.</exception>
    public static unsafe byte[] MacPng(string? background, uint color, string? foreground, int size)
    {
        uint needed;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_icon_mac_png(background, color, foreground, (uint)size, null, 0, &needed), nameof(AbyssFfi.abyss_icon_mac_png));
        byte[] bytes = new byte[needed];
        fixed (byte* output = bytes)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_icon_mac_png(background, color, foreground, (uint)size, output, needed, &needed), nameof(AbyssFfi.abyss_icon_mac_png));
        }

        return bytes;
    }

    /// <summary>The same icon as <see cref="MacPng"/> makes, as its pixels, four bytes each: what the editor shows.</summary>
    /// <exception cref="AbyssException">As <see cref="MacPng"/>.</exception>
    public static unsafe byte[] MacPixels(string? background, uint color, string? foreground, int size)
    {
        byte[] pixels = new byte[size * size * 4];
        fixed (byte* output = pixels)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_icon_mac_pixels(background, color, foreground, (uint)size, output, (uint)pixels.Length), nameof(AbyssFfi.abyss_icon_mac_pixels));
        }

        return pixels;
    }

    /// <summary>The size an iOS app's icon is made at, in pixels: the one image Xcode makes every size an iPhone and an iPad show from.</summary>
    public const int IOSSize = 1024;

    /// <summary>
    /// An iOS app's icon <paramref name="size"/> pixels square, as a PNG: the background filling the
    /// square and the foreground over it, opaque, white where they leave it clear, as iOS cuts it to
    /// its own shape and takes no transparency in it.
    /// </summary>
    /// <param name="background">The background's image, its whole path; null for <paramref name="color"/>.</param>
    /// <param name="color">The background's color, <c>0xRRGGBBAA</c>, where there is no image.</param>
    /// <param name="foreground">The foreground's image, its whole path; null for none.</param>
    /// <param name="size">How many pixels square, 1 to 1024.</param>
    /// <exception cref="AbyssException">An image cannot be read, or the size is none an icon has.</exception>
    public static unsafe byte[] IOSPng(string? background, uint color, string? foreground, int size)
    {
        uint needed;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_icon_ios_png(background, color, foreground, (uint)size, null, 0, &needed), nameof(AbyssFfi.abyss_icon_ios_png));
        byte[] bytes = new byte[needed];
        fixed (byte* output = bytes)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_icon_ios_png(background, color, foreground, (uint)size, output, needed, &needed), nameof(AbyssFfi.abyss_icon_ios_png));
        }

        return bytes;
    }

    /// <summary>The icon <see cref="IOSPng"/> makes as a home screen shows it, cut by its rounded shape, as its pixels, four bytes each: what the editor shows.</summary>
    /// <exception cref="AbyssException">As <see cref="IOSPng"/>.</exception>
    public static unsafe byte[] IOSPixels(string? background, uint color, string? foreground, int size)
    {
        byte[] pixels = new byte[size * size * 4];
        fixed (byte* output = pixels)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_icon_ios_pixels(background, color, foreground, (uint)size, output, (uint)pixels.Length), nameof(AbyssFfi.abyss_icon_ios_pixels));
        }

        return pixels;
    }

    /// <summary>
    /// One layer of an Android app's adaptive icon, <paramref name="size"/> pixels square, as a PNG:
    /// the image filling it, or, <paramref name="inset"/>, its middle 72 dp, which a launcher shows.
    /// </summary>
    /// <exception cref="AbyssException">The image cannot be read, or the size is none an icon has.</exception>
    public static unsafe byte[] AndroidLayerPng(string path, int size, bool inset)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        uint needed;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_icon_android_layer_png(path, (uint)size, inset ? 1u : 0u, null, 0, &needed), nameof(AbyssFfi.abyss_icon_android_layer_png));
        byte[] bytes = new byte[needed];
        fixed (byte* output = bytes)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_icon_android_layer_png(path, (uint)size, inset ? 1u : 0u, output, needed, &needed), nameof(AbyssFfi.abyss_icon_android_layer_png));
        }

        return bytes;
    }

    /// <summary>An Android app's adaptive icon as a launcher shows it, cut by a circle, as its pixels: what the editor shows.</summary>
    /// <exception cref="AbyssException">An image cannot be read, or the size is none an icon has.</exception>
    public static unsafe byte[] AndroidPixels(string? background, uint color, bool inset, string? foreground, int size)
    {
        byte[] pixels = new byte[size * size * 4];
        fixed (byte* output = pixels)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_icon_android_pixels(background, color, inset ? 1u : 0u, foreground, (uint)size, output, (uint)pixels.Length), nameof(AbyssFfi.abyss_icon_android_pixels));
        }

        return pixels;
    }
}
