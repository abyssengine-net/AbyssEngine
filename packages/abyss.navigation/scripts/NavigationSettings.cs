using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Navigation;

/// <summary>
/// A kind of agent a navmesh is baked for: how wide, how tall, the tallest step it walks up and the
/// steepest slope it walks - what decides where it can go. Listed in Project Settings > Navigation;
/// a <see cref="NavMeshSurface3D"/> names one by its place there.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct NavAgentType3D
{
    /// <summary>What it is called: <c>Humanoid</c>.</summary>
    [Tooltip("What it is called, as a Nav Mesh Surface 3D's Agent Type lists it.")]
    public FixedText32 Name;

    /// <summary>How far from a wall it keeps, in meters.</summary>
    [Tooltip("How far from a wall it keeps, in meters: half its width.")]
    public float Radius;

    /// <summary>How tall it is, in meters.</summary>
    [Tooltip("How tall it is, in meters: the room it needs above the floor.")]
    public float Height;

    /// <summary>The tallest step it walks up, in meters.</summary>
    [Tooltip("The tallest step it walks up, in meters.")]
    public float StepHeight;

    /// <summary>The steepest slope it walks, in degrees.</summary>
    [Tooltip("The steepest slope it walks, in degrees.")]
    [Range(0, 89)]
    public float MaxSlope;

    /// <summary>Most engines' first agent: half a meter from a wall, two meters tall.</summary>
    public static NavAgentType3D Humanoid => new()
    {
        Name = new FixedText32("Humanoid"),
        Radius = 0.5f,
        Height = 2f,
        StepHeight = 0.4f,
        MaxSlope = 45f,
    };

    /// <summary>How a navmesh is baked for it.</summary>
    public readonly NavMeshBake3D Bake() => new()
    {
        AgentRadius = Radius,
        AgentHeight = Height,
        AgentClimb = StepHeight,
        AgentSlope = MaxSlope,
    };
}

/// <summary>
/// A kind of floor of the project's own, beside Walkable and Not Walkable: water, mud, a road. A
/// navmesh is baked with each floor's area (<see cref="NavMeshModifier3D"/>,
/// <see cref="NavMeshModifierVolume3D"/>), a path costs each meter of it its <see cref="Cost"/>, and an
/// agent walks only the areas its Area Mask ticks.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct NavArea3D
{
    /// <summary>What it is called, as an Area and an Area Mask list it.</summary>
    [Tooltip("What it is called, as an Area and an agent's Area Mask list it.")]
    public FixedText32 Name;

    /// <summary>What a meter of it costs to walk, against Walkable's 1.</summary>
    [Tooltip("What a meter of it costs to walk, against Walkable's 1: water at 3 is crossed only where going around is longer, a road at 0.5 draws agents onto it.")]
    public float Cost;

    /// <summary>What it is drawn in on the navmesh, in the Scene.</summary>
    [Tooltip("What it is drawn in on the navmesh, in the Scene.")]
    [ColorUsage(false)]
    public Vector4 Color;

    /// <summary>One for a link that is jumped, as most engines start with: twice Walkable's cost, drawn orange.</summary>
    public static NavArea3D Jump => new()
    {
        Name = new FixedText32("Jump"),
        Cost = 2f,
        Color = new Vector4(1f, 0.6f, 0.2f, 1f),
    };
}

/// <summary>
/// The project's navigation, Project Settings > Navigation: the kinds of agent its navmeshes are baked
/// for, Humanoid first, and the kinds of floor, the project's own after Walkable and Not Walkable.
/// Kept in <c>settings/navigation.json</c>.
/// </summary>
/// <remarks>
/// <b>An area is named by its place</b>: 0 Walkable, 1 Not Walkable, then each of <see cref="Areas"/>
/// from 2. An agent's Area Mask has a bit an area but Not Walkable's: Walkable the lowest, then each of
/// the project's own. Detour tells sixteen apart by a polygon's flags, so the sixteenth of the
/// project's own is ticked or not with Walkable, though its cost is its own.
/// </remarks>
[ProjectSettings("Navigation")]
[StructLayout(LayoutKind.Sequential)]
public partial struct NavigationSettings
{
    /// <summary>The place of Walkable among the areas: any floor flat enough, at a cost of 1 a meter.</summary>
    public const int Walkable = 0;

    /// <summary>The place of Not Walkable among the areas: what is baked as a wall, however flat it is.</summary>
    public const int NotWalkable = 1;

    /// <summary>The kinds of agent, each a navmesh of its own where a surface is baked for it.</summary>
    [Tooltip("The kinds of agent navmeshes are baked for: a Nav Mesh Surface 3D names one as its Agent Type.")]
    public FixedList8<NavAgentType3D> AgentTypes = [NavAgentType3D.Humanoid];

    /// <summary>The project's own kinds of floor, after Walkable and Not Walkable.</summary>
    [Tooltip("The project's own kinds of floor, after Walkable and Not Walkable, each with what a meter of it costs: a Nav Mesh Modifier 3D or Modifier Volume 3D gives a floor one, a Nav Mesh Link 3D counts as one.")]
    public FixedList16<NavArea3D> Areas = [NavArea3D.Jump];

    /// <summary>The agent types and areas as the project has them.</summary>
    public NavigationSettings()
    {
    }

    /// <summary>The agent type of place <paramref name="agentType"/>, or Humanoid where there is none there.</summary>
    public readonly NavAgentType3D AgentType(int agentType) =>
        agentType >= 0 && agentType < AgentTypes.Count ? AgentTypes[agentType] : NavAgentType3D.Humanoid;

    /// <summary>Every area's name by its place: Walkable, Not Walkable, then the project's own.</summary>
    public readonly IReadOnlyList<string> AreaNames()
    {
        var names = new string[2 + Areas.Count];
        names[Walkable] = "Walkable";
        names[NotWalkable] = "Not Walkable";
        for (int at = 0; at < Areas.Count; at++)
        {
            string name = Areas[at].Name.ToString();
            names[2 + at] = name.Length > 0 ? name : $"Area {2 + at}";
        }

        return names;
    }

    /// <summary>
    /// What a meter of each area costs, by its place: 1 for Walkable, each of the project's own its own,
    /// what <see cref="NavMesh3D.SetAreaCosts"/> takes.
    /// </summary>
    public readonly float[] AreaCosts()
    {
        var costs = new float[2 + Areas.Count];
        costs[Walkable] = 1f;
        costs[NotWalkable] = 1f;
        for (int at = 0; at < Areas.Count; at++)
        {
            costs[2 + at] = Areas[at].Cost;
        }

        return costs;
    }

    /// <summary>What an area of place <paramref name="area"/> is drawn in, as a screen shows it; null for Walkable's own and for none.</summary>
    public readonly Vector4? AreaColor(int area) =>
        area >= 2 && area - 2 < Areas.Count ? Areas[area - 2].Color : null;
}
