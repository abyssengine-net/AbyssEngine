using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Orbit;

/// <summary>A fox that looks round, walks and runs, a few seconds of each, one after another.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Fox
{
    /// <summary>How long it does each, in seconds.</summary>
    [Range(1f, 20f)]
    [Tooltip("How long it looks round, walks or runs before the next, in seconds.")]
    public float Every;

    /// <summary>What it does now: 0 looks round, 1 walks, 2 runs; its <see cref="Pace"/> eases toward it.</summary>
    [Range(0, 2)]
    [Tooltip("What it does now: 0 looks round, 1 walks, 2 runs. Its Pace eases toward it.")]
    public int Gait;

    /// <summary>How fast it goes, easing toward its gait at one a second: what its controller's blend space is placed along, <c>Fox.Pace</c>.</summary>
    [Tooltip("How fast it goes, easing toward its Gait at one a second. Its animator controller, animators/fox.controller, mixes Walk at 1 and Run at 2 by it, and looks round below 0.1.")]
    public float Pace;

    /// <summary>Whether it looks round as it goes: what its controller's Look layer asks, <c>Fox.Looks</c>.</summary>
    [Tooltip("Whether it looks round as it goes: from one second into each gait to three. Its animator controller's Look layer turns its neck and head with Survey while it does.")]
    public bool Looks;

    /// <summary>How long it has done it, in seconds.</summary>
    [HideInInspector]
    public float Since;

    /// <summary>How fast its clips say it goes: written by the curve on each, blended while one fades into the next.</summary>
    [Tooltip("How fast its clips say it goes: 0 looking round, 1 walking, 3 running, written by each clip's curve and blended as one fades into the next.")]
    public float Speed;

    /// <summary>How many footsteps its clips have fired since the game began.</summary>
    [Tooltip("How many footsteps its Walk and Run have fired since Play: counted from their events.")]
    public int Steps;
}

/// <summary>A foot put down: an event on the Fox's Walk and Run, where each foot lands.</summary>
[AnimationEvent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Footstep
{
    /// <summary>Which foot: 0 the left, 1 the right.</summary>
    [Range(0, 1)]
    [Tooltip("Which foot: 0 the left, 1 the right.")]
    public int Foot;

    /// <summary>How hard it lands.</summary>
    [Range(0f, 1f)]
    [Tooltip("How hard it lands: a walk's lighter than a run's.")]
    public float Volume;
}

/// <summary>The fox's clip its code plays itself, once it is asked for, as a <see cref="ClipId.Value"/>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct FoxClips
{
    /// <summary>Survey: it stands and looks round.</summary>
    public ulong Survey;
}

/// <summary>
/// What a fox does while the game plays: a few seconds of each gait, one after another, a stop to
/// look round in each walk, and its footsteps counted.
/// </summary>
/// <remarks>
/// <b>Its clips are its controller's to play</b>: the fox's Animator names
/// <c>animators/fox.controller</c>, whose Move state plays while <c>Fox.Pace &gt; 0.1</c> — a blend
/// space along <c>Fox.Pace</c>, Walk at 1 and Run at 2, in step — and Survey otherwise, each faded
/// into over 0.4 seconds; and whose Look layer, masked to the neck and head, turns them with Survey
/// while <c>Fox.Looks</c>. This system says how fast the fox goes and when it looks round; and,
/// a second into each walk, it plays Survey itself over the Base layer's list — an action, at
/// priority 1, which holds the list until Survey is done — and fades the Look layer out meanwhile,
/// back in as the next gait starts.
/// </remarks>
public static class Foxes
{
    /// <summary>The model the fox is an instance of: Khronos' sample Fox; see its license beside it.</summary>
    public static PrefabAddress Model => Addresses.Models.Fox.FoxModel;

    /// <summary>Adds it to a schedule.</summary>
    public static void Add(Schedule schedule, ComponentType<Fox> fox)
    {
        World world = schedule.World;
        ResourceType<FoxClips> clips = world.RegisterResource<FoxClips>();
        world.InsertResource(clips);

        schedule.Add("Foxes", [fox.Write()], default, [clips.Write()], context =>
        {
            ref FoxClips loaded = ref context.ResourceMut<FoxClips>(0).Value;
            if (loaded.Survey == 0)
            {
                loaded.Survey = context.Assets.LoadClip(Addresses.Models.Fox.FoxModel.Survey).Value;
            }

            // The footsteps the clips fired on the last frame, each on the fox it is.
            IReadOnlyList<Fired<Footstep>> steps = context.Events<Footstep>();

            foreach (Chunk chunk in context.Chunks)
            {
                Span<Fox> foxes = chunk.GetSpan<Fox>(0);
                ReadOnlySpan<ulong> entities = chunk.Entities;

                for (int at = 0; at < foxes.Length; at++)
                {
                    ref Fox one = ref foxes[at];
                    foreach (Fired<Footstep> step in steps)
                    {
                        if (step.Animator == entities[at])
                        {
                            one.Steps++;
                        }
                    }

                    float before = one.Since;
                    one.Since += context.DeltaTime;
                    if (one.Since >= one.Every)
                    {
                        one.Since = 0f;
                        one.Gait = (one.Gait + 1) % 3;
                        if (one.Gait == 2)
                        {
                            context.Commands.SetLayerWeight(entities[at], "Look", 1f, fade: 0.4f);
                        }
                    }

                    // A second into a walk it stops to look round: Survey played over its Base
                    // layer's list from code, once, and its Look layer faded out meanwhile.
                    if (one.Gait == 1 && before < 1f && one.Since >= 1f)
                    {
                        context.Commands.Play(entities[at], new ClipId(loaded.Survey), fade: 0.4f, loop: false, layer: "Base", priority: 1);
                        context.Commands.SetLayerWeight(entities[at], "Look", 0f, fade: 0.4f);
                    }

                    // It looks round for two seconds of each gait.
                    one.Looks = one.Since > 1f && one.Since < 3f;

                    // Its pace eases toward its gait, one a second: a walk turns into a run in step.
                    one.Pace = one.Pace < one.Gait
                        ? MathF.Min(one.Gait, one.Pace + context.DeltaTime)
                        : MathF.Max(one.Gait, one.Pace - context.DeltaTime);
                }
            }
        }, structural: StructuralAccess.None.AndAnimate);
    }
}
