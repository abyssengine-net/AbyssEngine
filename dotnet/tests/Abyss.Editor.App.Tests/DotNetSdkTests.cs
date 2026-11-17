namespace Abyss.Editor.App.Tests;

/// <summary>
/// The SDK an editor carrying its own runtime builds a game with (<see cref="DotNetSdk"/>): a test run's host and
/// the installation running the editor first, then the first place with an SDK of the editor's .NET, the path's
/// last, and <c>dotnet</c> for the path where none has one.
/// </summary>
public sealed class DotNetSdkTests : IDisposable
{
    private static readonly string File = OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-sdk-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void TheFirstPlaceWithAnSdkOfTheEditorsDotNet_IsTheOneBuiltWith()
    {
        string none = Installation("none");
        string older = Installation("older", "8.0.404");
        string preview = Installation("preview", "10.0.100-rc.2.25502.107");
        string current = Installation("current", "9.0.100", "10.0.103");
        string missing = Path.Combine(_root, "missing");
        var variables = new Dictionary<string, string?>();

        Assert.Equal(Path.Combine(current, File), DotNetSdk.Find(Variable(variables), missing, [missing, none, older, current, preview], 10));

        // A preview of the editor's .NET is one of it; one of another .NET is not, newer or older.
        Assert.Equal(Path.Combine(preview, File), DotNetSdk.Find(Variable(variables), missing, [older, preview, current], 10));
        string newer = Installation("newer", "11.0.100");
        Assert.Equal(Path.Combine(current, File), DotNetSdk.Find(Variable(variables), missing, [newer, current], 10));
        Assert.Equal("dotnet", DotNetSdk.Find(Variable(variables), missing, [none, older], 10));

        // DOTNET_ROOT's before the usual places, the path's after them.
        variables["DOTNET_ROOT"] = preview;
        Assert.Equal(Path.Combine(preview, File), DotNetSdk.Find(Variable(variables), missing, [current], 10));
        variables["DOTNET_ROOT"] = null;
        variables["PATH"] = string.Join(Path.PathSeparator, none, current);
        Assert.Equal(Path.Combine(current, File), DotNetSdk.Find(Variable(variables), missing, [older], 10));
        Assert.Equal(Path.Combine(older, File), DotNetSdk.Find(Variable(variables), missing, [older], 8));
    }

    [Fact]
    public void ATestRunsHost_ThenTheInstallationRunningTheEditor_ComeFirst()
    {
        string current = Installation("current", "10.0.103");
        string running = Path.Combine(Installation("running"), File);
        string host = Path.Combine(Installation("host"), File);
        var variables = new Dictionary<string, string?> { ["DOTNET_HOST_PATH"] = host };

        // As they are, whatever SDK they have: the one running the editor is the one it was built with.
        Assert.Equal(host, DotNetSdk.Find(Variable(variables), running, [current], 10));
        variables["DOTNET_HOST_PATH"] = Path.Combine(_root, "gone", File);
        Assert.Equal(running, DotNetSdk.Find(Variable(variables), running, [current], 10));
        Assert.Equal(Path.Combine(current, File), DotNetSdk.Find(Variable(variables), Path.Combine(_root, "self-contained", File), [current], 10));
    }

    [Fact]
    public void TheUsualPlaces_AreThePersonsOwnFirst()
    {
        string home = Path.Combine(_root, "home");
        IReadOnlyList<string> usual = DotNetSdk.Usual(name => name switch
        {
            "LOCALAPPDATA" => Path.Combine(home, "Local"),
            "ProgramFiles" => Path.Combine(_root, "Programs"),
            _ => null,
        }, home);

        if (OperatingSystem.IsWindows())
        {
            Assert.Equal([Path.Combine(home, "Local", "Microsoft", "dotnet"), Path.Combine(_root, "Programs", "dotnet")], usual);
        }
        else
        {
            Assert.Equal(Path.Combine(home, ".dotnet"), usual[0]);
            Assert.Contains(OperatingSystem.IsMacOS() ? "/usr/local/share/dotnet" : "/usr/share/dotnet", usual);
        }
    }

    // An installation: its dotnet, and an SDK folder for each version said.
    private string Installation(string name, params string[] sdks)
    {
        string folder = Path.Combine(_root, name);
        Directory.CreateDirectory(folder);
        System.IO.File.WriteAllText(Path.Combine(folder, File), string.Empty);
        foreach (string sdk in sdks)
        {
            Directory.CreateDirectory(Path.Combine(folder, "sdk", sdk));
        }

        return folder;
    }

    private static Func<string, string?> Variable(Dictionary<string, string?> variables) => name => variables.GetValueOrDefault(name);
}
