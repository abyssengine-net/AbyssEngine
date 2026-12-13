using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Abyss.SourceGenerators;

/// <summary>
/// Generates registration helpers and chunk loops for methods marked <c>[AbyssSystem]</c>.
/// </summary>
/// <remarks>
/// A system's access is written once. Declared terms and the body that reads and writes the spans
/// must agree, and nothing downstream can check it: the conflict analysis trusts the declaration, so
/// a system that declares <c>Read</c> and then writes goes undetected. Deriving the terms from the
/// signature removes the chance to disagree. The per-entity loop is its own method, never inside a
/// scope holding a borrow, since the JIT optimizes less inside an exception-handling region.
/// </remarks>
[Generator(Microsoft.CodeAnalysis.LanguageNames.CSharp)]
public sealed class SystemGenerator : IIncrementalGenerator
{
    private const string AttributeName = "Abyss.Core.AbyssSystemAttribute";
    private const string ContextType = "Abyss.Core.SystemContext";

    /// <summary>The step each system's model comes out of, named for the tests that check it is cached.</summary>
    private const string SystemsStep = "Systems";

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<Result> systems = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                AttributeName,
                predicate: static (node, _) => node is MethodDeclarationSyntax,
                transform: static (ctx, _) => Interpret(ctx))
            .Where(static result => result is not null)
            .WithTrackingName(SystemsStep)!;

        context.RegisterSourceOutput(systems, static (spc, result) =>
        {
            foreach (Diagnostic diagnostic in result.Diagnostics)
            {
                spc.ReportDiagnostic(diagnostic);
            }

            if (result.Model is { } model)
            {
                spc.AddSource(HintName(model), Emit(model));
            }
        });
    }

    private static string HintName(SystemModel model)
    {
        var builder = new StringBuilder();
        if (model.ContainingNamespace is { } ns)
        {
            builder.Append(ns).Append('.');
        }

        foreach (TypeNest nest in model.TypeNesting)
        {
            builder.Append(nest.Name.Replace('<', '_').Replace('>', '_').Replace(',', '_'))
                   .Append('.');
        }

        return builder.Append(model.MethodName).Append(".g.cs").ToString();
    }

    // -----------------------------------------------------------------------------------------
    // Interpretation
    // -----------------------------------------------------------------------------------------

    private static Result Interpret(GeneratorAttributeSyntaxContext context)
    {
        if (context.TargetSymbol is not IMethodSymbol method)
        {
            return Result.Empty;
        }

        var diagnostics = ImmutableArray.CreateBuilder<Diagnostic>();
        Location location = method.Locations.FirstOrDefault() ?? Location.None;

        if (!method.IsStatic)
        {
            diagnostics.Add(Diagnostic.Create(Diagnostics.MustBeStatic, location, method.Name));
        }

        if (method.IsGenericMethod)
        {
            diagnostics.Add(Diagnostic.Create(Diagnostics.MustNotBeGeneric, location, method.Name));
        }

        if (!method.ReturnsVoid)
        {
            diagnostics.Add(Diagnostic.Create(Diagnostics.MustReturnVoid, location, method.Name));
        }

        ImmutableArray<TypeNest> nesting = BuildNesting(method.ContainingType, diagnostics, location);
        ImmutableArray<SystemParameter> parameters =
            InterpretParameters(method, diagnostics, out bool sawEntity, out bool sawChunk);

        if (sawEntity && sawChunk)
        {
            diagnostics.Add(Diagnostic.Create(Diagnostics.MixedForms, location, method.Name));
        }

        // A system touching only resources is legitimate - a clock advancing, say, and so is an input
        // system touching neither, which reads the devices and sets the step's inputs. Any other
        // touching neither components nor resources does nothing at all.
        bool sawResource = parameters.Any(p => p.Role == ParameterRole.Resource);
        if (!sawEntity && !sawChunk && !sawResource && !ResolveFlag(context, "Input"))
        {
            diagnostics.Add(Diagnostic.Create(Diagnostics.MustHaveAComponent, location, method.Name));
        }

        ReportDuplicateComponents(method, parameters, diagnostics, location);

        // A predicted system runs again over the steps a correction asks for, which only the fixed
        // systems are run for; an input system sets the inputs those runs take, and is never run again.
        bool predicted = ResolveFlag(context, "Predicted");
        if (predicted && (!ResolveFlag(context, "Fixed") || ResolveFlag(context, "Input")))
        {
            diagnostics.Add(Diagnostic.Create(Diagnostics.PredictedNotFixed, location, method.Name));
        }

        bool parallel = ResolveFlag(context, "Parallel");
        if (parallel)
        {
            ReportParallelMisuse(method, parameters, sawEntity || sawChunk, diagnostics, location);
        }

        // Reported separately from the errors below: this one is advisory, and emitting the code
        // anyway is the point - the system works, it is merely slower than it needs to be.
        ImmutableArray<Diagnostic> advisory = ImmutableArray<Diagnostic>.Empty;
        if (sawEntity && !sawChunk && !IsAggressivelyInlined(method))
        {
            advisory = ImmutableArray.Create(Diagnostic.Create(
                Diagnostics.ShouldBeAggressivelyInlined,
                location,
                method.Name));
        }

        if (diagnostics.Count > 0)
        {
            return new Result(null, diagnostics.ToImmutable());
        }

        var model = new SystemModel(
            containingNamespace: method.ContainingNamespace.IsGlobalNamespace
                ? null
                : method.ContainingNamespace.ToDisplayString(),
            typeNesting: nesting,
            methodName: method.Name,
            systemName: ResolveName(context, method),
            parameters: parameters,
            isChunkForm: sawChunk,
            isParallel: parallel,
            isFixed: ResolveFlag(context, "Fixed"),
            isInput: ResolveFlag(context, "Input"),
            isPredicted: predicted);

        return new Result(model, advisory);
    }

    /// <summary>Whether the method already asks the JIT to inline it aggressively.</summary>
    private static bool IsAggressivelyInlined(IMethodSymbol method)
    {
        const int AggressiveInlining = 256;

        foreach (AttributeData attribute in method.GetAttributes())
        {
            if (attribute.AttributeClass?.ToDisplayString()
                != "System.Runtime.CompilerServices.MethodImplAttribute")
            {
                continue;
            }

            foreach (TypedConstant argument in attribute.ConstructorArguments)
            {
                if (argument.Value is int options && (options & AggressiveInlining) != 0)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static string ResolveName(GeneratorAttributeSyntaxContext context, IMethodSymbol method)
    {
        foreach (AttributeData attribute in context.Attributes)
        {
            foreach (KeyValuePair<string, TypedConstant> argument in attribute.NamedArguments)
            {
                if (argument.Key == "Name" && argument.Value.Value is string name && name.Length > 0)
                {
                    return name;
                }
            }
        }

        return $"{method.ContainingType.Name}.{method.Name}";
    }

    /// <summary>Whether the attribute sets one of its flags - <c>Parallel = true</c>, <c>Fixed = true</c>.</summary>
    private static bool ResolveFlag(GeneratorAttributeSyntaxContext context, string flag)
    {
        foreach (AttributeData attribute in context.Attributes)
        {
            foreach (KeyValuePair<string, TypedConstant> argument in attribute.NamedArguments)
            {
                if (argument.Key == flag && argument.Value.Value is true)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>The context's members a slice is refused, as <c>SystemContext</c> refuses them.</summary>
    private static readonly HashSet<string> RefusedInParallel = new(System.StringComparer.Ordinal)
    {
        "Commands", "Gizmos", "Assets", "Scenes", "Services", "Events", "ResourceMut",
        "Input", "InputOf", "Text", "TextOf", "Localization", "Network", "ForEachChunkParallel",
    };

    /// <summary>
    /// What a parallel system cannot do, found while it is still being written rather than on the
    /// frame it first runs: write a resource, have no chunks, or use what a slice's context refuses.
    /// </summary>
    /// <remarks>
    /// The body is read for <c>context.Commands</c> and its like by name alone. Passing the context
    /// on to another method hides it from this, and the context refuses it there when it runs.
    /// </remarks>
    private static void ReportParallelMisuse(
        IMethodSymbol method,
        ImmutableArray<SystemParameter> parameters,
        bool touchesComponents,
        ImmutableArray<Diagnostic>.Builder diagnostics,
        Location location)
    {
        if (!touchesComponents)
        {
            diagnostics.Add(Diagnostic.Create(Diagnostics.ParallelNeedsComponents, location, method.Name));
        }

        foreach (SystemParameter parameter in parameters)
        {
            if (parameter.Role == ParameterRole.Resource && parameter.Writes)
            {
                diagnostics.Add(Diagnostic.Create(
                    Diagnostics.ParallelCannotWriteResource,
                    location,
                    method.Name,
                    parameter.ComponentType));
            }
        }

        IParameterSymbol? context = method.Parameters.FirstOrDefault(p =>
            Strip(p.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)) == ContextType);
        if (context is null)
        {
            return;
        }

        foreach (SyntaxReference reference in method.DeclaringSyntaxReferences)
        {
            foreach (MemberAccessExpressionSyntax access in reference.GetSyntax()
                .DescendantNodes()
                .OfType<MemberAccessExpressionSyntax>())
            {
                if (access.Expression is IdentifierNameSyntax { Identifier.ValueText: var name }
                    && name == context.Name
                    && RefusedInParallel.Contains(access.Name.Identifier.ValueText))
                {
                    diagnostics.Add(Diagnostic.Create(
                        Diagnostics.ParallelRefusesContextMember,
                        access.GetLocation(),
                        method.Name,
                        access.Name.Identifier.ValueText));
                }
            }
        }
    }

    private static ImmutableArray<TypeNest> BuildNesting(
        INamedTypeSymbol? type,
        ImmutableArray<Diagnostic>.Builder diagnostics,
        Location location)
    {
        if (type is null)
        {
            return ImmutableArray<TypeNest>.Empty;
        }

        ImmutableArray<TypeNest> nesting = Nesting.Of(type, out ImmutableArray<INamedTypeSymbol> notPartial);
        foreach (INamedTypeSymbol closed in notPartial)
        {
            diagnostics.Add(Diagnostic.Create(Diagnostics.ContainingTypeMustBePartial, location, closed.Name));
        }

        return nesting;
    }

    private static ImmutableArray<SystemParameter> InterpretParameters(
        IMethodSymbol method,
        ImmutableArray<Diagnostic>.Builder diagnostics,
        out bool sawEntity,
        out bool sawChunk)
    {
        var parameters = ImmutableArray.CreateBuilder<SystemParameter>();
        sawEntity = false;
        sawChunk = false;

        foreach (IParameterSymbol parameter in method.Parameters)
        {
            ITypeSymbol type = parameter.Type;
            string fullName = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

            if (Strip(fullName) == ContextType)
            {
                parameters.Add(new SystemParameter(ParameterRole.Context, null, writes: false));
                continue;
            }

            if (TryReadResource(type, out ITypeSymbol? resource, out bool resourceWrites))
            {
                RequireUnmanaged(resource!, parameter, diagnostics);
                parameters.Add(new SystemParameter(
                    ParameterRole.Resource,
                    resource!.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                    resourceWrites));
                continue;
            }

            if (TryReadBevy(fullName, out string? bevy, out bool bevyChunk))
            {
                sawChunk |= bevyChunk;
                sawEntity |= !bevyChunk;
                parameters.Add(new SystemParameter(
                    bevyChunk ? ParameterRole.Chunk : ParameterRole.Entity,
                    bevy,
                    writes: false,
                    bevy: bevy));
                continue;
            }

            if (TryReadList(type, out ITypeSymbol? item, out bool listWrites, out bool wholeChunk))
            {
                sawChunk |= wholeChunk;
                sawEntity |= !wholeChunk;
                RequireUnmanaged(item!, parameter, diagnostics);
                parameters.Add(new SystemParameter(
                    wholeChunk ? ParameterRole.Chunk : ParameterRole.Entity,
                    item!.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                    listWrites,
                    isList: true));
                continue;
            }

            if (TryReadSpan(type, out ITypeSymbol? element, out bool spanWrites))
            {
                sawChunk = true;
                RequireUnmanaged(element!, parameter, diagnostics);
                parameters.Add(new SystemParameter(
                    ParameterRole.Chunk,
                    element!.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                    spanWrites));
                continue;
            }

            if (parameter.RefKind is RefKind.Ref or RefKind.In or RefKind.RefReadOnlyParameter)
            {
                sawEntity = true;
                RequireUnmanaged(type, parameter, diagnostics);
                parameters.Add(new SystemParameter(
                    ParameterRole.Entity,
                    fullName,
                    writes: parameter.RefKind == RefKind.Ref));
                continue;
            }

            diagnostics.Add(Diagnostic.Create(
                Diagnostics.UnsupportedParameter,
                parameter.Locations.FirstOrDefault() ?? Location.None,
                parameter.Name,
                method.Name));
        }

        return parameters.ToImmutable();
    }

    private static void RequireUnmanaged(
        ITypeSymbol type,
        IParameterSymbol parameter,
        ImmutableArray<Diagnostic>.Builder diagnostics)
    {
        if (type.IsUnmanagedType)
        {
            return;
        }

        diagnostics.Add(Diagnostic.Create(
            Diagnostics.ComponentMustBeUnmanaged,
            parameter.Locations.FirstOrDefault() ?? Location.None,
            type.ToDisplayString()));
    }

    /// <summary>Recognizes <c>Res&lt;T&gt;</c> and <c>ResMut&lt;T&gt;</c>.</summary>
    /// <remarks>
    /// Resources get wrapper types rather than an attribute or a naming convention because a
    /// resource and a component are both just a struct - nothing about `in Gravity` says which
    /// one is meant, and guessing wrong would silently declare the wrong access.
    /// </remarks>
    private static bool TryReadResource(ITypeSymbol type, out ITypeSymbol? resource, out bool writes)
    {
        resource = null;
        writes = false;

        if (type is not INamedTypeSymbol { IsGenericType: true, TypeArguments.Length: 1 } named)
        {
            return false;
        }

        string definition = named.ConstructedFrom
            .ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

        switch (Strip(definition))
        {
            case "Abyss.Core.Res<T>":
                resource = named.TypeArguments[0];
                writes = false;
                return true;

            case "Abyss.Core.ResMut<T>":
                resource = named.TypeArguments[0];
                writes = true;
                return true;

            default:
                return false;
        }
    }

    /// <summary>
    /// Recognizes one of Bevy's components read through a view of its own: an entity's children,
    /// <c>ChildrenView</c> a row's and <c>ChildrenColumn</c> a chunk's, and its name, <c>NameView</c>
    /// and <c>NameColumn</c>. Each is read, never written.
    /// </summary>
    private static bool TryReadBevy(string fullName, out string? bevy, out bool wholeChunk)
    {
        (bevy, wholeChunk) = Strip(fullName) switch
        {
            "Abyss.Core.ChildrenView" => ("Children", false),
            "Abyss.Core.ChildrenColumn" => ("Children", true),
            "Abyss.Core.NameView" => ("Name", false),
            "Abyss.Core.NameColumn" => ("Name", true),
            _ => ((string?)null, false),
        };

        return bevy is not null;
    }

    /// <summary>
    /// Recognizes a list: <c>DynamicList&lt;T&gt;</c> and <c>ReadOnlyDynamicList&lt;T&gt;</c>, each
    /// row's, and <c>ListColumn&lt;T&gt;</c> and <c>ReadOnlyListColumn&lt;T&gt;</c>, a chunk's.
    /// </summary>
    private static bool TryReadList(ITypeSymbol type, out ITypeSymbol? item, out bool writes, out bool wholeChunk)
    {
        item = null;
        writes = false;
        wholeChunk = false;

        if (type is not INamedTypeSymbol { IsGenericType: true, TypeArguments.Length: 1 } named)
        {
            return false;
        }

        switch (Strip(named.ConstructedFrom.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)))
        {
            case "Abyss.Core.DynamicList<T>":
                writes = true;
                break;
            case "Abyss.Core.ReadOnlyDynamicList<T>":
                break;
            case "Abyss.Core.ListColumn<T>":
                writes = true;
                wholeChunk = true;
                break;
            case "Abyss.Core.ReadOnlyListColumn<T>":
                wholeChunk = true;
                break;
            default:
                return false;
        }

        item = named.TypeArguments[0];
        return true;
    }

    private static bool TryReadSpan(ITypeSymbol type, out ITypeSymbol? element, out bool writes)
    {
        element = null;
        writes = false;

        if (type is not INamedTypeSymbol { IsGenericType: true, TypeArguments.Length: 1 } named)
        {
            return false;
        }

        string definition = named.ConstructedFrom
            .ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

        switch (Strip(definition))
        {
            case "System.Span<T>":
                element = named.TypeArguments[0];
                writes = true;
                return true;

            case "System.ReadOnlySpan<T>":
                element = named.TypeArguments[0];
                writes = false;
                return true;

            default:
                return false;
        }
    }

    private static void ReportDuplicateComponents(
        IMethodSymbol method,
        ImmutableArray<SystemParameter> parameters,
        ImmutableArray<Diagnostic>.Builder diagnostics,
        Location location)
    {
        var seen = new HashSet<string>();
        foreach (SystemParameter parameter in parameters)
        {
            if (parameter.ComponentType is { } component && !seen.Add(component))
            {
                diagnostics.Add(Diagnostic.Create(
                    Diagnostics.DuplicateComponent,
                    location,
                    component,
                    method.Name));
            }
        }
    }

    private static string Strip(string fullyQualified) =>
        fullyQualified.StartsWith("global::", System.StringComparison.Ordinal)
            ? fullyQualified.Substring("global::".Length)
            : fullyQualified;

    // -----------------------------------------------------------------------------------------
    // Emission
    // -----------------------------------------------------------------------------------------

    private static string Emit(SystemModel model)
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

        EmitRegistration(writer, model);
        writer.Blank();
        EmitRunner(writer, model);

        foreach (TypeNest _ in model.TypeNesting)
        {
            writer.Close();
        }

        return writer.ToString();
    }

    private static void EmitRegistration(IndentedWriter writer, SystemModel model)
    {
        List<SystemParameter> components = model.Components.ToList();
        List<SystemParameter> resources = model.Resources.ToList();
        List<string> names = BuildParameterNames([.. components, .. resources]);
        List<string> resourceNames = names.Skip(components.Count).ToList();

        string terms = string.Join(
            ", ",
            components.Select((c, i) => $"{names[i]}.{(c.Writes ? "Write" : "Read")}()"));

        string resourceTerms = string.Join(
            ", ",
            resources.Select((r, i) => $"{resourceNames[i]}.{(r.Writes ? "Write" : "Read")}()"));

        writer.Line("/// <summary>");
        writer.Line($"/// Registers <see cref=\"{model.MethodName}\"/> with a schedule, using the access derived");
        writer.Line(
            model.IsInput ? "/// from its signature, among the schedule's input systems, which set the players' controls at the start of each fixed step."
            : model.IsPredicted ? "/// from its signature, among the schedule's fixed systems, which run at the game's fixed rate, as a predicted one."
            : model.IsFixed ? "/// from its signature, among the schedule's fixed systems, which run at the game's fixed rate."
            : "/// from its signature.");
        writer.Line("/// </summary>");
        writer.Line("[global::System.CodeDom.Compiler.GeneratedCode(\"Abyss.SourceGenerators\", \"1.0\")]");
        writer.Line($"public static global::Abyss.Core.SystemId Add{model.MethodName}(");
        writer.Line("    global::Abyss.Core.Schedule schedule,");

        for (int i = 0; i < components.Count; i++)
        {
            // One of Bevy's components read through a view is asked for as Bevy describes it: world.Children().
            string registered = components[i].Bevy is not null ? "global::Abyss.Core.ComponentLayout"
                : components[i].IsList ? $"global::Abyss.Core.ListType<{components[i].ComponentType}>"
                : $"global::Abyss.Core.ComponentType<{components[i].ComponentType}>";
            writer.Line($"    {registered} {names[i]},");
        }

        for (int i = 0; i < resources.Count; i++)
        {
            writer.Line(
                $"    global::Abyss.Core.ResourceType<{resources[i].ComponentType}> {resourceNames[i]},");
        }

        writer.Line("    global::System.ReadOnlySpan<global::Abyss.Core.QueryFilter> filters = default,");

        // `bool?` rather than `bool`, so leaving it unset means "let the schedule decide" exactly
        // as it does for a hand-written Add. A generated helper that passed `false` would silently
        // suppress change marking for a system writing an engine-owned component, and the symptom -
        // the entity stops moving after the first frame - is a long way from the cause.
        writer.Line("    bool? markChanged = null,");
        writer.Line("    global::Abyss.Core.StructuralAccess structural = default)");
        writer.Open();
        // A fixed system goes in the schedule's fixed systems, an input system in its input systems;
        // each phase is its own of that phase too.
        writer.Line(
            model.IsPredicted ? "global::Abyss.Core.SystemId id = schedule.Fixed.Add("
            : model.IsInput ? "return schedule.Input.Add("
            : model.IsFixed ? "return schedule.Fixed.Add("
            : "return schedule.Add(");
        writer.Line($"    {Quote(model.SystemName)},");
        writer.Line($"    [{terms}],");
        writer.Line("    filters,");
        writer.Line($"    [{resourceTerms}],");
        writer.Line($"    {model.MethodName}__Run,");
        writer.Line("    markChanged,");
        writer.Line("    structural);");
        if (model.IsPredicted)
        {
            writer.Line("schedule.Fixed.Predict(id);");
            writer.Line("return id;");
        }

        writer.Close();
    }

    /// <summary>
    /// Names the generated registration parameters after their component types.
    /// </summary>
    /// <remarks>
    /// <c>AddIntegrate(schedule, position, velocity)</c> reads; <c>AddIntegrate(schedule,
    /// component0, component1)</c> does not, and the order of two same-typed arguments is exactly
    /// the kind of thing a reader needs help with. Falls back to an indexed name where the
    /// derived one would collide or is a keyword - two components can share a short name when
    /// they come from different namespaces.
    /// </remarks>
    private static List<string> BuildParameterNames(List<SystemParameter> components)
    {
        var names = new List<string>(components.Count);
        var taken = new HashSet<string>(System.StringComparer.Ordinal)
            { "schedule", "filters", "markChanged", "structural", "id" };

        for (int i = 0; i < components.Count; i++)
        {
            string full = components[i].ComponentType!;
            int lastDot = full.LastIndexOf('.');
            string shortName = lastDot >= 0 ? full.Substring(lastDot + 1) : full;

            string candidate = shortName.Length > 0
                ? char.ToLowerInvariant(shortName[0]) + shortName.Substring(1)
                : $"component{i}";

            if (Keywords.Contains(candidate) || !taken.Add(candidate))
            {
                candidate = $"component{i}";
                taken.Add(candidate);
            }

            names.Add(candidate);
        }

        return names;
    }

    private static readonly HashSet<string> Keywords = new(System.StringComparer.Ordinal)
    {
        "base", "bool", "byte", "char", "class", "const", "decimal", "default", "delegate",
        "double", "else", "enum", "event", "false", "fixed", "float", "for", "foreach", "if",
        "in", "int", "interface", "lock", "long", "namespace", "new", "null", "object", "out",
        "override", "params", "private", "protected", "public", "readonly", "ref", "return",
        "sbyte", "sealed", "short", "static", "string", "struct", "switch", "this", "true",
        "try", "typeof", "uint", "ulong", "ushort", "using", "virtual", "void", "while",
    };

    private static void EmitRunner(IndentedWriter writer, SystemModel model)
    {
        List<SystemParameter> components = model.Components.ToList();
        bool wantsContext = model.Parameters.Any(p => p.Role == ParameterRole.Context);

        writer.Line("[global::System.CodeDom.Compiler.GeneratedCode(\"Abyss.SourceGenerators\", \"1.0\")]");
        writer.Line($"private static void {model.MethodName}__Run(global::Abyss.Core.SystemContext context)");
        writer.Open();

        if (components.Count == 0)
        {
            // Resource-only: there are no chunks to walk, so the body runs once per frame. A
            // chunk loop here would simply never execute.
            EmitChunkFormCall(writer, model, components, wantsContext);
            writer.Close();
            return;
        }

        if (model.IsParallel)
        {
            // The same loop over a chunk, given a slice of one by whichever thread took it.
            writer.Line($"context.ForEachChunkParallel({model.MethodName}__Chunk);");
            writer.Close();
            writer.Blank();
            EmitChunkMethodHeader(writer);
            writer.Line(
                $"private static void {model.MethodName}__Chunk(" +
                "global::Abyss.Core.Chunk chunk, in global::Abyss.Core.SystemContext context)");
            writer.Open();
            if (model.IsChunkForm)
            {
                EmitChunkFormCall(writer, model, components, wantsContext);
            }
            else
            {
                EmitEntityLoop(writer, model, components);
            }

            writer.Close();
            return;
        }

        writer.Line("foreach (var chunk in context.Chunks)");
        writer.Open();

        if (model.IsChunkForm)
        {
            EmitChunkFormCall(writer, model, components, wantsContext);
        }
        else
        {
            writer.Line($"{model.MethodName}__Chunk(chunk, in context);");
        }

        writer.Close();
        writer.Close();

        if (model.IsChunkForm)
        {
            return;
        }

        writer.Blank();
        EmitChunkMethodHeader(writer);
        writer.Line(
            $"private static void {model.MethodName}__Chunk(" +
            "global::Abyss.Core.Chunk chunk, in global::Abyss.Core.SystemContext context)");
        writer.Open();
        EmitEntityLoop(writer, model, components);
        writer.Close();
    }

    private static void EmitChunkMethodHeader(IndentedWriter writer)
    {
        writer.Line("/// <remarks>");
        writer.Line("/// Kept out of the caller so the per-entity loop never sits inside the scope that holds");
        writer.Line("/// the system's borrow: the JIT optimizes less aggressively inside an exception-handling");
        writer.Line("/// region.");
        writer.Line("/// </remarks>");
        writer.Line("[global::System.CodeDom.Compiler.GeneratedCode(\"Abyss.SourceGenerators\", \"1.0\")]");
        writer.Line("[global::System.Runtime.CompilerServices.MethodImpl(");
        writer.Line("    global::System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]");
    }

    /// <summary>The columns of a chunk as spans, and the method called for each row.</summary>
    private static void EmitEntityLoop(IndentedWriter writer, SystemModel model, List<SystemParameter> components)
    {
        for (int i = 0; i < components.Count; i++)
        {
            SystemParameter component = components[i];
            writer.Line($"var column{i} = {ColumnOf(component, i)};");
        }

        writer.Blank();
        writer.Line("for (int i = 0; i < column0.Length; i++)");
        writer.Open();
        writer.Line($"{model.MethodName}({BuildEntityArguments(model)});");
        writer.Close();
    }

    private static void EmitChunkFormCall(
        IndentedWriter writer,
        SystemModel model,
        List<SystemParameter> components,
        bool wantsContext)
    {
        var arguments = new List<string>();
        int column = 0;
        int resource = 0;

        foreach (SystemParameter parameter in model.Parameters)
        {
            switch (parameter.Role)
            {
                case ParameterRole.Context:
                    arguments.Add("in context");
                    break;

                case ParameterRole.Resource:
                    arguments.Add(ResourceArgument(parameter, resource++));
                    break;

                default:
                    arguments.Add(ColumnOf(parameter, column));
                    column++;
                    break;
            }
        }

        _ = components;
        _ = wantsContext;
        writer.Line($"{model.MethodName}({string.Join(", ", arguments)});");
    }

    private static string BuildEntityArguments(SystemModel model)
    {
        var arguments = new List<string>();
        int column = 0;
        int resource = 0;

        foreach (SystemParameter parameter in model.Parameters)
        {
            switch (parameter.Role)
            {
                case ParameterRole.Context:
                    arguments.Add("in context");
                    break;

                case ParameterRole.Resource:
                    arguments.Add(ResourceArgument(parameter, resource++));
                    break;

                default:
                    arguments.Add(parameter.IsList || parameter.Bevy is not null ? $"column{column}[i]" : parameter.Writes
                        ? $"ref column{column}[i]"
                        : $"in column{column}[i]");
                    column++;
                    break;
            }
        }

        return string.Join(", ", arguments);
    }

    /// <summary>How a chunk is asked for one parameter's column: its spans, its lists, or one of Bevy's components' views.</summary>
    private static string ColumnOf(SystemParameter parameter, int column) => parameter.Bevy switch
    {
        "Children" => $"chunk.GetChildren({column})",
        "Name" => $"chunk.GetNames({column})",
        _ => $"chunk.{Accessor(parameter)}<{parameter.ComponentType}>({column})",
    };

    /// <summary>What a chunk is asked for one parameter's column with: its spans, or its lists.</summary>
    private static string Accessor(SystemParameter parameter) => parameter.IsList
        ? parameter.Writes ? "GetLists" : "GetReadOnlyLists"
        : parameter.Writes ? "GetSpan" : "GetReadOnlySpan";

    private static string ResourceArgument(SystemParameter parameter, int index)
    {
        string accessor = parameter.Writes ? "ResourceMut" : "Resource";
        return $"context.{accessor}<{parameter.ComponentType}>({index})";
    }

    private static string Quote(string value) => SymbolDisplay.FormatLiteral(value, quote: true);

    /// <summary>
    /// A system's model and what was said of it. Equal when both are, so an edit elsewhere leaves the
    /// system's code cached rather than written again.
    /// </summary>
    private sealed class Result : IEquatable<Result>
    {
        internal static readonly Result Empty = new(null, ImmutableArray<Diagnostic>.Empty);

        internal Result(SystemModel? model, ImmutableArray<Diagnostic> diagnostics)
        {
            Model = model;
            Diagnostics = diagnostics;
        }

        internal SystemModel? Model { get; }

        internal ImmutableArray<Diagnostic> Diagnostics { get; }

        public bool Equals(Result? other) =>
            other is not null && Equals(Model, other.Model) && Diagnostics.SequenceEqual(other.Diagnostics);

        public override bool Equals(object? obj) => Equals(obj as Result);

        public override int GetHashCode() => Model?.GetHashCode() ?? Diagnostics.Length;
    }
}
