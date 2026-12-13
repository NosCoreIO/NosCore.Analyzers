using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace NosCore.Analyzers.Analyzers
{
    /// <summary>
    /// Checks that a log message read from an ILogLanguageLocalizer gets as many arguments as its text has
    /// placeholders. The texts come from the neutral .resx files, or the English en.json translation file, passed
    /// to the compiler as AdditionalFiles.
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public class LogLanguageArgumentsAnalyzer : DiagnosticAnalyzer
    {
        public const string DiagnosticId = "NosCoreLogArguments";

        private static readonly DiagnosticDescriptor Rule = new(
            DiagnosticId,
            "Log message argument count does not match its text",
            "'{0}' has {1} placeholder(s) but is given {2} argument(s)",
            "Usage",
            DiagnosticSeverity.Warning,
            isEnabledByDefault: true,
            description: "A log message with fewer arguments than placeholders throws a FormatException when it is written; extra arguments are silently dropped.");

        private const string LocalizerInterface = "NosCore.Shared.I18N.ILogLanguageLocalizer<T>";
        private const string LoggerExtensions = "Microsoft.Extensions.Logging.LoggerExtensions";
        private const string Logger = "Microsoft.Extensions.Logging.ILogger";

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterCompilationStartAction(start =>
            {
                var placeholders = ReadPlaceholders(start.Options.AdditionalFiles, start.CancellationToken);
                if (placeholders.Count == 0)
                {
                    return;
                }

                start.RegisterOperationAction(operation => Analyze(operation, placeholders), OperationKind.PropertyReference);
            });
        }

        private static void Analyze(OperationAnalysisContext context, IReadOnlyDictionary<string, Placeholders> placeholders)
        {
            var reference = (IPropertyReferenceOperation)context.Operation;
            if (!reference.Property.IsIndexer || !IsLogLanguageLocalizer(reference.Property.ContainingType)
                || reference.Arguments.Length == 0
                || reference.Arguments[0].Value is not IFieldReferenceOperation key
                || key.Field.ContainingType.TypeKind != TypeKind.Enum
                || !placeholders.TryGetValue(key.Field.Name, out var text))
            {
                return;
            }

            var (given, isLog) = reference.Arguments.Length > 1
                ? (CountArguments(reference.Arguments.Skip(1)), false)
                : CountConsumerArguments(reference);
            var expected = isLog ? text.Occurrences : text.FormatArguments;
            if (given is { } count && count != expected)
            {
                context.ReportDiagnostic(Diagnostic.Create(Rule, reference.Syntax.GetLocation(),
                    $"{key.Field.ContainingType.Name}.{key.Field.Name}", expected, count));
            }
        }

        private static bool IsLogLanguageLocalizer(INamedTypeSymbol type) =>
            IsLocalizerInterface(type) || type.AllInterfaces.Any(IsLocalizerInterface);

        private static bool IsLocalizerInterface(INamedTypeSymbol type) =>
            type.OriginalDefinition.ToDisplayString() == LocalizerInterface;

        private static (int? Count, bool IsLog) CountConsumerArguments(IOperation template)
        {
            var current = template.Parent;
            while (current is IConversionOperation)
            {
                current = current.Parent;
            }

            if (current is not IArgumentOperation { Parameter: { } parameter } argument
                || argument.Parent is not IInvocationOperation invocation)
            {
                return (null, false);
            }

            var method = invocation.TargetMethod;
            var isFormat = method.ContainingType.SpecialType == SpecialType.System_String && method.Name == "Format" && parameter.Name == "format";
            var isLog = parameter.Name == "message"
                && (method.ContainingType.ToDisplayString() == LoggerExtensions || ExtendsLogger(method, parameter));
            if (!isFormat && !isLog)
            {
                return (null, false);
            }

            return (CountArguments(invocation.Arguments.Where(a => a.Parameter != null && a.Parameter.Ordinal > parameter.Ordinal)), isLog);
        }

        // A project's own logging extensions, such as overloads taking a LocalizedString, are checked like the
        // framework's when they extend ILogger, name their template "message" and take nothing after it but the
        // params array of its arguments.
        private static bool ExtendsLogger(IMethodSymbol method, IParameterSymbol message)
        {
            var definition = method.ReducedFrom ?? method;
            var last = method.Parameters[method.Parameters.Length - 1];
            return definition.IsExtensionMethod && definition.Parameters.Length > 0
                && definition.Parameters[0].Type.ToDisplayString() == Logger
                && last.IsParams && last.Ordinal == message.Ordinal + 1;
        }

        private static int? CountArguments(IEnumerable<IArgumentOperation> arguments)
        {
            var count = 0;
            foreach (var argument in arguments)
            {
                if (argument.ArgumentKind == ArgumentKind.DefaultValue)
                {
                    continue;
                }

                if (argument.ArgumentKind == ArgumentKind.Explicit && argument.Parameter?.IsParams != true)
                {
                    count++;
                    continue;
                }

                var value = argument.Value;
                while (value is IConversionOperation conversion)
                {
                    value = conversion.Operand;
                }

                switch (value)
                {
                    case IArrayCreationOperation { Initializer: { } initializer }:
                        count += initializer.ElementValues.Length;
                        break;
                    case IArrayCreationOperation creation when creation.DimensionSizes.Length == 1
                        && creation.DimensionSizes[0].ConstantValue is { HasValue: true, Value: int size }:
                        count += size;
                        break;
                    case ICollectionExpressionOperation collection:
                        count += collection.Elements.Length;
                        break;
                    default:
                        return null;
                }
            }

            return count;
        }

        private static IReadOnlyDictionary<string, Placeholders> ReadPlaceholders(ImmutableArray<AdditionalText> files, System.Threading.CancellationToken token)
        {
            var result = new Dictionary<string, Placeholders>(StringComparer.Ordinal);
            var conflicting = new HashSet<string>(StringComparer.Ordinal);
            foreach (var file in files)
            {
                var entries = IsNeutralResx(file.Path) ? ReadResx(file, token)
                    : IsNeutralJson(file.Path) ? ReadJson(file, token)
                    : Enumerable.Empty<KeyValuePair<string, string>>();
                foreach (var entry in entries)
                {
                    var placeholders = CountPlaceholders(entry.Value);
                    if (result.TryGetValue(entry.Key, out var existing) && existing != placeholders)
                    {
                        conflicting.Add(entry.Key);
                    }

                    result[entry.Key] = placeholders;
                }
            }

            foreach (var name in conflicting)
            {
                result.Remove(name);
            }

            return result;
        }

        private static IEnumerable<KeyValuePair<string, string>> ReadResx(AdditionalText file, System.Threading.CancellationToken token)
        {
            var text = file.GetText(token)?.ToString();
            if (string.IsNullOrEmpty(text))
            {
                return Enumerable.Empty<KeyValuePair<string, string>>();
            }

            XDocument document;
            try
            {
                document = XDocument.Parse(text);
            }
            catch (System.Xml.XmlException)
            {
                return Enumerable.Empty<KeyValuePair<string, string>>();
            }

            var result = new List<KeyValuePair<string, string>>();
            foreach (var data in document.Root?.Elements("data") ?? Enumerable.Empty<XElement>())
            {
                if (data.Attribute("name")?.Value is { } name && data.Element("value")?.Value is { } value
                    && data.Attribute("type") == null)
                {
                    result.Add(new KeyValuePair<string, string>(name, value));
                }
            }

            return result;
        }

        // A translation entry is either its text or an object whose "text" member is the text.
        private static IEnumerable<KeyValuePair<string, string>> ReadJson(AdditionalText file, System.Threading.CancellationToken token)
        {
            var text = file.GetText(token)?.ToString();
            if (text is not { Length: > 0 } || !(JsonReader.TryParse(text, out var root) && root is Dictionary<string, object?> entries))
            {
                return Enumerable.Empty<KeyValuePair<string, string>>();
            }

            var result = new List<KeyValuePair<string, string>>();
            foreach (var entry in entries)
            {
                var value = entry.Value is Dictionary<string, object?> annotated && annotated.TryGetValue("text", out var inner)
                    ? inner
                    : entry.Value;
                if (value is string message)
                {
                    result.Add(new KeyValuePair<string, string>(entry.Key, message));
                }
            }

            return result;
        }

        private static bool IsNeutralJson(string path) =>
            string.Equals(Path.GetFileName(path), "en.json", StringComparison.OrdinalIgnoreCase);

        private static bool IsNeutralResx(string path)
        {
            if (!path.EndsWith(".resx", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var culture = Path.GetExtension(Path.GetFileNameWithoutExtension(path)).TrimStart('.');
            var language = culture.Split('-')[0];
            return !(language.Length is 2 or 3 && language.All(char.IsLetter));
        }

        /// <summary>
        /// The arguments a text needs: as a string.Format format, the highest index plus one (or the
        /// number of distinct names); as a logger message template, one per placeholder occurrence.
        /// </summary>
        public readonly struct Placeholders : IEquatable<Placeholders>
        {
            public Placeholders(int formatArguments, int occurrences)
            {
                FormatArguments = formatArguments;
                Occurrences = occurrences;
            }

            public int FormatArguments { get; }

            public int Occurrences { get; }

            public bool Equals(Placeholders other) => FormatArguments == other.FormatArguments && Occurrences == other.Occurrences;

            public override bool Equals(object? obj) => obj is Placeholders other && Equals(other);

            public override int GetHashCode() => FormatArguments * 397 ^ Occurrences;

            public static bool operator ==(Placeholders left, Placeholders right) => left.Equals(right);

            public static bool operator !=(Placeholders left, Placeholders right) => !left.Equals(right);

            public override string ToString() => $"format {FormatArguments}, occurrences {Occurrences}";
        }

        public static Placeholders CountPlaceholders(string text)
        {
            var names = new List<string>();
            for (var i = 0; i < text.Length; i++)
            {
                if (text[i] != '{')
                {
                    continue;
                }

                if (i + 1 < text.Length && text[i + 1] == '{')
                {
                    i++;
                    continue;
                }

                var end = text.IndexOf('}', i + 1);
                if (end < 0)
                {
                    break;
                }

                var hole = text.Substring(i + 1, end - i - 1);
                var stop = hole.IndexOfAny(new[] { ',', ':' });
                names.Add((stop < 0 ? hole : hole.Substring(0, stop)).Trim());
                i = end;
            }

            var format = names.Count > 0 && names.All(n => int.TryParse(n, out _))
                ? names.Max(int.Parse) + 1
                : names.Distinct(StringComparer.Ordinal).Count();
            return new Placeholders(format, names.Count);
        }
    }
}
