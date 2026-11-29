namespace Abyss.Editor.ViewModels;

/// <summary>A command that runs a delegate, which a panel's button and a test drive alike.</summary>
/// <remarks>
/// A panel asks <see cref="CanExecute"/> each frame it draws the button, so nothing is told when
/// the answer changes.
/// </remarks>
public sealed class RelayCommand
{
    private readonly Action _run;
    private readonly Func<bool>? _allowed;

    /// <summary>Creates a command.</summary>
    /// <param name="run">What to do.</param>
    /// <param name="allowed">Whether it may run, or <see langword="null"/> for always.</param>
    public RelayCommand(Action run, Func<bool>? allowed = null)
    {
        ArgumentNullException.ThrowIfNull(run);
        _run = run;
        _allowed = allowed;
    }

    /// <summary>Whether it may run now.</summary>
    public bool CanExecute() => _allowed?.Invoke() ?? true;

    /// <summary>Runs it.</summary>
    public void Execute() => _run();
}
