using System.Reflection.PortableExecutable;
using System.Text;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Rename;
using Microsoft.CodeAnalysis.Text;

namespace Abyss.Editor.App;

/// <summary>A component a game's C# declares, as its file says: its struct, and what a scene calls it.</summary>
/// <param name="Type">The struct's name.</param>
/// <param name="Name">
/// What a scene calls it: the <see cref="AbyssComponentAttribute.Name"/> its attribute gives it,
/// or the struct's full name, its namespace and the types it is in before its own:
/// <c>Abyss.Orbit.Wobble</c>, as a game's components are named.
/// </param>
internal sealed record DeclaredComponent(string Type, string Name);

/// <summary>
/// What renaming a C# file asks of the component in it: the component as it was and as it is to
/// be, or why it keeps its name.
/// </summary>
/// <param name="File">The file, where it is now.</param>
/// <param name="Was">The component as it is declared.</param>
/// <param name="Now">The component as it is to be.</param>
/// <param name="Why">Why it keeps its name, or null when it is to be renamed.</param>
internal sealed record ComponentRenamePlan(string File, DeclaredComponent Was, DeclaredComponent Now, string? Why);

/// <summary>What renaming a component's struct did, or why it did nothing.</summary>
/// <param name="Plan">What was asked.</param>
/// <param name="Scripts">Each C# file the struct was renamed in: none when nothing was.</param>
/// <param name="Why">Why nothing was renamed, or null.</param>
internal sealed record ComponentRenamed(ComponentRenamePlan Plan, IReadOnlyList<string> Scripts, string? Why);

/// <summary>What rewriting the scenes for a renamed component did.</summary>
/// <param name="Rewritten">Each scene and prefab that names the component as it is now.</param>
/// <param name="Notes">Each one that could not be read or written, and still names it as it was.</param>
internal sealed record ScenesRenamed(IReadOnlyList<string> Rewritten, IReadOnlyList<string> Notes);

/// <summary>
/// A component renamed by renaming its file in the Project panel: its struct throughout the game's
/// C#, and every scene and prefab that names it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Only a file named as its component.</b> A file declaring one component, by the name the
/// file had, renames it. A file declaring two or more renames none of them, and says so, since
/// nothing says which was meant. A file whose one component is named otherwise keeps it, as it
/// would keep any other type in it. Nor is a component given a name another has, or had, which a
/// scene naming it would mean (<see cref="Taken"/>).
/// </para>
/// <para>
/// <b>Why it is needed.</b> A scene names a component by what it is called, not by an identity of
/// its file (see <see cref="FormerlySerializedAsAttribute"/>). So a component
/// renamed in the code alone is another component, and saying the old name with
/// <c>[FormerlySerializedAs]</c> is what keeps its values. Renamed here, the files that name it
/// are rewritten to the new name as well, and nothing has to be said. The attribute stays for a
/// rename made anywhere else.
/// </para>
/// <para>
/// <b>By Roslyn</b>, the C# compiler's own rename, which is Visual Studio's and Rider's: every
/// place the name means the struct changes, in every file of the game, and nothing that only reads
/// the same, such as a string or another type's member. A rename that would stop the game building,
/// because the new name is a type's already, is not made.
/// </para>
/// </remarks>
internal static class ComponentRenames
{
    /// <summary>What the attribute marking a component is called, with and without its suffix.</summary>
    private static readonly HashSet<string> Marks = ["AbyssComponent", "AbyssComponentAttribute"];

    /// <summary>Every component a C# file's text declares, in the order it declares them.</summary>
    /// <remarks>
    /// Read from the text alone, so a file is read as it is on disk, built or not: each struct
    /// marked <c>[AbyssComponent]</c>, however its attribute's name is written, with the name the
    /// attribute gives it. As <see cref="GameAssembly.Components"/> finds them in a build.
    /// </remarks>
    /// <param name="text">The file's text.</param>
    public static IReadOnlyList<DeclaredComponent> Declared(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        SyntaxNode root = CSharpSyntaxTree.ParseText(text, Parsing).GetRoot();
        List<DeclaredComponent> found = [];

        foreach (StructDeclarationSyntax declared in root.DescendantNodes().OfType<StructDeclarationSyntax>())
        {
            AttributeSyntax? mark = declared.AttributeLists
                .SelectMany(list => list.Attributes)
                .FirstOrDefault(attribute => Marks.Contains(LastName(attribute.Name)));

            if (mark is null)
            {
                continue;
            }

            string type = declared.Identifier.ValueText;
            found.Add(new DeclaredComponent(type, NameIn(mark) ?? FullName(declared)));
        }

        return found;
    }

    /// <summary>
    /// What the inspector shows of a game's scripts beyond their text: the assembly
    /// <paramref name="assembly"/> says the game was last built into, the components a text
    /// declares (<see cref="Declared"/>), and whether <paramref name="world"/> has one, which it has
    /// once the build declaring it has loaded.
    /// </summary>
    /// <param name="world">The world the game's components are registered in.</param>
    /// <param name="assembly">The file the game's last build made, by its name alone, or null.</param>
    public static ScriptReading Reading(World world, Func<string?> assembly)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(assembly);

