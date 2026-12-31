using System.Diagnostics;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Bench;

/// <summary>Goes round a circle, as the swarm a person built to try big scenes on does.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Swirl
{
    /// <summary>How far from the center.</summary>
    public float Radius;

    /// <summary>How fast it goes round.</summary>
    public float Speed;

    /// <summary>Where it is on the circle.</summary>
    public float Angle;
}

/// <summary>Bobs up and down, as the sample's pyramids do.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Wobble
{
    /// <summary>How high.</summary>
    public float Height;

    /// <summary>How fast.</summary>
    public float Speed;

    /// <summary>Where in its bob.</summary>
    public float Phase;
}

/// <summary>
/// Loads a scene of a hundred thousand pyramids, as a game loads one while it plays, from its file
/// and from its image, and says what each cost the frames it was built in.
/// </summary>
/// <remarks>
/// The swarm a person built to try big scenes on: one root, and under it a hundred thousand
/// pyramids, each named, drawn with one mesh and one material, placed, going round and bobbing.
/// Loaded through the loader a game uses, with its budget of four milliseconds a frame, and shown
/// a few entities at a time, as the swarm's own test loads it; each load in a world of its own,
/// and each twice, the first to let the JIT settle and the second reported. What a frame pays is
/// what the loader's step took; what the collector stopped, and how much was made for it to
/// collect, are the other half of the question the image answers.
/// </remarks>
internal static class SceneLoadBenchmark
{
    private const int Pyramids = 100_000;

