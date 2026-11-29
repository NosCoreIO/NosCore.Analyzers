using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace NosCore.Analyzers.Analyzers
{
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public class PacketBoolNumberAnalyzer : DiagnosticAnalyzer
    {
        public const string DiagnosticId = "NosCorePacketBoolNumber";

        private static readonly DiagnosticDescriptor Rule = new(
            DiagnosticId,
            "Do not flatten a boolean to a number for a packet property",
            "'{0}' is given a boolean written as 0 or 1; declare the packet property as bool in NosCore.Packets and assign the condition",
            "Design",
            DiagnosticSeverity.Warning,
            isEnabledByDefault: true,
            description: "The serializer writes a bool as 0 or 1. A packet property that carries a yes or no keeps the bool type rather than a number picked at the assignment.");

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterCompilationStartAction(start =>
            {
                var packetIndex = start.Compilation.GetTypeByMetadataName(PacketPropertyHelper.PacketIndexMetadataName);
                if (packetIndex != null)
                {
                    start.RegisterOperationAction(operation => Analyze(operation, packetIndex), OperationKind.SimpleAssignment);
                }
            });
        }

        private static void Analyze(OperationAnalysisContext context, INamedTypeSymbol packetIndex)
        {
            var assignment = (ISimpleAssignmentOperation)context.Operation;
            if (assignment.Target is IPropertyReferenceOperation { Property: var property }
                && property.Type.SpecialType != SpecialType.System_Boolean
                && PacketPropertyHelper.IsSerialized(property, packetIndex)
                && IsFlattenedBool(TextHelper.Unwrap(assignment.Value)))
            {
                context.ReportDiagnostic(Diagnostic.Create(Rule, assignment.Value.Syntax.GetLocation(), property.Name));
            }
        }

        private static bool IsFlattenedBool(IOperation value) => value switch
        {
            IConditionalOperation { WhenFalse: { } whenFalse } conditional
                => (IsInteger(conditional.WhenTrue, 1) && IsInteger(whenFalse, 0))
                    || (IsInteger(conditional.WhenTrue, 0) && IsInteger(whenFalse, 1)),
            IInvocationOperation { TargetMethod: { ContainingType.Name: "Convert", ContainingType.ContainingNamespace.Name: "System" }, Arguments.Length: 1 } invocation
                => TextHelper.Unwrap(invocation.Arguments[0].Value).Type?.SpecialType == SpecialType.System_Boolean,
            _ => false,
        };

        private static bool IsInteger(IOperation operation, long expected)
        {
            // A literal only: an enum member whose value is 0 or 1 already carries its meaning.
            if (TextHelper.Unwrap(operation) is not ILiteralOperation { ConstantValue: { HasValue: true } constant })
            {
                return false;
            }

            return constant.Value is sbyte or byte or short or ushort or int or uint or long
                && System.Convert.ToInt64(constant.Value, System.Globalization.CultureInfo.InvariantCulture) == expected;
        }
    }
}
