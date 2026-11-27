using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The toolchains the engine is built with are pinned, so a new Rust or .NET release changes no build
/// until the engine moves to it; each editor's <c>requirements.json</c> is written from the pins.
/// </summary>
public sealed partial class ToolchainPinTests
{
    /// <summary>
    /// Rust is one release, never a channel that moves, with the formatter and linter the engine's checks
    /// run; the editor adds a phone's or a browser's target to that toolchain, as its build names it.
    /// </summary>
    [Fact]
    public void TheEnginesRustIsOneRelease()
    {
        string toolchain = File.ReadAllText(Path.Combine(Repository(), "rust", "rust-toolchain.toml"));
        Match channel = Channel().Match(toolchain);
        Assert.True(channel.Success, toolchain);
        Assert.Matches(@"^\d+\.\d+\.\d+$", channel.Groups[1].Value);
        Assert.Contains("\"rustfmt\"", toolchain, StringComparison.Ordinal);
        Assert.Contains("\"clippy\"", toolchain, StringComparison.Ordinal);

        string? built = typeof(EditorBundle).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(said => said.Key == "RustToolchain")?.Value;
        Assert.Equal(channel.Groups[1].Value, built);
    }

    /// <summary>
    /// The .NET SDK is one of the .NET the editor runs on, a newer feature band of it allowed and never a
    /// newer .NET or a preview.
    /// </summary>
    [Fact]
    public void TheEnginesDotNetSdkIsOfItsOwnDotNet()
    {
        using JsonDocument global = JsonDocument.Parse(File.ReadAllText(Path.Combine(Repository(), "global.json")));
        JsonElement sdk = global.RootElement.GetProperty("sdk");

        Version version = Version.Parse(sdk.GetProperty("version").GetString()!);
        Assert.Equal((Environment.Version.Major, Environment.Version.Minor), (version.Major, version.Minor));
        Assert.Equal("latestFeature", sdk.GetProperty("rollForward").GetString());
        Assert.False(sdk.GetProperty("allowPrerelease").GetBoolean());
    }

    [GeneratedRegex(@"channel\s*=\s*""([^""]*)""")]
    private static partial Regex Channel();

    private static string Repository()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "dotnet", "Abyss.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException($"no repository above {AppContext.BaseDirectory}");
    }
}
