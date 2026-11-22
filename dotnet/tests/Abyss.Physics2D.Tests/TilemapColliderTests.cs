using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Physics2D.Tests;

/// <summary>
/// A Tilemap Collider 2D: its Tilemap's outline met as ground — solid tiles rested on, one-way tiles
/// jumped up through and landed on, tiles met by nothing fallen through — each tile met as its slice
/// says in the image's sidecar, and made again as the tiles change while the game plays.
/// </summary>
public sealed class TilemapColliderTests : IDisposable
{
    private const float Step = 1f / 60f;
    private const string Tiles = "sprites/tiles.tga";

    private static readonly SpriteSlice Grass = new(0x0123_4567_89ab_cdef, "grass", 0, 0, 32, 32, Vector2.Zero, Vector4.Zero);
    private static readonly SpriteSlice Plank = new(0x0fed_cba9_8765_4321, "plank", 32, 0, 32, 32, Vector2.Zero, Vector4.Zero) { Collision = TileCollision.OneWay };
    private static readonly SpriteSlice Weed = new(0x1111_2222_3333_4444, "weed", 64, 0, 32, 32, Vector2.Zero, Vector4.Zero) { Collision = TileCollision.None };

    /// <summary>A crate's box: 0.64 meters across.</summary>
    private static readonly BoxCollider2D CrateBox = new() { Size = new Vector2(0.64f, 0.64f) };

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-tile-colliders-{Guid.NewGuid():N}");
    private readonly World _world;
    private readonly Schedule _schedule;
    private readonly ComponentType<Rigidbody2D> _rigidbody;
    private readonly ComponentType<BoxCollider2D> _box;
    private readonly ComponentType<TilemapCollider2D> _tiled;
    private readonly ComponentType<CapsuleCollider2D> _capsule;
    private readonly ComponentType<CharacterController2D> _character;

    public TilemapColliderTests()
    {
        // 96 by 32: grass, a plank and weeds side by side.
        string path = Path.Combine(_root, "sprites", "tiles.tga");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var bytes = new List<byte>([0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 96, 0, 32, 0, 32, 0x28]);
        for (int at = 0; at < 96 * 32; at++)
        {
            bytes.AddRange([40, 160, 60, 255]);
        }

        File.WriteAllBytes(path, [.. bytes]);
        var database = AssetDatabase.Open(_root);
        database.Set(Tiles, database.SettingsOf(Tiles) with { TextureType = ImportTextureType.Sprite });
        database.SetSprites(Tiles, new SpriteSheet(SpriteMode.Multiple, 96, 32, [Grass, Plank, Weed]) { PixelsPerUnit = 32 });

        _world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        Physics2DSettings.Register(_world);
        PhysicsMaterial2D.Register(_world);
        PlatformEffector2D.Register(_world);
        _rigidbody = Rigidbody2D.Register(_world);
        _box = BoxCollider2D.Register(_world);
        CircleCollider2D.Register(_world);
        _capsule = CapsuleCollider2D.Register(_world);
        PolygonCollider2D.Register(_world);
        EdgeCollider2D.Register(_world);
        _tiled = TilemapCollider2D.Register(_world);
        _character = CharacterController2D.Register(_world);
        HingeJoint2D.Register(_world);
        SliderJoint2D.Register(_world);
        WheelJoint2D.Register(_world);
        DistanceJoint2D.Register(_world);
        SpringJoint2D.Register(_world);
        FixedJoint2D.Register(_world);
        Assert.Empty(SpriteSheet.UseAll(_world, AssetDatabase.Open(_root)));
        _schedule = new Schedule(_world);
        _schedule.AddPlugin(new Physics2DPlugin());
    }

