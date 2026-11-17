using System.ComponentModel;
using System.Text;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Abyss.ApiReference.Tests;

/// <summary>A page of the Scripting API: a public type's, by its file's name under <c>docs/api</c>.</summary>
/// <param name="Page">Its file's name without <c>.md</c>: <c>abyss.core.world</c>.</param>
/// <param name="Title">Its name as code writes it: <c>World</c>, <c>Res&lt;T&gt;</c>, <c>World.Inner</c>.</param>
/// <param name="Namespace">Its namespace, which groups it in the tree.</param>
/// <param name="Kind">What it is: Class, Struct, Interface, Enum, Delegate, Record or Record struct.</param>
/// <param name="Summary">Its summary's first sentence, as plain text, for the namespace's list.</param>
/// <param name="Markdown">The page.</param>
internal sealed record ApiPage(string Page, string Title, string Namespace, string Kind, string Summary, string Markdown);

/// <summary>
/// The Scripting API reference, made from the code: each public type of the engine's assemblies and
/// the official packages' as a page of the manual, its declaration, its doc comment and each public
/// member's, every <c>cref</c> a link to the page and anchor of what it names.
/// </summary>
/// <remarks>
/// The anchors are made as the website makes a heading's — <see cref="Slug"/>, a second of one anchor
/// numbered, every <c>##</c> and <c>###</c> heading of the page counted in order — so a link to
/// <c>abyss.core.world.md#spawn-1</c> lands on the second <c>Spawn</c>.
/// </remarks>
internal static class ApiReference
{
    private static readonly SymbolDisplayFormat Signature = new(
        globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Omitted,
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypes,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters | SymbolDisplayGenericsOptions.IncludeTypeConstraints | SymbolDisplayGenericsOptions.IncludeVariance,
        memberOptions: SymbolDisplayMemberOptions.IncludeAccessibility | SymbolDisplayMemberOptions.IncludeModifiers | SymbolDisplayMemberOptions.IncludeType
            | SymbolDisplayMemberOptions.IncludeParameters | SymbolDisplayMemberOptions.IncludeRef | SymbolDisplayMemberOptions.IncludeConstantValue,
        delegateStyle: SymbolDisplayDelegateStyle.NameAndSignature,
        extensionMethodStyle: SymbolDisplayExtensionMethodStyle.StaticMethod,
        parameterOptions: SymbolDisplayParameterOptions.IncludeExtensionThis | SymbolDisplayParameterOptions.IncludeModifiers | SymbolDisplayParameterOptions.IncludeType
            | SymbolDisplayParameterOptions.IncludeName | SymbolDisplayParameterOptions.IncludeDefaultValue,
        propertyStyle: SymbolDisplayPropertyStyle.ShowReadWriteDescriptor,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes | SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers
            | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier | SymbolDisplayMiscellaneousOptions.AllowDefaultLiteral);

    private static readonly SymbolDisplayFormat Named = new(
        globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Omitted,
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypes,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes);

    /// <summary>The order the members' sections come in, by their headings.</summary>
    private static readonly string[] Sections = ["Constructors", "Properties", "Indexers", "Methods", "Operators", "Events", "Fields", "Constants"];

