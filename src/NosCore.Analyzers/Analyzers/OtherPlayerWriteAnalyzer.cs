using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace NosCore.Analyzers.Analyzers
{
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public class OtherPlayerWriteAnalyzer : DiagnosticAnalyzer
    {
        public const string DiagnosticId = "NosCoreOtherPlayerWrite";

        private const string Player = "PlayerComponentBundle";

        // What finds a player by id, name or map rather than being handed the one who acts.
        private static readonly ImmutableHashSet<string> Lookups =
            ImmutableHashSet.Create("TryGetCharacter", "GetCharacters", "GetSessionByCharacterId", "GetSessions");

        // What runs its work in the found player's own turn.
        private static readonly ImmutableHashSet<string> Turns =
            ImmutableHashSet.Create("OnMapAsync", "OnPlayersMapAsync", "TryWithPartnerAsync");

        private static readonly DiagnosticDescriptor Rule = new(
            DiagnosticId,
            "Another player must be changed in their own turn",
            "'{0}' is set on a player looked up elsewhere; change it inside OnPlayersMapAsync, or TryWithPartnerAsync when both sides change",
            "Reliability",
            DiagnosticSeverity.Warning,
            isEnabledByDefault: true,
            description: "A player found through the session registry can stand on another map and be acting at the same moment, so a direct write can overwrite what their own work is doing.");

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterOperationAction(Analyze, OperationKind.SimpleAssignment, OperationKind.CompoundAssignment,
                OperationKind.CoalesceAssignment, OperationKind.Increment, OperationKind.Decrement);
        }

        private static void Analyze(OperationAnalysisContext context)
        {
            var target = context.Operation switch
            {
                IAssignmentOperation assignment => assignment.Target,
                IIncrementOrDecrementOperation step => step.Target,
                _ => null,
            };
            if (target is not IPropertyReferenceOperation { Instance: { } instance } property
                || instance.Type?.Name != Player
                || !IsLookedUp(instance, context)
                || RunsInTurn(context.Operation))
            {
                return;
            }

            context.ReportDiagnostic(Diagnostic.Create(Rule, target.Syntax.GetLocation(), property.Property.Name));
        }

        private static bool IsLookedUp(IOperation instance, OperationAnalysisContext context)
        {
            if (ComesFromLookup(instance.Syntax))
            {
                return true;
            }

            // The session was looked up and its character is what is written to.
            while (instance is IMemberReferenceOperation { Instance: { } owner })
            {
                instance = owner;
            }

            if (instance is not ILocalReferenceOperation { Local: var local })
            {
                return false;
            }

            return local.DeclaringSyntaxReferences.Any(reference =>
            {
                var declaration = reference.GetSyntax(context.CancellationToken);
                foreach (var node in declaration.AncestorsAndSelf())
                {
                    switch (node)
                    {
                        case ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax call }:
                            return ComesFromLookup(call);
                        case VariableDeclaratorSyntax declarator:
                            return declarator.Initializer is { } initializer && ComesFromLookup(initializer.Value);
                        case ForEachStatementSyntax loop:
                            return ComesFromLookup(loop.Expression);
                        case IsPatternExpressionSyntax pattern:
                            return ComesFromLookup(pattern.Expression);
                        case StatementSyntax:
                            return false;
                    }
                }

                return false;
            });
        }

        private static bool ComesFromLookup(SyntaxNode expression) =>
            expression.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().Any(call => Lookups.Contains(NameOf(call)));

        private static bool RunsInTurn(IOperation operation) =>
            operation.Syntax.Ancestors().OfType<InvocationExpressionSyntax>().Any(call => Turns.Contains(NameOf(call)));

        private static string NameOf(InvocationExpressionSyntax call) => call.Expression switch
        {
            MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
            MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
            SimpleNameSyntax name => name.Identifier.ValueText,
            _ => string.Empty,
        };
    }
}
