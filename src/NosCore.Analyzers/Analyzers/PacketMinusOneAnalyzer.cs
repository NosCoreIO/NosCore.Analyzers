using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace NosCore.Analyzers.Analyzers
{
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public class PacketMinusOneAnalyzer : DiagnosticAnalyzer
    {
        public const string DiagnosticId = "NosCorePacketMinusOne";

        private static readonly DiagnosticDescriptor Rule = new(
            DiagnosticId,
            "Do not write -1 to a nullable packet property",
            "'{0}' is nullable and given -1; assign null, which the serializer writes as -1",
            "Design",
            DiagnosticSeverity.Warning,
            isEnabledByDefault: true,
            description: "The serializer writes null as -1, so a nullable packet property given -1 spells out the wire format by hand. Assign null and let the serializer own it.");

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
            if (assignment.Target is not IPropertyReferenceOperation { Property: var property }
                || property.Type.OriginalDefinition.SpecialType != SpecialType.System_Nullable_T
                || !PacketPropertyHelper.IsSerialized(property, packetIndex)
                || FindMinusOne(assignment.Value) is not { } minusOne)
            {
                return;
            }

            context.ReportDiagnostic(Diagnostic.Create(Rule, minusOne.Syntax.GetLocation(), property.Name));
        }

        private static IOperation? FindMinusOne(IOperation value)
        {
            value = TextHelper.Unwrap(value);
            return value switch
            {
                IConditionalOperation conditional => FindMinusOne(conditional.WhenTrue) ?? (conditional.WhenFalse is { } whenFalse ? FindMinusOne(whenFalse) : null),
                ICoalesceOperation coalesce => FindMinusOne(coalesce.WhenNull),
                _ when IsMinusOne(value) => value,
                _ => null,
            };
        }

        private static bool IsMinusOne(IOperation operation)
        {
            var constant = operation.ConstantValue;
            return constant.HasValue && constant.Value is sbyte or short or int or long
                && System.Convert.ToInt64(constant.Value, System.Globalization.CultureInfo.InvariantCulture) == -1;
        }
    }
}
