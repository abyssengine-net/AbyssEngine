using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// The painting boundary: a frame of triangles across the ABI, and the ways a caller can get one
/// wrong.
/// </summary>
/// <remarks>
/// <para>
/// The clipping arithmetic itself is the engine's and is tested there, on a function that needs no
/// world at all. What is covered here is the crossing - that the two structs really are the shapes
/// both compilers think they are, that a frame reaches a mesh, and that a malformed one is refused
/// rather than read past.
/// </para>
/// <para>
/// That last part is the reason these tests are worth having twice. The buffers are filled on this
/// side of the boundary and indexed on the other, so an index one past the end is a managed bug
/// that becomes an out-of-bounds native read.
/// </para>
/// </remarks>
public sealed unsafe class PaintingTests
{
    /// <summary>White, fully opaque, as every immediate-mode library packs it.</summary>
    private const uint White = 0xFFFFFFFF;

    private static World Headless() =>
        World.Create(new WorldSetup { Assets = new AssetSetup() });

    /// <summary>A triangle in the top-left corner of the nominal surface.</summary>
    private static (PaintVertex[] Vertices, uint[] Indices) Triangle()
    {
        static PaintVertex Corner(float x, float y) => new(x, y, 0f, 0f, White);

        return ([Corner(0, 0), Corner(64, 0), Corner(0, 64)], [0, 1, 2]);
    }

    private static PaintBatch Everything(uint offset = 0) => new(
        ClipMinX: 0,
        ClipMinY: 0,
        ClipMaxX: 4096,
        ClipMaxY: 4096,
        IndexOffset: offset,
        IndexCount: 3,
        Texture: Painting.WhiteTexture);

    /// <summary>
    /// The mirrors are the sizes the ABI names.
    /// </summary>
    /// <remarks>
    /// Asserted here as well as implied by everything else working, so a field added on one side
    /// and not the other fails as a test naming the struct rather than as an interface that draws
    /// noise.
    /// </remarks>
    [Fact]
    public void TheCrossingTypesAreTheSizesTheAbiNames()
    {
        Assert.Equal(20, sizeof(PaintVertex));
        Assert.Equal(32, sizeof(PaintBatch));
    }

    /// <summary>
    /// A vertex is laid out the way a UI library's own vertex is, which is what makes the buffers
    /// reusable without conversion.
    /// </summary>
    /// <remarks>
    /// Position, then texture coordinate, then a packed color - four floats and a <c>uint</c>,
    /// in that order and with no padding. If this ever stops being true, a library's vertex buffer
    /// can no longer be reinterpreted as a span of these, and the per-frame copy that avoids
    /// becomes a per-vertex conversion.
    /// </remarks>
    [Fact]
    public void AVertexIsFourFloatsThenAPackedColorWithNoPadding()
    {
        PaintVertex vertex = new(1f, 2f, 3f, 4f, 0x11223344);

        ReadOnlySpan<float> floats = MemoryMarshal.Cast<PaintVertex, float>(
            MemoryMarshal.CreateReadOnlySpan(ref vertex, 1));

        Assert.Equal(1f, floats[0]);
        Assert.Equal(2f, floats[1]);
        Assert.Equal(3f, floats[2]);
        Assert.Equal(4f, floats[3]);
        Assert.Equal(0x11223344u, BitConverter.SingleToUInt32Bits(floats[4]));
    }

    /// <summary>Painting before it is enabled says so rather than quietly drawing nothing.</summary>
    [Fact]
    public void PaintingBeforeEnablingIsRefused()
    {
        using World world = Headless();
        (PaintVertex[] vertices, uint[] indices) = Triangle();

        Assert.Throws<AbyssException>(() => world.Paint(vertices, indices, [Everything()]));
    }

    /// <summary>A frame reaches a mesh, and the count that comes back is what reached it.</summary>
    [Fact]
    public void AFrameReachesAMesh()
    {
        using World world = Headless();
        world.EnablePainting();

        (PaintVertex[] vertices, uint[] indices) = Triangle();

        Assert.Equal(1u, world.Paint(vertices, indices, [Everything()]));
        Assert.Equal(1u, world.PaintDrawCalls());
    }

