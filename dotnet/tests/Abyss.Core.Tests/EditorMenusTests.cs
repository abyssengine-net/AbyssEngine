using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Abyss.Core;

namespace Abyss.Core.Tests;

/// <summary>A component a plugin's item in the Inspector changes; see <see cref="EditorMenusTests"/>.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Lifted
{
    public float Height;
}

/// <summary>A component with a SIMD lane, as <see cref="Transform"/>'s rotation is, which marshaling cannot size; registered by hand, as no inspector can show it.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Turned
{
    public Vector128<float> Rotation;
    public float Scale;
}

/// <summary>
/// The items a plugin puts in the editor's menus (<see cref="Schedule.ToolsMenu"/>): kept with the
/// plugin that put them there, a fixed schedule's with its schedule's; let go of with the schedule;
/// a path of no name refused; a command run and one that throws said; a component's item changing
/// the component, its bytes before and after given back, and one that throws leaving it as it was.
/// </summary>
public sealed class EditorMenusTests
{
    /// <summary>A plugin of an item of each kind, one of them in the fixed schedule's.</summary>
    private sealed class Menus : IPlugin
    {
        public int Ran { get; private set; }

        public void Build(Schedule schedule)
        {
            schedule.ToolsMenu("Roads/Bake All", _ => Ran++);
            schedule.Fixed.ToolsMenu(" Check ", _ => throw new InvalidOperationException("nothing to check"));
            schedule.EntityMenu("Roads/Straight Road", (_, _) => { });
            schedule.ComponentMenu("Lift", (World _, ulong _, ref Lifted lifted) => lifted.Height += 2f);
            schedule.ComponentMenu("Break", (World _, ulong _, ref Lifted lifted) =>
            {
                lifted.Height = 99f;
                throw new InvalidOperationException("broken");
            });
        }
    }

    /// <summary>
    /// Each item is kept as the plugin's that put it there, in its order, its path trimmed, the fixed
    /// schedule's among them; the world's version moves as they come and go, with the schedule.
    /// </summary>
    [Fact]
    public void APluginsItemsAreKeptAsItsAndGoWithItsSchedule()
    {
        using World world = World.Create();
        ComponentType<Lifted> lifted = Lifted.Register(world);
        int before = world.MenuItemsVersion;
        var schedule = new Schedule(world);
        schedule.AddPlugin(new Menus());
        schedule.ToolsMenu("Loose", _ => { });

        Assert.Equal(
            ["Tools Roads/Bake All", "Tools Check", "Entity Roads/Straight Road", "Component Lift", "Component Break", "Tools Loose"],
            world.MenuItems.Select(item => $"{item.Place} {item.Path}"));
        Assert.Equal([typeof(Menus), typeof(Menus), typeof(Menus), typeof(Menus), typeof(Menus), null], world.MenuItems.Select(item => item.Plugin));
        Assert.Equal(("Straight Road", "Roads"), (world.MenuItems[2].Name, Assert.Single(world.MenuItems[2].Folders)));
        Assert.Equal(lifted.Id, world.MenuItems[3].Component);
        Assert.True(world.MenuItemsVersion > before);

        int full = world.MenuItemsVersion;
        schedule.Dispose();
        Assert.Empty(world.MenuItems);
        Assert.True(world.MenuItemsVersion > full);
    }

    /// <summary>A path with a part that is nothing is no item.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("Roads/")]
    [InlineData("/Bake")]
    [InlineData("Roads/ /Bake")]
    public void APathOfNoNameIsRefused(string path)
    {
        using World world = World.Create();
        using var schedule = new Schedule(world);
        Assert.Throws<ArgumentException>(() => schedule.ToolsMenu(path, _ => { }));
        Assert.Empty(world.MenuItems);
    }

    /// <summary>
    /// A command runs, and one that throws is said and stops nothing; a component's item changes its
    /// component, the bytes before and after given back, and one that throws leaves it as it was.
    /// </summary>
    [Fact]
    public void ItemsRunAndOnesThatThrowLeaveThingsAsTheyWere()
    {
        using World world = World.Create();
        ComponentType<Lifted> lifted = Lifted.Register(world);
        using var schedule = new Schedule(world);
        var menus = new Menus();
        schedule.AddPlugin(menus);
        IReadOnlyList<EditorMenuItem> items = world.MenuItems;

        Assert.True(world.RunTool(items[0]));
        Assert.Equal(1, menus.Ran);
        Assert.False(world.RunTool(items[1]));

        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(lifted.Id), 1);
        ulong entity = batch.Entities[0];
        world.Apply(commands);

        (byte[] before, byte[] after) = Assert.NotNull(world.RunComponentItem(items[3], entity));
        Assert.Equal(0f, MemoryMarshal.Read<Lifted>(before).Height);
        Assert.Equal(2f, MemoryMarshal.Read<Lifted>(after).Height);
        Assert.Equal(2f, Height(world, lifted, entity));

        Assert.Null(world.RunComponentItem(items[4], entity));
        Assert.Equal(2f, Height(world, lifted, entity));
        Assert.Null(world.RunComponentItem(items[0], entity));
    }

    /// <summary>A component's item works on one of a flag, whose size marshaling says wrong.</summary>
    [Fact]
    public void AComponentOfAFlagTakesItems()
    {
        using World world = World.Create();
        ComponentType<Opened> opened = Opened.Register(world);
        using var schedule = new Schedule(world);
        schedule.ComponentMenu("Open", (World _, ulong _, ref Opened open) => open.Open = true);

        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(opened.Id), 1);
        world.Apply(commands);

        (byte[] before, byte[] after) = Assert.NotNull(world.RunComponentItem(Assert.Single(world.MenuItems), batch.Entities[0]));
        Assert.Equal([(byte)0], before);
        Assert.Equal([(byte)1], after);
    }

    /// <summary>A component's item works on one with a SIMD lane, as <see cref="Transform"/> has.</summary>
    [Fact]
    public void AComponentWithASimdLaneTakesItems()
    {
        using World world = World.Create();
        ComponentType<Turned> turned = world.RegisterComponent<Turned>(nameof(Turned));
        using var schedule = new Schedule(world);
        schedule.ComponentMenu("Grow", (World _, ulong _, ref Turned turn) => turn.Scale *= 2f);

        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(turned.Id), 1);
        world.Apply(commands);
        ulong entity = batch.Entities[0];
        Turned start = new() { Rotation = Vector128.Create(0f, 0f, 0f, 1f), Scale = 3f };
        world.WriteComponent(entity, turned.Id, 0, MemoryMarshal.AsBytes(new ReadOnlySpan<Turned>(in start)));

        (byte[] _, byte[] after) = Assert.NotNull(world.RunComponentItem(Assert.Single(world.MenuItems), entity));
        Assert.Equal(6f, MemoryMarshal.Read<Turned>(after).Scale);
        Assert.Equal(1f, MemoryMarshal.Read<Turned>(after).Rotation.GetElement(3));
    }

    private static float Height(World world, ComponentType<Lifted> lifted, ulong entity)
    {
        var bytes = new byte[Marshal.SizeOf<Lifted>()];
        world.ReadComponent(entity, lifted.Id, bytes);
        return MemoryMarshal.Read<Lifted>(bytes).Height;
    }
}
