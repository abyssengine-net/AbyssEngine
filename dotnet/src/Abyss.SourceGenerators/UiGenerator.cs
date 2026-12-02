using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using Abyss.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Abyss.SourceGenerators;

/// <summary>
/// Writes half of each UI document's class into a game or package: its elements by name, a
/// <c>partial void</c> for each event of each element (<c>partial void OnPlayClicked();</c>), which the
/// game's half implements where it wants it, and the line that makes the engine create the class when
/// the document is shown.
/// </summary>
/// <remarks>
/// <para>
/// It reads the game's <c>.ui</c> files and their sidecars, which give each document's identity, the
/// one a UI Document refers to. A misspelled handler, or one left by a renamed element, implements a
/// <c>partial void</c> nothing declared, which is a compile error instead of a click nobody hears.
/// </para>
/// <para>
/// The class name is stored in the document when it is made, so renaming the file keeps it, and ends
/// in View, as every document's class does. Its half is written in the namespace the game declares the
/// class in, partial, wherever its script is, and in the game's namespace until it does. Elements are
/// named as the document names them, turned into identifiers word by word as input actions are
/// (<see cref="InputCodeNames"/>). A template placed in a document is the template's class there
/// (<c>public LevelButtonView Level1</c>), which handles its own events; one whose document is not the
/// game's is an ordinary element.
/// </para>
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class UiGenerator : IIncrementalGenerator
{
    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValueProvider<(ProjectKind Kind, string? Namespace)> project = context.AnalyzerConfigOptionsProvider.Select(static (options, _) =>
            (Projects.KindOf(options.GlobalOptions), Projects.NamespaceOf(options.GlobalOptions)));

        IncrementalValueProvider<ImmutableArray<(string Path, string? Text)>> files = context.AdditionalTextsProvider
            .Where(static file => IsDocument(file.Path) || IsSidecar(file.Path))
            .Select(static (file, cancel) => (file.Path, file.GetText(cancel)?.ToString()))
            .Collect();

        // The game's own partial classes, by name and namespace, read from its syntax alone: where a
        // document's class is declared, its half is written.
        IncrementalValueProvider<ImmutableArray<(string Name, string Namespace)>> declared = context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (node, _) => node is ClassDeclarationSyntax { Parent: BaseNamespaceDeclarationSyntax or CompilationUnitSyntax, TypeParameterList: null } type
                    && type.Modifiers.Any(SyntaxKind.PartialKeyword),
                transform: static (ctx, _) => (((ClassDeclarationSyntax)ctx.Node).Identifier.ValueText, NamespaceOf(ctx.Node)))
            .Collect();

        context.RegisterSourceOutput(project.Combine(files).Combine(declared), static (spc, all) =>
        {
            (((ProjectKind kind, string? ns), ImmutableArray<(string Path, string? Text)> found), ImmutableArray<(string Name, string Namespace)> declared) = all;
            if (kind == ProjectKind.Other)
            {
                return;
            }

            var guids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach ((string path, string? text) in found.Where(file => IsSidecar(file.Path)))
            {
                if (text is not null && GuidOf(text) is { } guid)
                {
                    guids[Normal(path.Substring(0, path.Length - ".abyss".Length))] = guid;
                }
            }

            var read = new List<(string Path, DocumentRead Document)>();
            var classes = new HashSet<string>(StringComparer.Ordinal);
            foreach ((string path, string? text) in found.Where(file => IsDocument(file.Path)).OrderBy(file => file.Path, StringComparer.Ordinal))
            {
                Location where = Location.Create(path, default(TextSpan), default(LinePositionSpan));
                DocumentRead document;
                try
                {
                    document = Read(text ?? throw new FormatException("it could not be read"), path);
                }
                catch (FormatException unread)
                {
                    spc.ReportDiagnostic(Diagnostic.Create(Diagnostics.UiDocumentUnread, where, unread.Message));
                    continue;
                }

                if (!classes.Add(document.Class))
                {
                    spc.ReportDiagnostic(Diagnostic.Create(Diagnostics.UiClassTwice, where, document.Class));
                    continue;
                }

                // Written all the same, so the error the build stops on is this one, not each handler
                // the game's half implements.
                if (!UiCodeNames.EndsInView(document.Class))
                {
                    spc.ReportDiagnostic(Diagnostic.Create(Diagnostics.UiClassNotView, where, document.Class, UiCodeNames.Viewed(document.Class)));
                }

                // The class finds each element by its id, so of two with one, as a file edited by hand or
                // merged can have, it finds one for both.
                var first = new Dictionary<ulong, ElementRead>();
                foreach (ElementRead element in document.Elements)
                {
                    if (first.TryGetValue(element.Id, out ElementRead? had))
                    {
                        spc.ReportDiagnostic(Diagnostic.Create(Diagnostics.UiElementIdTwice, where, Called(had), Called(element), element.Id));
                    }
                    else
                    {
                        first[element.Id] = element;
                    }
                }

                read.Add((path, document));
            }

            // Each document's class by its identity, for a template placed in another; or by its path
            // under the assets, where the one placing it does not say its identity.
            var byGuid = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach ((string path, DocumentRead document) in read)
            {
                if (guids.TryGetValue(Normal(path), out string? guid))
                {
                    byGuid[guid] = document.Class;
                }
            }

            string? ClassOf(TemplateRead placed) =>
                placed.Guid is { } guid && byGuid.TryGetValue(guid, out string? named) ? named
                : placed.Path is { } at ? read.Where(each => Normal(each.Path).EndsWith("/" + at, StringComparison.OrdinalIgnoreCase)).Select(each => each.Document.Class).FirstOrDefault()
                : null;

            // Where each class is: the namespace the game declares it in, partial, or the game's before
            // it does. Of two such, the half cannot tell which is its own.
            var spaces = new Dictionary<string, string?>(StringComparer.Ordinal);
            foreach ((string path, DocumentRead document) in read)
            {
                string[] declaredIn = [.. declared.Where(each => each.Name == document.Class).Select(each => each.Namespace).Distinct(StringComparer.Ordinal).OrderBy(each => each, StringComparer.Ordinal)];
                if (declaredIn.Length > 1)
                {
                    spc.ReportDiagnostic(Diagnostic.Create(
                        Diagnostics.UiClassInNamespaces,
                        Location.Create(path, default(TextSpan), default(LinePositionSpan)),
                        document.Class,
                        string.Join(", ", declaredIn.Select(each => each.Length == 0 ? "the global namespace" : each))));
                }

                spaces[document.Class] = declaredIn.Length == 0 ? ns : declaredIn[0].Length == 0 ? null : declaredIn[0];
            }

            string Full(string type) => spaces.TryGetValue(type, out string? space) && space is not null ? $"global::{space}.{type}" : $"global::{type}";

            var registered = new List<(string Guid, string Class)>();
            foreach ((string path, DocumentRead document) in read)
            {
                spc.AddSource($"{document.Class}.ui.g.cs", Emit(spaces[document.Class], document, path, ClassOf, Full));
                if (guids.TryGetValue(Normal(path), out string? guid))
                {
                    registered.Add((guid, Full(document.Class)));
                }
                else
                {
                    spc.ReportDiagnostic(Diagnostic.Create(Diagnostics.UiDocumentUnknown, Location.Create(path, default(TextSpan), default(LinePositionSpan)), document.Class));
                }
            }

            if (registered.Count > 0)
            {
                spc.AddSource(kind == ProjectKind.Game ? "AbyssGame.ui.g.cs" : "AbyssPackage.ui.g.cs", EmitRegistration(ns, registered, kind));
            }
        });
    }

    private static bool IsDocument(string path) => path.EndsWith(".ui", StringComparison.OrdinalIgnoreCase);

    private static bool IsSidecar(string path) => path.EndsWith(".ui.abyss", StringComparison.OrdinalIgnoreCase);

    private static string Normal(string path) => path.Replace('\\', '/');

    /// <summary>The namespace a declaration is in, its namespaces' names joined by dots; empty for the global one.</summary>
    private static string NamespaceOf(SyntaxNode node)
    {
        var names = new List<string>();
        for (SyntaxNode? at = node.Parent; at is not null; at = at.Parent)
        {
            if (at is BaseNamespaceDeclarationSyntax space)
            {
                names.Insert(0, space.Name.ToString());
            }
        }

        return string.Join(".", names);
    }

    /// <summary>The identity a sidecar says, as thirty-two hexadecimal digits, or null.</summary>
    private static string? GuidOf(string text)
    {
        try
        {
            return MiniJson.Read(text) is Dictionary<string, object?> sidecar
                && sidecar.TryGetValue("guid", out object? guid)
                && guid is string written
                && Guid.TryParse(written, out Guid parsed)
                ? parsed.ToString("N")
                : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    // -----------------------------------------------------------------------------------------
    // Reading
    // -----------------------------------------------------------------------------------------

    /// <summary>A document's class, its top's identity and its elements.</summary>
    private sealed record DocumentRead(string Class, ulong Root, List<ElementRead> Elements);

    /// <summary>
    /// An element: its name as the document says it, its identity, and whether it is a button; and the
    /// template it is the top of, for one placed in the document.
    /// </summary>
    private sealed record ElementRead(string Name, ulong Id, UiElementKind Kind, TemplateRead? Template);

    /// <summary>A template placed in a document: its document's path under the assets and its identity, as the document names it.</summary>
    private sealed record TemplateRead(string? Path, string? Guid);

    /// <exception cref="FormatException">It is not a UI document, saying why.</exception>
    private static DocumentRead Read(string text, string path)
    {
        if (MiniJson.Read(text) is not Dictionary<string, object?> root)
        {
            throw new FormatException("it is not an object");
        }

        string? named = root.TryGetValue("ui", out object? ui) && ui is Dictionary<string, object?> said
            && said.TryGetValue("class", out object? written) ? written as string : null;
        string name = named ?? ClassFor(path);
        if (!UiCodeNames.IsClassName(name))
        {
            throw new FormatException($"its class '{name}' is no name a class can have");
        }

        if (!root.TryGetValue("entities", out object? entities) || entities is not List<object?> list || list.Count == 0)
        {
            throw new FormatException("it has no elements");
        }

        // What the document places, by the keys it names each by.
        var placed = new Dictionary<string, TemplateRead>(StringComparer.Ordinal);
        if (root.TryGetValue("assets", out object? assets) && assets is List<object?> held)
        {
            foreach (Dictionary<string, object?> asset in held.OfType<Dictionary<string, object?>>())
            {
                if (asset.TryGetValue("name", out object? key) && key is string keyed
                    && asset.TryGetValue("kind", out object? kind) && kind is "prefab")
                {
                    string? at = asset.TryGetValue("path", out object? where) ? where as string : null;
                    string? guid = asset.TryGetValue("guid", out object? given) && given is string identity && Guid.TryParse(identity, out Guid parsed)
                        ? parsed.ToString("N")
                        : null;
                    placed[keyed] = new TemplateRead(at is null ? null : Normal(at), guid);
                }
            }
        }

        var elements = new List<ElementRead>();
        ulong top = 0;
        foreach (object? item in list)
        {
            if (item is not Dictionary<string, object?> entity || !entity.TryGetValue("id", out object? id) || id is not double number || number < 1)
            {
                throw new FormatException("an element has no identity");
            }

            ulong identity = (ulong)number;
            bool parented = entity.TryGetValue("parent", out object? parent) && parent is double;
            if (!parented && top == 0)
            {
                top = identity;
            }

            string elementName = entity.TryGetValue("name", out object? called) && called is string text2 ? text2 : string.Empty;
            UiElementKind kind = entity.TryGetValue("components", out object? components) && components is Dictionary<string, object?> carried
                ? UiCodeNames.KindOf(carried.Keys)
                : UiElementKind.None;
            TemplateRead? template = entity.TryGetValue("prefab", out object? reference) && reference is string instanced
                ? placed.TryGetValue(instanced, out TemplateRead? found) ? found : new TemplateRead(null, null)
                : null;
            elements.Add(new ElementRead(elementName, identity, kind, template));
        }

        return new DocumentRead(name, top, elements);
    }

    /// <summary>An element as a diagnostic names it: by the name the document gives it.</summary>
    private static string Called(ElementRead element) => element.Name.Length > 0 ? $"'{element.Name}'" : "an element with no name";

    /// <summary>What a document with no class named in it is named for: its file's name, as the engine names a new one.</summary>
    private static string ClassFor(string path) => UiCodeNames.ClassFor(System.IO.Path.GetFileNameWithoutExtension(Normal(path)));

    // -----------------------------------------------------------------------------------------
    // Emission
    // -----------------------------------------------------------------------------------------

    /// <param name="ns">The namespace of the document's class; null for the global one.</param>
    /// <param name="document">The document.</param>
    /// <param name="path">Its file.</param>
    /// <param name="classOf">The class of a template placed in it, by its name; null for one not the game's.</param>
    /// <param name="full">A document's class as code outside spells it: <c>global::Space.Game.UI.LevelButton</c>.</param>
    private static string Emit(string? ns, DocumentRead document, string path, Func<TemplateRead, string?> classOf, Func<string, string> full)
    {
        // Elements by name, made identifiers and numbered where taken, as the Inspector names them;
        // a template placed in it, whose document is the game's, by that document's class, which hears
        // what it does in place of this one.
        string?[] named = UiCodeNames.Members(document.Class, [.. document.Elements.Select(element => element.Name)]);
        var members = new List<(ElementRead Element, string Member)>();
        var placed = new Dictionary<ulong, string>();
        for (int at = 0; at < named.Length; at++)
        {
            ElementRead element = document.Elements[at];
            if (element.Template is { } template && classOf(template) is { } type)
            {
                placed[element.Id] = type;
                element = element with { Kind = UiElementKind.None };
            }

            if (named[at] is { } member)
            {
                members.Add((element, member));
            }
        }

        var writer = new IndentedWriter();
        writer.Line("// <auto-generated/>");
        writer.Line("#nullable enable");
        writer.Blank();
        if (ns is not null)
        {
            writer.Line($"namespace {ns};");
            writer.Blank();
        }

        writer.Line($"/// <summary>The UI document {Escape(Normal(path))}: its elements, and what each can do.</summary>");
        writer.Line($"partial class {document.Class} : global::Abyss.Core.UiView");
        writer.Open();
        foreach ((ElementRead element, string member) in members)
        {
            if (placed.TryGetValue(element.Id, out string? type))
            {
                writer.Line($"/// <summary>The template {Escape(element.Name)}, placed in the document: its class.</summary>");
                writer.Line($"public {full(type)} {member} => Template<{full(type)}>({Hex(element.Id)});");
                writer.Blank();
                continue;
            }

            writer.Line($"/// <summary>The element {Escape(element.Name)}.</summary>");
            writer.Line($"public global::Abyss.Core.UiElement {member} => Element({Hex(element.Id)});");
            writer.Blank();
        }

        foreach ((ElementRead element, string member) in members.Where(found => found.Element.Kind != UiElementKind.None))
        {
            foreach ((string signature, string says) in UiCodeNames.Handlers(member, element.Kind))
            {
                writer.Line($"/// <summary>{Escape(element.Name)} {Escape(says)}</summary>");
                writer.Line($"partial void {signature};");
                writer.Blank();
            }
        }

        writer.Line("/// <summary>The document was shown, its elements there.</summary>");
        writer.Line("partial void OnShown();");
        writer.Blank();
        writer.Line("/// <summary>The document goes: its UI Document named another, or went, or the game stopped.</summary>");
        writer.Line("partial void OnHidden();");
        writer.Blank();
        writer.Line("/// <summary>The UI map's Cancel - Escape, a gamepad's East - while the document is modal and the topmost.</summary>");
        writer.Line("partial void OnCancel();");
        writer.Blank();
        writer.Line("/// <inheritdoc/>");
        writer.Line($"protected override ulong RootId => {Hex(document.Root)};");
        writer.Blank();
        writer.Line("/// <inheritdoc/>");
        writer.Line("protected override void Dispatch(ulong element, global::Abyss.Core.UiEventKind kind, float value)");
        writer.Open();
        writer.Line("if (kind == global::Abyss.Core.UiEventKind.Canceled)");
        writer.Open();
        writer.Line("OnCancel();");
        writer.Line("return;");
        writer.Close();

        // A document with nothing that is heard hears Cancel alone: an empty switch is a warning,
        // which a game that treats warnings as errors does not build.
        List<(ElementRead Element, string Member)> heard = [.. members.Where(found => found.Element.Kind != UiElementKind.None)];
        if (heard.Count > 0)
        {
            writer.Blank();
            writer.Line("switch (element)");
            writer.Open();
        }

        foreach ((ElementRead element, string member) in heard)
        {
            (string Signature, string Says)[] handlers = UiCodeNames.Handlers(member, element.Kind);
            string Call(int at) => UiCodeNames.NameOf(handlers[at].Signature);
            writer.Line($"case {Hex(element.Id)}:");
            writer.Indent();
            switch (element.Kind)
            {
                case UiElementKind.Button:
                    When("Clicked", $"{Call(0)}();");
                    When("Pressed", $"{Call(1)}();");
                    break;
                case UiElementKind.Toggle:
                    When("Toggled", $"{Call(0)}(value != 0f);");
                    break;
                case UiElementKind.Slider:
                    When("Changed", $"{Call(0)}(value);");
                    When("ChangeEnded", $"{Call(1)}(value);");
                    break;
                case UiElementKind.TextField:
                    When("TextChanged", $"{Call(0)}();");
                    When("Submitted", $"{Call(1)}({member}.Text);");
                    break;
                case UiElementKind.NumberField:
                    When("Changed", $"{Call(0)}({member}.Number);");
                    When("Submitted", $"{Call(1)}({member}.Number);");
                    break;
                case UiElementKind.Dropdown:
                    When("Changed", $"{Call(0)}((int)value);");
                    break;
            }

            writer.Line("break;");
            writer.Outdent();
        }

        if (heard.Count > 0)
        {
            writer.Close();
        }

        writer.Close();

        void When(string kind, string call)
        {
            writer.Line($"if (kind == global::Abyss.Core.UiEventKind.{kind})");
            writer.Open();
            writer.Line(call);
            writer.Close();
            writer.Blank();
        }
        writer.Blank();
        writer.Line("/// <inheritdoc/>");
        writer.Line("protected override void Shown() => OnShown();");
        writer.Blank();
        writer.Line("/// <inheritdoc/>");
        writer.Line("protected override void Hidden() => OnHidden();");
        writer.Close();
        return writer.ToString();
    }

    /// <param name="ns">The game's or package's namespace.</param>
    /// <param name="registered">Each document's identity and its class, as code outside spells it.</param>
    /// <param name="kind">Whether a game or a package registers them.</param>
    private static string EmitRegistration(string? ns, List<(string Guid, string Class)> registered, ProjectKind kind)
    {
        var writer = new IndentedWriter();
        writer.Line("// <auto-generated/>");
        writer.Line("#nullable enable");
        writer.Blank();

        // A game's registration is its AbyssGame's; a package's its AbyssPackage's, in its namespace.
        if (kind == ProjectKind.Package && ns is not null)
        {
            writer.Line($"namespace {ns};");
            writer.Blank();
        }

        writer.Line(kind == ProjectKind.Game ? "internal static partial class AbyssGame" : "static partial class AbyssPackage");
        writer.Open();
        writer.Line("static partial void RegisterUi(global::Abyss.Core.World world)");
        writer.Open();
        foreach ((string guid, string named) in registered)
        {
            writer.Line($"world.Ui.Register<{named}>(global::Abyss.Core.AssetGuid.Parse(\"{guid}\"), static () => new {named}());");
        }

        writer.Close();
        writer.Close();
        return writer.ToString();
    }

    private static string Hex(ulong id) => "0x" + id.ToString("X", CultureInfo.InvariantCulture) + "UL";

    /// <summary>Text made safe for a documentation comment.</summary>
    private static string Escape(string text) => text
        .Replace("&", "&amp;")
        .Replace("<", "&lt;")
        .Replace(">", "&gt;")
        .Replace("\r", " ")
        .Replace("\n", " ");
}
