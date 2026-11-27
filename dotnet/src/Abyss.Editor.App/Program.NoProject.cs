namespace Abyss.Editor.App;

/// <summary>
/// The editor opens a project, or does not start: what it says when it was given none, or one that is
/// not there, in a dialog of the platform's as none of the editor's windows is open yet; see <see cref="ErrorDialog"/>.
/// </summary>
internal static partial class Program
{
    /// <summary>What the dialog says to do about it.</summary>
    private const string OpenOne = "Open a project from Abyss Hub, or start the editor with --project and the project's folder.";

    /// <summary>The game <paramref name="launch"/> names, or null where it names none or one that is not there, which is said.</summary>
    private static GameProject? FindGame(Launch launch)
    {
        string why = "No project to open.";
        if (launch.Project is { } asked)
        {
            try
            {
                return GameProject.Find(asked);
            }
            catch (GameProjectException missing)
            {
                why = missing.Message;
            }
        }

        ErrorDialog.Show(Title, string.Join(Environment.NewLine, [why, .. launch.Problems, string.Empty, OpenOne]));
        return null;
    }
}
