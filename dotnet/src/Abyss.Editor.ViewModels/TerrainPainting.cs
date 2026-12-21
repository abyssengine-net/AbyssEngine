using System.Numerics;
using System.Runtime.CompilerServices;
using Abyss.Core;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>What a brush does to a Terrain in the Scene panel; see <see cref="TerrainPainting"/>.</summary>
public enum TerrainTool
{
    /// <summary>No brush: the Scene panel picks and moves as it does.</summary>
    None,

    /// <summary>Lifts the ground, or with Shift held lowers it.</summary>
    Raise,

    /// <summary>Evens the ground out, each place toward the average around it.</summary>
    Smooth,

    /// <summary>Levels the ground at the height where the stroke began.</summary>
    Flatten,

    /// <summary>Levels the ground at the brush's <see cref="TerrainPainting.Height"/>.</summary>
    SetHeight,

    /// <summary>Paints the brush's <see cref="TerrainPainting.Layer"/>.</summary>
    Paint,
}

/// <summary>
/// The Scene panel's brushes for the picked Terrain: held down over its ground, they sculpt it and
/// paint its layers, each stroke one step of the undo, its file written as the stroke ends.
/// </summary>
/// <remarks>
/// <para>
/// A brush works on the one Terrain picked, and not while the game plays: what Stop puts back is the
/// scene, not the file. The first stroke on a Terrain naming no file of its own gives it one beside
/// its scene, as its Inspector's edits do (<see cref="World.WriteTerrain"/>), in the same step of the
/// undo; Escape gives a stroke up, its ground and the file it named as they were.
/// </para>
/// <para>
/// The engine changes the terrain in place as the stroke goes and draws again only what changed; the
/// stroke's step of the undo keeps the rectangle of the file it changed, as it was and is
/// (<see cref="TerrainStrokeChange"/>). What it does with the world is posted to the engine's thread,
/// so the outline under the pointer is read back from it, a frame behind.
/// </para>
/// </remarks>
public sealed class TerrainPainting
{
    /// <summary>The smallest <see cref="Size"/> a brush may have, in the world's units.</summary>
    public const float LeastSize = 0.1f;

    /// <summary>How many points the brush's outline on the ground goes through.</summary>
    public const int OutlinePoints = 64;

    /// <summary>What the log says what it says of brushes under.</summary>
    private const string LogSource = "terrain";

    private readonly EditorViewModel _editor;
    private readonly IEngineGateway _engine;

    /// <summary>Whether a stroke is under way, as the interface sees it.</summary>
    private bool _painting;

    /// <summary>The brush's outline on the ground under the pointer, written on the engine's thread.</summary>
    private volatile Vector3[] _outline = [];

    /// <summary>Where the pointer last met the ground, written on the engine's thread; null where it did not.</summary>
    private volatile StrongBox<Vector3>? _hovered;

    /// <summary>The stroke under way, the engine thread's; null for none.</summary>
    private Stroke? _stroke;

    internal TerrainPainting(EditorViewModel editor, IEngineGateway engine)
    {
        _editor = editor;
        _engine = engine;
    }

    /// <summary>The brush chosen; <see cref="TerrainTool.None"/> for none.</summary>
    public TerrainTool Tool { get; private set; }

    /// <summary>How wide the brush is, in the world's units, across.</summary>
    public float Size { get; private set; } = 25f;

    /// <summary>How hard it works, 0 to 1.</summary>
    public float Strength { get; private set; } = 0.5f;

    /// <summary>How much of it fades toward its edge, 0 to 1: none is a hard edge, all fades from its middle.</summary>
    public float Falloff { get; private set; } = 0.5f;

    /// <summary>The height Set Height levels the ground at, in the Terrain's own units above its lowest ground.</summary>
    public float Height { get; private set; }

    /// <summary>The layer Paint paints, the first 0.</summary>
    public int Layer { get; private set; }

    /// <summary>The Terrain the brushes work on: the one picked, none with several or none picked, or while the game plays.</summary>
    public ulong Target { get; private set; }

    /// <summary>Whether a brush is chosen for a Terrain picked, so a press over its ground strokes it and the handles step aside.</summary>
    public bool Active => Tool != TerrainTool.None && Target != 0;

    /// <summary>Whether a stroke is under way.</summary>
    public bool Painting => _painting;

    /// <summary>The brush's outline on the ground under the pointer, in the world, round; empty where the pointer is off the ground.</summary>
    public IReadOnlyList<Vector3> Outline => _outline;

