using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The undo and redo stacks of what a person has done.
/// </summary>
/// <remarks>
/// <para>
/// It holds plain data and applies nothing: the editor decides which write to post on which thread,
/// so this is tested without an engine.
/// </para>
/// <para>
/// A drag is one entry. A dragged number is written every frame so the world follows it, so a change
/// made while the control that made the last one is still held, to the same values, folds into that
/// entry: it keeps the first change's old value and the latest new one. The panel says which control
/// is held through <see cref="Hold"/>.
/// </para>
/// <para>
/// Controls that move a view rather than the world, such as the camera distance, and Play, Pause and
/// Step are not recorded.
/// </para>
/// </remarks>
public sealed class History
{
    /// <summary>How many changes are remembered before the oldest is forgotten.</summary>
    /// <remarks>
    /// A bound rather than a budget: an editor left open for a day would otherwise hold every
    /// number anybody typed. Two hundred is far past what anybody reaches for and small enough
    /// that the list costs nothing.
    /// </remarks>
    public const int Depth = 200;

    private readonly List<Change> _done = [];
    private readonly List<Change> _undone = [];

    /// <summary>The last entry, for as long as the control that made it is held; see <see cref="Hold"/>.</summary>
    private Change? _open;

    /// <summary>The control that made <see cref="_open"/>, or zero until the end of the frame it was made in.</summary>
    private uint _openBy;

    /// <summary>
    /// How many changes the world is past where it was last saved: one more for each done or done
    /// again, one fewer for each undone, so below zero after undoing past it. See <see cref="Unsaved"/>.
    /// </summary>
    private int _sinceSaved;

    /// <summary>Whether where it was saved cannot be come back to by undoing or doing again; see <see cref="Unsaved"/>.</summary>
    private bool _lost;

    /// <summary>Creates an empty history.</summary>
    public History()
    {
        Undo = new RelayCommand(StepBack, () => CanUndo);
        Redo = new RelayCommand(StepForward, () => CanRedo);
    }

    /// <summary>Asks for a change to be applied, forwards or backwards.</summary>
    /// <remarks>
    /// The second argument is the direction: <see langword="true"/> to do it again,
    /// <see langword="false"/> to put it back.
    /// </remarks>
    public event Action<Change, bool>? Replay;

    /// <summary>Takes back the last change.</summary>
    public RelayCommand Undo { get; }

    /// <summary>Does the last undone change again.</summary>
    public RelayCommand Redo { get; }

    /// <summary>Whether there is anything to take back.</summary>
    public bool CanUndo => _done.Count > 0;

    /// <summary>Whether there is anything to do again.</summary>
    public bool CanRedo => _undone.Count > 0;

    /// <summary>What the undo menu item reads.</summary>
    /// <remarks>
    /// Named rather than bare, because "Undo" alone asks a person to remember what they did and
    /// "Undo metallic" does not. It is the one place the editor says what a change <i>was</i>.
    /// </remarks>
    public string UndoName => CanUndo ? $"Undo {_done[^1].Name}" : "Undo";

    /// <summary>What the redo menu item reads.</summary>
    public string RedoName => CanRedo ? $"Redo {_undone[^1].Name}" : "Redo";

    /// <summary>How many changes are remembered.</summary>
    public int Count => _done.Count;

    /// <summary>Whether the world has changed since it was last saved or opened.</summary>
    /// <remarks>
    /// <para>
    /// It follows the position in the history: each change done moves one step away from the save and
    /// each undo one step back, so undoing to the save leaves nothing to save. A new change after undoing
    /// past the save discards the way back, and so does dropping the oldest change on that way past
    /// <see cref="Depth"/>; after either, only a save makes it saved again.
    /// </para>
    /// <para>
    /// A change saved as it is made, such as a material file's (<see cref="Change.Lasting"/>), does not
    /// count, since saving the scene would not save it. A change made outside the history is reported
    /// through <see cref="MarkUnsaved"/>.
    /// </para>
    /// </remarks>
    public bool Unsaved => _lost || _sinceSaved != 0;

    /// <summary>
    /// A count that rises as the world changes through here - a change made, folded into the last,
    /// undone, done again, gone back to, marked - so two readings that are the same say nothing has
    /// changed between them; what a scene's backup goes by.
    /// </summary>
    public int Edits { get; private set; }

