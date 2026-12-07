namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A game's keys written while the editor has it open, to obj/abyss/Addresses.g.cs: as its sidecars say,
/// at once, in its namespace; not written again where they would say the same; written again a moment
/// after an address changes or a folder of assets is deleted, and at once in a namespace a rebuild
/// changed; and not at all once let go of.
/// </summary>
public sealed class AddressesWriterTests : IDisposable
{
    private const string Coin = "11111111111111111111111111111111";

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-addresses-{Guid.NewGuid():N}");

    public AddressesWriterTests()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "icons"));
        Directory.CreateDirectory(Path.Combine(Assets, "sub"));
        Directory.CreateDirectory(Shaders);
        Sidecar(Path.Combine(Assets, "icons", "coin.png.abyss"), Coin, "icons/coin.png");
        Sidecar(Path.Combine(Assets, "sub", "b.mat.abyss"), "22222222222222222222222222222222", "b");
        Sidecar(Path.Combine(Shaders, "glow.wgsl.abyss"), "33333333333333333333333333333333", null);
        File.WriteAllText(Path.Combine(Assets, "c.png"), "not a sidecar");
    }

    private string Assets => Path.Combine(_game, "assets");

    private string Shaders => Path.Combine(_game, "shaders");

    public void Dispose()
    {
        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    [Fact]
    public void TheKeysAreWrittenAndFollowTheSidecars()
    {
        using var writer = new AddressesWriter(_game, Assets, Shaders, "Space.Game");
        Assert.Equal(Path.Combine(_game, "obj", "abyss", "Addresses.g.cs"), writer.File);
        Until(() => writer.Writes >= 1);

        string text = Read(writer.File);
        Assert.Contains("namespace Space.Game;", text, StringComparison.Ordinal);
        Assert.Contains($"Coin = new(\"icons/coin.png\", \"{Coin}\");", text, StringComparison.Ordinal);
        Assert.Contains("new(\"b\", \"22222222222222222222222222222222\");", text, StringComparison.Ordinal);
        Assert.Contains("new(\"glow.wgsl\", \"33333333333333333333333333333333\");", text, StringComparison.Ordinal);
        Assert.False(writer.Write(), "the same again is not written");

        Sidecar(Path.Combine(Assets, "icons", "coin.png.abyss"), Coin, "icons/gold.png");
        Until(() => Read(writer.File).Contains($"Gold = new(\"icons/gold.png\", \"{Coin}\");", StringComparison.Ordinal));
        Assert.DoesNotContain("new(\"icons/coin.png\"", Read(writer.File), StringComparison.Ordinal);

        Directory.Delete(Path.Combine(Assets, "sub"), recursive: true);
        Until(() => !Read(writer.File).Contains("new(\"b\"", StringComparison.Ordinal));

        writer.Namespace = "Other.Game";
        Until(() => Read(writer.File).Contains("namespace Other.Game;", StringComparison.Ordinal));
        Assert.Equal([writer.File], Directory.GetFiles(Path.GetDirectoryName(writer.File)!));

        writer.Dispose();
        int writes = writer.Writes;
        Sidecar(Path.Combine(Assets, "late.mat.abyss"), "44444444444444444444444444444444", "late");
        Thread.Sleep(600);
        Assert.Equal(writes, writer.Writes);
        Assert.False(writer.Write());
    }

    /// <summary>
    /// A write the file refuses, as Windows refuses to replace a file a code editor is reading,
    /// leaves nothing beside it and is tried again until it is written.
    /// </summary>
    [Fact]
    public void AWriteTheFileRefusesIsTriedAgain()
    {
        using var writer = new AddressesWriter(_game, Assets, Shaders, "Space.Game");
        Until(() => writer.Writes >= 1);

        using (new FileStream(writer.File, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Sidecar(Path.Combine(Assets, "icons", "coin.png.abyss"), Coin, "icons/gold.png");
            Thread.Sleep(800);

            // Between tries rather than at a moment: each try writes its own file beside the keys and deletes it
            // once refused, so a moment can fall inside one. One left behind never lets the folder settle.
            Until(() => Directory.GetFiles(Path.GetDirectoryName(writer.File)!).SequenceEqual([writer.File]));
        }

        Until(() => Read(writer.File).Contains($"Gold = new(\"icons/gold.png\", \"{Coin}\");", StringComparison.Ordinal));
    }

    /// <summary>A shader saved with a value it did not take has a key for it a moment later, and one taken out has none.</summary>
    [Fact]
    public void AShaderSavedAgainHasKeysForWhatItTakesNow()
    {
        string glow = Path.Combine(Shaders, "glow.wgsl");
        File.WriteAllText(glow, Params("speed: f32,"));
        using var writer = new AddressesWriter(_game, Assets, Shaders, "Space.Game");
        Until(() => Read(writer.File).Contains("ShaderParameter<float> Speed", StringComparison.Ordinal));

        File.WriteAllText(glow, Params("@color tint: vec4<f32>,"));
        Until(() => Read(writer.File).Contains("ShaderParameter<global::System.Numerics.Vector4> Tint", StringComparison.Ordinal));
        Assert.DoesNotContain(" Speed ", Read(writer.File), StringComparison.Ordinal);

        static string Params(string members) =>
            $"struct Params {{ {members} }}\n@group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;\n";
    }

    private static void Sidecar(string path, string guid, string? address) =>
        File.WriteAllText(path, address is null
            ? $$"""{ "version": 1, "guid": "{{guid}}" }"""
            : $$"""{ "version": 1, "guid": "{{guid}}", "address": "{{address}}" }""");

    private static string Read(string file)
    {
        try
        {
            return File.ReadAllText(file);
        }
        catch (IOException)
        {
            return string.Empty;
        }
    }

    private static void Until(Func<bool> done)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (!done())
        {
            Assert.True(DateTime.UtcNow < deadline, "never written so");
            Thread.Sleep(20);
        }
    }
}
