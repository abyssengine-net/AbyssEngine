using Abyss.DearImGui.Generator;

string repository = Repository.Find(Environment.CurrentDirectory);
IReadOnlyList<GeneratedFile> files = BindingWriter.Write(repository);

// The generated folder holds only what is written now: a struct cimgui no longer describes goes.
string output = Path.Combine(repository, BindingWriter.OutputFolder);
HashSet<string> written = new(files.Select(file => Path.GetFullPath(Path.Combine(repository, file.Path))), StringComparer.OrdinalIgnoreCase);
if (Directory.Exists(output))
{
    foreach (string stale in Directory.EnumerateFiles(output, "*.g.cs").Where(file => !written.Contains(Path.GetFullPath(file))))
    {
        File.Delete(stale);
    }
}

int changed = 0;
foreach (GeneratedFile file in files)
{
    string path = Path.Combine(repository, file.Path);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    if (!File.Exists(path) || File.ReadAllText(path).ReplaceLineEndings("\n") != file.Text)
    {
        File.WriteAllText(path, file.Text);
        changed++;
    }
}

Console.WriteLine($"{files.Count} files, {changed} changed");
return 0;

/// <summary>Where the repository is.</summary>
internal static class Repository
{
    /// <summary>The repository's root at or above <paramref name="folder"/>: the folder with dotnet/Abyss.slnx in it.</summary>
    public static string Find(string folder)
    {
        for (DirectoryInfo? at = new(folder); at is not null; at = at.Parent)
        {
            if (File.Exists(Path.Combine(at.FullName, "dotnet", "Abyss.slnx")))
            {
                return at.FullName;
            }
        }

        throw new InvalidOperationException($"no repository at or above {folder}");
    }
}
