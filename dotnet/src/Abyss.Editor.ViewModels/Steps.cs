namespace Abyss.Editor.ViewModels;

/// <summary>A number dragged, rounded to the step a pixel of the drag is.</summary>
public static class Steps
{
    /// <summary>
    /// <paramref name="value"/> rounded to as many decimals as <paramref name="step"/> has, up to the
    /// fifteen <see cref="Math.Round(double, int, MidpointRounding)"/> takes, so a drag shows no more
    /// digits than a pixel of it moves. A step of nothing leaves it as it is.
    /// </summary>
    public static double Round(double value, double step) =>
        step == 0 || !double.IsFinite(step)
            ? value
            : Math.Round(value, (int)Math.Clamp(-Math.Floor(Math.Log10(Math.Abs(step))), 0, 15), MidpointRounding.AwayFromZero);
}
