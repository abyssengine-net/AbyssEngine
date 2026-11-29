namespace Abyss.Editor.ViewModels;

/// <summary>An assignment that says whether it changed anything, for a setter with work to do only then.</summary>
internal static class Assignment
{
    /// <summary>Assigns <paramref name="value"/> to <paramref name="field"/>; whether it was new.</summary>
    public static bool Changed<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        return true;
    }
}