    /// <summary>
    /// The count that comes back is what was drawn, not what was submitted.
    /// </summary>
    /// <remarks>
    /// This is the distinction the whole readout exists for. A clip rectangle removes triangles
    /// and cuts others into more, so a caller cannot predict the number - and a frame that was
    /// clipped entirely away and a frame that never arrived look identical without it.
    /// </remarks>
    [Fact]
    public void TheCountThatComesBackIsWhatWasDrawnRatherThanWhatWasSubmitted()
    {
        using World world = Headless();
        world.EnablePainting();

        (PaintVertex[] vertices, uint[] indices) = Triangle();

        PaintBatch elsewhere = Everything() with
        {
            ClipMinX = 500,
            ClipMinY = 500,
            ClipMaxX = 600,
            ClipMaxY = 600,
        };

        Assert.Equal(0u, world.Paint(vertices, indices, [elsewhere]));
        Assert.Equal(0u, world.PaintDrawCalls());
    }

    /// <summary>
    /// An empty frame is a frame.
    /// </summary>
    /// <remarks>
    /// An editor draws one every frame between closing the last panel and opening the next, and a
    /// null pointer for an empty span is what would otherwise turn that into an error.
    /// </remarks>
    [Fact]
    public void AnEmptyFrameIsAllowed()
    {
        using World world = Headless();
        world.EnablePainting();

        Assert.Equal(0u, world.Paint([], [], []));
    }

    /// <summary>An index naming a vertex that is not there is refused rather than read.</summary>
    [Fact]
    public void AnIndexPastTheEndOfTheVerticesIsRefused()
    {
        using World world = Headless();
        world.EnablePainting();

        (PaintVertex[] vertices, _) = Triangle();

        Assert.Throws<AbyssException>(() => world.Paint(vertices, [0, 1, 9], [Everything()]));
    }

    /// <summary>A batch reaching past the indices it was given is refused rather than read.</summary>
    [Fact]
    public void ABatchPastTheEndOfTheIndicesIsRefused()
    {
        using World world = Headless();
        world.EnablePainting();

        (PaintVertex[] vertices, uint[] indices) = Triangle();
        PaintBatch tooLong = Everything() with { IndexCount = 6 };

        Assert.Throws<AbyssException>(() => world.Paint(vertices, indices, [tooLong]));
    }

    /// <summary>A texture nobody set is refused, and the frame that named it changes nothing.</summary>
    [Fact]
    public void AFrameNamingAnUnknownTextureIsRefusedBeforeAnythingIsDrawn()
    {
        using World world = Headless();
        world.EnablePainting();

        (PaintVertex[] vertices, uint[] indices) = Triangle();
        world.Paint(vertices, indices, [Everything()]);

        PaintBatch stranger = Everything() with { Texture = 42 };

        Assert.Throws<AbyssException>(() => world.Paint(vertices, indices, [stranger]));
        Assert.Equal(1u, world.PaintDrawCalls());
    }

    /// <summary>A texture arrives, and a second one costs a second draw call.</summary>
    /// <remarks>
    /// The draw-call count is the cheapest way to notice an interface that has started costing
    /// more than it needs to, which is why it is a readout rather than something only a profiler
    /// could answer.
    /// </remarks>
    [Fact]
    public void ASecondTextureIsASecondDrawCall()
    {
        using World world = Headless();
        world.EnablePainting();
        world.SetPaintTexture(1, 1, 1, [0xFF, 0xFF, 0xFF, 0xFF]);

        (PaintVertex[] vertices, uint[] first) = Triangle();
        uint[] indices = [.. first, .. first];

        PaintBatch other = Everything(3) with { Texture = 1 };

        Assert.Equal(2u, world.Paint(vertices, indices, [Everything(), other]));
        Assert.Equal(2u, world.PaintDrawCalls());
    }

    /// <summary>Pixels that do not describe an image of that size are refused.</summary>
    [Fact]
    public void ATextureWhosePixelsDoNotMatchItsSizeIsRefused()
    {
        using World world = Headless();
        world.EnablePainting();

        Assert.Throws<AbyssException>(() => world.SetPaintTexture(1, 2, 2, [0xFF, 0xFF, 0xFF, 0xFF]));
    }

    /// <summary>
    /// A painted interface is not counted as something the game drew.
    /// </summary>
    /// <remarks>
    /// Without this the editor's own interface would be the largest thing in the readout that is
    /// meant to say how much of the scene is on screen.
    /// </remarks>
    [Fact]
    public void PaintedGeometryIsNotCountedAsSomethingTheGameDrew()
    {
        using World world = Headless();
        world.EnablePainting();

        (PaintVertex[] vertices, uint[] indices) = Triangle();
        world.Paint(vertices, indices, [Everything()]);

        Assert.Equal(0u, world.VisibleCount());
    }
}
