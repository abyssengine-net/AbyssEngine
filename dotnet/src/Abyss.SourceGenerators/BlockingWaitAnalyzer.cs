using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Abyss.SourceGenerators;

/// <summary>
/// Refuses a game's or a package's code blocking on a task rather than awaiting it
/// (<see cref="Diagnostics.TaskBlockedOn"/>): <c>.Result</c>, <c>.Wait()</c>, <c>GetAwaiter().GetResult()</c>,
/// <c>Task.WaitAll</c> and <c>Task.WaitAny</c>.
/// </summary>
/// <remarks>
/// A game's code runs on the engine thread, and what it awaits resumes there: posted to the game session's
/// context, which runs it as the session is stepped, once a frame (<c>GameAsync.cs</c>'s <c>Context</c>, in
/// Abyss.Core). A task blocked on there that awaits anything waits for a step the thread it holds never gets
/// to: the game freezes, which the engine's watchdog then says. A lambda handed to
/// another thread — <c>Task.Run</c>, <c>TaskFactory.StartNew</c>, the thread pool, a <c>Thread</c> of its own —
/// is not run on the engine thread, so may block.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class BlockingWaitAnalyzer : DiagnosticAnalyzer
{
    private const string Tasks = "System.Threading.Tasks";
    private const string CompilerServices = "System.Runtime.CompilerServices";

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Diagnostics.TaskBlockedOn);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(static start =>
        {
            if (Projects.KindOf(start.Options.AnalyzerConfigOptionsProvider.GlobalOptions) == ProjectKind.Other)
            {
                return;
            }

            start.RegisterOperationAction(
                static operation =>
                {
                    if (operation.Operation is IPropertyReferenceOperation { Property.Name: "Result" } result
                        && IsTask(result.Property.ContainingType, generic: true))
                    {
                        Report(operation, ".Result");
                    }
                },
                OperationKind.PropertyReference);

            start.RegisterOperationAction(
                static operation =>
                {
                    if (operation.Operation is IInvocationOperation invocation && BlockingCall(invocation.TargetMethod) is { } what)
                    {
                        Report(operation, what);
                    }
                },
                OperationKind.Invocation);
        });
    }

    /// <summary>What a call that blocks on a task is said as; null for any other call.</summary>
    private static string? BlockingCall(IMethodSymbol method)
    {
        INamedTypeSymbol? type = method.ContainingType;
        if (type is null)
        {
            return null;
        }

        if (method.Name == "Wait" && !method.IsStatic && IsTask(type, generic: false))
        {
            return ".Wait()";
        }

        if (method.Name is "WaitAll" or "WaitAny" && method.IsStatic && type.Name == "Task" && type.ContainingNamespace?.ToDisplayString() == Tasks)
        {
            return $"Task.{method.Name}";
        }

        // Each of the awaiters a task's GetAwaiter gives, and ConfigureAwait's.
        return method.Name == "GetResult"
            && type.Name is "TaskAwaiter" or "ValueTaskAwaiter" or "ConfiguredTaskAwaiter" or "ConfiguredValueTaskAwaiter"
            && type.ContainingNamespace?.ToDisplayString() == CompilerServices
                ? "GetAwaiter().GetResult()"
                : null;
    }

    /// <summary>Whether <paramref name="type"/> is a task: <c>Task</c> and <c>ValueTask</c>, or only their generic forms where <paramref name="generic"/>.</summary>
    private static bool IsTask(INamedTypeSymbol type, bool generic)
    {
        INamedTypeSymbol bare = type.OriginalDefinition;
        return bare.Name is "Task" or "ValueTask"
            && (!generic || bare.Arity == 1)
            && bare.ContainingNamespace?.ToDisplayString() == Tasks;
    }

    private static void Report(OperationAnalysisContext operation, string what)
    {
        if (OnAnotherThread(operation.Operation))
        {
            return;
        }

        operation.ReportDiagnostic(Diagnostic.Create(Diagnostics.TaskBlockedOn, operation.Operation.Syntax.GetLocation(), what));
    }

    /// <summary>Whether <paramref name="operation"/> is in a lambda handed to another thread to run.</summary>
    private static bool OnAnotherThread(IOperation operation)
    {
        for (IOperation? at = operation.Parent; at is not null; at = at.Parent)
        {
            if (at is not IAnonymousFunctionOperation)
            {
                continue;
            }

            // The lambda's delegate, and what it is given to.
            IOperation? given = at.Parent is IDelegateCreationOperation made ? made.Parent : at.Parent;
            if (given is IConversionOperation conversion)
            {
                given = conversion.Parent;
            }

            if (given is IArgumentOperation { Parent: { } call } && RunsElsewhere(call))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether a call or a construction runs the delegate it is given on another thread.</summary>
    private static bool RunsElsewhere(IOperation call) => call switch
    {
        IInvocationOperation { TargetMethod: var method } => method.ContainingType is { } type
            && ((type.Name == "Task" && type.ContainingNamespace?.ToDisplayString() == Tasks && method.Name == "Run")
                || (type.OriginalDefinition.Name == "TaskFactory" && type.ContainingNamespace?.ToDisplayString() == Tasks && method.Name == "StartNew")
                || (type.Name == "ThreadPool" && type.ContainingNamespace?.ToDisplayString() == "System.Threading" && method.Name.EndsWith("QueueUserWorkItem", System.StringComparison.Ordinal))),
        IObjectCreationOperation { Type: { Name: "Thread" } thread } => thread.ContainingNamespace?.ToDisplayString() == "System.Threading",
        _ => false,
    };
}
