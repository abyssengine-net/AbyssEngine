using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Abyss.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Abyss.SourceGenerators;

/// <summary>
/// Refuses game and package code that loads an asset by a string instead of the key the build writes
/// for it (<see cref="Diagnostics.LoadedByAString"/>): every load taking a path, address or label (the
/// world's, its scene loader's, a scene file opened, a shader read) and any key made from a string.
/// For a literal string it suggests the key that loads it, or why the file has none. It also refuses
/// a project model's blend shape named by a literal string where the build writes the shape's key
/// (<see cref="Diagnostics.ShapeByAString"/>), and warns of a shader's value or texture named by one where the build writes
/// its key (<see cref="Diagnostics.ShaderValueByAString"/>).
/// </summary>
/// <remarks>
/// <para>
/// Only keys are allowed, since a string names a file only until someone moves, renames or forgets to
/// tick it, and a built game packs only what is addressable or reached by its scenes; a key becomes a
/// build error when it no longer loads anything. Data a game keeps about an asset (a save) holds the
/// key's identity, which <c>PrefabAddress.FromId(id)</c> turns back into a key.
/// </para>
/// <para>
/// The editor's and engine's own calls are unaffected: the path-based loads are theirs, built outside a
/// game, and only game and package code is held to keys. It reads the same sidecars as the keys, through
/// <see cref="AddressSidecars"/>.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class AddressAnalyzer : DiagnosticAnalyzer
{
    private const string AssetsProperty = "build_property.AbyssAssets";

    private const string ShadersProperty = "build_property.AbyssShaders";

    private const string KeyType = "Abyss.Core.AssetKey";

    private const string LabelType = "Abyss.Core.LabelName";

    /// <summary>What a model's blend shapes are set through, by a key or by a name.</summary>
    private const string ShapesType = "Abyss.Core.BlendShapes";

    /// <summary>What a material's values are set and read through by name, as well as by their keys.</summary>
    private const string WorldType = "Abyss.Core.World";

    private const string AccessType = "Abyss.Core.AssetAccess";

    /// <summary>The calls that name a material's value by a string.</summary>
    private static readonly HashSet<string> ByName = new(StringComparer.Ordinal)
    {
        "SetFloat", "SetInt", "SetVector", "SetColor", "SetMatrix", "SetWords", "SetTexture", "GetFloat", "GetInt", "GetVector", "WordsOf",
    };

    /// <summary>What a piece of a model is, as a string naming one is told.</summary>
    private const string Mesh = "mesh";

    private const string Material = "material";

    private const string Clip = "clip";

    /// <summary>What a string load is told a key of its kind is made from, from saved data.</summary>
    private const string FromData = "from saved data, a key is made from its identity: PrefabAddress.FromId(id)";

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Diagnostics.LoadedByAString, Diagnostics.ShapeByAString, Diagnostics.ShaderValueByAString);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(static start =>
        {
            var options = start.Options.AnalyzerConfigOptionsProvider.GlobalOptions;
            ProjectKind kind = Projects.KindOf(options);
            if (kind == ProjectKind.Other)
            {
                return;
            }

            options.TryGetValue(AssetsProperty, out string? assets);
            options.TryGetValue(ShadersProperty, out string? shaders);
            (string Path, string? Text)[] sidecars = [.. start.Options.AdditionalFiles
                .Where(file => file.Path.EndsWith(AddressSidecars.Extension, StringComparison.OrdinalIgnoreCase) || file.Path.EndsWith(AddressCodeNames.Localized, StringComparison.OrdinalIgnoreCase) || AddressSidecars.IsShader(file.Path))
                .Select(file => (file.Path, file.GetText(start.CancellationToken)?.ToString()))];
            var known = new Known(
                AddressSidecars.Read(sidecars, string.IsNullOrWhiteSpace(assets) ? null : assets!.Trim()),
                AddressSidecars.ReadShaders(sidecars, string.IsNullOrWhiteSpace(shaders) ? null : shaders!.Trim(), kind == ProjectKind.Package ? Projects.PackageIdOf(options) : null));
            start.RegisterOperationAction(operation => Loaded(operation, known), OperationKind.Invocation);
            start.RegisterOperationAction(operation => Made(operation, known), OperationKind.ObjectCreation);
            start.RegisterOperationAction(Taken, OperationKind.MethodReference);
            if (known.Shapes.Count > 0)
            {
                start.RegisterOperationAction(operation => Shaped(operation, known), OperationKind.PropertyReference, OperationKind.Invocation);
            }

            if (known.ShaderValues.Count > 0)
            {
                start.RegisterOperationAction(operation => Valued(operation, known), OperationKind.Invocation);
            }
        });
    }

    /// <summary>
    /// A shader's value or texture named by a string written as it is, set or read on a material by name, where a
    /// shader of the project's takes one of that name and the build writes its key. A warning, not an error: the
    /// string may name a value of a shader the game picks as it runs, which its key does not. A string the code
    /// works out is let be.
    /// </summary>
    private static void Valued(OperationAnalysisContext context, Known known)
    {
        var call = (IInvocationOperation)context.Operation;
        IMethodSymbol method = call.TargetMethod;
        if (method.ContainingType?.ToDisplayString() is not (WorldType or AccessType) || !ByName.Contains(method.Name))
        {
            return;
        }

        IArgumentOperation? named = call.Arguments.FirstOrDefault(argument => argument.Parameter is { Name: "name", Type.SpecialType: SpecialType.System_String });
        bool texture = method.Name == "SetTexture";
        if (named?.Value.ConstantValue is { HasValue: true, Value: string text } && known.ShaderValues.TryGetValue((text, texture), out List<(string Shader, string Key)>? keys))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Diagnostics.ShaderValueByAString,
                named.Value.Syntax.GetLocation(),
                text,
                texture ? "texture" : "value",
                string.Join(" and ", keys.Select(key => key.Shader).Distinct()),
                string.Join(" or ", keys.Select(key => key.Key))));
        }
    }

    /// <summary>
    /// A blend shape named by a string written as it is, set, read or asked of
    /// <c>BlendShapes</c>, where a model of the project's has a shape of that name, whose key names
    /// it. A string the code works out is let be: it names a shape of a model the game downloads.
    /// </summary>
    private static void Shaped(OperationAnalysisContext context, Known known)
    {
        (ISymbol? member, ImmutableArray<IArgumentOperation> arguments) = context.Operation switch
        {
            IPropertyReferenceOperation { Property.IsIndexer: true } indexer => ((ISymbol?)indexer.Property, indexer.Arguments),
            IInvocationOperation call => ((ISymbol?)call.TargetMethod, call.Arguments),
            _ => ((ISymbol?)null, ImmutableArray<IArgumentOperation>.Empty),
        };
        if (member?.ContainingType?.ToDisplayString() != ShapesType)
        {
            return;
        }

        IArgumentOperation? named = arguments.FirstOrDefault(argument => argument.Parameter?.Type.SpecialType == SpecialType.System_String);
        if (named?.Value.ConstantValue is { HasValue: true, Value: string text } && known.Shapes.TryGetValue(text, out List<(string Model, string Key)>? keys))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Diagnostics.ShapeByAString,
                named.Value.Syntax.GetLocation(),
                text,
                string.Join(" and ", keys.Select(key => key.Model).Distinct()),
                string.Join(" or ", keys.Select(key => key.Key))));
        }
    }

    /// <summary>A load by a string taken as a delegate, which is called with strings nobody sees here.</summary>
    private static void Taken(OperationAnalysisContext context)
    {
        IMethodSymbol method = ((IMethodReferenceOperation)context.Operation).Method;
        if (method.Parameters.Any(parameter => parameter.Type.SpecialType == SpecialType.System_String) && IsLoad(method))
        {
            context.ReportDiagnostic(Diagnostic.Create(Diagnostics.LoadedByAString, context.Operation.Syntax.GetLocation(), Given(method.Name)));
        }
    }

    /// <summary>What a load is told that is given a string the build cannot read.</summary>
    private static string Given(string method) =>
        $"{method} is given a string: a game loads an asset by the key the build writes for it — Addresses, Labels, Shaders — not by a string; {FromData}";

    /// <summary>What a string is checked against: the project's assets, their addresses, keys, clips and labels, and its shaders.</summary>
    private sealed class Known
    {
        internal Known(AddressProject project, List<AddressEntry> shaders)
        {
            Paths = project.Paths;
            Addresses = project.Addresses;
            Keys = AddressCodeNames.KeysByAddress(AddressCodeNames.Layout(project.Entries));
            foreach (AddressEntry entry in project.Entries)
            {
                ByPath[entry.Path] = entry;
                foreach (AddressMesh part in entry.Meshes)
                {
                    Pieces[entry.Address + "#" + part.Label] = Mesh;
                }

                foreach (AddressMaterial material in entry.Materials)
                {
                    Pieces[entry.Address + "#" + material.Label] = Material;
                }

                if (entry.Shapes.Count > 0 && Keys.TryGetValue(entry.Address, out string? model))
                {
                    foreach ((string shape, string name) in AddressCodeNames.ShapeNames(entry.Shapes))
                    {
                        if (!Shapes.TryGetValue(shape, out List<(string Model, string Key)>? keys))
                        {
                            Shapes[shape] = keys = [];
                        }

                        keys.Add((entry.Path, $"{model}.{AddressCodeNames.BlendShapes}.{name}"));
                    }
                }
            }

            foreach ((string label, string name) in AddressCodeNames.LabelNames(project.Labels))
            {
                Labels[label] = AddressCodeNames.Labels + "." + name;
            }

            AddressClass shaderKeys = AddressCodeNames.Layout(shaders, AddressCodeNames.Shaders);
            foreach (KeyValuePair<string, string> shader in AddressCodeNames.KeysByAddress(shaderKeys))
            {
                Shaders[shader.Key] = shader.Value;
            }

            foreach ((string name, string shader, bool texture, string key) in AddressCodeNames.ShaderKeys(shaderKeys))
            {
                if (!ShaderValues.TryGetValue((name, texture), out List<(string Shader, string Key)>? keys))
                {
                    ShaderValues[(name, texture)] = keys = [];
                }

                keys.Add((shader, key));
            }
        }

        internal HashSet<string> Paths { get; }

        internal HashSet<string> Addresses { get; }

        internal Dictionary<string, string> Keys { get; }

        /// <summary>
        /// What each piece of a model a key loads is, by its address, which <see cref="Keys"/> holds
        /// beside its clips: <c>door#Mesh0/Primitive0</c> a mesh, <c>door#Material0</c> a material.
        /// </summary>
        internal Dictionary<string, string> Pieces { get; } = new(StringComparer.Ordinal);

        internal Dictionary<string, AddressEntry> ByPath { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>The models with a blend shape of each name, by their paths, and the shape's key in each.</summary>
        internal Dictionary<string, List<(string Model, string Key)>> Shapes { get; } = new(StringComparer.Ordinal);

        internal Dictionary<string, string> Labels { get; } = new(StringComparer.Ordinal);

        internal Dictionary<string, string> Shaders { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>The shaders taking a value of each name, by their paths, and the value's key in each; textures apart.</summary>
        internal Dictionary<(string Name, bool Texture), List<(string Shader, string Key)>> ShaderValues { get; } = [];
    }

    /// <summary>A load given a string, said wherever it is.</summary>
    private static void Loaded(OperationAnalysisContext context, Known known)
    {
        var call = (IInvocationOperation)context.Operation;
        IMethodSymbol method = call.TargetMethod;

        // The string it loads by, first of its strings: a scene file is opened into a world given before it.
        IParameterSymbol? named = method.Parameters.FirstOrDefault(parameter => parameter.Type.SpecialType == SpecialType.System_String);
        if (named is null || !IsLoad(method))
        {
            return;
        }

        IArgumentOperation? first = call.Arguments.FirstOrDefault(argument => argument.Parameter?.Ordinal == named.Ordinal);
        string said = first?.Value.ConstantValue is { HasValue: true, Value: string text }
            ? Said(text, method.Name, known)
            : Given(method.Name);
        context.ReportDiagnostic(Diagnostic.Create(Diagnostics.LoadedByAString, (first?.Value.Syntax ?? call.Syntax).GetLocation(), said));
    }

    /// <summary>A key made from a string, said; the ones the build writes are in its code, which is not read here.</summary>
    private static void Made(OperationAnalysisContext context, Known known)
    {
        var made = (IObjectCreationOperation)context.Operation;
        if (made.Type is not INamedTypeSymbol type || !IsKey(type))
        {
            return;
        }

        IArgumentOperation? first = made.Arguments.FirstOrDefault(argument => argument.Value.Type?.SpecialType == SpecialType.System_String);
        if (first is null)
        {
            return;
        }

        // Checked as the load its kind is given to would be.
        string name = type.ToDisplayString();
        string key = name == LabelType ? "a label's name" : "a key";
        string loads = name switch
        {
            LabelType => "LoadPrefabs",
            "Abyss.Core.ShaderAddress" => "LoadShader",
            "Abyss.Core.ClipAddress" => "LoadClip",
            "Abyss.Core.MeshAddress" => "LoadMesh",
            "Abyss.Core.MaterialAddress" => "LoadMaterial",
            "Abyss.Core.FontAddress" => "SetFont",
            _ => "LoadPrefab",
        };
        string meant = first.Value.ConstantValue is { HasValue: true, Value: string text } && Meant(text, loads, known) is { } found
            ? $" — {found}"
            : string.Empty;
        context.ReportDiagnostic(Diagnostic.Create(
            Diagnostics.LoadedByAString,
            first.Value.Syntax.GetLocation(),
            $"{type.Name} is made from a string: {key} is the build's, written for each addressable asset{meant}; {FromData}"));
    }

    /// <summary>The load that takes a model's piece of <paramref name="kind"/>.</summary>
    private static string LoadOf(string kind) => kind switch
    {
        Mesh => "LoadMesh",
        Material => "LoadMaterial",
        _ => "LoadClip",
    };

    /// <summary>Whether a method loads, or finds, an asset by what its first string names.</summary>
    private static bool IsLoad(IMethodSymbol method)
    {
        string type = method.ContainingType?.ToDisplayString() ?? string.Empty;
        if (type is not ("Abyss.Core.AssetAccess" or "Abyss.Core.SceneAccess" or "Abyss.Core.World" or "Abyss.Core.Scenes.SceneLoader" or "Abyss.Core.Scenes.SceneFile"))
        {
            return false;
        }

        return method.Name is "LoadPrefab" or "LoadPrefabs" or "LoadImage" or "LoadMesh" or "LoadMaterial" or "LoadClip" or "LoadAudioClip" or "LoadShader" or "Addressed" or "Labeled"
            || (method.Name == "Load" && type is "Abyss.Core.SceneAccess" or "Abyss.Core.Scenes.SceneLoader")
            || (method.Name == "Open" && type == "Abyss.Core.Scenes.SceneFile");
    }

    /// <summary>Whether a type is a key's - one of the engine's, or a model's own the build writes - or a label's name.</summary>
    private static bool IsKey(INamedTypeSymbol type)
    {
        if (type.ToDisplayString() == LabelType)
        {
            return true;
        }

        for (INamedTypeSymbol? at = type; at is not null; at = at.BaseType)
        {
            if (at.ToDisplayString() == KeyType)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>What is said of a string written as it is: the key it most likely meant, or why there is none.</summary>
    private static string Said(string text, string method, Known known)
    {
        string loads = $"'{text}' is a string, and a game loads an asset by the key the build writes for it";
        return Meant(text, method, known) is { } meant ? $"{loads}: {meant}" : $"{loads}; {FromData}";
    }

    /// <summary>The key a string most likely meant, said, or why its file has none; null where nothing is near.</summary>
    private static string? Meant(string text, string method, Known known)
    {
        if (method is "LoadPrefabs" or "Labeled")
        {
            return known.Labels.TryGetValue(text, out string? label) ? $"{label} is '{text}'"
                : AddressCodeNames.Nearest(text, known.Labels.Keys) is { } close ? $"no addressable asset carries the label '{text}'; {known.Labels[close]} is '{close}'"
                : $"no addressable asset carries the label '{text}'";
        }

        if (method == "LoadShader")
        {
            return known.Shaders.TryGetValue(text, out string? shader) ? $"{shader} is '{text}'"
                : AddressCodeNames.Nearest(text, known.Shaders.Keys) is { } close ? $"no shader is '{text}'; {known.Shaders[close]} is '{close}'"
                : $"no shader is '{text}'";
        }

        int hash = text.IndexOf('#');
        string source = hash < 0 ? text : text.Substring(0, hash);
        string? piece = hash < 0 ? null : text.Substring(hash + 1);

        // By its address, or by its path where its file is addressable.
        string address = known.ByPath.TryGetValue(source, out AddressEntry? file) ? file.Address : source;
        string full = piece is null ? address : address + "#" + piece;
        // What a piece of a model this load takes: a mesh for a mesh load, a material for a material
        // load, and a clip for any other.
        string what = method switch
        {
            "LoadMesh" => Mesh,
            "LoadMaterial" => Material,
            _ => Clip,
        };
        string KindOf(string name) => known.Pieces.TryGetValue(name, out string? kind) ? kind : Clip;

        if (known.Keys.TryGetValue(full, out string? key))
        {
            // A piece of another kind than the load takes, whose key would not compile where it is.
            return piece is not null && KindOf(full) is var kind && kind != what
                ? $"{key} is '{text}', a {kind}, which {LoadOf(kind)} takes"
                : $"{key} is '{text}'";
        }

        if (piece is not null && known.Keys.TryGetValue(address, out key))
        {
            // A piece of the model mistyped: the nearest of its pieces of the kind the load takes.
            string within = address + "#";
            IEnumerable<string> pieces = known.Keys.Keys
                .Where(name => name.StartsWith(within, StringComparison.Ordinal) && KindOf(name) == what)
                .Select(name => name.Substring(within.Length));
            return AddressCodeNames.Nearest(piece, pieces) is { } part
                ? $"{key} has no {what} '{piece}'; {known.Keys[within + part]} is '{part}'"
                : $"{key} has no {what} '{piece}'";
        }

        if (known.Paths.Contains(source))
        {
            return $"'{source}' is not addressable, so it has no key: tick it Addressable, and its key is written as the game is built";
        }

        if (known.Addresses.Contains(source))
        {
            return $"'{source}' is the address of a file nothing loads by a key";
        }

        if (AddressCodeNames.Nearest(source, known.Addresses.Concat(known.Paths)) is { } near)
        {
            string nearest = known.ByPath.TryGetValue(near, out AddressEntry? found) ? found.Address : near;
            if (piece is not null && known.Keys.TryGetValue(nearest + "#" + piece, out key))
            {
                return $"no asset is '{source}'; {key} is '{near}#{piece}'";
            }

            return known.Keys.TryGetValue(nearest, out key) ? $"no asset is '{source}'; {key} is '{near}'" : $"no asset is '{source}'; the nearest is '{near}'";
        }

        return null;
    }
}
