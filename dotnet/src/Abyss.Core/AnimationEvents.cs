using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Abyss.Core.Scenes;

namespace Abyss.Core;

/// <summary>
/// One event of type <typeparamref name="T"/> a clip fired on an animator as it passed it: what a
/// system reads with <see cref="SystemContext.Events{T}"/>, and a flow awaits with
/// <see cref="GameCode.AnimationEvent{T}"/>.
/// </summary>
/// <typeparam name="T">The event's struct, marked <see cref="AnimationEventAttribute"/>.</typeparam>
/// <param name="Animator">The animator: the entity with an <c>Animator</c>, a model's instance's root.</param>
/// <param name="Clip">The clip that fired it.</param>
/// <param name="Time">Its time on the clip, in seconds.</param>
/// <param name="Weight">How much of what is drawn the clip was: 1 alone.</param>
/// <param name="Event">The struct, its fields as the clip's timeline set them.</param>
public readonly record struct Fired<T>(ulong Animator, ClipId Clip, float Time, float Weight, T Event)
    where T : unmanaged;

/// <summary>An animation event's struct, described for an editor to place and fill in. See <see cref="World.AnimationEventTypes"/>.</summary>
/// <param name="Name">The name clips' events name it by.</param>
/// <param name="Fields">Its fields, by their dotted names, as its layout has them.</param>
/// <param name="Hints">What its fields' attributes say of showing them.</param>
/// <param name="Start">The bytes it starts as, which a field an event does not set keeps.</param>
public sealed record AnimationEventType(string Name, IReadOnlyList<ComponentField> Fields, IReadOnlyList<FieldHint> Hints, byte[] Start);

/// <summary>
/// An event's fields, as a model's import settings keep them: a JSON object of the struct's fields
/// by their dotted names, each a number, or a list of numbers for an array, as a scene keeps a
/// component's.
/// </summary>
public static class ClipEventFields
{
    /// <summary>The fields an event's JSON holds, by name, in its order; none for text that is not an object.</summary>
    /// <param name="json">The event's fields.</param>
    public static IReadOnlyList<(string Name, FieldValue[] Values)> Read(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return [];
            }

            var fields = new List<(string, FieldValue[])>();
            foreach (JsonProperty field in document.RootElement.EnumerateObject())
            {
                try
                {
                    fields.Add((field.Name, SceneJson.ReadValues(field.Value, field.Name)));
                }
                catch (SceneFormatException)
                {
                    // A field that is no number is no field of a struct's: left out, as an unknown name is.
                }
            }

            return fields;
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>Writes fields as an event's JSON, each number as short as it can be without changing it.</summary>
    /// <param name="fields">The fields, by name.</param>
    public static string Write(IEnumerable<(string Name, FieldValue[] Values)> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            foreach ((string name, FieldValue[] values) in fields)
            {
                writer.WritePropertyName(name);
                if (values.Length == 1)
                {
                    SceneJson.WriteNumber(writer, values[0]);
                    continue;
                }

                writer.WriteStartArray();
                foreach (FieldValue value in values)
                {
                    SceneJson.WriteNumber(writer, value);
                }

                writer.WriteEndArray();
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>
    /// The struct's bytes, made of an event's fields: what the struct starts as, each field the JSON
    /// names written over it by its layout. A name the struct does not have is left out, as a scene
    /// leaves out a field its component no longer has.
    /// </summary>
    internal static byte[] Encode(World world, ComponentId component, string json)
    {
        byte[] bytes = world.StartOf(component);
        if (world.LayoutOf(component) is not { } layout)
        {
            return bytes;
        }

        foreach ((string name, FieldValue[] values) in Read(json))
        {
            if (!layout.Has(name))
            {
                continue;
            }

            ComponentField field = layout[name];
            int width = field.Kind.SizeOf();
            for (int i = 0; i < Math.Min(values.Length, field.Count); i++)
            {
                field.Kind.Encode(values[i], bytes.AsSpan(field.Offset + (i * width), width));
            }
        }

        return bytes;
    }
}

public sealed unsafe partial class World
{
    private readonly object _firedLock = new();
    private FiredFrame? _fired;

    /// <summary>
    /// The events of type <typeparamref name="T"/> clips fired on the last frame, in the order they
    /// fired, each its struct made of its fields: of the clips an animator plays at once, only the one
    /// drawn most fires, and a clip held by <see cref="Pose"/> fires none.
    /// </summary>
    /// <remarks>
    /// Read once a frame from the engine and kept until the world's next <see cref="Tick"/>, so
    /// every system asking in a frame sees the same, from any thread.
    /// </remarks>
    /// <typeparam name="T">The event's struct, registered by <see cref="RegisterAnimationEvent{T}"/>.</typeparam>
    public IReadOnlyList<Fired<T>> FiredEvents<T>()
        where T : unmanaged
    {
        ThrowIfDisposed();
        FiredFrame frame = FiredThisFrame();
        List<Fired<T>>? found = null;
        foreach ((FiredClipEvent fired, string type, byte[] bytes) in frame.Events)
        {
            if (_animationEvents.TryGetValue(type, out (Type Type, ComponentId _) registered)
                && registered.Type == typeof(T)
                && bytes.Length >= sizeof(T))
            {
                (found ??= []).Add(new Fired<T>(fired.Animator, fired.Clip, fired.Time, fired.Weight, MemoryMarshal.Read<T>(bytes)));
            }
        }

        return found is null ? [] : found;
    }

    /// <summary>The last frame's events, read from the engine and made into their structs once.</summary>
    private FiredFrame FiredThisFrame()
    {
        lock (_firedLock)
        {
            if (_fired is { } kept)
            {
                return kept;
            }

            var made = new List<(FiredClipEvent, string, byte[])>();
            var listed = new Dictionary<ClipId, IReadOnlyList<ClipEvent>>();
            foreach (FiredClipEvent fired in FiredClipEvents())
            {
                if (!listed.TryGetValue(fired.Clip, out IReadOnlyList<ClipEvent>? events))
                {
                    events = EventsOf(fired.Clip);
                    listed[fired.Clip] = events;
                }

                if (fired.Index < 0 || fired.Index >= events.Count)
                {
                    continue;
                }

                ClipEvent placed = events[fired.Index];
                byte[] bytes = _animationEvents.TryGetValue(placed.Type, out (Type _, ComponentId Component) registered)
                    ? ClipEventFields.Encode(this, registered.Component, placed.Fields)
                    : [];
                made.Add((fired, placed.Type, bytes));
            }

            _fired = new FiredFrame(made);
            return _fired;
        }
    }

    /// <summary>Lets go of the last frame's events, so the next asking reads the next frame's.</summary>
    private void ForgetFired()
    {
        lock (_firedLock)
        {
            _fired = null;
        }
    }

    private sealed record FiredFrame(IReadOnlyList<(FiredClipEvent Fired, string Type, byte[] Bytes)> Events);
}