    /// <summary>Records a change a person just made.</summary>
    /// <remarks>
    /// Recording clears the redo stack; the history does not branch. A change made while the control
    /// that made the last one is still held, to the same values, folds into it (<see cref="Hold"/>), and
    /// a fold back to where the entry began removes it: a color picked and then put back with Escape
    /// leaves no entry.
    /// </remarks>
    /// <param name="change">The change.</param>
    public void Record(Change change)
    {
        ArgumentNullException.ThrowIfNull(change);

        if (_open is { } open && _openBy != 0 && _done.Count > 0 && ReferenceEquals(open, _done[^1]) && open.Fold(change) is { } folded)
        {
            if (folded.Unchanged)
            {
                // Back where it began: there is nothing to take back, so there is no entry.
                Step(open, -1);
                _done.RemoveAt(_done.Count - 1);
                _open = null;
                _openBy = 0;
                Announce();
                return;
            }

            // Nothing a menu reads changes: the entry is the same one, going further.
            _done[^1] = folded;
            _open = folded;
            Edits++;
            return;
        }

        // Where it was saved, if that is ahead, goes with everything that could be done again.
        if (_sinceSaved < 0)
        {
            _lost = true;
        }

        _undone.Clear();
        _done.Add(change);
        Step(change, 1);

        if (_done.Count > Depth)
        {
            _done.RemoveAt(0);
        }

        _open = change;
        _openBy = 0;
        Announce();
    }

    /// <summary>Says which control is held at the end of a frame: zero for none. Interface thread.</summary>
    /// <remarks>
    /// <para>
    /// The panel calls it once a frame, after drawing, with the toolkit's id for the control being held
    /// (a number box pressed or typed in). The id must be stable across frames and unique. This layer
    /// cannot see a drag any other way.
    /// </para>
    /// <para>
    /// An entry belongs to the control held when its frame ends, not when it was made, since a control
    /// can change a value in the frame it is pressed (a slider jumps to the press). The entry stays open
    /// to folding while every later frame ends with that control held. Letting go, taking another
    /// control, an undo and Stop (<see cref="ReturnTo"/>) close it, so two drags of the same box are two
    /// entries.
    /// </para>
    /// </remarks>
    /// <param name="control">The control held, or zero.</param>
    public void Hold(uint control)
    {
        if (_open is null)
        {
            return;
        }

        if (control == 0 || (_openBy != 0 && control != _openBy))
        {
            _open = null;
            _openBy = 0;
            return;
        }

        _openBy = control;
    }

    /// <summary>Forgets everything, which is what opening a different scene means.</summary>
    /// <remarks>
    /// An entry names an entity and a component id, and those mean something only in the world
    /// that issued them. Keeping a history across a scene being replaced would be keeping writes
    /// aimed at entities that no longer exist - refused if you are lucky, and aimed at whatever
    /// reused the slot if you are not.
    /// </remarks>
    public void Clear()
    {
        _sinceSaved = 0;
        _lost = false;

        if (_done.Count == 0 && _undone.Count == 0)
        {
            return;
        }

        _done.Clear();
        _undone.Clear();
        Announce();
    }

    /// <summary>Says the world is as it was saved, now: what a save does.</summary>
    /// <remarks>
    /// Closes the entry a held control is still adding to, so a drag going on through a save is two
    /// changes, the one saved and the one not.
    /// </remarks>
    public void Saved()
    {
        _open = null;
        _openBy = 0;

        if (!Unsaved)
        {
            return;
        }

        _sinceSaved = 0;
        _lost = false;
    }

    /// <summary>
    /// Says the world has changed in a way no change in here records - a prefab built into it - so
    /// it is unsaved until the next save, whatever is undone.
    /// </summary>
    public void MarkUnsaved()
    {
        Edits++;
        if (_lost)
        {
            return;
        }

        _lost = true;
    }

    /// <summary>What the history holds now, to come back to with <see cref="ReturnTo"/>.</summary>
    /// <remarks>
    /// Closes the entry a held control is still adding to, so nothing done after the mark folds
    /// into an entry from before it.
    /// </remarks>
    public Bookmark Mark()
    {
        _open = null;
        _openBy = 0;
        return new([.. _done], [.. _undone], _sinceSaved, _lost);
    }

