using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace NosCore.Analyzers.Analyzers
{
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public class BundleBackingFieldAnalyzer : DiagnosticAnalyzer
    {
        public const string DiagnosticId = "NosCoreBundleBackingField";

        private static readonly DiagnosticDescriptor Rule = new(
            DiagnosticId,
            "Component bundles must not declare backing fields",
            "'{0}' stores state on bundle '{1}'; put it in a component and expose a computed view instead",
            "Design",
            DiagnosticSeverity.Warning,
            isEnabledByDefault: true,
            description: "Components own all entity state. Hand-written members of a [ComponentBundle] struct are computed views only, so they cannot declare fields or auto-properties.");

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterSymbolAction(Analyze, SymbolKind.Field, SymbolKind.Property);
        }

        private static void Analyze(SymbolAnalysisContext context)
        {
            var symbol = context.Symbol;
            if (symbol.IsImplicitlyDeclared || symbol.ContainingType is not { TypeKind: TypeKind.Struct } bundle || !IsBundle(bundle))
            {
                return;
            }

            var storesState = symbol switch
            {
                IFieldSymbol field => !field.IsConst,
                IPropertySymbol property => HasBackingField(property),
                _ => false,
            };
            if (!storesState)
            {
                return;
            }

            foreach (var location in symbol.Locations.Where(l => l.IsInSource))
            {
                context.ReportDiagnostic(Diagnostic.Create(Rule, location, symbol.Name, bundle.Name));
            }
        }

        // Covers auto-properties and properties that use the 'field' keyword alike.
        private static bool HasBackingField(IPropertySymbol property) =>
            property.ContainingType.GetMembers()
                .OfType<IFieldSymbol>()
                .Any(field => SymbolEqualityComparer.Default.Equals(field.AssociatedSymbol, property));

        private static bool IsBundle(INamedTypeSymbol type) =>
            type.GetAttributes().Any(a => a.AttributeClass?.Name == "ComponentBundleAttribute");
    }
}
