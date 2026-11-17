using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Core.Tests;

/// <summary>A component naming one of a list the project keeps by its place, as a navmesh surface names its agent type.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Agented
{
    [Tooltip("Which agent it is for.")]
    public int AgentType;

    public float Weight;

    public int Areas;
}

/// <summary>
/// The names a plugin has the Inspector offer for a component's field
/// (<see cref="Schedule.ChoicesInEditor{T}"/>): its choices, each name's place its number, as they
/// are each time asked, its tooltip kept; another component's hints as they were; a plugin that
/// throws offering nothing; a mask's names a bit each, ticked, with Everything every bit; and let go of
/// with the schedule.
/// </summary>
public sealed class ChoicesInEditorTests
{
    [Fact]
    public void APluginsNamesAreAFieldsChoicesAsTheyAreNow()
    {
        using World world = World.Create();
        ComponentType<Agented> agented = Agented.Register(world);
        ComponentType<Lifted> other = Lifted.Register(world);
        List<string> agents = ["Humanoid", "Wolf"];
        var schedule = new Schedule(world);
        schedule.ChoicesInEditor<Agented>("AgentType", _ => agents);
        schedule.ChoicesInEditor<Agented>("Weight", _ => throw new InvalidOperationException("no list"));

        IReadOnlyList<FieldHint> hints = world.HintsInEditor(agented.Id, world.HintsOf(agented.Id));
        FieldHint agent = Assert.Single(hints, hint => hint.Field == "AgentType");
        Assert.Equal([new FieldChoice("Humanoid", 0), new FieldChoice("Wolf", 1)], agent.Choices);
        Assert.Equal("Which agent it is for.", agent.Tooltip);
        Assert.DoesNotContain(hints, hint => hint.Field == "Weight" && hint.Choices.Count > 0);

        agents.Add("Giant");
        Assert.Equal(3, world.HintsInEditor(agented.Id, world.HintsOf(agented.Id)).Single(hint => hint.Field == "AgentType").Choices.Count);

        IReadOnlyList<FieldHint> others = world.HintsOf(other.Id);
        Assert.Same(others, world.HintsInEditor(other.Id, others));

        schedule.Dispose();
        IReadOnlyList<FieldHint> plain = world.HintsOf(agented.Id);
        Assert.Same(plain, world.HintsInEditor(agented.Id, plain));
    }

    [Fact]
    public void APluginsMaskIsTickedABitAName()
    {
        using World world = World.Create();
        ComponentType<Agented> agented = Agented.Register(world);
        List<string> areas = ["Walkable", "Road", "Water"];
        using var schedule = new Schedule(world);
        schedule.MaskInEditor<Agented>("Areas", _ => areas);

        FieldHint mask = Assert.Single(world.HintsInEditor(agented.Id, world.HintsOf(agented.Id)), hint => hint.Field == "Areas");
        Assert.True(mask.Flags);
        Assert.Equal([new FieldChoice("Walkable", 1), new FieldChoice("Road", 2), new FieldChoice("Water", 4), new FieldChoice("Everything", -1)], mask.Choices);

        areas.Add("Mud");
        Assert.Contains(new FieldChoice("Mud", 8), world.HintsInEditor(agented.Id, world.HintsOf(agented.Id)).Single(hint => hint.Field == "Areas").Choices);
    }
}