    /// <summary>
    /// Puts the history back as it was at a <see cref="Mark"/>, dropping what came since except what
    /// stays changed (<see cref="Change.Lasting"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// What Stop does. Stop restores everything changed during play, so a change recorded then has lost
    /// its "before": undoing it would write a value from the middle of a game into the scene. The entries
    /// from before Play still hold, since they name the same entities, holding the same values.
    /// </para>
    /// <para>
    /// Material file changes are kept: each was saved to its file as it was made, and Stop does not undo
    /// them. They go after the older entries, in order, so undo goes through them first; without them, an
    /// undo of a change from before Play, which writes the whole surface, would also erase every change
    /// made to the file during play. Once one is kept, the redo stack at the mark is gone, as after any
    /// new change.
    /// </para>
    /// </remarks>
    public void ReturnTo(Bookmark mark)
    {
        ArgumentNullException.ThrowIfNull(mark);
        _open = null;

        var marked = new HashSet<Change>(mark.Done, ReferenceEqualityComparer.Instance);
        Change[] kept = [.. _done.Where(change => change.Lasting && !marked.Contains(change))];

        _done.Clear();
        _done.AddRange(mark.Done);
        _done.AddRange(kept);
        if (_done.Count > Depth)
        {
            _done.RemoveRange(0, _done.Count - Depth);
        }

        _undone.Clear();
        if (kept.Length == 0)
        {
            _undone.AddRange(mark.Undone);
        }

        // Nothing is saved while the game plays, so it is as far from the save as it was at the
        // mark: what was done since is put back, and what stays changed was never counted.
        _sinceSaved = mark.SinceSaved;
        _lost = mark.Lost;

        Announce();
    }

    /// <summary>
    /// Moves every entry that names a re-registered component onto the component as it is now, and drops
    /// what cannot be moved.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Used when a game's rebuilt scripts load. A component is registered again under the same name, but
    /// an entry holds the old id and field offsets, so each is moved: a number to wherever its field is
    /// now, an add to the component under its current name. What cannot be moved: a number whose field
    /// is gone, and anything that kept a value of the old component (a component removed, or an entity
    /// deleted, or a copy an undo removed, that carried one).
    /// </para>
    /// <para>
    /// An entry that cannot be moved is dropped with everything further from now (older on the undo side,
    /// newer on the redo side), so the rest still steps in the order it happened: undoing past a hole
    /// would restore a world nobody ever had.
    /// </para>
    /// </remarks>
    /// <param name="moves">Each re-registered component, and where its values went.</param>
    /// <param name="gone">Each component the rebuilt scripts no longer declare.</param>
    /// <returns>How many entries were dropped.</returns>
    public int Move(IReadOnlyList<ComponentMove> moves, IReadOnlyCollection<ComponentId> gone)
    {
        ArgumentNullException.ThrowIfNull(moves);
        ArgumentNullException.ThrowIfNull(gone);

        if (moves.Count == 0 && gone.Count == 0)
        {
            return 0;
        }

        var moved = new Moving(moves.ToDictionary(move => move.From), [.. gone]);
        int ahead = moved.Carry(_undone);
        int forgotten = moved.Carry(_done) + ahead;

        // Where it was saved, if that is ahead, is gone if what led to it is.
        if (ahead > 0 && _sinceSaved < 0 && _undone.Count(change => !change.Lasting) < -_sinceSaved)
        {
            _lost = true;
        }

        Announce();
        return forgotten;
    }

    /// <summary>What a history held at one moment; see <see cref="Mark"/>.</summary>
    public sealed class Bookmark
    {
        internal Bookmark(Change[] done, Change[] undone, int sinceSaved, bool lost)
        {
            Done = done;
            Undone = undone;
            SinceSaved = sinceSaved;
            Lost = lost;
        }

        internal Change[] Done { get; }

        internal Change[] Undone { get; }

        internal int SinceSaved { get; }

        internal bool Lost { get; }

        /// <summary>Whether the world had changed since it was saved, at the mark: what it is again once the history goes back to it.</summary>
        public bool Unsaved => Lost || SinceSaved != 0;
    }

    private void StepBack()
    {
        if (_done.Count == 0)
        {
            return;
        }

        _open = null;

        Change change = _done[^1];
        _done.RemoveAt(_done.Count - 1);
        _undone.Add(change);
        Step(change, -1);

        Announce();
        Replay?.Invoke(change, false);
    }

    private void StepForward()
    {
        if (_undone.Count == 0)
        {
            return;
        }

        Change change = _undone[^1];
        _undone.RemoveAt(_undone.Count - 1);
        _done.Add(change);
        Step(change, 1);

        Announce();
        Replay?.Invoke(change, true);
    }

