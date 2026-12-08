using System.ComponentModel;
using System.Diagnostics;

namespace Abyss.Core.Tests;

/// <summary>
/// A web game's page keeping its player's data in IndexedDB (<c>dotnet/build/player-web/page/abyss-web.js</c>), run in
/// Node by <c>Browser/kept-data.mjs</c>: the key of the player's protected preferences kept sealed by a key of the page's
/// own that no one can read, opened as the page loads, left out where it cannot be opened, and kept as it is by a page
/// with no WebCrypto.
/// </summary>
public sealed class BrowserStorageTests
{
    /// <summary>The page keeps a player's protected preferences' key sealed, as <c>kept-data.mjs</c> checks it; where Node is not installed, there is nothing to run it with.</summary>
    [Fact]
    public async Task ThePageKeepsTheProtectedKeySealed()
    {
        string script = Repository("dotnet", "tests", "Abyss.Core.Tests", "Browser", "kept-data.mjs");
        string page = Repository("dotnet", "build", "player-web", "page", "abyss-web.js");
        var start = new ProcessStartInfo("node")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.ArgumentList.Add(script);
        start.ArgumentList.Add(page);

        Process node;
        try
        {
            node = Process.Start(start)!;
        }
        catch (Win32Exception)
        {
            return;
        }

        using (node)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
            Task<string> output = node.StandardOutput.ReadToEndAsync(timeout.Token);
            Task<string> errors = node.StandardError.ReadToEndAsync(timeout.Token);
            await node.WaitForExitAsync(timeout.Token);
            string said = await output;
            Assert.True(node.ExitCode == 0, $"kept-data.mjs failed:\n{said}\n{await errors}");
            Assert.Contains("every check passed", said, StringComparison.Ordinal);
        }
    }

    /// <summary>A path in the repository this test was built from.</summary>
    private static string Repository(params string[] parts)
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "dotnet", "Abyss.slnx")))
            {
                return Path.Combine([folder.FullName, .. parts]);
            }
        }

        throw new InvalidOperationException($"no repository above {AppContext.BaseDirectory}");
    }
}