    /// <summary>Whether the pointer was over the Terrain's ground when last asked.</summary>
    public bool OverGround => _hovered is not null;

    /// <summary>Chooses <paramref name="tool"/>, or no brush where it is chosen already; not during a stroke.</summary>
    public void Choose(TerrainTool tool)
    {
        if (!_painting)
        {
            Tool = Tool == tool ? TerrainTool.None : tool;
        }
    }

    /// <summary>Sets <see cref="Size"/>, kept to <see cref="LeastSize"/> at least.</summary>
    public void SetSize(float size)
    {
        if (float.IsFinite(size))
        {
            Size = MathF.Max(LeastSize, size);
        }
    }

    /// <summary>Sets <see cref="Strength"/>, kept to 0 to 1.</summary>
    public void SetStrength(float strength)
    {
        if (float.IsFinite(strength))
        {
            Strength = Math.Clamp(strength, 0f, 1f);
        }
    }

    /// <summary>Sets <see cref="Falloff"/>, kept to 0 to 1.</summary>
    public void SetFalloff(float falloff)
    {
        if (float.IsFinite(falloff))
        {
            Falloff = Math.Clamp(falloff, 0f, 1f);
        }
    }

    /// <summary>Sets <see cref="Height"/>, kept to 0 at least.</summary>
    public void SetHeight(float height)
    {
        if (float.IsFinite(height))
        {
            Height = MathF.Max(0f, height);
        }
    }

    /// <summary>Sets <see cref="Layer"/>, kept to the layers a Terrain may have.</summary>
    public void SetLayer(int layer) => Layer = Math.Clamp(layer, 0, TerrainLayersRow.MostLayers - 1);

    /// <summary>
    /// Follows what is picked: the Terrain the brushes work on, when exactly one entity is picked and it
    /// carries one, and the game is not playing. A stroke under way on one no longer followed ends.
    /// Asked once a frame, before the Scene panel's handles are placed.
    /// </summary>
    public void Follow()
    {
        InspectorViewModel inspector = _editor.Inspector;
        ulong target = !_editor.Play.IsPlaying && inspector.Several == 0 && !inspector.HasFile
            && inspector.Sections.Any(section => section.Editor is TerrainEditor)
                ? inspector.Entity
                : 0;
        if (target == Target)
        {
            return;
        }

        End();
        Target = target;
        Leave();
    }

    /// <summary>
    /// The pointer over the Scene panel, its ray from <paramref name="origin"/> going
    /// <paramref name="direction"/> in the world: where it meets the ground, and the brush's outline
    /// there, are read on the engine's thread. Each frame while a brush is chosen and no stroke is
    /// under way.
    /// </summary>
    public void Point(Vector3 origin, Vector3 direction)
    {
        if (!Active || _painting)
        {
            return;
        }

        ulong target = Target;
        float radius = Size / 2f;
        _engine.Post(world => Hover(world, _editor.Now(target), origin, direction, radius));
    }

    /// <summary>The pointer off the Scene panel: no outline.</summary>
    public void Leave()
    {
        _outline = [];
        _hovered = null;
    }

    /// <summary>
    /// A press over the Scene panel: begins a stroke where the pointer is over the Terrain's ground,
    /// lowering with <paramref name="lower"/> where the brush raises, its first step over
    /// <paramref name="seconds"/>. False where no brush is chosen or the pointer is off the ground, so
    /// the press picks as it does.
    /// </summary>
    public bool Begin(Vector3 origin, Vector3 direction, bool lower, float seconds)
    {
        if (!Active || _painting || !OverGround)
        {
            return false;
        }

        if (_editor.Refused())
        {
            return true;
        }

        _painting = true;
        ulong target = Target;
        TerrainBrushTool tool = Tool switch
        {
            TerrainTool.Raise => lower ? TerrainBrushTool.Lower : TerrainBrushTool.Raise,
            TerrainTool.Smooth => TerrainBrushTool.Smooth,
            TerrainTool.Flatten => TerrainBrushTool.Flatten,
            TerrainTool.SetHeight => TerrainBrushTool.SetHeight,
            _ => TerrainBrushTool.Paint,
        };
        string name = NameOf(tool, Layer);
        NativeTerrainBrush brush = Brush(seconds);
        _engine.Post(world => Started(world, _editor.Now(target), tool, name, origin, direction, brush));
        _editor.RequestCapture();
        return true;
    }

