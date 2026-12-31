using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Abyss.SourceGenerators;

/// <summary>
/// Gives a struct marked <c>[AbyssComponent]</c> a field table the engine can inspect it through.
/// </summary>
/// <remarks>
/// <para>
/// It writes no offsets. It emits code that measures them, each field's address in a real value minus
/// the value's address, so the table is whatever the CLR chose for this build. The engine can only
/// check that a field fits, not where it is, so a typed-out offset would be believed even after
/// someone added a field above it. Rust components likewise use <c>offset_of!</c> or reflection, so
/// neither side ever asserts a number.
/// </para>
/// <para>
/// Nested structs are flattened with dotted names, so a <c>Vector3</c> field becomes
/// <c>Velocity.X</c>, <c>Velocity.Y</c> and <c>Velocity.Z</c>. That matches what reflection gives for
/// Bevy's types (a <c>Transform</c> describes <c>translation.x</c>), so the Inspector has one rule,
/// and the panel groups them back into rows.
/// </para>
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class ComponentGenerator : IIncrementalGenerator
{
    internal const string AttributeName = "Abyss.Core.AbyssComponentAttribute";

    private const string ListAttributeName = "Abyss.Core.AbyssListAttribute";
    private const string EventAttributeName = "Abyss.Core.AnimationEventAttribute";

    private const string SettingsAttributeName = "Abyss.Core.ProjectSettingsAttribute";

    private const string DataAttributeName = "Abyss.Core.DataAssetAttribute";

    private const string WindowStateAttributeName = "Abyss.Core.WindowStateAttribute";
    private const string ImportSettingsAttributeName = "Abyss.Core.ImportSettingsAttribute";

    private const string LayerMaskName = "Abyss.Core.LayerMask";

    private const string LayerMatrixName = "Abyss.Core.LayerMatrix";

    /// <summary>A player of a networked game, which a component holds as its number.</summary>
    private const string NetPlayerName = "Abyss.Core.NetPlayer";

    private const string RangeAttributeName = "Abyss.Core.RangeAttribute";

    private const string TooltipAttributeName = "Abyss.Core.TooltipAttribute";

    private const string HideAttributeName = "Abyss.Core.HideInInspectorAttribute";

    private const string FormerlyAttributeName = "Abyss.Core.FormerlySerializedAsAttribute";

    private const string PrefabRefName = "Abyss.Core.PrefabRef";

    private const string AudioClipRefName = "Abyss.Core.AudioClipRef";

    private const string SceneRefName = "Abyss.Core.SceneRef";

    private const string FileRefName = "Abyss.Core.FileRef";

    private const string FileKindAttributeName = "Abyss.Core.FileKindAttribute";

    private const string ColorUsageAttributeName = "Abyss.Core.ColorUsageAttribute";
    private const string ColorName = "Abyss.Core.Color";

    private const string EntityRefName = "Abyss.Core.EntityRef";

    private const string SharedTextName = "Abyss.Core.SharedText";

    private const string ProcessLocalAttributeName = "Abyss.Core.ProcessLocalAttribute";

    private const string LocalizedStringName = "Abyss.Core.LocalizedString";

    /// <summary>How deep nested structs are followed before giving up.</summary>
    /// <remarks>
    /// A bound rather than a judgment. Nothing sensible nests a component four deep, and a limit
    /// means a pathological type cannot make the compiler recurse forever.
    /// </remarks>
    private const int MaximumDepth = 4;

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<ComponentResult> components = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                AttributeName,
                predicate: static (node, _) => node is StructDeclarationSyntax,
                transform: static (ctx, _) => Interpret(ctx, DescribedKind.Component));

        // A list's item is described the same way, and registered as a list of them.
        IncrementalValuesProvider<ComponentResult> lists = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                ListAttributeName,
                predicate: static (node, _) => node is StructDeclarationSyntax,
                transform: static (ctx, _) => Interpret(ctx, DescribedKind.List));

        // An animation event's struct is described the same way, and registered as an event.
        IncrementalValuesProvider<ComponentResult> events = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                EventAttributeName,
                predicate: static (node, _) => node is StructDeclarationSyntax,
                transform: static (ctx, _) => Interpret(ctx, DescribedKind.Event));

        // A project's settings are described the same way, and registered as settings.
        IncrementalValuesProvider<ComponentResult> settings = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                SettingsAttributeName,
                predicate: static (node, _) => node is StructDeclarationSyntax,
                transform: static (ctx, _) => Interpret(ctx, DescribedKind.Settings));

        // A kind of data asset is described the same way, and registered as one.
        IncrementalValuesProvider<ComponentResult> kinds = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                DataAttributeName,
                predicate: static (node, _) => node is StructDeclarationSyntax,
                transform: static (ctx, _) => Interpret(ctx, DescribedKind.Data));

        // An editor window's state is described the same way, and registered as one.
        IncrementalValuesProvider<ComponentResult> states = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                WindowStateAttributeName,
                predicate: static (node, _) => node is StructDeclarationSyntax,
                transform: static (ctx, _) => Interpret(ctx, DescribedKind.WindowState));

        // An importer's settings are described the same way, and registered as such.
        IncrementalValuesProvider<ComponentResult> imports = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                ImportSettingsAttributeName,
                predicate: static (node, _) => node is StructDeclarationSyntax,
                transform: static (ctx, _) => Interpret(ctx, DescribedKind.ImportSettings));

        // A game's components, events and lists, and a package's, are named by their full names, which
        // keep each from another's of the same name; the engine's by their own.
        IncrementalValueProvider<bool> inFull = context.AnalyzerConfigOptionsProvider.Select(static (options, _) =>
            Projects.KindOf(options.GlobalOptions) != ProjectKind.Other);

        context.RegisterSourceOutput(events.Combine(inFull), static (spc, pair) => Output(spc, pair.Left, pair.Right));
        context.RegisterSourceOutput(settings, static (spc, result) => Output(spc, result));
        context.RegisterSourceOutput(kinds, static (spc, result) => Output(spc, result));
        context.RegisterSourceOutput(states, static (spc, result) => Output(spc, result));
        context.RegisterSourceOutput(imports, static (spc, result) => Output(spc, result));
        context.RegisterSourceOutput(components.Combine(inFull), static (spc, pair) => Output(spc, pair.Left, pair.Right));
        context.RegisterSourceOutput(lists.Combine(inFull), static (spc, pair) => Output(spc, pair.Left, pair.Right));
    }

    private static string HintName(ComponentModel model)
    {
        var builder = new StringBuilder();
        if (model.ContainingNamespace is { } ns)
        {
            builder.Append(ns).Append('.');
        }

        foreach (TypeNest nest in model.TypeNesting)
        {
            builder.Append(nest.Name).Append('.');
        }

        return builder.Append(model.TypeName).Append(model.IsEvent ? ".event.g.cs" : model.IsSettings ? ".settings.g.cs" : model.IsData ? ".data.g.cs" : model.IsWindowState ? ".window.g.cs" : model.IsImportSettings ? ".import.g.cs" : model.IsList ? ".list.g.cs" : ".component.g.cs").ToString();
    }

    // -----------------------------------------------------------------------------------------
    // Interpretation
    // -----------------------------------------------------------------------------------------

    /// <summary>A component's, an event's or a list's, named in full in a game or a package.</summary>
    private static void Output(SourceProductionContext spc, ComponentResult result, bool full)
    {
        foreach (Diagnostic diagnostic in result.Diagnostics)
        {
            spc.ReportDiagnostic(diagnostic);
        }

        if (result.Model is { } model)
        {
            spc.AddSource(HintName(model), Emit(model, full));
        }
    }

    private static void Output(SourceProductionContext spc, ComponentResult result)
    {
        foreach (Diagnostic diagnostic in result.Diagnostics)
        {
            spc.ReportDiagnostic(diagnostic);
        }

        if (result.Model is { } model)
        {
            spc.AddSource(HintName(model), Emit(model));
        }
    }

    /// <summary>The first field of <paramref name="type"/> that holds what has no fixed size, named as code names it (an auto-property by its own name); null for none.</summary>
    private static (string Name, string Type, Location? Location)? ManagedMember(INamedTypeSymbol type)
    {
        foreach (IFieldSymbol field in type.GetMembers().OfType<IFieldSymbol>())
        {
            if (field.IsStatic || field.IsConst || field.Type.IsUnmanagedType)
            {
                continue;
            }

            ISymbol named = field.AssociatedSymbol ?? field;
            return (named.Name, field.Type.ToDisplayString(), named.Locations.FirstOrDefault());
        }

        return null;
    }

    internal static ComponentResult Interpret(GeneratorAttributeSyntaxContext context, DescribedKind kind)
    {
        var diagnostics = new List<Diagnostic>();

        if (context.TargetSymbol is not INamedTypeSymbol type)
        {
            return new ComponentResult(null, diagnostics.ToImmutableArray());
        }

        Location location = context.TargetNode.GetLocation();

        if (!type.IsUnmanagedType)
        {
            // Settings say which member holds what no fixed-size struct can, and that a class could.
            diagnostics.Add(kind == DescribedKind.Settings && ManagedMember(type) is { } member
                ? Diagnostic.Create(Diagnostics.SettingsStructNotFixed, member.Location ?? location, type.Name, member.Name, member.Type)
                : Diagnostic.Create(Diagnostics.DescribedComponentMustBeUnmanaged, location, type.ToDisplayString()));
            return new ComponentResult(null, diagnostics.ToImmutableArray());
        }

        ImmutableArray<TypeNest> nesting = BuildNesting(type, diagnostics, location);
        if (nesting.IsDefault)
        {
            return new ComponentResult(null, diagnostics.ToImmutableArray());
        }

        var fields = new List<DescribedField>();
        var hints = new List<DescribedHint>();
        Collect(type, prefix: string.Empty, access: string.Empty, depth: 0, fields, hints, diagnostics, location, sameAssembly: true);

        // A text lives while a component or a list holds it, and what these are kept as holds none.
        if (kind is not (DescribedKind.Component or DescribedKind.List))
        {
            foreach (DescribedField text in fields.Where(field => field.Kind == "Text").ToList())
            {
                diagnostics.Add(Diagnostic.Create(Diagnostics.SharedTextNotHeld, location, text.Name, type.Name));
                fields.Remove(text);
            }
        }

        // A marker, with no fields at all, is a tag, which the attribute registers as it does any
        // component; only fields of which none could be described are the mistake worth a warning.
        if (fields.Count == 0 && type.GetMembers().OfType<IFieldSymbol>().Any(field => !field.IsStatic && !field.IsConst && !field.IsImplicitlyDeclared))
        {
            diagnostics.Add(Diagnostic.Create(
                Diagnostics.NothingToDescribe,
                location,
                type.Name));
        }

        string? name = context.Attributes
            .SelectMany(attribute => attribute.NamedArguments)
            .Where(pair => pair.Key == "Name")
            .Select(pair => pair.Value.Value as string)
            .FirstOrDefault();

        // A project's settings: their page's title, the file the title makes unless they say one, and
        // the file of the settings whose page theirs is under.
        string? title = null;
        string? file = null;
        string? parent = null;
        if (kind == DescribedKind.Settings)
        {
            (title, file, parent, string? refused) = SettingsPages.Of(type, context.Attributes.FirstOrDefault());
            if (Abyss.Core.ProjectSettingsNames.WhyNot(title, file) is { } why)
            {
                diagnostics.Add(Diagnostic.Create(Diagnostics.SettingsMisnamed, location, type.Name, why));
            }

            if (refused is not null)
            {
                diagnostics.Add(Diagnostic.Create(Diagnostics.SettingsParentUnusable, location, type.Name, refused));
            }
        }

        // A kind of data asset: its title, and where Create offers it.
        string? dataTitle = null;
        string? dataMenu = null;
        if (kind == DescribedKind.Data)
        {
            dataTitle = (context.Attributes.FirstOrDefault()?.ConstructorArguments.FirstOrDefault().Value as string ?? string.Empty).Trim();
            dataMenu = context.Attributes
                .SelectMany(attribute => attribute.NamedArguments)
                .Where(pair => pair.Key == "Menu")
                .Select(pair => pair.Value.Value as string)
                .FirstOrDefault() ?? string.Empty;
            if (dataTitle.Length == 0)
            {
                diagnostics.Add(Diagnostic.Create(Diagnostics.DataAssetUntitled, location, type.Name));
            }
        }

        var model = new ComponentModel(
            type.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() : null,
            nesting,
            type.Name,
            name ?? type.Name,
            fields.ToImmutableArray(),
            hints.ToImmutableArray(),
            kind,
            named: name is not null,
            needsConstructor: Initialized(type) && !type.InstanceConstructors.Any(constructor => constructor.Parameters.Length == 0 && !constructor.IsImplicitlyDeclared),
            settingsTitle: title,
            settingsFile: file,
            settingsParent: parent,
            dataTitle: dataTitle,
            dataMenu: dataMenu);

        return new ComponentResult(model, diagnostics.ToImmutableArray());
    }

    /// <summary>
    /// Whether a field or property of the struct's own is given a value where it is declared -
    /// <c>public float GravityScale = 1f;</c> - which C# runs only in a constructor the struct
    /// declares, so the generated part declares one where the struct has none.
    /// </summary>
    private static bool Initialized(INamedTypeSymbol type) =>
        type.DeclaringSyntaxReferences
            .Select(reference => reference.GetSyntax())
            .OfType<TypeDeclarationSyntax>()
            .SelectMany(declaration => declaration.Members)
            .Any(member => member switch
            {
                FieldDeclarationSyntax field => !field.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.StaticKeyword) || modifier.IsKind(SyntaxKind.ConstKeyword))
                    && field.Declaration.Variables.Any(variable => variable.Initializer is not null),
                PropertyDeclarationSyntax property => !property.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.StaticKeyword))
                    && property.Initializer is not null,
                _ => false,
            });

    /// <summary>
    /// Walks the struct's fields, flattening anything nested and reporting the rest.
    /// </summary>
    /// <remarks>
    /// Accessibility matters: the generated code lives inside the struct, so its own private fields are
    /// reachable, but a nested struct's are not, and a nested struct from another assembly offers only
    /// its public ones; getting it wrong produces code that does not compile.
    /// <para>
    /// A field's <c>[Range]</c>, <c>[Tooltip]</c>, <c>[HideInInspector]</c> and
    /// <c>[FormerlySerializedAs]</c> are read on the way, on nested structs' fields as well as the
    /// component's, and kept under the field's dotted name, only for fields in the table, since a hint
    /// about any other would name nothing.
    /// </para>
    /// </remarks>
    private static void Collect(
        INamedTypeSymbol type,
        string prefix,
        string access,
        int depth,
        List<DescribedField> fields,
        List<DescribedHint> hints,
        List<Diagnostic> diagnostics,
        Location location,
        bool sameAssembly)
    {
        foreach (IFieldSymbol field in type.GetMembers().OfType<IFieldSymbol>())
        {
            if (field.IsStatic || field.IsConst || field.IsImplicitlyDeclared)
            {
                continue;
            }

            if (depth > 0 && !Reachable(field, sameAssembly))
            {
                continue;
            }

            string name = prefix.Length == 0 ? field.Name : $"{prefix}.{field.Name}";
            string path = access.Length == 0 ? field.Name : $"{access}.{field.Name}";
            Location at = field.Locations.FirstOrDefault() ?? location;

            // A fixed text is its room's bytes, its UTF-8 and zeros after, and a hint saying so, so
            // the inspector shows a box to type in and a file writes the text it holds.
            if (TextRoomOf(field.Type) is { } room)
            {
                fields.Add(new DescribedField(name, path, "U8", field.Type.ToDisplayString(), count: room));
                Hint(field, name, kind: null, hints, diagnostics, at, shown: FieldShown.Text);
                continue;
            }

            // A mask of the project's layers is its number, a bit a layer, and a hint saying so, so the
            // inspector shows the layers to tick; which layers meet which is a number a layer.
            if (field.Type.ToDisplayString() == LayerMaskName)
            {
                fields.Add(new DescribedField(name, path, "U32", LayerMaskName));
                Hint(field, name, kind: null, hints, diagnostics, at, shown: FieldShown.LayerMask);
                continue;
            }

            if (field.Type.ToDisplayString() == LayerMatrixName)
            {
                fields.Add(new DescribedField(name, path, "U32", LayerMatrixName, count: 32));
                Hint(field, name, kind: null, hints, diagnostics, at, shown: FieldShown.LayerMatrix);
                continue;
            }

            // A player of a networked game is the one whole number every copy of the game knows them by,
            // which a replicated component holds to say whose something is. Its only field is the one the
            // compiler makes for its positional member, which no walk of its fields finds.
            if (field.Type.ToDisplayString() == NetPlayerName)
            {
                fields.Add(new DescribedField(name, path, "U64", NetPlayerName));
                Hint(field, name, "U64", hints, diagnostics, at);
                continue;
            }

            // A reference to an asset is one field of two whole numbers, its identity's halves, and a
            // hint saying what it names, so the inspector shows a slot rather than two numbers.
            // A reference to a data asset is a reference as a prefab's is, its hint naming the kind it
            // takes, so the inspector's slot takes only those.
            if (DataOf(field.Type) is { } named)
            {
                fields.Add(new DescribedField(name, path, "U64", field.Type.ToDisplayString(), count: 2));
                Hint(field, name, kind: null, hints, diagnostics, at, "Data", dataType: named.ToDisplayString());
                if (!named.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() == DataAttributeName))
                {
                    diagnostics.Add(Diagnostic.Create(Diagnostics.NoDataAsset, at, name, named.ToDisplayString()));
                }

                continue;
            }

            // An entity is one whole number, the one the engine knows it by, and a hint saying so, so
            // the inspector shows a slot and a scene writes the entity's scene id.
            if (IsEntityRef(field.Type))
            {
                fields.Add(new DescribedField(name, path, "U64", field.Type.ToDisplayString(), count: 1));
                Hint(field, name, kind: null, hints, diagnostics, at, shown: FieldShown.Entity);
                continue;
            }

            // A string of the game's is three whole numbers, its table's identity's halves and its
            // entry's, and a hint saying so, so the inspector shows a slot it is picked in and a file
            // writes its table, its entry and its name.
            if (field.Type.ToDisplayString() == LocalizedStringName)
            {
                fields.Add(new DescribedField(name, path, "U64", field.Type.ToDisplayString(), count: 3));
                Hint(field, name, kind: null, hints, diagnostics, at, shown: FieldShown.Localized);
                continue;
            }

            // A reference to a file of a package's own kind, its hint naming the ending its slot takes.
            if (field.Type.ToDisplayString() == FileRefName)
            {
                fields.Add(new DescribedField(name, path, "U64", field.Type.ToDisplayString(), count: 2));
                Hint(field, name, kind: null, hints, diagnostics, at, "File", fileKind: FileKindOf(field));
                continue;
            }

            if (AssetOf(field.Type) is { } asset)
            {
                fields.Add(new DescribedField(name, path, "U64", field.Type.ToDisplayString(), count: 2));
                Hint(field, name, kind: null, hints, diagnostics, at, asset);
                continue;
            }

            // A fixed list is its count and each item of its room, Points.Count and Points[0], an item
            // that is a struct flattened as any struct is - Points[0].X - and a hint saying how many
            // it has room for, so the inspector shows one list.
            if (ListOf(field.Type) is { } list && depth < MaximumDepth)
            {
                int hinted = hints.Count;
                int warned = diagnostics.Count;
                fields.Add(new DescribedField(name + ".Count", path + ".CountSlot", "I32", "int"));
                bool described = true;
                for (int index = 0; index < list.Capacity && described; index++)
                {
                    string item = $"{name}[{index.ToString(CultureInfo.InvariantCulture)}]";
                    string reach = $"{path}.Slot({index.ToString(CultureInfo.InvariantCulture)})";
                    described = Item(list.Item, item, reach);

                    // What an item's struct holds that cannot be described is said once, for the first.
                    if (index == 0)
                    {
                        warned = diagnostics.Count;
                    }
                    else
                    {
                        diagnostics.RemoveRange(warned, diagnostics.Count - warned);
                    }
                }

                if (described)
                {
                    // The list's own hint goes before its items', as a struct's does.
                    int count = hints.Count;
                    Hint(field, name, kind: null, hints, diagnostics, at, list: list.Capacity);
                    if (hints.Count > count)
                    {
                        DescribedHint own = hints[count];
                        hints.RemoveAt(count);
                        hints.Insert(hinted, own);
                    }

                    continue;
                }

                fields.RemoveAll(described => described.Name == name + ".Count" || described.Name.StartsWith(name + "[", StringComparison.Ordinal));
                hints.RemoveRange(hinted, hints.Count - hinted);
            }

            // An enum is its number, as its underlying type is stored, and a hint naming its members,
            // so the inspector shows a list to pick from.
            if (field.Type is INamedTypeSymbol { TypeKind: TypeKind.Enum, EnumUnderlyingType: { } underlying } enumeration
                && KindOf(underlying) is { } number)
            {
                fields.Add(new DescribedField(name, path, number, field.Type.ToDisplayString()));
                Hint(field, name, number, hints, diagnostics, at, choices: MembersOf(enumeration), flags: IsFlags(enumeration));
                continue;
            }

            if (field.Type is not INamedTypeSymbol { TypeKind: TypeKind.Enum } && KindOf(field.Type) is { } kind)
            {
                fields.Add(new DescribedField(name, path, kind, field.Type.ToDisplayString()));
                Hint(field, name, kind, hints, diagnostics, at);
                continue;
            }

            if (depth < MaximumDepth
                && field.Type is INamedTypeSymbol nested
                && nested.TypeKind == TypeKind.Struct
                && nested.IsUnmanagedType)
            {
                int before = fields.Count;
                int hinted = hints.Count;
                Collect(
                    nested,
                    name,
                    path,
                    depth + 1,
                    fields,
                    hints,
                    diagnostics,
                    location,
                    SymbolEqualityComparer.Default.Equals(nested.ContainingAssembly, type.ContainingAssembly));

                if (fields.Count > before)
                {
                    // The struct's own hint goes before those of the fields inside it, so the
                    // table reads in the order the source does.
                    int count = hints.Count;
                    Hint(field, name, kind: null, hints, diagnostics, at);
                    if (hints.Count > count)
                    {
                        DescribedHint own = hints[count];
                        hints.RemoveAt(count);
                        hints.Insert(hinted, own);
                    }

                    continue;
                }
            }

            diagnostics.Add(Diagnostic.Create(
                Diagnostics.UndescribableField,
                field.Locations.FirstOrDefault() ?? location,
                name,
                field.Type.ToDisplayString()));
        }

        // One item of a fixed list, under its own name: a number or a flag, an enum with its members,
        // or a struct flattened; false for anything else, which leaves the list undescribed.
        bool Item(ITypeSymbol item, string name, string path)
        {
            if (item is INamedTypeSymbol { TypeKind: TypeKind.Enum, EnumUnderlyingType: { } underlying } enumeration && KindOf(underlying) is { } number)
            {
                fields.Add(new DescribedField(name, path, number, item.ToDisplayString()));
                hints.Add(new DescribedHint(name, null, null, false, ImmutableArray<string>.Empty, choices: MembersOf(enumeration), flags: IsFlags(enumeration)));
                return true;
            }

            if (item is not INamedTypeSymbol { TypeKind: TypeKind.Enum } && KindOf(item) is { } kind)
            {
                fields.Add(new DescribedField(name, path, kind, item.ToDisplayString()));
                return true;
            }

            if (item is INamedTypeSymbol { TypeKind: TypeKind.Struct, IsUnmanagedType: true } nested && depth + 1 < MaximumDepth)
            {
                int before = fields.Count;
                Collect(nested, name, path, depth + 1, fields, hints, diagnostics, location, SymbolEqualityComparer.Default.Equals(nested.ContainingAssembly, type.ContainingAssembly));
                return fields.Count > before;
            }

            return false;
        }
    }

    /// <summary>How many bytes a fixed text has room for - <c>FixedText64</c> is 64 - or null for any other type.</summary>
    private static int? TextRoomOf(ITypeSymbol type) => type.ToDisplayString() switch
    {
        "Abyss.Core.FixedText32" => 32,
        "Abyss.Core.FixedText64" => 64,
        "Abyss.Core.FixedText128" => 128,
        "Abyss.Core.FixedText256" => 256,
        _ => null,
    };

    /// <summary>
    /// A fixed list's room and what it holds - <c>FixedList64&lt;Vector2&gt;</c> is 64 and
    /// <c>Vector2</c> - or null for any other type. Known by its name, as the attributes are.
    /// </summary>
    private static (int Capacity, ITypeSymbol Item)? ListOf(ITypeSymbol type) =>
        type is INamedTypeSymbol { IsGenericType: true, TypeArguments.Length: 1 } named
        && named.ContainingNamespace?.ToDisplayString() == "Abyss.Core"
        && named.Name switch
        {
            "FixedList8" => 8,
            "FixedList16" => 16,
            "FixedList32" => 32,
            "FixedList64" => 64,
            "FixedList128" => 128,
            _ => 0,
        } is var capacity and > 0
            ? (capacity, named.TypeArguments[0])
            : null;

    /// <summary>
    /// Reads what a field's attributes say about showing it and what it was called, and keeps it if
    /// anything is left once a range that cannot bound the field has been reported and dropped. An
    /// old name that is empty, a path, or the name the field has now says nothing, and is passed over.
    /// </summary>
    /// <param name="field">The field, whose attributes are read.</param>
    /// <param name="name">Its dotted name in the table.</param>
    /// <param name="kind">Its kind if it is a single value; null if it holds a struct.</param>
    /// <param name="hints">Where a hint goes.</param>
    /// <param name="diagnostics">Where a complaint goes.</param>
    /// <param name="location">Where the complaint points.</param>
    private static void Hint(
        IFieldSymbol field,
        string name,
        string? kind,
        List<DescribedHint> hints,
        List<Diagnostic> diagnostics,
        Location location,
        string? asset = null,
        ImmutableArray<(string Name, long Value, ImmutableArray<string> Was)> choices = default,
        bool flags = false,
        int list = 0,
        string? dataType = null,
        string? fileKind = null,
        FieldShown shown = FieldShown.Plain)
    {
        (double Min, double Max)? range = null;
        string? tooltip = null;
        bool hidden = false;
        ImmutableArray<string>.Builder former = ImmutableArray.CreateBuilder<string>();
        (bool Alpha, bool Hdr)? color = null;

        // A quaternion flattened to its four numbers is a turn, shown as angles and animated whole.
        if (shown == FieldShown.Plain && kind is null && field.Type.ToDisplayString() == "System.Numerics.Quaternion")
        {
            shown = FieldShown.Turn;
        }

        // A color flattened to its four numbers is shown as one, its alpha picked, unless its [ColorUsage] says not.
        if (kind is null && field.Type.ToDisplayString() == ColorName)
        {
            color = (true, false);
        }

        // An old name is the field's own, not a path; the table names it under the struct it is in,
        // by the struct's name now, so a struct renamed too is found by its own attribute first.
        int dot = name.LastIndexOf('.');
        string prefix = dot < 0 ? string.Empty : name.Substring(0, dot + 1);

        foreach (AttributeData attribute in field.GetAttributes())
        {
            switch (attribute.AttributeClass?.ToDisplayString())
            {
                case RangeAttributeName when attribute.ConstructorArguments.Length == 2:
                    double min = Number(attribute.ConstructorArguments[0]);
                    double max = Number(attribute.ConstructorArguments[1]);

                    if (WhyNotRange(kind, field.Type, min, max) is { } why)
                    {
                        diagnostics.Add(Diagnostic.Create(Diagnostics.RangeCannotBound, location, name, why));
                    }
                    else
                    {
                        range = (min, max);
                    }

                    break;

                case TooltipAttributeName when attribute.ConstructorArguments.Length == 1:
                    tooltip = attribute.ConstructorArguments[0].Value as string;
                    break;

                case HideAttributeName:
                    hidden = true;
                    break;

                case ColorUsageAttributeName:
                    string held = field.Type.ToDisplayString();
                    if (held == ColorName)
                    {
                        bool alpha = attribute.ConstructorArguments.Length < 1 || attribute.ConstructorArguments[0].Value is not false;
                        bool hdr = attribute.ConstructorArguments.Length > 1 && attribute.ConstructorArguments[1].Value is true;
                        color = (alpha, hdr);
                    }
                    else
                    {
                        diagnostics.Add(Diagnostic.Create(Diagnostics.ColorUsageNoColor, location, name, held));
                    }

                    break;

                case FormerlyAttributeName when attribute.ConstructorArguments.Length == 1:
                    if (attribute.ConstructorArguments[0].Value is string { Length: > 0 } old
                        && old.IndexOf('.') < 0
                        && old != field.Name)
                    {
                        former.Add(prefix + old);
                    }

                    break;

                default:
                    break;
            }
        }

        if (tooltip is { Length: 0 })
        {
            tooltip = null;
        }

        bool local = IsProcessLocal(field.Type)
            || field.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() == ProcessLocalAttributeName);
        if (range is not null || tooltip is not null || hidden || former.Count > 0 || asset is not null || !choices.IsDefaultOrEmpty || flags || list > 0 || shown != FieldShown.Plain || color is not null || local)
        {
            hints.Add(new DescribedHint(name, range, tooltip, hidden, former.ToImmutable(), asset, choices, flags, list, dataType, fileKind, color, shown, local));
        }
    }

    /// <summary>Why a range cannot bound a field, or null if it can.</summary>
    /// <remarks>
    /// The same three refusals <c>World.RegisterComponent</c> makes of a table written by hand, so
    /// what the generator lets through is always registered.
    /// </remarks>
    private static string? WhyNotRange(string? kind, ITypeSymbol type, double min, double max)
    {
        if (kind is null or "Bool" or "Text")
        {
            return $"it holds a {type.ToDisplayString()}, and a range is for a number";
        }

        if (double.IsNaN(min) || double.IsInfinity(min) || double.IsNaN(max) || double.IsInfinity(max) || min > max)
        {
            return "it needs two finite numbers, the smaller first";
        }

        if (kind is not ("F32" or "F64") && Math.Ceiling(min) > Math.Floor(max))
        {
            return $"no whole number lies between {Literal(min)} and {Literal(max)}";
        }

        return null;
    }

    private static double Number(TypedConstant constant) =>
        constant.Value is { } value ? Convert.ToDouble(value, CultureInfo.InvariantCulture) : double.NaN;

    /// <summary>A double as C# reads it back exactly.</summary>
    private static string Literal(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    private static bool Reachable(IFieldSymbol field, bool sameAssembly) =>
        field.DeclaredAccessibility switch
        {
            Accessibility.Public => true,
            Accessibility.Internal or Accessibility.ProtectedOrInternal => sameAssembly,
            _ => false,
        };

    /// <summary>
    /// The engine's number kinds and its flag, and nothing else: an entity is only described by the engine.
    /// </summary>
    /// <remarks>
    /// <c>char</c> is absent: it is a letter, not a number, and the engine has no kind that shows
    /// one. A field of one is reported and skipped.
    /// </remarks>
    private static string? KindOf(ITypeSymbol type) => type.ToDisplayString() == SharedTextName ? "Text" : type.SpecialType switch
    {
        SpecialType.System_Single => "F32",
        SpecialType.System_Double => "F64",
        SpecialType.System_Int32 => "I32",
        SpecialType.System_UInt32 => "U32",
        SpecialType.System_Int64 => "I64",
        SpecialType.System_UInt64 => "U64",
        SpecialType.System_Byte => "U8",
        SpecialType.System_SByte => "I8",
        SpecialType.System_Int16 => "I16",
        SpecialType.System_UInt16 => "U16",
        SpecialType.System_Boolean => "Bool",
        _ => null,
    };

    /// <summary>An enum's members, by name and number, in the order it declares them.</summary>
    /// <remarks>An unsigned enum's number past <see cref="long.MaxValue"/> is kept as its bits, which is what the field holds.</remarks>
    private static ImmutableArray<(string Name, long Value, ImmutableArray<string> Was)> MembersOf(INamedTypeSymbol enumeration) =>
        enumeration.GetMembers()
            .OfType<IFieldSymbol>()
            .Where(member => member.HasConstantValue)
            .Select(member => (
                member.Name,
                member.ConstantValue is ulong large ? unchecked((long)large) : Convert.ToInt64(member.ConstantValue, CultureInfo.InvariantCulture),
                FormerNamesOf(member)))
            .ToImmutableArray();

    /// <summary>
    /// The names an enum's member had, which a file written before it was renamed holds it by:
    /// <c>[FormerlySerializedAs]</c> on the member, as on a field.
    /// </summary>
    private static ImmutableArray<string> FormerNamesOf(IFieldSymbol member) =>
        member.GetAttributes()
            .Where(attribute => attribute.AttributeClass?.ToDisplayString() == FormerlyAttributeName && attribute.ConstructorArguments.Length == 1)
            .Select(attribute => attribute.ConstructorArguments[0].Value as string)
            .Where(old => old is { Length: > 0 } && old != member.Name)
            .Select(old => old!)
            .ToImmutableArray();

    /// <summary>Whether an enum says <c>[Flags]</c>: its values are bits to be held together.</summary>
    private static bool IsFlags(INamedTypeSymbol enumeration) =>
        enumeration.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() == "System.FlagsAttribute");

    /// <summary>
    /// Whether what a field of this type holds is a number that means something only in this running copy of the game: a
    /// type marked <c>[ProcessLocal]</c> - an entity, a shared text, a mesh's number - or a fixed list of one.
    /// </summary>
    private static bool IsProcessLocal(ITypeSymbol type) =>
        type.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() == ProcessLocalAttributeName)
        || (ListOf(type) is { } list && IsProcessLocal(list.Item));

    /// <summary>Whether a field's type is the engine's <c>EntityRef</c>, known by its full name as a prefab reference is.</summary>
    private static bool IsEntityRef(ITypeSymbol type) => type.ToDisplayString() == EntityRefName;

    /// <summary>The kind of data asset an <c>AssetRef&lt;T&gt;</c> names - <c>T</c> - or null for any other type.</summary>
    private static ITypeSymbol? DataOf(ITypeSymbol type) =>
        type is INamedTypeSymbol { IsGenericType: true, Name: "AssetRef", TypeArguments.Length: 1 } named
        && named.ContainingNamespace?.ToDisplayString() == "Abyss.Core"
            ? named.TypeArguments[0]
            : null;

    /// <summary>The ending a <c>FileRef</c> field's <c>[FileKind]</c> says its slot takes, or null for any file.</summary>
    private static string? FileKindOf(IFieldSymbol field) =>
        field.GetAttributes()
            .Where(attribute => attribute.AttributeClass?.ToDisplayString() == FileKindAttributeName)
            .Select(attribute => attribute.ConstructorArguments.FirstOrDefault().Value as string)
            .FirstOrDefault(ending => ending is { Length: > 0 });

    /// <summary>The kind of asset a reference field names, as <c>FieldAsset</c> spells it, or null for a type that is no reference.</summary>
    /// <remarks>
    /// Known by its name, as the attributes are: the generator cannot reference the engine, and a
    /// struct of the same name elsewhere is not the engine's.
    /// </remarks>
    private static string? AssetOf(ITypeSymbol type) => type.ToDisplayString() switch
    {
        PrefabRefName => "Prefab",
        AudioClipRefName => "Audio",
        SceneRefName => "Scene",
        _ => null,
    };

    private static ImmutableArray<TypeNest> BuildNesting(
        INamedTypeSymbol type,
        List<Diagnostic> diagnostics,
        Location location)
    {
        ImmutableArray<TypeNest> nesting = Nesting.Of(type, out ImmutableArray<INamedTypeSymbol> notPartial);
        if (notPartial.Length > 0)
        {
            diagnostics.Add(Diagnostic.Create(Diagnostics.ComponentMustBePartial, location, notPartial[0].Name));
            return default;
        }

        return nesting;
    }

    // -----------------------------------------------------------------------------------------
    // Emission
    // -----------------------------------------------------------------------------------------

    private static string Emit(ComponentModel model, bool full = false)
    {
        var writer = new IndentedWriter();
        writer.Line("// <auto-generated/>");
        writer.Line("#nullable enable");
        writer.Blank();

        if (model.ContainingNamespace is { } ns)
        {
            writer.Line($"namespace {ns};");
            writer.Blank();
        }

        foreach (TypeNest nest in model.TypeNesting)
        {
            writer.Line($"partial {nest.Keyword} {nest.Name}");
            writer.Open();
        }

        writer.Line("/// <summary>Where this component's fields are, measured rather than assumed.</summary>");
        writer.Line($"public static global::System.ReadOnlySpan<global::Abyss.Core.ComponentFieldSpec> AbyssFields => AbyssFieldTable;");
        writer.Blank();

        writer.Line("/// <summary>What this component's fields say about how an inspector shows them.</summary>");
        writer.Line("public static global::System.ReadOnlySpan<global::Abyss.Core.FieldHint> AbyssHints => AbyssHintTable;");
        writer.Blank();

        if (model.NeedsConstructor)
        {
            writer.Line("/// <summary>A new one, each field as its initializer says: what Add Component, a scene load and a spawn give it.</summary>");
            writer.Line($"public {model.TypeName}()");
            writer.Open();
            writer.Close();
            writer.Blank();
        }

        if (model.IsData)
        {
            writer.Line("/// <summary>Registers this kind of data asset, field table, hints and all, as Create offers it and its files name it, and what a new one starts as: its fields' initializers, or zero.</summary>");
            writer.Line($"public static global::Abyss.Core.ComponentType<{model.TypeName}> Register(global::Abyss.Core.World world, string? name = null) =>");
            writer.Indent();
            writer.Line($"world.RegisterDataAsset<{model.TypeName}>(AbyssFields, AbyssHints, name ?? {Quote(model.GameName)}, {Quote(model.DataTitle!)}, {Quote(model.DataMenu!)}, new {model.TypeName}());");
            writer.Outdent();
            writer.Blank();
        }
        else if (model.IsWindowState)
        {
            writer.Line("/// <summary>Registers this editor window's state, field table, hints and all, and what it starts as: its fields' initializers, or zero.</summary>");
            writer.Line($"public static global::Abyss.Core.ComponentType<{model.TypeName}> Register(global::Abyss.Core.World world, string? name = null) =>");
            writer.Indent();
            writer.Line($"world.RegisterWindowState<{model.TypeName}>(AbyssFields, AbyssHints, name ?? {Quote(model.GameName)}, new {model.TypeName}());");
            writer.Outdent();
            writer.Blank();
        }
        else if (model.IsImportSettings)
        {
            writer.Line("/// <summary>Registers this importer's settings, field table, hints and all, and what they start as: their fields' initializers, or zero.</summary>");
            writer.Line($"public static global::Abyss.Core.ComponentType<{model.TypeName}> Register(global::Abyss.Core.World world, string? name = null) =>");
            writer.Indent();
            writer.Line($"world.RegisterImportSettings<{model.TypeName}>(AbyssFields, AbyssHints, name ?? {Quote(model.GameName)}, new {model.TypeName}());");
            writer.Outdent();
            writer.Blank();
        }
        else if (model.IsSettings)
        {
            writer.Line("/// <summary>Registers these settings, field table, hints and all, as the page and the file they are, and the resource they are from now on: what their fields' initializers say.</summary>");
            writer.Line($"public static global::Abyss.Core.ResourceType<{model.TypeName}> Register(global::Abyss.Core.World world, string? name = null) =>");
            writer.Indent();
            string parent = model.SettingsParent is null ? string.Empty : $", parent: {Quote(model.SettingsParent)}";
            writer.Line($"world.RegisterSettings<{model.TypeName}>(AbyssFields, AbyssHints, name ?? {Quote(model.GameName)}, {Quote(model.SettingsTitle!)}, {Quote(model.SettingsFile!)}, new {model.TypeName}(){parent});");
            writer.Outdent();
            writer.Blank();
        }
        else if (model.IsList)
        {
            writer.Line("/// <summary>Registers the list this is the item of, its field table, hints and all, and what a new item starts as: its fields' initializers, or zero.</summary>");
            writer.Line($"public static global::Abyss.Core.ListType<{model.TypeName}> Register(global::Abyss.Core.World world, string? name = null) =>");
            writer.Indent();
            writer.Line($"world.RegisterList<{model.TypeName}>(AbyssFields, AbyssHints, name ?? {Quote(full ? model.GameName : model.ComponentName)}, new {model.TypeName}());");
            writer.Outdent();
            writer.Blank();
        }
        else
        {
            writer.Line(model.IsEvent
                ? "/// <summary>Registers this animation event, field table, hints and all.</summary>"
                : "/// <summary>Registers this component, field table, hints and all, and what a new one starts as: its fields' initializers, or zero.</summary>");
            writer.Line($"public static global::Abyss.Core.ComponentType<{model.TypeName}> Register(global::Abyss.Core.World world, string? name = null) =>");
            writer.Indent();
            writer.Line(model.IsEvent
                ? $"world.RegisterAnimationEvent<{model.TypeName}>(AbyssFields, AbyssHints, name ?? {Quote(full ? model.GameName : model.ComponentName)});"
                : $"world.RegisterComponent<{model.TypeName}>(AbyssFields, AbyssHints, name ?? {Quote(full ? model.GameName : model.ComponentName)}, new {model.TypeName}());");
            writer.Outdent();
            writer.Blank();
        }

        EmitHints(writer, model.Hints);

        writer.Line("private static readonly global::Abyss.Core.ComponentFieldSpec[] AbyssFieldTable = BuildAbyssFieldTable();");
        writer.Blank();

        writer.Line("private static global::Abyss.Core.ComponentFieldSpec[] BuildAbyssFieldTable()");
        writer.Open();

        if (model.Fields.Length == 0)
        {
            writer.Line("return [];");
        }
        else
        {
            writer.Line("// Every offset below is measured from a real value of this struct, so the table is");
            writer.Line("// whatever the runtime actually laid out rather than what anybody expected it to.");
            writer.Line($"{model.TypeName} probe = default;");
            writer.Line($"ref byte origin = ref global::System.Runtime.CompilerServices.Unsafe.As<{model.TypeName}, byte>(ref probe);");
            writer.Blank();
            writer.Line("return");
            writer.OpenCollection();

            foreach (DescribedField field in model.Fields)
            {
                writer.Line(
                    $"new({Quote(field.Name)}, " +
                    $"(int)global::System.Runtime.CompilerServices.Unsafe.ByteOffset(ref origin, " +
                    $"ref global::System.Runtime.CompilerServices.Unsafe.As<{field.TypeName}, byte>(ref probe.{field.Path})), " +
                    $"global::Abyss.Core.FieldKind.{field.Kind}, {field.Count}),");
            }

            writer.CloseCollection();
        }

        writer.Close();

        foreach (TypeNest _ in model.TypeNesting)
        {
            writer.Close();
        }

        return writer.ToString();
    }

    /// <summary>The hints as the table the generated <c>Register</c> hands over.</summary>
    private static void EmitHints(IndentedWriter writer, ImmutableArray<DescribedHint> hints)
    {
        if (hints.Length == 0)
        {
            writer.Line("private static readonly global::Abyss.Core.FieldHint[] AbyssHintTable = [];");
            writer.Blank();
            return;
        }

        writer.Line("private static readonly global::Abyss.Core.FieldHint[] AbyssHintTable =");
        writer.OpenCollection();

        foreach (DescribedHint hint in hints)
        {
            var said = new List<string>();
            if (hint.Range is { } range)
            {
                said.Add($"Range = new global::Abyss.Core.FieldRange({Literal(range.Min)}d, {Literal(range.Max)}d)");
            }

            if (hint.Tooltip is { } tooltip)
            {
                said.Add($"Tooltip = {Quote(tooltip)}");
            }

            if (hint.Hidden)
            {
                said.Add("Hidden = true");
            }

            if (hint.FormerNames.Length > 0)
            {
                said.Add($"FormerNames = new string[] {{ {string.Join(", ", hint.FormerNames.Select(Quote))} }}");
            }

            if (hint.Asset is { } asset)
            {
                said.Add($"Asset = global::Abyss.Core.FieldAsset.{asset}");
            }

            if (hint.Choices.Length > 0)
            {
                said.Add($"Choices = new global::Abyss.Core.FieldChoice[] {{ {string.Join(", ", hint.Choices.Select(Choice))} }}");
            }

            if (hint.Flags)
            {
                said.Add("Flags = true");
            }

            if (hint.List > 0)
            {
                said.Add($"List = {hint.List.ToString(CultureInfo.InvariantCulture)}");
            }

            if (hint.LayerMask)
            {
                said.Add("LayerMask = true");
            }

            if (hint.LayerMatrix)
            {
                said.Add("LayerMatrix = true");
            }

            if (hint.Text)
            {
                said.Add("Text = true");
            }

            if (hint.DataType is { } kind)
            {
                said.Add($"DataType = {Quote(kind)}");
            }

            if (hint.FileKind is { } ending)
            {
                said.Add($"FileKind = {Quote(ending)}");
            }

            if (hint.Entity)
            {
                said.Add("Entity = true");
            }

            if (hint.ProcessLocal)
            {
                said.Add("ProcessLocal = true");
            }

            if (hint.Localized)
            {
                said.Add("Localized = true");
            }

            if (hint.Color is { } usage)
            {
                said.Add($"Color = new global::Abyss.Core.FieldColor({(usage.Alpha ? "true" : "false")}, {(usage.Hdr ? "true" : "false")})");
            }

            if (hint.Turn)
            {
                said.Add("Turn = true");
            }

            writer.Line($"new({Quote(hint.Name)}) {{ {string.Join(", ", said)} }},");
        }

        writer.CloseCollection();
        writer.Blank();
    }

    /// <summary>A string as a C# literal, whatever is in it: a tooltip can hold a quote or a line break.</summary>
    private static string Quote(string value) => SymbolDisplay.FormatLiteral(value, quote: true);

    /// <summary>One member of an enum a field holds, as the hint names it: its name, its number and the names it had.</summary>
    private static string Choice((string Name, long Value, ImmutableArray<string> Was) choice)
    {
        string made = $"new global::Abyss.Core.FieldChoice({Quote(choice.Name)}, {choice.Value.ToString(CultureInfo.InvariantCulture)}L)";
        return choice.Was.IsDefaultOrEmpty
            ? made
            : $"{made} {{ FormerNames = new string[] {{ {string.Join(", ", choice.Was.Select(Quote))} }} }}";
    }

    /// <summary>What interpreting one struct produced: a model, some complaints, or both.</summary>
    internal readonly struct ComponentResult
    {
        internal ComponentResult(ComponentModel? model, ImmutableArray<Diagnostic> diagnostics)
        {
            Model = model;
            Diagnostics = diagnostics;
        }

        internal ComponentModel? Model { get; }

        internal ImmutableArray<Diagnostic> Diagnostics { get; }
    }
}
