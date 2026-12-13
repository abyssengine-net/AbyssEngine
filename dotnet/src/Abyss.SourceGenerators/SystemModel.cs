using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Abyss.SourceGenerators;

/// <summary>How a system parameter maps onto the engine's query model.</summary>
internal enum ParameterRole
{
    /// <summary>A component, one entity at a time (<c>ref T</c> / <c>in T</c>).</summary>
    Entity,

    /// <summary>A component, a whole chunk at a time (<c>Span&lt;T&gt;</c> / <c>ReadOnlySpan&lt;T&gt;</c>).</summary>
    Chunk,

    /// <summary>The <c>SystemContext</c>.</summary>
    Context,

    /// <summary>A resource (<c>Res&lt;T&gt;</c> or <c>ResMut&lt;T&gt;</c>).</summary>
    Resource,
}

/// <summary>One parameter of a system method, after interpretation.</summary>
internal sealed class SystemParameter
{
    internal SystemParameter(ParameterRole role, string? componentType, bool writes, bool isList = false, string? bevy = null)
    {
        Role = role;
        ComponentType = componentType;
        Writes = writes;
        IsList = isList;
        Bevy = bevy;
    }

    internal ParameterRole Role { get; }

    /// <summary>Fully qualified component or resource type, or null for the context.</summary>
    internal string? ComponentType { get; }

    internal bool Writes { get; }

    /// <summary>Whether it is a list component's item, reached as each row's list or as a chunk's lists.</summary>
    internal bool IsList { get; }

    /// <summary>
    /// For one of Bevy's components read through a view of its own, <c>Children</c> or <c>Name</c>,
    /// its name; null for any other parameter.
    /// </summary>
    internal string? Bevy { get; }
}

/// <summary>Everything the emitter needs about one system, with no Roslyn symbols retained.</summary>
/// <remarks>
/// Deliberately a plain value: an incremental generator caches the models it produces between
/// compilations, and holding a <see cref="ISymbol"/> in the cache keeps an entire compilation
/// alive. Equality is structural for the same reason - it is what lets the pipeline skip work
/// when nothing relevant changed.
/// </remarks>
internal sealed class SystemModel : IEquatable<SystemModel>
{
    internal SystemModel(
        string? containingNamespace,
        ImmutableArray<TypeNest> typeNesting,
        string methodName,
        string systemName,
        ImmutableArray<SystemParameter> parameters,
        bool isChunkForm,
        bool isParallel,
        bool isFixed = false,
        bool isInput = false,
        bool isPredicted = false)
    {
        ContainingNamespace = containingNamespace;
        TypeNesting = typeNesting;
        MethodName = methodName;
        SystemName = systemName;
        Parameters = parameters;
        IsChunkForm = isChunkForm;
        IsParallel = isParallel;
        IsFixed = isFixed;
        IsInput = isInput;
        IsPredicted = isPredicted;
    }

    internal string? ContainingNamespace { get; }

    /// <summary>The chain of types to reopen, outermost first.</summary>
    internal ImmutableArray<TypeNest> TypeNesting { get; }

    internal string MethodName { get; }

    internal string SystemName { get; }

    internal ImmutableArray<SystemParameter> Parameters { get; }

    internal bool IsChunkForm { get; }

    /// <summary>Whether the attribute asked for the chunks to be run a slice at a time, across cores.</summary>
    internal bool IsParallel { get; }

    /// <summary>Whether the attribute asked for it to run at the game's fixed rate, in the schedule's fixed systems.</summary>
    internal bool IsFixed { get; }

    /// <summary>Whether the attribute asked for it to set the players' controls at the start of each fixed step, in the schedule's input systems.</summary>
    internal bool IsInput { get; }

    /// <summary>Whether the attribute asked for it to run again over the steps a correction asks for, as a predicted fixed system.</summary>
    internal bool IsPredicted { get; }

    /// <summary>The component parameters, in the order they became query terms.</summary>
    internal IEnumerable<SystemParameter> Components =>
        Parameters.Where(p => p.Role is ParameterRole.Entity or ParameterRole.Chunk);

    /// <summary>The resource parameters, in the order they became resource terms.</summary>
    internal IEnumerable<SystemParameter> Resources =>
        Parameters.Where(p => p.Role == ParameterRole.Resource);

    public bool Equals(SystemModel? other)
    {
        if (other is null)
        {
            return false;
        }

        return ContainingNamespace == other.ContainingNamespace
            && MethodName == other.MethodName
            && SystemName == other.SystemName
            && IsChunkForm == other.IsChunkForm
            && IsParallel == other.IsParallel
            && IsFixed == other.IsFixed
            && IsInput == other.IsInput
            && IsPredicted == other.IsPredicted
            && TypeNesting.SequenceEqual(other.TypeNesting)
            && Parameters.Length == other.Parameters.Length
            && Parameters
                .Zip(other.Parameters, (a, b) =>
                    a.Role == b.Role && a.ComponentType == b.ComponentType && a.Writes == b.Writes && a.IsList == b.IsList && a.Bevy == b.Bevy)
                .All(equal => equal);
    }

    public override bool Equals(object? obj) => Equals(obj as SystemModel);

    public override int GetHashCode()
    {
        unchecked
        {
            int hash = 17;
            hash = (hash * 31) + (ContainingNamespace?.GetHashCode() ?? 0);
            hash = (hash * 31) + MethodName.GetHashCode();
            hash = (hash * 31) + SystemName.GetHashCode();
            hash = (hash * 31) + IsChunkForm.GetHashCode();
            hash = (hash * 31) + IsParallel.GetHashCode();
            hash = (hash * 31) + IsFixed.GetHashCode();
            hash = (hash * 31) + IsInput.GetHashCode();
            hash = (hash * 31) + IsPredicted.GetHashCode();
            hash = (hash * 31) + Parameters.Length;
            return hash;
        }
    }
}

/// <summary>One level of type nesting that the generated file has to reopen.</summary>
internal readonly struct TypeNest : IEquatable<TypeNest>
{
    internal TypeNest(string keyword, string name)
    {
        Keyword = keyword;
        Name = name;
    }

    /// <summary>"class", "struct", or "record".</summary>
    internal string Keyword { get; }

    /// <summary>Type name including any type-parameter list.</summary>
    internal string Name { get; }

    public bool Equals(TypeNest other) => Keyword == other.Keyword && Name == other.Name;

    public override bool Equals(object? obj) => obj is TypeNest other && Equals(other);

    public override int GetHashCode() => unchecked((Keyword.GetHashCode() * 31) + Name.GetHashCode());
}