    /// <summary>The stroke under way moved to where the pointer's ray meets the ground, over <paramref name="seconds"/>: a frame's time.</summary>
    public void Drag(Vector3 origin, Vector3 direction, float seconds)
    {
        if (!_painting)
        {
            return;
        }

        NativeTerrainBrush brush = Brush(seconds);
        _engine.Post(world => Step(world, origin, direction, brush));
        _editor.RequestCapture();
    }

    /// <summary>Ends the stroke under way, as one step of the undo, its Terrain's file written.</summary>
    public void End()
    {
        if (!_painting)
        {
            return;
        }

        _painting = false;
        _engine.Post(Ended);
        _editor.RequestCapture();
    }

    /// <summary>Gives the stroke under way up: Escape. Its ground, and the file its Terrain named, are as they were.</summary>
    public void Cancel()
    {
        if (!_painting)
        {
            return;
        }

        _painting = false;
        _engine.Post(Cancelled);
        _editor.RequestCapture();
    }

    /// <summary>
    /// Puts <paramref name="region"/>, a rectangle of the terrain's file at <paramref name="path"/> a
    /// stroke changed, back into the terrain the world holds and writes the file: an undo's or a
    /// redo's. Engine thread.
    /// </summary>
    internal void Replay(World world, string path, byte[] region)
    {
        try
        {
            AssetGuid file = world.SceneLoader.Database.IdOf(path);
            if (!file.Known)
            {
                Log.Write(LogSeverity.Warning, LogSource, $"{path} is gone, so a stroke on it is not put back");
                return;
            }

            world.SaveAssetFile(path, world.TerrainWithRegion(new FileRef(file), region));
        }
        catch (Exception refused) when (refused is AbyssException or IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            Log.Write(LogSeverity.Warning, LogSource, $"{path} could not be written: {refused.Message}");
        }
    }

    /// <summary>What a stroke of <paramref name="tool"/> is called in the Edit menu, Paint's with its <paramref name="layer"/>.</summary>
    internal static string NameOf(TerrainBrushTool tool, int layer) => tool switch
    {
        TerrainBrushTool.Raise => "Raise Terrain",
        TerrainBrushTool.Lower => "Lower Terrain",
        TerrainBrushTool.Smooth => "Smooth Terrain",
        TerrainBrushTool.Flatten => "Flatten Terrain",
        TerrainBrushTool.SetHeight => "Set Terrain Height",
        _ => $"Paint Terrain Layer {layer + 1}",
    };

    /// <summary>The brush as it is set, for a step over <paramref name="seconds"/>; where it goes is the engine thread's to say.</summary>
    private NativeTerrainBrush Brush(float seconds) => new()
    {
        Radius = Size / 2f,
        Strength = Strength,
        Falloff = Falloff,
        Height = Height,
        Layer = (uint)Layer,
        Seconds = float.IsFinite(seconds) ? MathF.Max(0f, seconds) : 0f,
    };

    /// <summary>
    /// Where the ray meets the ground of the Terrain on <paramref name="entity"/>, kept with the brush's
    /// outline there, <paramref name="radius"/> out; null, with none, where it misses. Engine thread.
    /// </summary>
    private Vector3? Hover(World world, ulong entity, Vector3 origin, Vector3 direction, float radius)
    {
        try
        {
            if (world.TerrainRayHit(entity, origin, direction) is { } middle)
            {
                _outline = Around(world, entity, middle, radius);
                _hovered = new StrongBox<Vector3>(middle);
                return middle;
            }
        }
        catch (AbyssException)
        {
            // Gone, or its file cannot be read, which the log said as the world first read it.
        }

        Leave();
        return null;
    }

    /// <summary>The brush's outline, <paramref name="radius"/> out round <paramref name="middle"/>, each point on the ground. Engine thread.</summary>
    private static Vector3[] Around(World world, ulong entity, Vector3 middle, float radius)
    {
        var points = new Vector3[OutlinePoints];
        for (int at = 0; at < OutlinePoints; at++)
        {
            float turn = at * MathF.Tau / OutlinePoints;
            var point = new Vector3(middle.X + (MathF.Cos(turn) * radius), middle.Y, middle.Z + (MathF.Sin(turn) * radius));
            point.Y = world.Terrains.HeightAt(entity, point);
            points[at] = point;
        }

        return points;
    }

