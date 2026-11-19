using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The smallest thing a binding needs: a property that says when it changed.
/// </summary>
/// <remarks>
/// Hand-written rather than taken from a toolkit, for the same reason the rest of this repository
/// counts its dependencies: what a community MVVM package adds beyond this is source generators,
/// messaging and validation, none of which the editor uses, and all of which would have to be
/// listed, licensed and upgraded. If any of those start earning their place, take the package then.
/// </remarks>
public abstract class ObservableObject : INotifyPropertyChanged
{
    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Announces that <paramref name="property"/> changed.</summary>
    protected void Notify([CallerMemberName] string? property = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));

    /// <summary>Assigns <paramref name="field"/> and announces it, if the value is new.</summary>
    /// <returns><see langword="true"/> if the value changed.</returns>
    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? property = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        Notify(property);
        return true;
    }
}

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
    /// <param name="parameter">Not read.</param>
    public bool CanExecute(object? parameter) => _allowed?.Invoke() ?? true;

    /// <summary>Runs it.</summary>
    /// <param name="parameter">Not read.</param>
    public void Execute(object? parameter) => _run();
}
