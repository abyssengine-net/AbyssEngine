using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>The steps the Scene view's handles snap to, and the project's file that keeps them.</summary>
public sealed class SceneSnappingTests : IDisposable
{
    private readonly string _home = Path.Combine(Path.GetTempPath(), "abyss-snapping-" + Guid.NewGuid().ToString("N"));

    public SceneSnappingTests() => Directory.CreateDirectory(_home);

    public void Dispose() => Directory.Delete(_home, recursive: true);

    /// <summary>
    /// A value lands on the multiple of a step nearest it, with exactly the step's decimals, a half
    /// away from nothing; one no step can be taken of, or a step that is none, is left as it is.
    /// </summary>
    [Fact]
    public void AValueLandsOnTheMultipleNearest()
    {
        Assert.Equal(0.7f, SnapSteps.Land(0.69f, 0.1f));
        Assert.Equal(0.7f, SnapSteps.Land(0.1f * 7f, 0.1f));

        // Nine tenths and thirteen as they are written, where nine and thirteen times a tenth in floats are not.
        Assert.Equal(0.9f, SnapSteps.Land(0.88f, 0.1f));
        Assert.Equal(1.3f, SnapSteps.Land(1.31f, 0.1f));
        Assert.Equal(0.75f, SnapSteps.Land(0.8f, 0.25f));
        Assert.Equal(0.5f, SnapSteps.Land(0.375f, 0.25f));
        Assert.Equal(-0.5f, SnapSteps.Land(-0.375f, 0.25f));
        Assert.Equal(45f, SnapSteps.Land(37.5f, 15f));
        Assert.Equal(0f, SnapSteps.Land(-0.01f, 0.25f));
        Assert.Equal(2.003f, SnapSteps.Land(2.0031f, 0.001f));

        Assert.Equal(0.3f, SnapSteps.Land(0.3f, 0f));
        Assert.Equal(0.3f, SnapSteps.Land(0.3f, -1f));
        Assert.Equal(0.3f, SnapSteps.Land(0.3f, float.NaN));
        Assert.Equal(float.PositiveInfinity, SnapSteps.Land(float.PositiveInfinity, 0.25f));
        Assert.Equal(3e30f, SnapSteps.Land(3e30f, 0.25f));
    }

    /// <summary>A step is held to what it can be: none, a negative one or one too large brought within, one that is not a number its default.</summary>
    [Fact]
    public void AStepIsHeldToWhatItCanBe()
    {
        Assert.Equal(new SnapSteps(SnapSteps.Least, SnapSteps.MostRotate, SnapSteps.MostScale), new SnapSteps(0f, 900f, 1e6f).Held());
        Assert.Equal(new SnapSteps(SnapSteps.MostMove, SnapSteps.LeastRotate, SnapSteps.Least), new SnapSteps(1e9f, -3f, -1f).Held());
        Assert.Equal(SnapSteps.Default, new SnapSteps(float.NaN, float.PositiveInfinity, float.NaN).Held());
    }

    /// <summary>
    /// A project with no file snaps to the defaults, and writes none until a step is changed; changed,
    /// the file is written at once, and read back as it opens again.
    /// </summary>
    [Fact]
    public void TheStepsAreTheProjectsFile()
    {
        var snapping = new SceneSnapping();
        snapping.Open(_home);
        Assert.Equal(SnapSteps.Default, snapping.Steps);
        Assert.False(File.Exists(SceneSnapping.FileIn(_home)));

        snapping.Set(SnapSteps.Default);
        Assert.False(File.Exists(SceneSnapping.FileIn(_home)));

        snapping.Set(new SnapSteps(1f, 90f, 0.5f));
        Assert.Equal("{\n  \"abyssSnapping\": 1,\n  \"move\": 1,\n  \"rotate\": 90,\n  \"scale\": 0.5\n}\n", File.ReadAllText(SceneSnapping.FileIn(_home)));

        snapping.Set(new SnapSteps(0.1f, 22.5f, 0f));
        var again = new SceneSnapping();
        again.Open(_home);
        Assert.Equal(new SnapSteps(0.1f, 22.5f, SnapSteps.Least), again.Steps);
        Assert.Contains("\"move\": 0.1,", File.ReadAllText(SceneSnapping.FileIn(_home)), StringComparison.Ordinal);

        // No game open: changed for the session, written nowhere.
        var none = new SceneSnapping();
        none.Open(string.Empty);
        none.Set(new SnapSteps(2f, 45f, 1f));
        Assert.Equal(new SnapSteps(2f, 45f, 1f), none.Steps);
    }

    /// <summary>
    /// A file that is not steps this build reads leaves the defaults, says why, and is left as it is
    /// when a step is changed; one that leaves a step out has its default for it.
    /// </summary>
    [Fact]
    public void AFileThatCannotBeReadIsLeftAsItIs()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SceneSnapping.FileIn(_home))!);
        foreach ((string text, string says) in new[]
        {
            ("{ broken", "not JSON"),
            ("{\"move\": 1}", "abyssSnapping"),
            ("{\"abyssSnapping\": 2}", "version 2"),
            ("{\"abyssSnapping\": 1, \"move\": \"far\"}", "\"move\""),
        })
        {
            File.WriteAllText(SceneSnapping.FileIn(_home), text);
            var snapping = new SceneSnapping();
            snapping.Open(_home);
            Assert.Equal(SnapSteps.Default, snapping.Steps);
            Assert.Contains(says, snapping.Problem, StringComparison.Ordinal);

            snapping.Set(new SnapSteps(1f, 90f, 1f));
            Assert.Equal(text, File.ReadAllText(SceneSnapping.FileIn(_home)));
        }

        File.WriteAllText(SceneSnapping.FileIn(_home), "{\"abyssSnapping\": 1, \"rotate\": 5}");
        var partly = new SceneSnapping();
        partly.Open(_home);
        Assert.Null(partly.Problem);
        Assert.Equal(SnapSteps.Default with { Rotate = 5f }, partly.Steps);

        // Another project opened reads its own, the problem gone with the last.
        partly.Open(string.Empty);
        Assert.Equal(SnapSteps.Default, partly.Steps);
    }
}