    /// <summary>
    /// Begins a stroke of <paramref name="tool"/> on the Terrain on <paramref name="entity"/>, giving it a
    /// file of its own first where it names none, and makes its first step. Engine thread.
    /// </summary>
    private void Started(World world, ulong entity, TerrainBrushTool tool, string name, Vector3 origin, Vector3 direction, NativeTerrainBrush brush)
    {
        _stroke = null;
        string? path;
        TerrainWrite? made;
        string? why;
        try
        {
            path = world.OwnTerrainFile(entity, out made, out why);
        }
        catch (Exception refused) when (refused is AbyssException or IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            (path, made, why) = (null, null, refused.Message);
        }

        if (path is null)
        {
            Log.Write(LogSeverity.Warning, LogSource, $"{name} was not done to {world.EntityName(entity) ?? "a Terrain"}: {why}");
            return;
        }

        try
        {
            world.TerrainStrokeBegin(entity, tool);
        }
        catch (AbyssException refused)
        {
            Log.Write(LogSeverity.Warning, LogSource, $"{name} was not done to {world.EntityName(entity) ?? "a Terrain"}: {refused.Message}");
            if (made is not null)
            {
                world.UnnameTerrainFile(made);
            }

            return;
        }

        _stroke = new Stroke(entity, path, name, made);
        Step(world, origin, direction, brush);
    }

    /// <summary>
    /// Moves the stroke under way to where the ray meets the ground, from where it last was over it; off
    /// the ground it waits, to go on from where it comes back. Engine thread.
    /// </summary>
    private void Step(World world, Vector3 origin, Vector3 direction, NativeTerrainBrush brush)
    {
        if (_stroke is not { } stroke)
        {
            return;
        }

        if (Hover(world, stroke.Entity, origin, direction, brush.Radius) is not { } at)
        {
            stroke.Last = null;
            return;
        }

        brush.From = stroke.Last ?? at;
        brush.To = at;
        try
        {
            world.TerrainStroke(stroke.Entity, brush);
            stroke.Last = at;
        }
        catch (AbyssException refused)
        {
            Log.Write(LogSeverity.Warning, LogSource, $"{stroke.Name} stopped: {refused.Message}");
            _stroke = null;
            Quietly(() => world.TerrainStrokeCancel(stroke.Entity));
        }
    }

    /// <summary>Ends the stroke under way: its file written, and what it changed one step of the undo. Engine thread.</summary>
    private void Ended(World world)
    {
        if (_stroke is not { } stroke)
        {
            return;
        }

        _stroke = null;
        List<Change> changes = [];
        try
        {
            TerrainStroke? ended = world.TerrainStrokeEnd(stroke.Entity);
            if (ended is not null)
            {
                world.SaveAssetFile(stroke.Path, ended.Written);
            }

            // A Terrain given its file by the stroke takes it whole, the file as the stroke left it.
            if (stroke.Made is { } made)
            {
                changes.AddRange(TerrainEditing.Steps(ended is null ? made : made with { After = ended.Written }, stroke.Name));
            }
            else if (ended is not null)
            {
                changes.Add(new TerrainStrokeChange(stroke.Path, ended.Before, ended.After, stroke.Name));
            }
        }
        catch (Exception refused) when (refused is AbyssException or IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            Log.Write(LogSeverity.Warning, LogSource, $"{stroke.Path} could not be written: {refused.Message}");
        }

        if (changes.Count > 0)
        {
            _editor.DoneOnEngine(changes.Count == 1 ? changes[0] : new ManyChange(changes, stroke.Name));
        }
    }

    /// <summary>Gives the stroke under way up, its ground as it was and its Terrain naming what it named. Engine thread.</summary>
    private void Cancelled(World world)
    {
        if (_stroke is not { } stroke)
        {
            return;
        }

        _stroke = null;
        Quietly(() => world.TerrainStrokeCancel(stroke.Entity));
        if (stroke.Made is { } made)
        {
            world.UnnameTerrainFile(made);
        }
    }

    /// <summary>Does <paramref name="work"/>, saying in the log why it could not be done.</summary>
    private static void Quietly(Action work)
    {
        try
        {
            work();
        }
        catch (AbyssException refused)
        {
            Log.Write(LogSeverity.Warning, LogSource, refused.Message);
        }
    }

    /// <summary>
    /// A stroke under way: its Terrain, the file it changes, what it is called, the file the stroke gave
    /// the Terrain where it gave it one, and where it last was over the ground.
    /// </summary>
    private sealed class Stroke(ulong entity, string path, string name, TerrainWrite? made)
    {
        public ulong Entity { get; } = entity;

        public string Path { get; } = path;

        public string Name { get; } = name;

        public TerrainWrite? Made { get; } = made;

        public Vector3? Last { get; set; }
    }
}
