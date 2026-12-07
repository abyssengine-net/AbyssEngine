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
internal sealed record ComponentRenamePlan(string File, DeclaredComponent Was, DeclaredComponent Now, string? Why)
{
    /// <summary>
    /// Whether what is renamed is a component, which scenes name; false for a type that is not, named
    /// after its file all the same (<see cref="ComponentRenames.Plan"/>), which no scene names.
    /// </summary>
    public bool Component { get; init; } = true;
}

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
/// Only a file named after its component renames it: one declaring exactly one component with the
/// file's old name. A file declaring several renames none and says so, since nothing says which was
/// meant; a file whose one component has another name keeps it, like any other type in it. A
/// component is never given a name another component has or had, which a scene would read as that
/// one (<see cref="Taken"/>). A file declaring no component renames the type named after it, unless
/// that type is partial: another file or the source generator declares it too.
/// </para>
/// <para>
/// What a script names after its type besides - the class holding its system, the system's method
/// and what it calls the component, the plugin (<see cref="CSharpScript"/>) - is renamed with it,
/// where the file declares it under that name; one named otherwise keeps its name.
/// </para>
/// <para>
/// A scene names a component by name, not by a file identity (<see cref="FormerlySerializedAsAttribute"/>),
/// so a component renamed only in code is a different component unless <c>[FormerlySerializedAs]</c>
/// names the old one. Renamed here, the files naming it are rewritten too, so nothing needs saying;
/// the attribute remains for renames made elsewhere.
/// </para>
/// <para>
/// It uses Roslyn's rename, the one Visual Studio and Rider use: every place the name means the
/// struct changes, in every file of the game, and nothing that merely reads the same, such as a
/// string or another type's member. A rename that would break the build, because the new name is
/// already a type's, is not made.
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
    public static IReadOnlyList<DeclaredComponent> Declared(string text) => [.. Marked(text).Select(found => found.Component)];

    /// <summary>
    /// Every component a C# file's text declares, as <see cref="Declared"/> finds them, each with the
    /// line its struct's name is on, from 1: where Edit Script opens it.
    /// </summary>
    /// <param name="text">The file's text.</param>
    public static IReadOnlyList<ScriptComponent> Scripted(string text) =>
        [.. Marked(text).Select(found => new ScriptComponent(found.Component.Type, found.Component.Name, found.Line))];

    /// <summary>The components a text declares, each with the line its struct's name is on, from 1.</summary>
    private static List<(DeclaredComponent Component, int Line)> Marked(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        SyntaxNode root = CSharpSyntaxTree.ParseText(text, Parsing).GetRoot();
        List<(DeclaredComponent, int)> found = [];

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
            int line = declared.Identifier.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            found.Add((new DeclaredComponent(type, NameIn(mark) ?? FullName(declared)), line));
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
            Scripted,
            name => world.ComponentByName(name) is not null);
    }

    /// <summary>
    /// What renaming a C# file from <paramref name="from"/> to <paramref name="to"/> asks of the
    /// component in it, whose text is <paramref name="text"/>, or of the type named after it where it
    /// declares no component: null when it has neither.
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
                return PlainPlan(to, text, was, now);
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
    /// What renaming a C# file that declares no component asks of the type named after it: one that
    /// is not <c>partial</c>, declared outside any other type, renamed with it; null when it has none.
    /// </summary>
    /// <remarks>
    /// A partial type is left alone: another file or the engine's source generator declares it too,
    /// as a UI document's class is, whose name its document says.
    /// </remarks>
    private static ComponentRenamePlan? PlainPlan(string file, string text, string was, string now)
    {
        if (PlainType(CSharpSyntaxTree.ParseText(text, Parsing).GetRoot(), was) is not { } type)
        {
            return null;
        }

        var declared = new DeclaredComponent(was, FullName(type));
        if (!SyntaxFacts.IsValidIdentifier(now) || SyntaxFacts.GetKeywordKind(now) != SyntaxKind.None)
        {
            return new ComponentRenamePlan(file, declared, declared, $"{declared.Name} keeps its name: '{now}' cannot be a type's name") { Component = false };
        }

        return new ComponentRenamePlan(file, declared, new DeclaredComponent(now, declared.Name[..^was.Length] + now), null) { Component = false };
    }

    /// <summary>The type called <paramref name="name"/> that a file declares outside any other type, not partial; null where it has none.</summary>
    private static BaseTypeDeclarationSyntax? PlainType(SyntaxNode root, string name) =>
        root.DescendantNodes(node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
            .OfType<BaseTypeDeclarationSyntax>()
            .FirstOrDefault(type => type.Identifier.ValueText == name && !type.Modifiers.Any(SyntaxKind.PartialKeyword));

    /// <summary>
    /// What a copy of the C# file named <paramref name="was"/> holds when the copy is named
    /// <paramref name="now"/>: the file's component, named after the file, renamed to the copy's name,
    /// or the type named after it where it declares no component, with what the script names after it;
    /// or the file as it was, with the reason, when it declares several, or one with another name.
    /// </summary>
    /// <param name="text">The file's text.</param>
    /// <param name="was">The file's name, without <c>.cs</c>.</param>
    /// <param name="now">The copy's name, without <c>.cs</c>.</param>
    /// <remarks>
    /// <para>
    /// The rename's rule applies (<see cref="Plan"/>): a file declaring one component named after the
    /// file, or a type named after it that is not partial, and what the script names after either. A
    /// copy of any other file that declares a type declares it twice, which the build refuses
    /// until one is renamed, and this says so; so does a copy of a component's file that declares
    /// another type too, whose component is renamed anyway. A file declaring no type needs no note.
    /// </para>
    /// <para>
    /// The rename is in the copy only and bound by the compiler: every name in it that means the struct
    /// (its declaration, constructors, uses, a <c>nameof</c> or <c>cref</c>), and nothing that merely
    /// reads the same, as <see cref="Rename"/> finds them. The rest of the game's code and every scene
    /// still mean the original.
    /// </para>
    /// <para>
    /// The copy is its own component, named as its struct. A name from its <c>[AbyssComponent]</c> is the
    /// original's, and so is each old name a <c>[FormerlySerializedAs]</c> gives, which scenes are read
    /// into (<see cref="FormerlySerializedAsAttribute"/>), so the copy drops them instead of two
    /// components claiming one name; every other byte is as in the file.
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
        BaseTypeDeclarationSyntax? plain = declared is [] ? PlainType(root, was) : null;
        (string file, string copy) = (was + ".cs", now + ".cs");

        string? why = declared switch
        {
            [] when plain is null && (root.DescendantNodes().Any(node => node is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax or GlobalStatementSyntax) || Assembly(root).Any()) =>
                $"{copy} declares what {file} does, which is not a component, so the game will not build until one of them is renamed",
            [] when plain is null => null,
            [_, _, ..] =>
                $"{copy} declares {declared.Count} components, {Joined([.. declared.Select(component => component.Name)])}, as {file} does: only a script declaring one component has it renamed in its copy, so the game will not build until the copy's are renamed",
            [var one] when one.Type != was =>
                $"{copy} declares {one.Name} as {file} does: a component is renamed in its copy only when it is named as its file, so the game will not build until one of them is renamed",
            _ when !SyntaxFacts.IsValidIdentifier(now) || SyntaxFacts.GetKeywordKind(now) != SyntaxKind.None =>
                plain is null
                    ? $"{copy} declares {declared[0].Name} as {file} does: '{now}' cannot be a struct's name, so the game will not build until one of them is renamed"
                    : $"{copy} declares {FullName(plain)} as {file} does: '{now}' cannot be a type's name, so the game will not build until one of them is renamed",
            _ => string.Empty,
        };

        if (why is not { Length: 0 })
        {
            return new ScriptCopy(text, why);
        }

        SemanticModel model = CSharpCompilation.Create("copy", [tree]).GetSemanticModel(tree);
        INamedTypeSymbol symbol = plain is not null
            ? (INamedTypeSymbol)model.GetDeclaredSymbol(plain)!
            : root.DescendantNodes()
                .OfType<StructDeclarationSyntax>()
                .Where(declaration => declaration.Identifier.ValueText == was && Marked(declaration))
                .Select(declaration => model.GetDeclaredSymbol(declaration))
                .OfType<INamedTypeSymbol>()
                .First();

        // The type and what the file names after it (CSharpScript), each with the copy's name.
        Dictionary<ISymbol, string> renames = new(SymbolEqualityComparer.Default) { [symbol] = now };
        INamedTypeSymbol? system = TopSymbol(CSharpScript.SystemOf(was));
        if (system is not null)
        {
            renames[system] = CSharpScript.SystemOf(now);
            if (system.GetMembers(CSharpScript.UpdateOf(was)).OfType<IMethodSymbol>().FirstOrDefault() is { } update)
            {
                renames[update] = CSharpScript.UpdateOf(now);
                (string given, string giving) = (CSharpScript.ParameterOf(was), CSharpScript.ParameterOf(now));
                if (given != giving && update.Parameters.FirstOrDefault(parameter => parameter.Name == given) is { } parameter)
                {
                    renames[parameter] = giving;
                }
            }
        }

        if (TopSymbol(CSharpScript.PluginOf(was)) is { } plugin)
        {
            renames[plugin] = CSharpScript.PluginOf(now);
        }

        SourceText source = SourceText.From(text);
        List<TextSpan> gone = [];

        // What the original component is known by: taken off every part of the struct in the file.
        foreach (TypeDeclarationSyntax part in root.DescendantNodes().OfType<TypeDeclarationSyntax>().Where(part => plain is null && Means(model.GetDeclaredSymbol(part), symbol)))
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
            if (!token.IsKind(SyntaxKind.IdentifierToken) || gone.Any(span => span.Contains(token.Span)))
            {
                continue;
            }

            if (Renamed(token) is { } renamed)
            {
                changes.Add(new TextChange(token.Span, renamed));
            }
            else if (system is not null && token.ValueText == CSharpScript.AddOf(was) && token.Parent is IdentifierNameSyntax name && Adds(name, model, system.Name))
            {
                changes.Add(new TextChange(token.Span, CSharpScript.AddOf(now)));
            }
        }

        string copied = source.WithChanges(changes.OrderBy(change => change.Span.Start)).ToString();

        // Any other type the file declares, its copy declares again; and what it says of the
        // assembly, where the copy says it alike.
        List<string> others = [.. root.DescendantNodes()
            .OfType<MemberDeclarationSyntax>()
            .Where(member => member.Parent is BaseNamespaceDeclarationSyntax or CompilationUnitSyntax
                && !(model.GetDeclaredSymbol(member) is { } own && renames.ContainsKey(Original(own))))
            .Select(member => member switch
            {
                BaseTypeDeclarationSyntax type => type.Identifier.ValueText,
                DelegateDeclarationSyntax called => called.Identifier.ValueText,
                _ => null,
            })
            .OfType<string>()
            .Concat(Assembly(root).Intersect(Assembly(CSharpSyntaxTree.ParseText(copied, Parsing).GetRoot())))
            .Distinct()];

        return new ScriptCopy(
            copied,
            others.Count == 0 ? null : $"{copy} declares {Joined(others)} as {file} does, beside {(plain is null ? "its component" : "its " + now)}, so the game will not build until one of them is renamed");

        // The type the file declares called so, outside any other type, as a symbol.
        INamedTypeSymbol? TopSymbol(string named) =>
            root.DescendantNodes(node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
                .OfType<BaseTypeDeclarationSyntax>()
                .Where(type => type.Identifier.ValueText == named)
                .Select(type => model.GetDeclaredSymbol(type))
                .OfType<INamedTypeSymbol>()
                .FirstOrDefault();

        // What a token called as one of the renamed is called in the copy: where it declares one -
        // a type, a constructor, the method, its parameter - or the compiler binds it to one, which
        // a `new`, a `nameof`, a `cref` and a type argument all are; null where it is none of them.
        string? Renamed(SyntaxToken token)
        {
            ISymbol? meant = token.Parent switch
            {
                BaseTypeDeclarationSyntax part when part.Identifier == token => model.GetDeclaredSymbol(part),
                ConstructorDeclarationSyntax made when made.Identifier == token => model.GetDeclaredSymbol(made)?.ContainingType,
                MethodDeclarationSyntax method when method.Identifier == token => model.GetDeclaredSymbol(method),
                ParameterSyntax parameter when parameter.Identifier == token => model.GetDeclaredSymbol(parameter),
                SimpleNameSyntax name => model.GetSymbolInfo(name) is var info ? info.Symbol ?? info.CandidateSymbols.FirstOrDefault() : null,
                _ => null,
            };

            return meant is not null && Original(meant) is var original && original.Name == token.ValueText && renames.TryGetValue(original, out string? to) ? to : null;
        }
    }

    /// <summary>A type as it is declared, not as a use of it with type arguments; any other symbol as it is.</summary>
    private static ISymbol Original(ISymbol symbol) => symbol is INamedTypeSymbol type ? type.OriginalDefinition : symbol;

    /// <summary>
    /// What a file says of the whole assembly, as a sentence names it - <c>[assembly: AbyssPlugin&lt;OrbitGame&gt;]</c> -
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
    /// Renames a component's struct throughout a game's C#, as <paramref name="plan"/> says, and writes
    /// every file that changed.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It covers every C# file under the game's folder that the .NET SDK builds, except build output
    /// (<c>bin</c>, <c>obj</c>) and hidden folders, bound against the .NET libraries and the game's last
    /// build so names resolve to what they mean.
    /// </para>
    /// <para>
    /// It is not made when it would break the build: the code is compiled before and after, and a rename
    /// that adds errors (as a name another type already has would) is left undone, with the first error
    /// reported. A name that only hides a type the code uses is allowed, and Roslyn writes that type's
    /// namespace out where it is used, so it still means the same. The compilation is not the build, since
    /// the engine's source generator does not run in it, so it has errors of its own: an error counts
    /// against the rename when its line had none before, since a rename changes names, not lines. Counts
    /// are not compared, because one error can hide another: a type declared twice is no longer asked
    /// for the member only the generator would have given it, so the count can stay the same.
    /// </para>
    /// <para>
    /// Each file is written back in the encoding it was read in, identical except for the renamed names:
    /// its byte order mark kept or omitted, and a non-UTF-8 file read and written one byte per character.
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

        INamedTypeSymbol? symbol = renaming is null ? null
            : plan.Component ? await Struct(solution.GetDocument(renaming)!, was, cancel)
            : await TopType(solution.GetDocument(renaming)!, was, cancel);
        if (symbol is null)
        {
            return new ComponentRenamed(plan, [], $"{plan.Was.Name} keeps its name: its {(plan.Component ? "struct" : "type")} was not found in {Path.GetFileName(plan.File)}");
        }

        Solution after = await Renamer.RenameSymbolAsync(solution, symbol, new SymbolRenameOptions(), now, cancel);
        after = await RenameCompanions(after, renaming!, was, now, cancel);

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
    /// <paramref name="was"/> to name it as <paramref name="now"/> is named; see
    /// <see cref="RenameInScenes(string, string, string)"/>.
    /// </summary>
    /// <param name="assets">The game's assets.</param>
    /// <param name="was">The component as it was.</param>
    /// <param name="now">The component as it is now.</param>
    public static ScenesRenamed RenameInScenes(string assets, DeclaredComponent was, DeclaredComponent now)
    {
        ArgumentNullException.ThrowIfNull(was);
        ArgumentNullException.ThrowIfNull(now);
        return RenameInScenes(assets, was.Name, now.Name);
    }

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
        Together(home, assets, folder => RenameInScenes(folder, was, now));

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

    /// <summary>
    /// Rewrites every scene and prefab under <paramref name="assets"/> that names the component
    /// <paramref name="was"/> to name it <paramref name="now"/>, on every entity and in every instance's
    /// overrides.
    /// </summary>
    /// <remarks>
    /// Files are read and written as a scene is saved (<see cref="SceneJson"/>), so a file the editor
    /// wrote changes only in the component's name, keeping its line endings, final line ending and byte
    /// order mark. Where both names are on one entity they are one component, as a load reads them: the
    /// new name's values first, with the old name's filling in the rest.
    /// </remarks>
    /// <param name="assets">The game's assets.</param>
    /// <param name="was">The component's old name.</param>
    /// <param name="now">Its new name.</param>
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
    /// Why a component named <paramref name="was"/> cannot be renamed <paramref name="now"/> in a world,
    /// or null when it can: another component has or had that name.
    /// </summary>
    /// <remarks>
    /// A former name counts, since scenes naming a component by a former name are read into it: one whose
    /// struct says <c>[FormerlySerializedAs(now)]</c>, or one a not-yet-built rename took the name from;
    /// a scene naming <paramref name="now"/> would mean either. The component being renamed may be
    /// <paramref name="was"/> under a rename not yet built, and <paramref name="now"/> may be what the
    /// world still calls it when a file is renamed back before the build: that is the same component,
    /// not a collision.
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
    /// A type's full name, as a game's component is named by its struct's: its namespace, the types it
    /// is in and its own, joined by dots.
    /// </summary>
    private static string FullName(BaseTypeDeclarationSyntax declared) =>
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

    /// <summary>The type called <paramref name="name"/> that a document declares outside any other type, as a symbol; null where it has none.</summary>
    private static async Task<INamedTypeSymbol?> TopType(Document document, string name, CancellationToken cancel)
    {
        SyntaxNode root = (await document.GetSyntaxRootAsync(cancel))!;
        SemanticModel model = (await document.GetSemanticModelAsync(cancel))!;

        return root.DescendantNodes(node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
            .OfType<BaseTypeDeclarationSyntax>()
            .Where(declared => declared.Identifier.ValueText == name)
            .Select(declared => model.GetDeclaredSymbol(declared, cancel))
            .OfType<INamedTypeSymbol>()
            .FirstOrDefault();
    }

    /// <summary>
    /// Renames, after the type the file is named after, what a script names after that type where the
    /// file declares it (<see cref="CSharpScript"/>): the class holding its system, the system's method
    /// and what the method calls the component, each call of what the source generator adds the system
    /// with, and the plugin. One the developer has named otherwise is not found, and keeps its name.
    /// </summary>
    private static async Task<Solution> RenameCompanions(Solution solution, DocumentId file, string was, string now, CancellationToken cancel)
    {
        string system = CSharpScript.SystemOf(now);
        if (await TopType(solution.GetDocument(file)!, CSharpScript.SystemOf(was), cancel) is { } held)
        {
            solution = await Renamer.RenameSymbolAsync(solution, held, new SymbolRenameOptions(), system, cancel);

            // Found again after each rename, as a symbol is its solution's.
            (string given, string giving) = (CSharpScript.ParameterOf(was), CSharpScript.ParameterOf(now));
            if (given != giving && await Update(solution, file, system, was, cancel) is { } before
                && before.Parameters.FirstOrDefault(parameter => parameter.Name == given) is { } parameter)
            {
                solution = await Renamer.RenameSymbolAsync(solution, parameter, new SymbolRenameOptions(), giving, cancel);
            }

            if (await Update(solution, file, system, was, cancel) is { } update)
            {
                solution = await Renamer.RenameSymbolAsync(solution, update, new SymbolRenameOptions(), CSharpScript.UpdateOf(now), cancel);
            }

            solution = await RenameAdds(solution, system, was, now, cancel);
        }

        if (await TopType(solution.GetDocument(file)!, CSharpScript.PluginOf(was), cancel) is { } plugin)
        {
            solution = await Renamer.RenameSymbolAsync(solution, plugin, new SymbolRenameOptions(), CSharpScript.PluginOf(now), cancel);
        }

        return solution;
    }

    /// <summary>The system's method named after the type <paramref name="was"/>, in the class <paramref name="system"/>; null where it has none.</summary>
    private static async Task<IMethodSymbol?> Update(Solution solution, DocumentId file, string system, string was, CancellationToken cancel) =>
        (await TopType(solution.GetDocument(file)!, system, cancel))?.GetMembers(CSharpScript.UpdateOf(was)).OfType<IMethodSymbol>().FirstOrDefault();

    /// <summary>
    /// Renames each call of what the source generator adds the system with - <c>MoverSystem.AddUpdateMover</c> -
    /// to the renamed system's: the generator does not run here, so nothing binds the name for Roslyn to
    /// rename it by. A call on the class <paramref name="system"/>, or one inside it.
    /// </summary>
    private static async Task<Solution> RenameAdds(Solution solution, string system, string was, string now, CancellationToken cancel)
    {
        string add = CSharpScript.AddOf(was);
        foreach (DocumentId id in solution.Projects.SelectMany(project => project.DocumentIds).ToList())
        {
            Document document = solution.GetDocument(id)!;
            SyntaxNode root = (await document.GetSyntaxRootAsync(cancel))!;
            List<IdentifierNameSyntax> named = [.. root.DescendantNodes().OfType<IdentifierNameSyntax>().Where(name => name.Identifier.ValueText == add)];
            if (named.Count == 0)
            {
                continue;
            }

            SemanticModel model = (await document.GetSemanticModelAsync(cancel))!;
            List<TextChange> changes = [.. named.Where(name => Adds(name, model, system)).Select(name => new TextChange(name.Identifier.Span, CSharpScript.AddOf(now)))];
            if (changes.Count > 0)
            {
                solution = solution.WithDocumentText(id, (await document.GetTextAsync(cancel)).WithChanges(changes));
            }
        }

        return solution;
    }

    /// <summary>Whether a name is a call of what the source generator adds a system of the class <paramref name="system"/> with.</summary>
    private static bool Adds(IdentifierNameSyntax name, SemanticModel model, string system) => name.Parent switch
    {
        MemberAccessExpressionSyntax access when access.Name == name => model.GetSymbolInfo(access.Expression).Symbol is INamedTypeSymbol { Name: var held } && held == system,
        _ => name.Ancestors().OfType<BaseTypeDeclarationSyntax>().Any(type => type.Identifier.ValueText == system),
    };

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