    /// <summary>Counts a change done, or undone, away from where it was saved or back, unless it stays changed.</summary>
    private void Step(Change change, int by)
    {
        if (!change.Lasting)
        {
            _sinceSaved += by;
        }
    }

    private void Announce()
    {
        Edits++;
    }

    /// <summary>Moves entries onto components registered again; see <see cref="Move"/>.</summary>
    private sealed class Moving(Dictionary<ComponentId, ComponentMove> moves, HashSet<ComponentId> gone)
    {
        /// <summary>Moves what it can of one stack, and forgets the rest with everything further from now.</summary>
        /// <remarks>Both stacks end nearest now, so the first entry is the furthest from it either way.</remarks>
        public int Carry(List<Change> changes)
        {
            int forget = 0;

            for (int at = 0; at < changes.Count; at++)
            {
                if (Moved(changes[at]) is { } moved)
                {
                    changes[at] = moved;
                }
                else
                {
                    forget = at + 1;
                }
            }

            changes.RemoveRange(0, forget);
            return forget;
        }

        private Change? Moved(Change change) => change switch
        {
            FieldChange field => Moved(field.Before) is { } before && Moved(field.After) is { } after
                ? field with { Before = before, After = after }
                : null,
            FieldsChange fields => Moved(fields.Before) is { } before && Moved(fields.After) is { } after
                ? fields with { Before = before, After = after }
                : null,
            AddComponentChange add => add.Brought.Ids.Any(gone.Contains)
                ? null
                : add with { Component = Renamed(add.Component), Brought = add.Brought.Moved(Moved) },
            RemoveComponentChange remove => remove.Components.Concat(remove.Along).Any(Touched) ? null : remove,

            // What a reset kept is kept as it was, of the components as they were, as a removal's is.
            ResetComponentChange reset => reset.Components.Any(Touched) ? null : reset,

            ChoiceChange choice => Touched(choice.Component) ? null : choice,

            // Bytes of a layout that may be no more.
            SceneEditChange edited => Touched(edited.Component) ? null : edited,

            // A whole world of components as they were, the scripts' among them.
            ToolChange => null,

            // What a delete kept is kept as it was, of the components as they were, as a removal's is;
            // and so is a copy an undo took out, duplicated or pasted.
            DeleteChange delete => delete.Taken.Components.Any(Touched) ? null : delete,
            DuplicateChange duplicate => duplicate.Copy.Taken.Components.Any(Touched) ? null : duplicate,
            PasteChange paste => paste.Copy.Taken.Components.Any(Touched) ? null : paste,

            // All of it or none: undoing part of what was done at once would put back a world nobody had.
            ManyChange many => Moved(many.Changes) is { } each ? many with { Changes = each } : null,
            _ => change,
        };

        private Change[]? Moved(IReadOnlyList<Change> changes)
        {
            var moved = new Change[changes.Count];

            for (int at = 0; at < changes.Count; at++)
            {
                if (Moved(changes[at]) is not { } change)
                {
                    return null;
                }

                moved[at] = change;
            }

            return moved;
        }

        private bool Touched(ComponentId component) => moves.ContainsKey(component) || gone.Contains(component);

        private uint Moved(uint component) =>
            moves.TryGetValue(new ComponentId(component), out ComponentMove? move) ? move.To.Value : component;

        /// <summary>
        /// What an add's component is called now: an add is done again by name, and a component
        /// renamed is found by its new one only.
        /// </summary>
        private string Renamed(string component) =>
            moves.Values.FirstOrDefault(move => string.Equals(move.FromName, component, StringComparison.Ordinal))?.ToName
            ?? component;

        private FieldEdit[]? Moved(IReadOnlyList<FieldEdit> edits)
        {
            var moved = new FieldEdit[edits.Count];

            for (int at = 0; at < edits.Count; at++)
            {
                if (Moved(edits[at]) is not { } edit)
                {
                    return null;
                }

                moved[at] = edit;
            }

            return moved;
        }

        private FieldEdit? Moved(FieldEdit edit)
        {
            if (gone.Contains(edit.Component))
            {
                return null;
            }

            if (!moves.TryGetValue(edit.Component, out ComponentMove? move))
            {
                return edit;
            }

            // A list's count, which the move kept, as it carried every item.
            if (edit.Offset == ComponentSnapshot.ListCountOffset)
            {
                return move.Lists ? edit with { Component = move.To } : null;
            }

            return move.Find(edit.Offset) is { } found
                ? edit with { Component = move.To, Offset = found.Offset, Kind = found.Kind }
                : null;
        }
    }
}
