using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A value the world reports and a person can change: held while they are changing it, and after,
/// until the world agrees or has disagreed for long enough.
/// </summary>
/// <remarks>The rule <see cref="FieldValueViewModel"/> follows, for values that are not numbers.</remarks>
internal sealed class Held<T>
    where T : notnull
{
    private readonly IEqualityComparer<T> _same;
    private T _value;
    private T _held;
    private T _missed;
    private bool _holding;
    private bool _hasMissed;
    private int _patience;

    /// <param name="value">What the world says to begin with.</param>
    /// <param name="same">
    /// What counts as the world agreeing; the type's own equality if not said. An enum's value is
    /// JSON, and the engine writes <c>1.0</c> where the panel wrote <c>1</c>.
    /// </param>
    internal Held(T value, IEqualityComparer<T>? same = null)
    {
        _same = same ?? EqualityComparer<T>.Default;
        _value = value;
        _held = value;
        _missed = value;
    }

    /// <summary>What to show.</summary>
    internal T Value => _value;

    /// <summary>Whether somebody is changing it right now. Leaving puts back what the world said meanwhile.</summary>
    internal bool Editing
    {
        get;
        set
        {
            field = value;

            if (!value && _hasMissed)
            {
                _hasMissed = false;
                Push(_missed);
            }
        }
    }

    /// <summary>Shows what somebody set, and keeps showing it until the world reports it back.</summary>
    internal void Commit(T value)
    {
        _value = value;
        _held = value;
        _holding = true;
        _patience = FieldValueViewModel.Patience;
    }

    /// <summary>Offers what the world says. Returns whether what is shown changed.</summary>
    internal bool Push(T value)
    {
        if (Editing)
        {
            _missed = value;
            _hasMissed = true;
            return false;
        }

        if (_holding)
        {
            if (_same.Equals(value, _held) || --_patience <= 0)
            {
                _holding = false;
            }
            else
            {
                return false;
            }
        }

        if (_same.Equals(value, _value))
        {
            return false;
        }

        _value = value;
        return true;
    }

    /// <summary>Stops holding a committed value; the focus hold stays, since somebody is still there.</summary>
    internal void Release()
    {
        _holding = false;
        _hasMissed = false;
    }

    /// <summary>Forgets everything, for another entity.</summary>
    internal void Reset(T value)
    {
        _value = value;
        _holding = false;
        _hasMissed = false;
        Editing = false;
    }
}
