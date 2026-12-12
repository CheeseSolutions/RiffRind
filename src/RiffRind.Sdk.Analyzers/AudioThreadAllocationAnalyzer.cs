using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace RiffRind.Sdk.Analyzers;

/// <summary>
/// RR0001: code that runs on the audio thread must not allocate. Checks the bodies of overrides of
/// <c>RiffRind.Sdk.Effect.Process</c>, <c>Reset</c> and <c>OnParamChanged</c>, and of members marked
/// <c>[AudioThread]</c>. It sees allocations written in those bodies; what called methods do is caught at runtime by
/// the host's allocation counter.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class AudioThreadAllocationAnalyzer : DiagnosticAnalyzer
{
    public const string Id = "RR0001";

    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        "Allocation on the audio thread",
        "{0} allocates on the audio thread; allocate in the constructor or OnPrepare instead",
        "Performance",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Effect.Process, Reset, OnParamChanged and [AudioThread] members run on the real-time audio thread. "
            + "An allocation there can trigger a garbage collection, which stalls audio.");

    private static readonly string[] AudioMethods = ["Process", "Reset", "OnParamChanged"];

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Rule];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var effect = start.Compilation.GetTypeByMetadataName("RiffRind.Sdk.Effect");
            var audioThread = start.Compilation.GetTypeByMetadataName("RiffRind.Sdk.AudioThreadAttribute");
            var enumerable = start.Compilation.GetTypeByMetadataName("System.Linq.Enumerable");
            if (effect is null && audioThread is null) return;
            start.RegisterOperationBlockStartAction(block =>
            {
                if (!IsAudioThread(block.OwningSymbol, effect, audioThread)) return;
                block.RegisterOperationAction(op => Check(op, enumerable),
                    OperationKind.ObjectCreation, OperationKind.ArrayCreation, OperationKind.AnonymousFunction,
                    OperationKind.InterpolatedString, OperationKind.Binary, OperationKind.Conversion, OperationKind.Invocation,
                    OperationKind.Await, OperationKind.DelegateCreation, OperationKind.CollectionExpression,
                    OperationKind.AnonymousObjectCreation, OperationKind.TypeParameterObjectCreation);
            });
        });
    }

    private static bool IsAudioThread(ISymbol symbol, INamedTypeSymbol? effect, INamedTypeSymbol? audioThread)
    {
        if (audioThread is not null && symbol.GetAttributes().Any(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, audioThread)))
            return true;
        if (symbol is IMethodSymbol { AssociatedSymbol: IPropertySymbol property } && audioThread is not null &&
            property.GetAttributes().Any(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, audioThread)))
        {
            return true;
        }

        if (effect is null || symbol is not IMethodSymbol method || !method.IsOverride || !AudioMethods.Contains(method.Name)) return false;
        for (var m = method.OverriddenMethod; m is not null; m = m.OverriddenMethod)
            if (SymbolEqualityComparer.Default.Equals(m.ContainingType, effect)) return true;
        return false;
    }

    private static void Check(OperationAnalysisContext context, INamedTypeSymbol? enumerable)
    {
        var op = context.Operation;
        if (InThrow(op)) return; // the error path: the host stops the plugin anyway
        if (op.Syntax.FirstAncestorOrSelf<AttributeSyntax>() is not null) return; // attributes are metadata, not code
        var what = op switch
        {
            IObjectCreationOperation { Type: { IsReferenceType: true } type } => $"'new {type.Name}'",
            ITypeParameterObjectCreationOperation => "'new T()'",
            IAnonymousObjectCreationOperation => "An anonymous object",
            IArrayCreationOperation { IsImplicit: true } => "A params array",
            IArrayCreationOperation => "An array creation",
            IAnonymousFunctionOperation lambda when !IsStatic(lambda) => "A lambda (closure and delegate)",
            IDelegateCreationOperation { Target: IMethodReferenceOperation } => "A method group conversion (delegate)",
            IInterpolatedStringOperation => "String interpolation",
            IBinaryOperation { OperatorKind: BinaryOperatorKind.Add, Type.SpecialType: SpecialType.System_String } => "String concatenation",
            IConversionOperation { Conversion.IsUserDefined: false, Operand.Type: { IsValueType: true } from, Type.IsReferenceType: true }
                => $"Boxing '{from.Name}'",
            IInvocationOperation call when enumerable is not null && SymbolEqualityComparer.Default.Equals(call.TargetMethod.ContainingType, enumerable)
                => $"LINQ '{call.TargetMethod.Name}'",
            IInvocationOperation { TargetMethod.Name: "ToString" } => "'ToString()'",
            IAwaitOperation => "'await'",
            ICollectionExpressionOperation { Type: { } type } when !IsSpan(type) => "A collection expression",
            _ => null,
        };
        if (what is not null) context.ReportDiagnostic(Diagnostic.Create(Rule, op.Syntax.GetLocation(), what));
    }

    private static bool InThrow(IOperation op)
    {
        for (var p = op.Parent; p is not null; p = p.Parent)
            if (p is IThrowOperation) return true;
        return false;
    }

    private static bool IsStatic(IAnonymousFunctionOperation lambda) => lambda.Syntax switch
    {
        LambdaExpressionSyntax l => l.Modifiers.Any(SyntaxKind.StaticKeyword),
        AnonymousMethodExpressionSyntax a => a.Modifiers.Any(SyntaxKind.StaticKeyword),
        _ => false,
    };

    private static bool IsSpan(ITypeSymbol type) =>
        type is INamedTypeSymbol { Name: "Span" or "ReadOnlySpan", ContainingNamespace.Name: "System", IsGenericType: true };
}
