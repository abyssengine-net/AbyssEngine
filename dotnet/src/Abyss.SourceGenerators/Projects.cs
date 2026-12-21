using System;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Abyss.SourceGenerators;

/// <summary>What a project the generators run in is.</summary>
internal enum ProjectKind
{
    /// <summary>Neither a game nor a package: the engine's own libraries, a test.</summary>
    Other,

    /// <summary>A game: <c>dotnet/build/Abyss.Game.targets</c> says <c>AbyssGame</c>.</summary>
    Game,

    /// <summary>A package of a game's: the project the engine writes for it says <c>AbyssPackage</c> (<c>dotnet/build/Abyss.Package.targets</c>).</summary>
    Package,
}

/// <summary>What the build says of the project being compiled, as the generators read it.</summary>
internal static class Projects
{
    private const string GameProperty = "build_property.AbyssGame";
    private const string PackageProperty = "build_property.AbyssPackage";
    private const string PackageIdProperty = "build_property.AbyssPackageId";
    private const string PackageNeedsProperty = "build_property.AbyssPackageNeeds";
    private const string AndroidNamespaceProperty = "build_property.AbyssAndroidNamespace";
    private const string SwiftModuleProperty = "build_property.AbyssSwiftModule";
    private const string NamespaceProperty = "build_property.RootNamespace";

    /// <summary>Whether the project is a game, a package, or neither.</summary>
    internal static ProjectKind KindOf(AnalyzerConfigOptions global) =>
        IsTrue(global, GameProperty) ? ProjectKind.Game
        : IsTrue(global, PackageProperty) ? ProjectKind.Package
        : ProjectKind.Other;

    /// <summary>The project's root namespace, trimmed; null where it says none.</summary>
    internal static string? NamespaceOf(AnalyzerConfigOptions global) =>
        global.TryGetValue(NamespaceProperty, out string? ns) && !string.IsNullOrWhiteSpace(ns) ? ns!.Trim() : null;

    /// <summary>A package's id; null where the project is not one, or says none.</summary>
    internal static string? PackageIdOf(AnalyzerConfigOptions global) =>
        global.TryGetValue(PackageIdProperty, out string? id) && !string.IsNullOrWhiteSpace(id) ? id!.Trim() : null;

    /// <summary>The Java package a package's Android code is built in, as its project says it; null where it says none.</summary>
    internal static string? AndroidNamespaceOf(AnalyzerConfigOptions global) =>
        global.TryGetValue(AndroidNamespaceProperty, out string? space) && !string.IsNullOrWhiteSpace(space) ? space!.Trim() : null;

    /// <summary>The Swift module a package's iOS code is compiled as, as its project says it; null where it says none.</summary>
    internal static string? SwiftModuleOf(AnalyzerConfigOptions global) =>
        global.TryGetValue(SwiftModuleProperty, out string? module) && !string.IsNullOrWhiteSpace(module) ? module!.Trim() : null;

    /// <summary>
    /// The ids of the packages a package needs, as its project says them: joined by <c>|</c>, as the compiler's
    /// analyzer config, an .editorconfig, ends a value at a <c>;</c>, which starts a comment there.
    /// </summary>
    internal static string PackageNeedsOf(AnalyzerConfigOptions global) =>
        global.TryGetValue(PackageNeedsProperty, out string? needs) && needs is not null ? needs.Trim() : string.Empty;

    private static bool IsTrue(AnalyzerConfigOptions global, string property) =>
        global.TryGetValue(property, out string? value) && string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
}