    public void Dispose()
    {
        _schedule.Stop();
        _schedule.Dispose();
        _world.Dispose();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// A crate falling onto a floor of grass tiles rests on its top; one thrown up through a row of
    /// planks lands on top of them; one over two weed tiles falls through the floor; and the grass
    /// under the first taken away as the game plays, it falls through where it was.
    /// </summary>
    [Fact]
    public void ATilemapsOutlineIsMetAsItsTilesSay()
    {
        ulong map = Tilemap();
        List<PlacedTile> laid = [.. Enumerable.Range(-10, 21).Select(x => new PlacedTile(x, -1, new Tile(x is 8 or 9 ? Weed.Id : Grass.Id)))];
        laid.AddRange(Enumerable.Range(-2, 4).Select(x => new PlacedTile(x, 3, new Tile(Plank.Id))));
        _world.Tilemaps.SetTiles(map, [.. laid]);
        _world.AddComponent(map, _tiled.Id);

        ulong resting = Crate(new Vector2(-5f, 3f));
        ulong thrown = Crate(new Vector2(-0.5f, 1f));
        ulong falling = Crate(new Vector2(9f, 2f));
        Run(1);
        Write(thrown, Body(thrown) with { LinearVelocity = new Vector2(0f, 9f) });

        float highest = 0f;
        for (int step = 0; step < 150; step++)
        {
            Run(1);
            highest = MathF.Max(highest, Y(thrown));
        }

        Assert.Equal(0.32f, Y(resting), 0.02f);
        Assert.True(highest > 4.8f, $"it went up through the planks: {highest}");
        Assert.Equal(4.32f, Y(thrown), 0.02f);
        Assert.True(Y(falling) < -2f, $"it fell through the weeds: {Y(falling)}");

        // The grass under the resting crate taken away, it falls through.
        _world.Tilemaps.SetTiles(map, [.. Enumerable.Range(-7, 5).Select(x => new PlacedTile(x, -1, Tile.None))]);
        Run(90);
        Assert.True(Y(resting) < -1f, $"it fell where the grass was: {Y(resting)}");
        Assert.Equal(4.32f, Y(thrown), 0.02f);
    }

    /// <summary>
    /// A character pressed against the side of a column of tiles hanging in the air slides down it,
    /// past its bottom corner, and lands on the floor, as it would past a box's, wherever it is as it
    /// reaches the corner: the edge under the column, which the outline makes a line, is not ground
    /// where it is met from inside the tiles beside the corner. A knight's capsule, sliding down as
    /// his script holds him, hung there from half these heights, standing on it.
    /// </summary>
    [Fact]
    public void ACharacterSlidesPastTheBottomOfAHangingColumn()
    {
        ulong map = Tilemap();
        List<PlacedTile> laid = [.. Enumerable.Range(-10, 21).Select(x => new PlacedTile(x, -1, new Tile(Grass.Id)))];
        for (int y = 3; y <= 8; y++)
        {
            laid.Add(new PlacedTile(2, y, new Tile(Grass.Id)));
            laid.Add(new PlacedTile(3, y, new Tile(Grass.Id)));
        }

        _world.Tilemaps.SetTiles(map, [.. laid]);
        _world.AddComponent(map, _tiled.Id);

        // Started a step's fall apart, each reaches the corner a different way.
        for (int at = 0; at < 10; at++)
        {
            float startY = 7f + (at * 0.005f);
            ulong hero = Character(new Vector2(1.2f, startY));
            for (int step = 0; step < 200; step++)
            {
                Rigidbody2D body = Body(hero);
                CharacterController2D stood = Read<CharacterController2D>(hero, _character.Id);
                float vy = stood.OnWall && !stood.IsGrounded ? MathF.Max(body.LinearVelocity.Y, -2.5f) : body.LinearVelocity.Y;
                Write(hero, body with { LinearVelocity = new Vector2(Y(hero) > 2f ? 5.5f : 0f, vy) });
                Run(1);
                Assert.False(Read<CharacterController2D>(hero, _character.Id).IsGrounded && Y(hero) > 2f, $"from {startY} it stood on the column's corner at {Y(hero)}");
            }

            Assert.True(Y(hero) < 1f, $"from {startY} it slid past the column and landed: {Y(hero)}");
            Assert.True(Read<CharacterController2D>(hero, _character.Id).IsGrounded);
            CommandBuffer commands = _world.CreateCommandBuffer();
            commands.Despawn([hero]);
            _world.Apply(commands);
        }
    }

    /// <summary>A character as the knight is: a Kinematic body falling three times as hard, a capsule 0.55 across and 1.25 tall set 0.24 down, its controller.</summary>
    private ulong Character(Vector2 at)
    {
        CommandBuffer commands = _world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(_world.CreateArchetype([_world.Transform().Id, _rigidbody.Id, _capsule.Id, _character.Id]), 1);
        Transform placed = Transform.Identity;
        placed.TranslationX = at.X;
        placed.TranslationY = at.Y;
        batch.GetSpan<Transform>(0)[0] = placed;
        ulong entity = batch.Entities[0];
        _world.Apply(commands);
        _world.RunBevyFrame();
        Put(entity, _rigidbody.Id, new Rigidbody2D { Type = BodyType2D.Kinematic, Mass = 1f, GravityScale = 3f, FreezeRotation = true });
        Put(entity, _capsule.Id, new CapsuleCollider2D { Size = new Vector2(0.55f, 1.25f), Offset = new Vector2(0f, -0.24f) });
        Put(entity, _character.Id, new CharacterController2D());
        return entity;
    }

    private T Read<T>(ulong entity, ComponentId component)
        where T : unmanaged
    {
        Span<byte> bytes = stackalloc byte[Marshal.SizeOf<T>()];
        _world.ReadComponent(entity, component, bytes);
        return MemoryMarshal.Read<T>(bytes);
    }

    /// <summary>A Tilemap of the tile set, a tile a unit across, where the world's origin is.</summary>
    private ulong Tilemap()
    {
        SceneLoad loaded = SceneFile.Apply(_world, SceneJson.Parse($$"""
            {
              "abyssScene": 14,
              "assets": [],
              "entities": [
                { "name": "Ground", "transform": {}, "components": { "Tilemap": { "tileset": { "image": "{{Tiles}}" } } } }
              ]
            }
            """), _world.CreateScene(), AssetDatabase.Open(_root), PrefabSource.None);
        _world.RunBevyFrame();
        return loaded.Entities[0];
    }

    /// <summary>Frames of the game: each its frame's systems, Bevy's propagation, and one fixed step.</summary>
    private void Run(int steps)
    {
        for (int at = 0; at < steps; at++)
        {
            _schedule.Run(Step);
            _world.RunBevyFrame();
            _schedule.RunFixed(Step);
            _world.RunBevyFrame();
        }
    }

    /// <summary>A dynamic crate of a kilogram, its middle at <paramref name="at"/>.</summary>
    private ulong Crate(Vector2 at)
    {
        CommandBuffer commands = _world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(_world.CreateArchetype([_world.Transform().Id, _rigidbody.Id, _box.Id]), 1);
        Transform placed = Transform.Identity;
        placed.TranslationX = at.X;
        placed.TranslationY = at.Y;
        batch.GetSpan<Transform>(0)[0] = placed;
        ulong entity = batch.Entities[0];
        _world.Apply(commands);
        _world.RunBevyFrame();
        Put(entity, _rigidbody.Id, new Rigidbody2D { Type = BodyType2D.Dynamic, Mass = 1f, GravityScale = 1f, AngularDamping = 0.05f });
        Put(entity, _box.Id, CrateBox);
        return entity;
    }

    private float Y(ulong entity) => _world.ReadTransform(entity)!.Value.TranslationY;

    private void Put<T>(ulong entity, ComponentId component, T value)
        where T : unmanaged =>
        _world.WriteComponent(entity, component, 0, MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in value)));

    private Rigidbody2D Body(ulong entity)
    {
        Span<byte> bytes = stackalloc byte[Marshal.SizeOf<Rigidbody2D>()];
        _world.ReadComponent(entity, _rigidbody.Id, bytes);
        return MemoryMarshal.Read<Rigidbody2D>(bytes);
    }

    private void Write(ulong entity, Rigidbody2D body) => Put(entity, _rigidbody.Id, body);
}
