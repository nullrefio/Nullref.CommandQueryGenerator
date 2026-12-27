using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using static Nullref.Analyzers.DesignRules.DesignRuleSymbols;

namespace Nullref.Analyzers.DesignRules
{
    /// <summary>
    /// Enforces the enum rules of the platform standard (§3): int-backed, explicit values, never reused.
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class EnumDesignAnalyzer : DiagnosticAnalyzer
    {
        public const string EnumMemberMissingExplicitValueId = "NR0044";
        public const string EnumNotIntBackedId = "NR0045";
        public const string EnumDuplicateValueId = "NR0046";

        private static readonly DiagnosticDescriptor EnumMemberMissingExplicitValueRule = new DiagnosticDescriptor(
            id: EnumMemberMissingExplicitValueId,
            title: "Enum member must declare an explicit value",
            messageFormat: "Enum member '{0}.{1}' must declare an explicit value",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Every enum member must have an explicit '= N' value so that values are never renumbered by reordering or inserting members.");

        private static readonly DiagnosticDescriptor EnumNotIntBackedRule = new DiagnosticDescriptor(
            id: EnumNotIntBackedId,
            title: "Enum must be int-backed",
            messageFormat: "Enum '{0}' must use 'int' as its underlying type, not '{1}'",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Enums must use the default 'int' underlying type.");

        private static readonly DiagnosticDescriptor EnumDuplicateValueRule = new DiagnosticDescriptor(
            id: EnumDuplicateValueId,
            title: "Enum values must not be reused",
            messageFormat: "Enum member '{0}.{1}' reuses the value {2} already assigned to '{3}'",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Each enum member must have a unique value. Values are never reused; new members are only appended.");

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
            ImmutableArray.Create(EnumMemberMissingExplicitValueRule, EnumNotIntBackedRule, EnumDuplicateValueRule);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterSymbolAction(AnalyzeNamedType, SymbolKind.NamedType);
        }

        private static void AnalyzeNamedType(SymbolAnalysisContext context)
        {
            var type = (INamedTypeSymbol)context.Symbol;
            if (type.TypeKind != TypeKind.Enum)
                return;

            var underlyingType = type.EnumUnderlyingType;
            if (underlyingType != null && underlyingType.SpecialType != SpecialType.System_Int32)
            {
                context.ReportDiagnostic(Diagnostic.Create(EnumNotIntBackedRule, GetLocation(type), type.Name, underlyingType.ToDisplayString()));
            }

            var firstMemberByValue = new Dictionary<object, IFieldSymbol>();
            foreach (var member in type.GetMembers().OfType<IFieldSymbol>().Where(f => f.HasConstantValue))
            {
                var declaration = member.DeclaringSyntaxReferences
                    .Select(r => r.GetSyntax(context.CancellationToken))
                    .OfType<EnumMemberDeclarationSyntax>()
                    .FirstOrDefault();

                if (declaration != null && declaration.EqualsValue == null)
                {
                    context.ReportDiagnostic(Diagnostic.Create(EnumMemberMissingExplicitValueRule, GetLocation(member), type.Name, member.Name));
                }

                var value = member.ConstantValue!;
                if (firstMemberByValue.TryGetValue(value, out var existing))
                {
                    context.ReportDiagnostic(Diagnostic.Create(EnumDuplicateValueRule, GetLocation(member), type.Name, member.Name, value, existing.Name));
                }
                else
                {
                    firstMemberByValue.Add(value, member);
                }
            }
        }
    }
}