    public static void Run()
    {
        Console.WriteLine();
        Console.WriteLine($"=== a scene of {Pyramids:N0} pyramids, loaded within 4 ms a frame ===");

        string assets = Path.Combine(Path.GetTempPath(), $"abyss-bench-scenes-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(assets, "scenes"));

        try
        {
            SceneDocument document = Swarm();
            string file = Path.Combine(assets, "scenes", "swarm.scene");
            string image = Path.Combine(assets, "scenes", "swarm.abyscene");
            File.WriteAllText(file, SceneJson.ToJson(document));

            using (World writer = Ready(assets))
            using (FileStream output = File.Create(image))
            {
                var watch = Stopwatch.StartNew();
                SceneImage.Write(writer, document, PrefabSource.None, output);
                Console.WriteLine($"image written in {watch.Elapsed.TotalMilliseconds:F0} ms, as a build would write it");
            }

            Console.WriteLine($"file {new FileInfo(file).Length / 1048576.0:F1} MB, image {new FileInfo(image).Length / 1048576.0:F1} MB");

            foreach (bool reported in (bool[])[false, true])
            {
                Measure(assets, "scenes/swarm.scene", "file ", reported);
                Measure(assets, "scenes/swarm.abyscene", "image", reported);
            }
        }
        finally
        {
            Directory.Delete(assets, recursive: true);
        }
    }

    private static World Ready(string assets)
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(assets) });
        Swirl.Register(world);
        Wobble.Register(world);
        return world;
    }

    /// <summary>The swarm, as its file holds it: a root and the pyramids under it.</summary>
    private static SceneDocument Swarm()
    {
        var random = new Random(1);
        var document = new SceneDocument();
        document.Assets.Add(new SceneAsset { Name = "Cube", Kind = SceneAssetKind.Mesh });
        document.Assets.Add(new SceneAsset { Name = "stone", Kind = SceneAssetKind.Material, Material = new SceneMaterial { BaseColor = new Color(0.8f, 0.77f, 0.74f) } });
        document.Entities.Add(new SceneEntity { Name = "Swarm", Components = [Placed(0, 1.5, 0, 1)] });

        for (int at = 1; at <= Pyramids; at++)
        {
            double size = 0.05 + (random.NextDouble() * 0.05);
            document.Entities.Add(new SceneEntity
            {
                Name = $"Pyramid {at}",
                Parent = 0,
                Mesh = "Cube",
                Material = "stone",
                Components =
                [
                    Placed((random.NextDouble() * 24) - 12, 0, (random.NextDouble() * 24) - 12, size),
                    Three("Swirl", "Radius", 4 + (random.NextDouble() * 8), "Speed", 0.2 + (random.NextDouble() * 0.4), "Angle", random.NextDouble() * 6.28),
                    Three("Wobble", "Height", 0.2 + random.NextDouble(), "Speed", 1 + (random.NextDouble() * 3), "Phase", random.NextDouble() * 6.28),
                ],
            });
        }

        return document;
    }

    private static SceneComponent Placed(double x, double y, double z, double scale) =>
        new()
        {
            Name = "Transform",
            Fields =
            [
                new SceneField("translation.x", [x]),
                new SceneField("translation.y", [y]),
                new SceneField("translation.z", [z]),
                new SceneField("scale.x", [scale]),
                new SceneField("scale.y", [scale]),
                new SceneField("scale.z", [scale]),
            ],
        };

    private static SceneComponent Three(string name, string a, double first, string b, double second, string c, double third) =>
        new() { Name = name, Fields = [new SceneField(a, [first]), new SceneField(b, [second]), new SceneField(c, [third])] };

    /// <summary>Loads one scene in a world of its own, stepping its loader as frames would, and says what it cost.</summary>
    private static void Measure(string assets, string path, string what, bool reported)
    {
        using World world = Ready(assets);
        world.SceneLoader.Budget = TimeSpan.FromMilliseconds(4);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        long allocated = GC.GetTotalAllocatedBytes(precise: true);
        int[] collections = [GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)];
        TimeSpan paused = GC.GetTotalPauseDuration();

        var whole = Stopwatch.StartNew();
        SceneId scene = world.SceneLoader.Load(path, SceneMode.Additive, pace: ScenePace.Gradual);

        var step = new Stopwatch();
        double reading = 0;
        double building = 0;
        double longest = 0;
        float longestFrom = 0;
        float longestTo = 0;
        int over = 0;
        int frames = 0;

        while (world.SceneLoader.StateOf(scene) != SceneState.Active)
        {
            float before = world.SceneLoader.ProgressOf(scene);
            step.Restart();
            world.SceneLoader.Step();
            step.Stop();

            // Until the file is read off the frame, a step has nothing to build.
            if (world.SceneLoader.ProgressOf(scene) == 0f && world.SceneLoader.StateOf(scene) == SceneState.Loading)
            {
                reading = whole.Elapsed.TotalMilliseconds;
                continue;
            }

            frames++;
            building += step.Elapsed.TotalMilliseconds;
            over += step.Elapsed.TotalMilliseconds > 5 ? 1 : 0;
            if (step.Elapsed.TotalMilliseconds > longest)
            {
                longest = step.Elapsed.TotalMilliseconds;
                longestFrom = before;
                longestTo = world.SceneLoader.ProgressOf(scene);
            }
        }

        whole.Stop();
        int entities = world.EntitiesIn(scene).Length;

        if (!reported)
        {
            return;
        }

        Console.WriteLine(
            $"{what}: read {reading,6:F0} ms off the frame, built in {frames,5} frames, {building,7:F0} ms in all, " +
            $"longest {longest,5:F1} ms, from {longestFrom:P0} to {longestTo:P0} of it, {over} past 5 ms; {entities:N0} entities");
        Console.WriteLine(
            $"       collections {GC.CollectionCount(0) - collections[0]}/{GC.CollectionCount(1) - collections[1]}/{GC.CollectionCount(2) - collections[2]} " +
            $"(gen0/1/2), paused {(GC.GetTotalPauseDuration() - paused).TotalMilliseconds:F0} ms, " +
            $"{(GC.GetTotalAllocatedBytes(precise: true) - allocated) / 1048576.0:F0} MB made");
    }
}