    /// <summary>Compiles one assembly's sources as its build would, to read its symbols and their doc comments.</summary>
    public static CSharpCompilation Compile(string assembly, IEnumerable<string> files, IEnumerable<MetadataReference> references)
    {
        var options = new CSharpParseOptions(LanguageVersion.Preview, DocumentationMode.Parse);
        List<SyntaxTree> trees = [.. files.Select(file => CSharpSyntaxTree.ParseText(File.ReadAllText(file), options, file))];
        return CSharpCompilation.Create(assembly, trees, references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));
    }

    /// <summary>A heading's anchor, as the website makes it: lowercase letters, digits and hyphens, a hyphen for each run of spaces.</summary>
    public static string Slug(string heading)
    {
        var slug = new StringBuilder();
        foreach (char each in heading.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(each) || each == '-')
            {
                slug.Append(each);
            }
            else if (char.IsWhiteSpace(each) && slug.Length > 0 && slug[^1] != '-')
            {
                slug.Append('-');
            }
        }

        return slug.ToString().Trim('-');
    }

    /// <summary>A type's page: its full name in lowercase, a nested type's after its container's, a generic's arity after a hyphen.</summary>
    public static string PageOf(INamedTypeSymbol type)
    {
        string name = type.MetadataName.Replace('`', '-');
        string outer = type.ContainingType is { } container ? PageOf(container) : type.ContainingNamespace.IsGlobalNamespace ? string.Empty : type.ContainingNamespace.ToDisplayString();
        return (outer.Length == 0 ? name : $"{outer}.{name}").ToLowerInvariant();
    }

    /// <summary>Every public type of a compilation a game can reach: public itself and in every type around it, not hidden from the editor's completion.</summary>
    public static IEnumerable<INamedTypeSymbol> PublicTypes(Compilation compilation)
    {
        var waiting = new Stack<INamespaceOrTypeSymbol>([compilation.Assembly.GlobalNamespace]);
        while (waiting.TryPop(out INamespaceOrTypeSymbol? next))
        {
            foreach (ISymbol member in next.GetMembers())
            {
                if (member is INamespaceSymbol ns)
                {
                    waiting.Push(ns);
                }
                else if (member is INamedTypeSymbol type && Shown(type))
                {
                    yield return type;
                    waiting.Push(type);
                }
            }
        }
    }

    private static bool Shown(ISymbol symbol) =>
        symbol.DeclaredAccessibility == Accessibility.Public
        && !symbol.IsImplicitlyDeclared
        && !symbol.Name.StartsWith("__", StringComparison.Ordinal)
        && !symbol.GetAttributes().Any(attribute => attribute.AttributeClass?.Name == nameof(EditorBrowsableAttribute)
            && attribute.ConstructorArguments is [{ Value: int state }] && state == (int)EditorBrowsableState.Never);

    /// <summary>A type's public members a page lists: no accessor, no explicit interface implementation, none the compiler wrote.</summary>
    private static List<ISymbol> MembersOf(INamedTypeSymbol type) =>
    [
        .. type.GetMembers()
            .Where(Shown)
            .Where(member => member is not INamedTypeSymbol)
            .Where(member => member is not IMethodSymbol method || method.MethodKind is MethodKind.Ordinary or MethodKind.Constructor or MethodKind.UserDefinedOperator or MethodKind.Conversion)
            .OrderBy(member => member.Locations.FirstOrDefault()?.SourceTree?.FilePath ?? string.Empty, StringComparer.Ordinal)
            .ThenBy(member => member.Locations.FirstOrDefault()?.SourceSpan.Start ?? 0),
    ];

    private static string SectionOf(ISymbol member) => member switch
    {
        IMethodSymbol { MethodKind: MethodKind.Constructor } => "Constructors",
        IMethodSymbol { MethodKind: MethodKind.UserDefinedOperator or MethodKind.Conversion } => "Operators",
        IMethodSymbol => "Methods",
        IPropertySymbol { IsIndexer: true } => "Indexers",
        IPropertySymbol => "Properties",
        IEventSymbol => "Events",
        IFieldSymbol { IsConst: true } => "Constants",
        _ => "Fields",
    };

    /// <summary>What a member's heading says: its name, a constructor its type's, an operator as code writes it.</summary>
    private static string HeadingOf(ISymbol member) => member switch
    {
        IMethodSymbol { MethodKind: MethodKind.Constructor } constructor => constructor.ContainingType.Name,
        IMethodSymbol { MethodKind: MethodKind.UserDefinedOperator or MethodKind.Conversion } op => op.ToDisplayString(new SymbolDisplayFormat(memberOptions: SymbolDisplayMemberOptions.None, miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes)),
        IPropertySymbol { IsIndexer: true } => "this[]",
        IMethodSymbol { IsGenericMethod: true } generic => $"{generic.Name}<{string.Join(", ", generic.TypeParameters.Select(p => p.Name))}>",
        _ => member.Name,
    };

    public static string KindOf(INamedTypeSymbol type) => type.TypeKind switch
    {
        TypeKind.Interface => "Interface",
        TypeKind.Enum => "Enum",
        TypeKind.Delegate => "Delegate",
        TypeKind.Struct when type.IsRecord => "Record struct",
        TypeKind.Struct => "Struct",
        _ when type.IsRecord => "Record",
        _ => "Class",
    };

    /// <summary>A type's declaration as code writes it: its modifiers, its kind, its name and what it derives from.</summary>
    public static string DeclarationOf(INamedTypeSymbol type)
    {
        if (type.TypeKind == TypeKind.Delegate && type.DelegateInvokeMethod is { } invoke)
        {
            return $"public delegate {invoke.ReturnType.ToDisplayString(Signature)} {type.ToDisplayString(Named)}({string.Join(", ", invoke.Parameters.Select(p => p.ToDisplayString(Signature)))});";
        }

        var text = new StringBuilder("public ");
        if (type.IsStatic)
        {
            text.Append("static ");
        }
        else if (type.IsAbstract && type.TypeKind == TypeKind.Class)
        {
            text.Append("abstract ");
        }
        else if (type.IsSealed && type.TypeKind == TypeKind.Class && !type.IsRecord)
        {
            text.Append("sealed ");
        }

        if (type.IsReadOnly && type.TypeKind == TypeKind.Struct)
        {
            text.Append("readonly ");
        }

        if (type.IsRefLikeType)
        {
            text.Append("ref ");
        }

        text.Append(KindOf(type) switch
        {
            "Record struct" => "record struct",
            var kind => kind.ToLowerInvariant(),
        });
        text.Append(' ').Append(type.ToDisplayString(Named));

        List<string> bases = [];
        if (type.TypeKind == TypeKind.Enum && type.EnumUnderlyingType is { SpecialType: not SpecialType.System_Int32 } underlying)
        {
            bases.Add(underlying.ToDisplayString(Named));
        }
        else if (type.BaseType is { SpecialType: not (SpecialType.System_Object or SpecialType.System_ValueType or SpecialType.System_Enum) } baseType && !(type.IsRecord && baseType.SpecialType == SpecialType.System_Object))
        {
            bases.Add(baseType.ToDisplayString(Named));
        }

        if (type.TypeKind != TypeKind.Enum)
        {
            bases.AddRange(type.Interfaces.Where(i => i.DeclaredAccessibility == Accessibility.Public && !(type.IsRecord && i.Name == "IEquatable")).Select(i => i.ToDisplayString(Named)));
        }

        if (bases.Count > 0)
        {
            text.Append(" : ").Append(string.Join(", ", bases));
        }

        foreach (ITypeParameterSymbol parameter in type.TypeParameters)
        {
            List<string> constraints = [];
            if (parameter.HasUnmanagedTypeConstraint)
            {
                constraints.Add("unmanaged");
            }
            else if (parameter.HasValueTypeConstraint)
            {
                constraints.Add("struct");
            }
            else if (parameter.HasReferenceTypeConstraint)
            {
                constraints.Add("class");
            }

            constraints.AddRange(parameter.ConstraintTypes.Select(t => t.ToDisplayString(Named)));
            if (parameter.HasConstructorConstraint)
            {
                constraints.Add("new()");
            }

            if (constraints.Count > 0)
            {
                text.Append($" where {parameter.Name} : {string.Join(", ", constraints)}");
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// Every page of the reference: each public type of each compilation, sorted by page, with every
    /// <c>cref</c> of any of them linked to the page and anchor of what it names.
    /// </summary>
    public static List<ApiPage> Pages(IReadOnlyList<Compilation> compilations)
    {
        List<INamedTypeSymbol> types = [.. compilations.SelectMany(PublicTypes).OrderBy(PageOf, StringComparer.Ordinal)];

        // Where each type and member is: its page, and a member's anchor as its page's headings make it.
        var places = new Dictionary<string, string>(StringComparer.Ordinal);
        var layouts = new Dictionary<INamedTypeSymbol, List<(string Section, List<(ISymbol Member, string Anchor)> Members)>>(SymbolEqualityComparer.Default);
        foreach (INamedTypeSymbol type in types)
        {
            string page = PageOf(type);
            places[DocumentationCommentId.CreateDeclarationId(type)!] = page + ".md";
            // The type's own headings first, those its page has, as Write puts them.
            var anchors = new Anchors();
            XElement doc = DocOf(type, compilations);
            if (HasContent(doc.Element("remarks")))
            {
                anchors.Take("Remarks");
            }

            if (doc.Elements("example").Any(HasContent))
            {
                anchors.Take("Example");
            }

            if (type.TypeParameters.Length > 0)
            {
                anchors.Take("Type parameters");
            }

            if (type.TypeKind == TypeKind.Enum)
            {
                anchors.Take("Values");
            }

            List<(string, List<(ISymbol, string)>)> layout = [];
            List<ISymbol> members = type.TypeKind == TypeKind.Enum || type.TypeKind == TypeKind.Delegate ? [] : MembersOf(type);
            foreach (string section in Sections)
            {
                List<ISymbol> these = [.. members.Where(member => SectionOf(member) == section)];
                if (these.Count == 0)
                {
                    continue;
                }

                anchors.Take(section);
                List<(ISymbol, string)> placed = [];
                foreach (ISymbol member in these)
                {
                    string anchor = anchors.Take(HeadingOf(member));
                    placed.Add((member, anchor));
                    // As a cref names it too: Roslyn's id of a method ends in its return type, ~System.Boolean,
                    // which a cref has only for a conversion operator.
                    string id = DocumentationCommentId.CreateDeclarationId(member)!;
                    places[id] = $"{page}.md#{anchor}";
                    if (id.IndexOf('~', StringComparison.Ordinal) is var tilde and > 0)
                    {
                        places.TryAdd(id[..tilde], $"{page}.md#{anchor}");
                    }
                }

                layout.Add((section, placed));
            }

            layouts[type] = layout;
        }

        string? Link(string cref)
        {
            if (places.TryGetValue(cref, out string? place))
            {
                return place;
            }

            // A member the reference has no anchor for, on a type it has a page for.
            foreach (Compilation compilation in compilations)
            {
                if (DocumentationCommentId.GetFirstSymbolForDeclarationId(cref, compilation) is { ContainingType: { } container }
                    && places.TryGetValue(DocumentationCommentId.CreateDeclarationId(container)!, out string? page))
                {
                    return page;
                }
            }

            return null;
        }

        string NameOf(string cref)
        {
            foreach (Compilation compilation in compilations)
            {
                if (DocumentationCommentId.GetFirstSymbolForDeclarationId(cref, compilation) is { } symbol)
                {
                    return symbol switch
                    {
                        INamedTypeSymbol type => type.ToDisplayString(Named),
                        IMethodSymbol { MethodKind: MethodKind.Constructor } constructor => constructor.ContainingType.ToDisplayString(Named),
                        _ when symbol.ContainingType is { } container => $"{container.ToDisplayString(Named)}.{symbol.Name}",
                        _ => symbol.Name,
                    };
                }
            }

            string bare = cref.Length > 2 && cref[1] == ':' ? cref[2..] : cref;
            int paren = bare.IndexOf('(', StringComparison.Ordinal);
            bare = paren < 0 ? bare : bare[..paren];
            string[] parts = bare.Split('.');
            string last = parts[^1];
            int tick = last.IndexOf('`', StringComparison.Ordinal);
            return tick < 0 ? last : $"{last[..tick]}<T>";
        }

        var docs = new DocXml(Link, NameOf);
        List<ApiPage> pages = [];
        foreach (INamedTypeSymbol type in types)
        {
            pages.Add(Write(type, layouts[type], docs, compilations));
        }

        return pages;
    }

    /// <summary>The anchors of one page's headings, in order, as the website makes them.</summary>
    private sealed class Anchors
    {
        private readonly Dictionary<string, int> _seen = new(StringComparer.Ordinal);

        public string Take(string heading)
        {
            string slug = Slug(heading);
            int count = _seen.GetValueOrDefault(slug);
            _seen[slug] = count + 1;
            return count == 0 ? slug : $"{slug}-{count}";
        }
    }

    /// <summary>A symbol's doc comment, as its <c>member</c> element; where it says <c>inheritdoc</c>, what it inherits filled in.</summary>
    private static XElement DocOf(ISymbol symbol, IReadOnlyList<Compilation> compilations, int depth = 0)
    {
        string xml = MainPartDoc(symbol, compilations) ?? symbol.GetDocumentationCommentXml(expandIncludes: true) ?? string.Empty;
        XElement doc;
        try
        {
            doc = xml.Length == 0 ? new XElement("member") : XElement.Parse(xml, LoadOptions.PreserveWhitespace);
        }
        catch (System.Xml.XmlException)
        {
            doc = new XElement("member");
        }

        if (doc.Element("inheritdoc") is not { } inherit || depth > 4)
        {
            return doc;
        }

        ISymbol? from = null;
        if ((string?)inherit.Attribute("cref") is { } cref)
        {
            from = compilations.Select(c => DocumentationCommentId.GetFirstSymbolForDeclarationId(cref, c)).FirstOrDefault(s => s is not null);
        }
        else
        {
            from = symbol switch
            {
                IMethodSymbol { OverriddenMethod: { } overridden } => overridden,
                IPropertySymbol { OverriddenProperty: { } overridden } => overridden,
                IEventSymbol { OverriddenEvent: { } overridden } => overridden,
                INamedTypeSymbol { BaseType: { SpecialType: SpecialType.None } baseType } => baseType,
                _ => null,
            };

            if (from is null && symbol.ContainingType is { } container)
            {
                from = container.AllInterfaces
                    .SelectMany(i => i.GetMembers(symbol.Name))
                    .FirstOrDefault(member => SymbolEqualityComparer.Default.Equals(container.FindImplementationForInterfaceMember(member), symbol));
            }
        }

        if (from is null)
        {
            inherit.Remove();
            return doc;
        }

        XElement inherited = DocOf(from, compilations, depth + 1);
        inherit.Remove();
        foreach (XElement part in inherited.Elements())
        {
            bool named = part.Attribute("name") is not null;
            bool has = named
                ? doc.Elements(part.Name).Any(mine => (string?)mine.Attribute("name") == (string?)part.Attribute("name"))
                : doc.Element(part.Name) is not null;
            if (!has)
            {
                doc.Add(part);
            }
        }

        return doc;
    }

    /// <summary>
    /// The doc comment of a partial type documented in several of its files, from its main one alone — the file
    /// named after it, or else the first — as the compiler joins every part's, and the others say what their files
    /// add; its <c>cref</c>s bound as the compiler binds them. Null for any other symbol.
    /// </summary>
    private static string? MainPartDoc(ISymbol symbol, IReadOnlyList<Compilation> compilations)
    {
        if (symbol is not INamedTypeSymbol type)
        {
            return null;
        }

        List<SyntaxNode> documented = [.. type.DeclaringSyntaxReferences
            .Select(reference => reference.GetSyntax())
            .Where(node => node.GetLeadingTrivia().Any(t => t.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia)))];
        if (documented.Count < 2)
        {
            return null;
        }

        SyntaxNode main = documented.FirstOrDefault(node => Path.GetFileNameWithoutExtension(node.SyntaxTree.FilePath) == type.Name) ?? documented[0];
        var trivia = (Microsoft.CodeAnalysis.CSharp.Syntax.DocumentationCommentTriviaSyntax)main.GetLeadingTrivia()
            .First(t => t.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia)).GetStructure()!;
        string text = System.Text.RegularExpressions.Regex.Replace(trivia.ToFullString(), @"^[ \t]*///[ ]?", string.Empty, System.Text.RegularExpressions.RegexOptions.Multiline);
        XElement doc;
        try
        {
            doc = XElement.Parse($"<member>{text}</member>", LoadOptions.PreserveWhitespace);
        }
        catch (System.Xml.XmlException)
        {
            return null;
        }

        // Each cref bound, in the order they are written, as the compiler writes the joined comment's.
        Compilation compilation = compilations.First(c => c.ContainsSyntaxTree(main.SyntaxTree));
        SemanticModel model = compilation.GetSemanticModel(main.SyntaxTree);
        List<string?> bound = [.. trivia.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.XmlCrefAttributeSyntax>()
            .Select(cref => model.GetSymbolInfo(cref.Cref).Symbol is { } target ? DocumentationCommentId.CreateDeclarationId(target) : null)];
        int at = 0;
        foreach (XAttribute cref in doc.Descendants().Attributes("cref"))
        {
            if (at < bound.Count && bound[at++] is { } id)
            {
                cref.Value = id.IndexOf('~', StringComparison.Ordinal) is var tilde and > 0 && !id.Contains("op_Implicit", StringComparison.Ordinal) && !id.Contains("op_Explicit", StringComparison.Ordinal) ? id[..tilde] : id;
            }
        }

        return doc.ToString(SaveOptions.DisableFormatting);
    }

    /// <summary>Whether a part of a doc comment says anything: words, or an element such as a <c>see</c> that makes some.</summary>
    private static bool HasContent(XElement? element) => element is not null && (element.Value.Trim().Length > 0 || element.Descendants().Any());

    /// <summary>The first sentence of a summary's Markdown, as plain text: links as their words, code as its text, escapes as what they keep.</summary>
    private static string Sentence(string markdown)
    {
        string plain = System.Text.RegularExpressions.Regex.Replace(markdown, @"\[([^\]]*)\]\([^)]*\)", "$1");
        plain = System.Text.RegularExpressions.Regex.Replace(plain.Replace("`", string.Empty, StringComparison.Ordinal), @"\\(.)", "$1");
        string text = string.Join(" ", plain.Split((char[])[' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries));
        int end = text.IndexOf(". ", StringComparison.Ordinal);
        return end < 0 ? text : text[..(end + 1)];
    }

    private static ApiPage Write(INamedTypeSymbol type, List<(string Section, List<(ISymbol Member, string Anchor)> Members)> layout, DocXml docs, IReadOnlyList<Compilation> compilations)
    {
        XElement doc = DocOf(type, compilations);
        string title = type.ToDisplayString(Named);
        string kind = KindOf(type);
        string ns = type.ContainingNamespace.IsGlobalNamespace ? string.Empty : type.ContainingNamespace.ToDisplayString();
        var page = new StringBuilder();
        page.Append("# ").Append(Escape(title)).Append("\n\n");
        page.Append(kind).Append(" in ").Append(DocXml.Code(ns));
        if (type.ContainingType is { } outer)
        {
            page.Append(", inside [").Append(Escape(outer.ToDisplayString(Named))).Append("](").Append(PageOf(outer)).Append(".md)");
        }

        page.Append(", from ").Append(DocXml.Code(type.ContainingAssembly.Name)).Append(".\n\n");
        Append(page, docs.Blocks(doc.Element("summary")));
        page.Append("```csharp\n").Append(DeclarationOf(type)).Append("\n```\n\n");

        // Each heading where the anchors were counted with it: see Pages.
        if (HasContent(doc.Element("remarks")))
        {
            page.Append("## Remarks\n\n");
            Append(page, docs.Blocks(doc.Element("remarks")));
        }

        if (doc.Elements("example").Any(HasContent))
        {
            page.Append("## Example\n\n");
            Append(page, string.Join("\n\n", doc.Elements("example").Where(HasContent).Select(docs.Blocks)));
        }

        if (type.TypeParameters.Length > 0)
        {
            Append(page, Heading("##", "Type parameters", string.Join("\n", type.TypeParameters.Select(p =>
                $"- {DocXml.Code(p.Name)}: {Paragraph(docs, doc.Elements("typeparam").FirstOrDefault(e => (string?)e.Attribute("name") == p.Name))}"))));
        }

        if (type.TypeKind == TypeKind.Enum)
        {
            var values = new StringBuilder("| Name | Value | Description |\n| --- | --- | --- |");
            foreach (IFieldSymbol field in type.GetMembers().OfType<IFieldSymbol>().Where(f => f.IsConst && Shown(f)))
            {
                values.Append($"\n| {DocXml.Code(field.Name)} | {field.ConstantValue} | {Paragraph(docs, DocOf(field, compilations).Element("summary")).Replace("\n", " ")} |");
            }

            Append(page, Heading("##", "Values", values.ToString()));
        }

        if (type.TypeKind == TypeKind.Delegate && type.DelegateInvokeMethod is { } invoke)
        {
            Append(page, Details(docs, doc, invoke));
        }

        foreach ((string section, List<(ISymbol Member, string Anchor)> members) in layout)
        {
            page.Append("## ").Append(section).Append("\n\n");
            foreach ((ISymbol member, _) in members)
            {
                page.Append("### ").Append(Escape(HeadingOf(member))).Append("\n\n");
                page.Append("```csharp\n").Append(member.ToDisplayString(Signature)).Append("\n```\n\n");
                XElement memberDoc = DocOf(member, compilations);
                Append(page, docs.Blocks(memberDoc.Element("summary")));
                Append(page, Details(docs, memberDoc, member));
                if (memberDoc.Element("remarks") is { } remarks)
                {
                    Append(page, docs.Blocks(remarks));
                }

                foreach (XElement example in memberDoc.Elements("example"))
                {
                    Append(page, docs.Blocks(example));
                }
            }
        }

        return new ApiPage(PageOf(type), title, ns, kind, Sentence(docs.Blocks(doc.Element("summary"))), page.ToString().TrimEnd() + "\n");
    }

    /// <summary>A member's parameters, type parameters, what it returns or holds, and what it throws.</summary>
    private static string Details(DocXml docs, XElement doc, ISymbol member)
    {
        var parts = new List<string>();
        ImmutableParameters parameters = member switch
        {
            IMethodSymbol method => new(method.Parameters, method.TypeParameters),
            IPropertySymbol property => new(property.Parameters, []),
            _ => new([], []),
        };

        if (parameters.Types.Length > 0)
        {
            parts.Add("**Type parameters**\n\n" + string.Join("\n", parameters.Types.Select(p =>
                $"- {DocXml.Code(p.Name)}: {Paragraph(docs, doc.Elements("typeparam").FirstOrDefault(e => (string?)e.Attribute("name") == p.Name))}".TrimEnd(' ', ':'))));
        }

        if (parameters.Values.Length > 0)
        {
            parts.Add("**Parameters**\n\n" + string.Join("\n", parameters.Values.Select(p =>
                $"- {DocXml.Code(p.Name)}: {Paragraph(docs, doc.Elements("param").FirstOrDefault(e => (string?)e.Attribute("name") == p.Name))}".TrimEnd(' ', ':'))));
        }

        if (doc.Element("returns") is { } returns && Paragraph(docs, returns) is { Length: > 0 } returned)
        {
            parts.Add("**Returns** " + returned);
        }

        if (doc.Element("value") is { } value && Paragraph(docs, value) is { Length: > 0 } held)
        {
            parts.Add("**Value** " + held);
        }

        List<XElement> exceptions = [.. doc.Elements("exception")];
        if (exceptions.Count > 0)
        {
            parts.Add("**Exceptions**\n\n" + string.Join("\n", exceptions.Select(e =>
                $"- {docs.Inline(new XElement("see", new XAttribute("cref", (string?)e.Attribute("cref") ?? string.Empty)))}: {Paragraph(docs, e)}")));
        }

        return string.Join("\n\n", parts);
    }

    private readonly record struct ImmutableParameters(System.Collections.Immutable.ImmutableArray<IParameterSymbol> Values, System.Collections.Immutable.ImmutableArray<ITypeParameterSymbol> Types);

    /// <summary>An element's Markdown on one line, for a list item or a table's cell.</summary>
    private static string Paragraph(DocXml docs, XElement? element) => element is null ? string.Empty : docs.Blocks(element).Replace("\n\n", " ");

    private static string Heading(string level, string text, string body) => body.Length == 0 ? string.Empty : $"{level} {text}\n\n{body}";

    private static void Append(StringBuilder page, string block)
    {
        if (block.Length > 0)
        {
            page.Append(block).Append("\n\n");
        }
    }

    /// <summary>A name as heading text, its angle brackets escaped so Markdown reads them as themselves.</summary>
    private static string Escape(string text) => text.Replace("<", @"\<", StringComparison.Ordinal).Replace(">", @"\>", StringComparison.Ordinal);
}