        return new ScriptReading(
            assembly,
            text => [.. Declared(text).Select(component => new ScriptComponent(component.Type, component.Name))],
            name => world.ComponentByName(name) is not null);
    }

    /// <summary>
    /// What renaming a C# file from <paramref name="from"/> to <paramref name="to"/> asks of the
    /// component in it, whose text is <paramref name="text"/>: null when it declares none.
    /// </summary>
    /// <param name="from">Where the file was.</param>
    /// <param name="to">Where it is now.</param>
    /// <param name="text">What it holds.</param>
    /// <param name="taken">
    /// Why the component called the first name cannot be called the second, or null when it can;
    /// see <see cref="Taken"/>.
    /// </param>
    public static ComponentRenamePlan? Plan(string from, string to, string text, Func<string, string, string?> taken)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        ArgumentNullException.ThrowIfNull(taken);

        if (!IsScript(from) || !IsScript(to))
        {
            return null;
        }

        IReadOnlyList<DeclaredComponent> declared = Declared(text);
        string file = Path.GetFileName(to);
        string was = Path.GetFileNameWithoutExtension(from);
        string now = Path.GetFileNameWithoutExtension(to);

        switch (declared)
        {
            case []:
                return null;
            case [_, _, ..]:
                return new ComponentRenamePlan(to, declared[0], declared[0],
                    $"{file} declares {declared.Count} components, {Joined([.. declared.Select(component => component.Name)])}, so none is renamed with it: " +
                    "only a file declaring one component renames it");
        }

        DeclaredComponent component = declared[0];

        if (component.Type != was)
        {
            return new ComponentRenamePlan(to, component, component,
                $"{component.Name}, the component in {file}, keeps its name: a component is renamed with its file only when they are named alike");
        }

        if (!SyntaxFacts.IsValidIdentifier(now) || SyntaxFacts.GetKeywordKind(now) != SyntaxKind.None)
        {
            return new ComponentRenamePlan(to, component, component,
                $"{component.Name} keeps its name: '{now}' cannot be a struct's name");
        }

        // What a scene calls it changes only where it is the struct's own, full, name.
        bool own = component.Name == component.Type || component.Name.EndsWith("." + component.Type, StringComparison.Ordinal);
        var renamed = new DeclaredComponent(now, own ? component.Name[..^component.Type.Length] + now : component.Name);

        if (renamed.Name != component.Name && taken(component.Name, renamed.Name) is { } why)
        {
            return new ComponentRenamePlan(to, component, component, $"{component.Name} keeps its name: {why}");
        }

        return new ComponentRenamePlan(to, component, renamed, null);
    }

    /// <summary>
    /// What a copy of the C# file called <paramref name="was"/> holds when the copy is called
    /// <paramref name="now"/>: the component the file declares, named as the file, renamed to the
    /// copy's name; or what the file held, and why, where it declares none, or more than one, or one
    /// named otherwise.
    /// </summary>
    /// <param name="text">What the file holds.</param>
    /// <param name="was">The file's name, without <c>.cs</c>.</param>
    /// <param name="now">The copy's name, without <c>.cs</c>.</param>
    /// <remarks>
    /// <para>
    /// <b>The rename's rule</b> (see <see cref="Plan"/>): a file declaring one component, named as the
    /// file is. A copy of any other file declaring a type declares it twice, which the build refuses
    /// until one of them is renamed, and says so; and so does a copy of a component's file that
    /// declares another type beside it, whose component is renamed all the same. One declaring no type
    /// at all has nothing to say.
    /// </para>
    /// <para>
    /// <b>In the copy alone, and bound by the compiler</b>: every name in it that means the struct —
    /// where it is declared, its constructors, where it is used, a <c>nameof</c> or a <c>cref</c> — and
    /// nothing that only reads the same, as <see cref="Rename"/> finds them. The rest of the game's
    /// code still means the original, and so does every scene.
    /// </para>
    /// <para>
    /// <b>The copy is a component of its own, called as its struct is.</b> A name its
    /// <c>[AbyssComponent]</c> gave it is the original's, and so is each name a
    /// <c>[FormerlySerializedAs]</c> on the struct says it had, which a scene naming it is read into
    /// (see <see cref="FormerlySerializedAsAttribute"/>): the copy has them taken off, rather than
    /// two components saying they had one name, and every byte else is as the file had it.
    /// </para>
    /// </remarks>
    public static ScriptCopy Copied(string text, string was, string now)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(was);
        ArgumentNullException.ThrowIfNull(now);

        SyntaxTree tree = CSharpSyntaxTree.ParseText(text, Parsing);
        SyntaxNode root = tree.GetRoot();
        IReadOnlyList<DeclaredComponent> declared = Declared(text);
        (string file, string copy) = (was + ".cs", now + ".cs");

        string? why = declared switch
        {
            [] when root.DescendantNodes().Any(node => node is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax or GlobalStatementSyntax) || Assembly(root).Any() =>
                $"{copy} declares what {file} does, which is not a component, so the game will not build until one of them is renamed",
            [] => null,
            [_, _, ..] =>
                $"{copy} declares {declared.Count} components, {Joined([.. declared.Select(component => component.Name)])}, as {file} does: only a script declaring one component has it renamed in its copy, so the game will not build until the copy's are renamed",
            [var one] when one.Type != was =>
                $"{copy} declares {one.Name} as {file} does: a component is renamed in its copy only when it is named as its file, so the game will not build until one of them is renamed",
            _ when !SyntaxFacts.IsValidIdentifier(now) || SyntaxFacts.GetKeywordKind(now) != SyntaxKind.None =>
                $"{copy} declares {declared[0].Name} as {file} does: '{now}' cannot be a struct's name, so the game will not build until one of them is renamed",
            _ => string.Empty,
        };

        if (why is not { Length: 0 })
        {
            return new ScriptCopy(text, why);
        }

        SemanticModel model = CSharpCompilation.Create("copy", [tree]).GetSemanticModel(tree);
        INamedTypeSymbol symbol = root.DescendantNodes()
            .OfType<StructDeclarationSyntax>()
            .Where(declaration => declaration.Identifier.ValueText == was && Marked(declaration))
            .Select(declaration => model.GetDeclaredSymbol(declaration))
            .OfType<INamedTypeSymbol>()
            .First();

        SourceText source = SourceText.From(text);
        List<TextSpan> gone = [];

        // What the original is known by: taken off every part of the struct in the file.
        foreach (TypeDeclarationSyntax part in root.DescendantNodes().OfType<TypeDeclarationSyntax>().Where(part => Means(model.GetDeclaredSymbol(part), symbol)))
        {
            foreach (AttributeListSyntax list in part.AttributeLists)
            {
                if (list.Attributes.All(Formerly))
                {
                    gone.Add(Alone(source, list.Span));
                    continue;
                }

                gone.AddRange(Without(list.Attributes, Formerly));

                foreach (AttributeSyntax mark in list.Attributes.Where(attribute => Marks.Contains(LastName(attribute.Name))))
                {
                    if (mark.ArgumentList is not { } arguments)
                    {
                        continue;
                    }

                    gone.AddRange(arguments.Arguments.All(Names) ? [arguments.Span] : Without(arguments.Arguments, Names));
                }
            }
        }

        List<TextChange> changes = [.. gone.Select(span => new TextChange(span, string.Empty))];

        foreach (SyntaxToken token in root.DescendantTokens(descendIntoTrivia: true))
        {
            if (token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == was && !gone.Any(span => span.Contains(token.Span)) && Named(token))
            {
                changes.Add(new TextChange(token.Span, now));
            }
        }

        // Any other type the file declares, its copy declares again.
        List<string> others = [.. root.DescendantNodes()
            .OfType<MemberDeclarationSyntax>()
            .Where(declared => declared.Parent is BaseNamespaceDeclarationSyntax or CompilationUnitSyntax
                && !(declared is TypeDeclarationSyntax part && Means(model.GetDeclaredSymbol(part), symbol)))
            .Select(declared => declared switch
            {
                BaseTypeDeclarationSyntax type => type.Identifier.ValueText,
                DelegateDeclarationSyntax called => called.Identifier.ValueText,
                _ => null,
            })
            .OfType<string>()
            .Concat(Assembly(root))
            .Distinct()];

        return new ScriptCopy(
            source.WithChanges(changes.OrderBy(change => change.Span.Start)).ToString(),
            others.Count == 0 ? null : $"{copy} declares {Joined(others)} as {file} does, beside its component, so the game will not build until one of them is renamed");

        // Whether a token called what the struct is means the struct: its name where it is declared, a
        // constructor's, or a name the compiler binds to it — which a `new`, a `nameof` and a `cref`
        // all are.
        bool Named(SyntaxToken token) => token.Parent switch
        {
            TypeDeclarationSyntax part when part.Identifier == token => Means(model.GetDeclaredSymbol(part), symbol),
            ConstructorDeclarationSyntax made => Means(model.GetDeclaredSymbol(made)?.ContainingType, symbol),
            SimpleNameSyntax name => model.GetSymbolInfo(name) is var info
                && (info.Symbol is { } one ? [one] : info.CandidateSymbols).Any(found => Means(found, symbol)),
            _ => false,
        };
    }

    /// <summary>
    /// What a file says of the whole assembly, as a sentence names it — <c>[assembly: AbyssPlugin&lt;OrbitGame&gt;]</c> —
    /// which a copy of it says again.
    /// </summary>
    private static IEnumerable<string> Assembly(SyntaxNode root) =>
        root is CompilationUnitSyntax unit
            ? unit.AttributeLists.SelectMany(list => list.Attributes.Select(attribute => $"[{list.Target?.Identifier.ValueText ?? "assembly"}: {attribute.Name}]"))
            : [];

    /// <summary>Whether a symbol is the struct, or a use of it with type arguments.</summary>
    private static bool Means(ISymbol? found, INamedTypeSymbol symbol) =>
        found is INamedTypeSymbol type && SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, symbol);

    /// <summary>Whether an attribute is <c>[FormerlySerializedAs]</c>, however its name is written.</summary>
    private static bool Formerly(AttributeSyntax attribute) => LastName(attribute.Name) is "FormerlySerializedAs" or "FormerlySerializedAsAttribute";

    /// <summary>Whether an attribute's argument is its <c>Name</c>.</summary>
    private static bool Names(AttributeArgumentSyntax argument) => argument.NameEquals?.Name.Identifier.ValueText == "Name";

    /// <summary>Whether a struct is marked as a component.</summary>
    private static bool Marked(StructDeclarationSyntax declaration) =>
        declaration.AttributeLists.SelectMany(list => list.Attributes).Any(attribute => Marks.Contains(LastName(attribute.Name)));

    /// <summary>What to take out to take out <paramref name="span"/>: the whole line, where nothing else is on it.</summary>
    private static TextSpan Alone(SourceText source, TextSpan span)
    {
        TextLine line = source.Lines.GetLineFromPosition(span.Start);
        bool alone = span.End <= line.End
            && string.IsNullOrWhiteSpace(source.ToString(TextSpan.FromBounds(line.Start, span.Start)))
            && string.IsNullOrWhiteSpace(source.ToString(TextSpan.FromBounds(span.End, line.End)));

        return alone ? line.SpanIncludingLineBreak : span;
    }

    /// <summary>
    /// What to take out of a list, not all of which goes, to take out what <paramref name="goes"/>:
    /// each run of it, with the commas after it, or before it for a run at the end.
    /// </summary>
    private static IEnumerable<TextSpan> Without<T>(SeparatedSyntaxList<T> list, Func<T, bool> goes)
        where T : SyntaxNode
    {
        for (int at = 0; at < list.Count; at++)
        {
            if (!goes(list[at]))
            {
                continue;
            }

            int last = at;
            while (last + 1 < list.Count && goes(list[last + 1]))
            {
                last++;
            }

            yield return last + 1 < list.Count
                ? TextSpan.FromBounds(list[at].SpanStart, list[last + 1].SpanStart)
                : TextSpan.FromBounds(list[at - 1].Span.End, list[last].Span.End);

            at = last;
        }
    }

    /// <summary>
    /// Renames a component's struct throughout a game's C#, as <paramref name="plan"/> says, and
    /// writes every file that changed.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every C# file under the game's folder, as the .NET SDK builds them, except what its builds
    /// write, in <c>bin</c> and <c>obj</c>, and hidden folders. Bound against the .NET libraries
    /// and what the game's last build put beside it, so that the name is known for what it means.
    /// </para>
    /// <para>
    /// <b>Not made where it would stop the game building</b>: the game's code is compiled before
    /// the rename and after it, and a rename that brings errors the code did not have, as a name
    /// another type has already would, is left undone, and the first of them said. A name that only
    /// hides a type the code uses is given, and Roslyn writes that type's namespace out where it is
    /// used, so it goes on meaning what it meant. The compilation is not the build, since the
    /// engine's source generator does not run in it, so it has errors of its own. An error is the
    /// rename's when no error was on its line before, since a rename changes names and not lines.
    /// Not how many there are, because an error can hide another: a type declared twice is no
    /// longer asked for the member only the generator would have given it, so the count of a rename
    /// to another type's name can stay the same.
    /// </para>
    /// <para>
    /// A file is written back in the encoding it was read in, byte for byte but for the renamed
    /// names: its byte order mark kept or left out, and a file that is not UTF-8 read and written a
    /// byte a character.
    /// </para>
    /// </remarks>
    /// <param name="folder">The game's folder.</param>
    /// <param name="plan">What to rename; one that says why not is returned as it is.</param>
    /// <param name="references">The assemblies the game's code is bound against; see <see cref="References"/>.</param>
    /// <param name="cancel">Stops it before anything is written.</param>
    public static async Task<ComponentRenamed> Rename(
        string folder,
        ComponentRenamePlan plan,
        IReadOnlyList<string> references,
        CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(references);

        if (plan.Why is not null)
        {
            return new ComponentRenamed(plan, [], plan.Why);
        }

        string was = plan.Was.Type;
        string now = plan.Now.Type;

        // The game's C# and each package's, a project each, as the build has them: a package's
        // referencing the packages it needs, and the game's every package. A package's assembly the
        // game's build put beside it is the same assembly as its project, which Roslyn reads instead.
        IReadOnlyList<InstalledPackage> packages = GamePackages.In(folder);
        MetadataReference[] shared = [.. references.Select(path => MetadataReference.CreateFromFile(path))];

        using var workspace = new AdhocWorkspace();
        Solution solution = workspace.CurrentSolution;
        Dictionary<string, ProjectId> projects = new(StringComparer.Ordinal);
        foreach (InstalledPackage package in packages)
        {
            projects[package.Manifest.Id] = ProjectId.CreateNewId();
            solution = solution.AddProject(Project(projects[package.Manifest.Id], package.Manifest.Namespace, shared));
        }

        ProjectId game = ProjectId.CreateNewId();
        solution = solution.AddProject(Project(game, "game", shared));
        foreach (InstalledPackage package in packages)
        {
            solution = solution.AddProjectReference(game, new ProjectReference(projects[package.Manifest.Id]));
            foreach (string needed in package.Manifest.Dependencies.Keys.Where(projects.ContainsKey))
            {
                solution = solution.AddProjectReference(projects[package.Manifest.Id], new ProjectReference(projects[needed]));
            }
        }

        Dictionary<DocumentId, (string Path, Encoding Encoding)> files = [];
        DocumentId? renaming = null;

        IEnumerable<(ProjectId Project, string Path)> sources = Sources(folder).Select(path => (game, path))
            .Concat(packages.SelectMany(package => PackageSources(package.Folder).Select(path => (projects[package.Manifest.Id], path))));
        foreach ((ProjectId project, string path) in sources)
        {
            (string text, Encoding encoding) = Read(path);
            DocumentId id = DocumentId.CreateNewId(project);
            solution = solution.AddDocument(id, Path.GetFileName(path), SourceText.From(text, encoding), filePath: path);
            files[id] = (path, encoding);

            if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(plan.File), StringComparison.OrdinalIgnoreCase))
            {
                renaming = id;
            }
        }

        if (renaming is null || await Struct(solution.GetDocument(renaming)!, was, cancel) is not { } symbol)
        {
            return new ComponentRenamed(plan, [], $"{plan.Was.Name} keeps its name: its struct was not found in {Path.GetFileName(plan.File)}");
        }

        Solution after = await Renamer.RenameSymbolAsync(solution, symbol, new SymbolRenameOptions(), now, cancel);

        HashSet<(string?, int)> had = [.. (await ErrorsIn(solution, cancel)).Select(Where)];

        if ((await ErrorsIn(after, cancel)).FirstOrDefault(error => !had.Contains(Where(error))) is { } first)
        {
            return new ComponentRenamed(plan, [],
                $"{plan.Was.Name} keeps its name: calling it {now} would stop {Path.GetFileName(folder)} building: {first.GetMessage(System.Globalization.CultureInfo.InvariantCulture)}");
        }

        List<(string Path, string Text, Encoding Encoding)> changed = [];
        foreach (DocumentId id in after.GetChanges(solution).GetProjectChanges().SelectMany(change => change.GetChangedDocuments()))
        {
            SourceText text = await after.GetDocument(id)!.GetTextAsync(cancel);
            changed.Add((files[id].Path, text.ToString(), files[id].Encoding));
        }

        cancel.ThrowIfCancellationRequested();

        foreach ((string path, string text, Encoding encoding) in changed.OrderBy(file => file.Path, StringComparer.OrdinalIgnoreCase))
        {
            File.WriteAllText(path, text, encoding);
        }

        return new ComponentRenamed(plan, [.. changed.Select(file => file.Path).Order(StringComparer.OrdinalIgnoreCase)], null);
    }

    /// <summary>
    /// Rewrites every scene and prefab under <paramref name="assets"/> that names the component
    /// <paramref name="was"/> to name it as <paramref name="now"/> is named: by its name, and where
    /// its name is its struct's full name, by its struct's name alone, as a scene not saved since a
    /// game's components were named in full calls it. See
    /// <see cref="RenameInScenes(string, string, string)"/>.
    /// </summary>
    /// <param name="assets">The game's assets.</param>
    /// <param name="was">The component as it was.</param>
    /// <param name="now">The component as it is now.</param>
    public static ScenesRenamed RenameInScenes(string assets, DeclaredComponent was, DeclaredComponent now) =>
        RenameInScenesOf(assets, was, now);

    /// <summary>
    /// Rewrites the scenes and prefabs of a game and of every package it has to name a renamed
    /// component as it is named now (<see cref="RenameInScenes(string, DeclaredComponent, DeclaredComponent)"/>):
    /// a package's scene may name a game's component no more than its code may, but the game's may
    /// name a package's, and a package's its own.
    /// </summary>
    /// <param name="home">The game's folder, its packages in its <c>packages</c>.</param>
    /// <param name="assets">The game's assets.</param>
    /// <param name="was">The component as it was.</param>
    /// <param name="now">The component as it is now.</param>
    public static ScenesRenamed RenameInScenes(string home, string assets, DeclaredComponent was, DeclaredComponent now) =>
        Together(home, assets, folder => RenameInScenesOf(folder, was, now));

    /// <summary>
    /// Rewrites the scenes and prefabs of a game and of every package it has that name a component
    /// <paramref name="was"/> to name it <paramref name="now"/>; see
    /// <see cref="RenameInScenes(string, string, string)"/>.
    /// </summary>
    /// <param name="home">The game's folder, its packages in its <c>packages</c>.</param>
    /// <param name="assets">The game's assets.</param>
    /// <param name="was">What the component was called.</param>
    /// <param name="now">What it is called now.</param>
    public static ScenesRenamed RenameInScenes(string home, string assets, string was, string now) =>
        Together(home, assets, folder => RenameInScenes(folder, was, now));

    /// <summary>The scenes of the game's assets and of each package's rewritten, together.</summary>
    private static ScenesRenamed Together(string home, string assets, Func<string, ScenesRenamed> rename)
    {
        ArgumentNullException.ThrowIfNull(home);

        List<string> rewritten = [];
        List<string> notes = [];
        foreach (string folder in (string[])[assets, .. GamePackages.In(home).Select(package => Path.Combine(package.Folder, "assets"))])
        {
            ScenesRenamed done = rename(folder);
            rewritten.AddRange(done.Rewritten);
            notes.AddRange(done.Notes);
        }

        return new ScenesRenamed(rewritten, notes);
    }

    /// <summary>One asset folder's scenes rewritten; see <see cref="RenameInScenes(string, DeclaredComponent, DeclaredComponent)"/>.</summary>
    private static ScenesRenamed RenameInScenesOf(string assets, DeclaredComponent was, DeclaredComponent now)
    {
        ArgumentNullException.ThrowIfNull(was);
        ArgumentNullException.ThrowIfNull(now);

        ScenesRenamed named = RenameInScenes(assets, was.Name, now.Name);
        if (!was.Name.EndsWith("." + was.Type, StringComparison.Ordinal))
        {
            return named;
        }

        ScenesRenamed older = RenameInScenes(assets, was.Type, now.Name);
        return new ScenesRenamed(
            [.. named.Rewritten.Union(older.Rewritten, StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)],
            [.. named.Notes, .. older.Notes]);
    }

    /// <summary>
    /// Rewrites every scene and prefab under <paramref name="assets"/> that names the component
    /// <paramref name="was"/> to name it <paramref name="now"/>, on every entity and in every
    /// instance's overrides.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Read and written as a scene is saved (<see cref="SceneJson"/>), so a file the editor wrote
    /// changes in the component's name and nothing else, its line ends, last line end and byte
    /// order mark kept as they were. One written at an older version is written at this one, as
    /// saving it would.
    /// </para>
    /// <para>
    /// <b>Where both names are on one entity</b>, they are one component, as a load reads them: what
    /// the new name holds first, and what the old one holds filling in the rest.
    /// </para>
    /// </remarks>
    /// <param name="assets">The game's assets.</param>
    /// <param name="was">What the component was called.</param>
    /// <param name="now">What it is called now.</param>
    public static ScenesRenamed RenameInScenes(string assets, string was, string now)
    {
        ArgumentNullException.ThrowIfNull(assets);
        ArgumentException.ThrowIfNullOrEmpty(was);
        ArgumentException.ThrowIfNullOrEmpty(now);

        List<string> rewritten = [];
        List<string> notes = [];

        if (!Directory.Exists(assets))
        {
            return new ScenesRenamed(rewritten, notes);
        }

        foreach (string path in Directory.EnumerateFiles(assets, "*", SearchOption.AllDirectories)
            .Where(path => IsSceneFile(path) && !Hidden(assets, path))
            .Order(StringComparer.OrdinalIgnoreCase))
        {
            string name = Path.GetRelativePath(assets, path).Replace('\\', '/');

            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                bool bom = bytes is [0xEF, 0xBB, 0xBF, ..];
                string text = Encoding.UTF8.GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));

                // Most scenes do not name it, and are not read any further.
                if (!text.Contains($"\"{was}\"", StringComparison.Ordinal))
                {
                    continue;
                }

                SceneDocument document = SceneJson.Parse(text);
                bool changed = false;

                foreach (SceneEntity entity in document.Entities)
                {
                    changed |= Rename(entity.Components, was, now) | RenameInside(entity.Overrides, was, now);
                }

                if (changed)
                {
                    // In the file's own line ends, with the last one if it had one, and its byte
                    // order mark if it had one: a scene lives in a repository, where a file that
                    // changes past its component's name is a change somebody has to read.
                    string newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
                    string written = SceneJson.ToJson(document).ReplaceLineEndings(newline);
                    File.WriteAllText(path, text.EndsWith('\n') ? written + newline : written, new UTF8Encoding(bom));
                    rewritten.Add(name);
                }
            }
            catch (Exception error) when (error is SceneFormatException or IOException or UnauthorizedAccessException)
            {
                notes.Add($"{name} still names {was}, since it could not be rewritten: {error.Message}");
            }
        }

        return new ScenesRenamed(rewritten, notes);
    }

    /// <summary>
    /// The assemblies a game's code is bound against: the .NET libraries the editor runs on, and
    /// the managed assemblies its last build put beside it, but for its own.
    /// </summary>
    /// <param name="built">The game's assembly, as its last build wrote it; null with none, and then the engine's is the editor's.</param>
    public static IReadOnlyList<string> References(string? built)
    {
        string runtime = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        Dictionary<string, string> found = new(StringComparer.OrdinalIgnoreCase);

        foreach (string path in (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Where(path => string.Equals(Path.GetDirectoryName(path), runtime, StringComparison.OrdinalIgnoreCase)))
        {
            found[Path.GetFileName(path)] = path;
        }

        if (built is not null && Path.GetDirectoryName(built) is { } output && Directory.Exists(output))
        {
            foreach (string path in Directory.EnumerateFiles(output, "*.dll"))
            {
                if (!string.Equals(Path.GetFileName(path), Path.GetFileName(built), StringComparison.OrdinalIgnoreCase) && IsManaged(path))
                {
                    found[Path.GetFileName(path)] = path;
                }
            }
        }

        found.TryAdd(Path.GetFileName(typeof(World).Assembly.Location), typeof(World).Assembly.Location);
        return [.. found.Values.Order(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// Why a component called <paramref name="was"/> cannot be called <paramref name="now"/> in a
    /// world, or null when it can: another component is called that, or was.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Or was</b>, because a scene naming a component by a name it had is read into it: one
    /// whose struct says <c>[FormerlySerializedAs(now)]</c>, or one a rename not yet built took the
    /// name from. A scene naming <paramref name="now"/> would mean either.
    /// </para>
    /// <para>
    /// The component being renamed may be called <paramref name="was"/> under a rename not yet
    /// built, and <paramref name="now"/> may be what the world still calls it, when a file is renamed
    /// back before the build: that is the same component, and no collision.
    /// </para>
    /// </remarks>
    public static string? Taken(World world, string was, string now)
    {
        ArgumentNullException.ThrowIfNull(world);

        ComponentId? self = world.ComponentByName(was) ?? (world.ComponentsFormerlyNamed(was) is [var one] ? one : null);

        if (world.ComponentByName(now) is { } there && there != self)
        {
            return $"a component is called {now} already";
        }

        return world.ComponentsFormerlyNamed(now).Any(other => other != self)
            ? $"a scene naming {now} means another component"
            : null;
    }

    /// <summary>
    /// Adds a rename to those not yet built, as one from the first name to the last where it
    /// renames one of them again, and as none where that is back to where it started.
    /// </summary>
    /// <param name="pending">The renames since the game's scripts last loaded, by old name and new.</param>
    /// <param name="was">What the component was called.</param>
    /// <param name="now">What it is called now.</param>
    public static void Chain(List<(string Was, string Now)> pending, string was, string now)
    {
        ArgumentNullException.ThrowIfNull(pending);

        List<(string Was, string Now)> through = [.. pending.Where(pair => pair.Now == was).Select(pair => (pair.Was, now))];
        pending.RemoveAll(pair => pair.Now == was);
        pending.AddRange(through.Where(pair => pair.Was != pair.Now));
        pending.Add((was, now));
    }

    /// <summary>Files, as a rename says them: by name, or how many there are past three.</summary>
    public static string Listed(IReadOnlyList<string> names) => names.Count <= 3 ? Joined(names) : $"{names.Count} files";

    /// <summary>Names, as a sentence says them: <c>A</c>, <c>A and B</c>, <c>A, B and C</c>.</summary>
    public static string Joined(IReadOnlyList<string> names) => names switch
    {
        [] => "nothing",
        [var one] => one,
        _ => $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}",
    };

    /// <summary>Whether a file is a scene or a prefab, which hold the same document and name components alike.</summary>
    private static bool IsSceneFile(string path) =>
        path.EndsWith(SceneFile.SceneExtension, StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(SceneFile.PrefabExtension, StringComparison.OrdinalIgnoreCase);

    /// <summary>How the game's C# is read: whatever the SDK's newest C# accepts.</summary>
    private static readonly CSharpParseOptions Parsing = new(LanguageVersion.Preview);

    private static bool IsScript(string path) => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase);

    /// <summary>The last name of an attribute's, however much of its namespace is written.</summary>
    private static string LastName(NameSyntax name) => name switch
    {
        QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        _ => name.ToString(),
    };

    /// <summary>
    /// A struct's full name, as a game's component is named by it: its namespace, the types it is in
    /// and its own, joined by dots.
    /// </summary>
    private static string FullName(StructDeclarationSyntax declared) =>
        string.Join(".", declared.Ancestors().Reverse()
            .Select(node => node switch
            {
                BaseNamespaceDeclarationSyntax space => space.Name.ToString(),
                BaseTypeDeclarationSyntax type => type.Identifier.ValueText,
                _ => null,
            })
            .OfType<string>()
            .Append(declared.Identifier.ValueText));

    /// <summary>The name <c>[AbyssComponent(Name = "...")]</c> gives, or null for none.</summary>
    private static string? NameIn(AttributeSyntax mark) =>
        mark.ArgumentList?.Arguments
            .Where(argument => argument.NameEquals?.Name.Identifier.ValueText == nameof(AbyssComponentAttribute.Name))
            .Select(argument => argument.Expression)
            .OfType<LiteralExpressionSyntax>()
            .Where(literal => literal.IsKind(SyntaxKind.StringLiteralExpression))
            .Select(literal => literal.Token.ValueText)
            .FirstOrDefault(name => name.Length > 0);

    /// <summary>
    /// Every C# file the SDK builds for a game, but for what its builds write, hidden folders, and its
    /// packages', which are their own projects', referenced by the game's as assemblies.
    /// </summary>
    private static IEnumerable<string> Sources(string folder) =>
        Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(path => !Hidden(folder, path) && !Built(folder, path))
            .Order(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether a path is under <c>bin</c> or <c>obj</c> of the folder, which a build writes, or <c>packages</c>.</summary>
    private static bool Built(string folder, string path)
    {
        string first = Path.GetRelativePath(folder, path).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];
        return first.Equals("bin", StringComparison.OrdinalIgnoreCase) || first.Equals("obj", StringComparison.OrdinalIgnoreCase)
            || first.Equals(GamePackages.FolderName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether a path is in a folder whose name starts with a dot, as <c>.git</c> and <c>.vs</c> do.</summary>
    private static bool Hidden(string folder, string path) =>
        Path.GetRelativePath(folder, path)
            .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .SkipLast(1)
            .Any(part => part.StartsWith('.'));

    /// <summary>A file's text, and the encoding to write it back in.</summary>
    private static (string Text, Encoding Encoding) Read(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);

        if (bytes is [0xEF, 0xBB, 0xBF, ..])
        {
            var bom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
            return (bom.GetString(bytes, 3, bytes.Length - 3), bom);
        }

        if (bytes is [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..])
        {
            var wide = new UnicodeEncoding(bigEndian: bytes[0] == 0xFE, byteOrderMark: true);
            return (wide.GetString(bytes, 2, bytes.Length - 2), wide);
        }

        try
        {
            var plain = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
            return (plain.GetString(bytes), plain);
        }
        catch (DecoderFallbackException)
        {
            // An eight-bit code page, which a byte a character carries through unchanged.
            return (Encoding.Latin1.GetString(bytes), Encoding.Latin1);
        }
    }

    /// <summary>The struct called <paramref name="name"/> marked as a component in a document, as a symbol.</summary>
    private static async Task<INamedTypeSymbol?> Struct(Document document, string name, CancellationToken cancel)
    {
        SyntaxNode root = (await document.GetSyntaxRootAsync(cancel))!;
        SemanticModel model = (await document.GetSemanticModelAsync(cancel))!;

        return root.DescendantNodes()
            .OfType<StructDeclarationSyntax>()
            .Where(declared => declared.Identifier.ValueText == name
                && declared.AttributeLists.SelectMany(list => list.Attributes).Any(attribute => Marks.Contains(LastName(attribute.Name))))
            .Select(declared => model.GetDeclaredSymbol(declared, cancel))
            .FirstOrDefault(symbol => symbol is not null);
    }

    /// <summary>A compilation's errors.</summary>
    private static IEnumerable<Diagnostic> Errors(Compilation compilation) =>
        compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

    /// <summary>Every error of every project of a solution: the game's and its packages'.</summary>
    private static async Task<List<Diagnostic>> ErrorsIn(Solution solution, CancellationToken cancel)
    {
        List<Diagnostic> errors = [];
        foreach (Project project in solution.Projects)
        {
            errors.AddRange(Errors((await project.GetCompilationAsync(cancel))!));
        }

        return errors;
    }

    /// <summary>A project of the rename's: the game's or a package's, compiled as their builds compile them.</summary>
    private static ProjectInfo Project(ProjectId id, string name, IEnumerable<MetadataReference> references) => ProjectInfo.Create(
        id,
        VersionStamp.Create(),
        name,
        name,
        LanguageNames.CSharp,
        compilationOptions: new CSharpCompilationOptions(
            OutputKind.DynamicallyLinkedLibrary,
            allowUnsafe: true,
            nullableContextOptions: NullableContextOptions.Enable),
        parseOptions: Parsing,
        metadataReferences: references);

    /// <summary>A package's C#: what is under its <c>scripts</c>, as the project the engine writes for it compiles, but hidden folders.</summary>
    private static IEnumerable<string> PackageSources(string package)
    {
        string scripts = Path.Combine(package, GameProject.ScriptsFolder);
        return Directory.Exists(scripts)
            ? Directory.EnumerateFiles(scripts, "*.cs", SearchOption.AllDirectories).Where(path => !Hidden(scripts, path)).Order(StringComparer.OrdinalIgnoreCase)
            : [];
    }

    /// <summary>Where an error is, across a rename: its file and its line, since a rename changes names and not lines.</summary>
    private static (string?, int) Where(Diagnostic error) =>
        (error.Location.SourceTree?.FilePath, error.Location.GetLineSpan().StartLinePosition.Line);

    /// <summary>Whether a file is a managed assembly, which the compiler can read, rather than a native library.</summary>
    private static bool IsManaged(string path)
    {
        try
        {
            using FileStream file = File.OpenRead(path);
            using var reader = new PEReader(file);
            return reader.HasMetadata;
        }
        catch (Exception error) when (error is BadImageFormatException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Renames the component <paramref name="was"/> to <paramref name="now"/> in what an instance
    /// changed and added below its root, an instance added inside it included.
    /// </summary>
    /// <returns>Whether any of them named <paramref name="was"/>.</returns>
    private static bool RenameInside(List<SceneOverride> overrides, string was, string now)
    {
        bool changed = false;

        foreach (SceneOverride over in overrides)
        {
            changed |= Rename(over.Components, was, now) | RenameInside(over.Overrides, was, now);
        }

        return changed;
    }

    /// <summary>
    /// Renames one list's component <paramref name="was"/> to <paramref name="now"/>, merging it
    /// into one by the new name already there.
    /// </summary>
    /// <remarks>
    /// Put where its new name goes among the rest, in name order, as a scene is saved, so a file
    /// saved afterwards does not move it again.
    /// </remarks>
    /// <returns>Whether it named <paramref name="was"/>.</returns>
    private static bool Rename(List<SceneComponent> components, string was, string now)
    {
        int old = components.FindIndex(component => component.Name == was);
        if (old < 0)
        {
            return false;
        }

        SceneComponent renaming = components[old];
        components.RemoveAt(old);

        if (components.Find(component => component.Name == now) is { } kept)
        {
            HashSet<string> named = [.. kept.Fields.Select(field => field.Name)];
            kept.Fields.AddRange(renaming.Fields.Where(field => !named.Contains(field.Name)));
            return true;
        }

        int at = components.FindIndex(component => string.CompareOrdinal(component.Name, now) > 0);
        components.Insert(at < 0 ? components.Count : at, new SceneComponent { Name = now, Fields = renaming.Fields });
        return true;
    }
}
