using Abyss.DearImGui.Generator;

namespace Abyss.DearImGui.Tests;

/// <summary>The binding in the repository is what its generator writes from the description of the library in the repository.</summary>
public sealed class GeneratedBindingTests
{
    /// <summary>
    /// Every file the generator writes is as it is in the repository, and the binding's generated
    /// folder has no other: a description updated without the binding written again, or a written
    /// file edited by hand, fails here.
    /// </summary>
    [Fact]
    public void TheBindingIsWhatTheGeneratorWrites()
    {
        string repository = Repository.Find(AppContext.BaseDirectory);
        IReadOnlyList<GeneratedFile> files = BindingWriter.Write(repository);

        List<string> differ = [];
        foreach (GeneratedFile file in files)
        {
            string path = Path.Combine(repository, file.Path);
            if (!File.Exists(path) || File.ReadAllText(path).ReplaceLineEndings("\n") != file.Text)
            {
                differ.Add(file.Path);
            }
        }

        HashSet<string> written = new(files.Select(file => file.Path), StringComparer.OrdinalIgnoreCase);
        string generated = Path.Combine(repository, BindingWriter.OutputFolder);
        differ.AddRange(Directory.EnumerateFiles(generated, "*.g.cs")
            .Select(file => Path.GetRelativePath(repository, file).Replace('\\', '/'))
            .Where(file => !written.Contains(file)));

        Assert.True(differ.Count == 0, $"run `dotnet run --project dotnet/tools/Abyss.DearImGui.Generator`, as these differ from what it writes: {string.Join(", ", differ)}");
    }
}
