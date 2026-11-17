using System.Runtime.InteropServices;

namespace Abyss.Core;

/// <summary>
/// What the Inspector says under a <typeparamref name="T"/> on <paramref name="entity"/>, from what
/// the entity is now: a mesh collider saying a dynamic body meets its mesh as its hull. Null or empty
/// to say nothing.
/// </summary>
/// <param name="world">The world, on the engine thread.</param>
/// <param name="entity">The entity the component is on.</param>
/// <param name="component">The component as it is now.</param>
public delegate string? NotedInEditor<T>(World world, ulong entity, in T component)
    where T : unmanaged;

/// <remarks>What the Inspector says under a component; see <see cref="NoteInEditor{T}"/>.</remarks>
public sealed partial class Schedule
{
    private readonly List<(ComponentId Component, Func<World, ulong, string?> Note)> _notedInEditor = [];

    /// <summary>
    /// Has the Inspector say a line under a <typeparamref name="T"/>'s section, above its fields, from
    /// what its entity is now: how a component says what it will do that its fields alone do not —
    /// a mesh collider on a dynamic body meeting its mesh as its hull. For an
    /// <see cref="EditorOnlyAttribute"/> plugin's <see cref="IPlugin.Build"/>; let go of with this
    /// schedule.
    /// </summary>
    /// <remarks>
    /// Asked each time the Inspector reads the entity, so it follows what changes; it says nothing
    /// where it gives null or nothing. One that throws is said in the logs, and says nothing.
    /// </remarks>
    /// <returns>This schedule, for chaining.</returns>
    public Schedule NoteInEditor<T>(NotedInEditor<T> note)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(note);
        ComponentType<T> type = World.Component<T>();

        string? Note(World world, ulong entity)
        {
            int size = ComponentType<T>.Size;
            Span<byte> bytes = size <= 1024 ? stackalloc byte[size] : new byte[size];
            world.ReadComponent(entity, type.Id, bytes);
            T held = MemoryMarshal.Read<T>(bytes);
            return note(world, entity, held);
        }

        _notedInEditor.Add((type.Id, Note));
        World.NotesInEditor(type.Id, Note);
        return this;
    }

    /// <summary>Lets go of what this schedule asked the Inspector to say under components.</summary>
    private void ForgetNotedInEditor()
    {
        foreach ((ComponentId component, Func<World, ulong, string?> note) in _notedInEditor)
        {
            World.ForgetNoteInEditor(component, note);
        }

        _notedInEditor.Clear();
    }
}

/// <remarks>What plugins have the Inspector say under a component; see <see cref="Schedule.NoteInEditor{T}"/>.</remarks>
public sealed partial class World
{
    private readonly Dictionary<uint, List<Func<World, ulong, string?>>> _notesInEditor = [];

    /// <summary>
    /// What the plugins have the Inspector say under <paramref name="component"/> on
    /// <paramref name="entity"/> (<see cref="Schedule.NoteInEditor{T}"/>), each a line; empty for
    /// nothing. What the editor asks as it reads an entity. Engine thread.
    /// </summary>
    public string NoteInEditor(ulong entity, ComponentId component)
    {
        ThrowIfDisposed();
        if (!_notesInEditor.TryGetValue(component.Value, out List<Func<World, ulong, string?>>? notes))
        {
            return string.Empty;
        }

        var said = new List<string>();
        foreach (Func<World, ulong, string?> note in notes.ToArray())
        {
            try
            {
                if (note(this, entity) is { Length: > 0 } line)
                {
                    said.Add(line);
                }
            }
            catch (Exception failed) when (failed is not OutOfMemoryException)
            {
                Log.Write(LogSeverity.Warning, "editor", $"what {NameOf(component)} says in the Inspector could not be worked out: {failed.Message}");
            }
        }

        return string.Join('\n', said);
    }

    internal void NotesInEditor(ComponentId component, Func<World, ulong, string?> note)
    {
        if (!_notesInEditor.TryGetValue(component.Value, out List<Func<World, ulong, string?>>? notes))
        {
            notes = [];
            _notesInEditor[component.Value] = notes;
        }

        notes.Add(note);
    }

    internal void ForgetNoteInEditor(ComponentId component, Func<World, ulong, string?> note)
    {
        if (_notesInEditor.TryGetValue(component.Value, out List<Func<World, ulong, string?>>? notes))
        {
            notes.Remove(note);
            if (notes.Count == 0)
            {
                _notesInEditor.Remove(component.Value);
            }
        }
    }
}
