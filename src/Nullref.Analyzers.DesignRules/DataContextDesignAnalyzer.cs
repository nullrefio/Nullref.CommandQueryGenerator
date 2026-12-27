using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using static Nullref.Analyzers.DesignRules.DesignRuleSymbols;

namespace Nullref.Analyzers.DesignRules
{
    /// <summary>
    /// Enforces the EF Core configuration and data context rules of the platform standard (§4, §5).
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class DataContextDesignAnalyzer : DiagnosticAnalyzer
    {
        public const string EntityConfigurationMustBeInternalId = "NR0049";
        public const string BannedFluentConfigurationCallId = "NR0050";
        public const string HandWrittenJsonbColumnId = "NR0052";
        public const string LazyLoadingProxiesEnabledId = "NR0053";
        public const string DbSetShapeId = "NR0054";
        public const string SaveChangesOverridePairId = "NR0055";
        public const string BaseOnModelCreatingNotLastId = "NR0056";

        private const string EntityFrameworkNamespace = "Microsoft.EntityFrameworkCore";

        private static readonly DiagnosticDescriptor EntityConfigurationMustBeInternalRule = new DiagnosticDescriptor(
            id: EntityConfigurationMustBeInternalId,
            title: "Entity configuration class must be internal",
            messageFormat: "Entity configuration '{0}' must be declared 'internal'",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Classes implementing IEntityTypeConfiguration<T> must be declared 'internal class …Configuration'.");

        private static readonly DiagnosticDescriptor BannedFluentConfigurationCallRule = new DiagnosticDescriptor(
            id: BannedFluentConfigurationCallId,
            title: "Banned fluent EF Core configuration call",
            messageFormat: "Do not call '{0}': {1}",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "ToTable is not allowed because the snake-case naming convention owns table names. HasData is not allowed because seed data belongs to MockData or the seed services.");

        private static readonly DiagnosticDescriptor HandWrittenJsonbColumnRule = new DiagnosticDescriptor(
            id: HandWrittenJsonbColumnId,
            title: "Map jsonb columns with PropertyJson or PropertyJsonNeverNull",
            messageFormat: "Do not call HasColumnType(\"jsonb\"); map the property with builder.PropertyJson(...) or builder.PropertyJsonNeverNull(...)",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "jsonb columns are mapped with builder.PropertyJson(e => e.X), or builder.PropertyJsonNeverNull(e => e.X) for a [Required] property, never with a hand-written HasColumnType(\"jsonb\") / HasConversion / ValueComparer.");

        private static readonly DiagnosticDescriptor LazyLoadingProxiesEnabledRule = new DiagnosticDescriptor(
            id: LazyLoadingProxiesEnabledId,
            title: "Lazy-loading proxies must be disabled",
            messageFormat: "Lazy-loading proxies must be disabled; call UseLazyLoadingProxies(false)",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Lazy loading is turned off: contexts call UseLazyLoadingProxies(false) in OnConfiguring and set ChangeTracker.LazyLoadingEnabled = false in the constructor.");

        private static readonly DiagnosticDescriptor DbSetShapeRule = new DiagnosticDescriptor(
            id: DbSetShapeId,
            title: "DbSet must be 'public virtual DbSet<X> X { get; protected set; }'",
            messageFormat: "DbSet property '{0}' on '{1}' must be declared 'public virtual DbSet<{2}> {2} {{ get; protected set; }}'",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "DbSets are public virtual with a protected setter, and are named singular, the same as the entity. Names starting with '__' (such as __DataMigration) are exempt from the naming check.");

        private static readonly DiagnosticDescriptor SaveChangesOverridePairRule = new DiagnosticDescriptor(
            id: SaveChangesOverridePairId,
            title: "Override both SaveChanges and SaveChangesAsync",
            messageFormat: "'{0}' overrides {1} but not {2}; override both so every save runs the same logic",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "A data context that overrides SaveChanges must also override SaveChangesAsync, and vice versa, so validation such as EntityDebugValidator runs on every save path.");

        private static readonly DiagnosticDescriptor BaseOnModelCreatingNotLastRule = new DiagnosticDescriptor(
            id: BaseOnModelCreatingNotLastId,
            title: "base.OnModelCreating must be the last statement",
            messageFormat: "OnModelCreating in '{0}' must call base.OnModelCreating(...) as its last statement",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "The context base applies conventions (such as forcing Restrict on foreign keys) in OnModelCreating, so base.OnModelCreating must always run last.");

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
            ImmutableArray.Create(EntityConfigurationMustBeInternalRule, BannedFluentConfigurationCallRule, HandWrittenJsonbColumnRule, LazyLoadingProxiesEnabledRule, DbSetShapeRule, SaveChangesOverridePairRule, BaseOnModelCreatingNotLastRule);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterSymbolAction(AnalyzeNamedType, SymbolKind.NamedType);
            context.RegisterOperationAction(AnalyzeInvocation, OperationKind.Invocation);
        }

        private static void AnalyzeNamedType(SymbolAnalysisContext context)
        {
            var type = (INamedTypeSymbol)context.Symbol;
            if (type.TypeKind != TypeKind.Class)
                return;

            if (!type.IsAbstract &&
                type.DeclaredAccessibility != Accessibility.Internal &&
                type.AllInterfaces.Any(i => i.Name == "IEntityTypeConfiguration" && GetNamespace(i) == EntityFrameworkNamespace))
            {
                context.ReportDiagnostic(Diagnostic.Create(EntityConfigurationMustBeInternalRule, GetLocation(type), type.Name));
            }

            if (!InheritsFromDbContext(type))
                return;

            var members = type.GetMembers();

            foreach (var property in members.OfType<IPropertySymbol>().Where(p => !p.IsStatic && !p.IsImplicitlyDeclared))
            {
                if (property.Type is not INamedTypeSymbol propertyType ||
                    propertyType.Name != "DbSet" ||
                    propertyType.TypeArguments.Length != 1 ||
                    GetNamespace(propertyType) != EntityFrameworkNamespace)
                {
                    continue;
                }

                var entityName = propertyType.TypeArguments[0].Name;
                var isExemptName = property.Name.StartsWith("__", System.StringComparison.Ordinal);
                var isValid =
                    property.DeclaredAccessibility == Accessibility.Public &&
                    (property.IsVirtual || property.IsOverride) &&
                    property.GetMethod?.DeclaredAccessibility == Accessibility.Public &&
                    property.SetMethod?.DeclaredAccessibility == Accessibility.Protected &&
                    (isExemptName || property.Name == entityName);

                if (!isValid)
                {
                    context.ReportDiagnostic(Diagnostic.Create(DbSetShapeRule, GetLocation(property), property.Name, type.Name, entityName));
                }
            }

            var methods = members.OfType<IMethodSymbol>().Where(m => m.MethodKind == MethodKind.Ordinary && m.IsOverride).ToList();
            var saveChanges = methods.Where(m => m.Name == "SaveChanges").ToList();
            var saveChangesAsync = methods.Where(m => m.Name == "SaveChangesAsync").ToList();

            if (saveChanges.Count > 0 && saveChangesAsync.Count == 0)
                ReportSaveChangesPair(context, type, saveChanges, "SaveChanges", "SaveChangesAsync");
            else if (saveChangesAsync.Count > 0 && saveChanges.Count == 0)
                ReportSaveChangesPair(context, type, saveChangesAsync, "SaveChangesAsync", "SaveChanges");

            foreach (var onModelCreating in methods.Where(m => m.Name == "OnModelCreating" && m.Parameters.Length == 1))
            {
                var declaration = onModelCreating.DeclaringSyntaxReferences
                    .Select(r => r.GetSyntax(context.CancellationToken))
                    .OfType<MethodDeclarationSyntax>()
                    .FirstOrDefault();

                if (declaration == null)
                    continue;

                var lastExpression = declaration.ExpressionBody?.Expression ??
                    (declaration.Body?.Statements.LastOrDefault() as ExpressionStatementSyntax)?.Expression;

                if (!IsBaseOnModelCreatingCall(lastExpression))
                {
                    context.ReportDiagnostic(Diagnostic.Create(BaseOnModelCreatingNotLastRule, GetLocation(onModelCreating), type.Name));
                }
            }
        }

        private static void ReportSaveChangesPair(SymbolAnalysisContext context, INamedTypeSymbol type, List<IMethodSymbol> overrides, string present, string missing)
        {
            foreach (var method in overrides)
            {
                context.ReportDiagnostic(Diagnostic.Create(SaveChangesOverridePairRule, GetLocation(method), type.Name, present, missing));
            }
        }

        private static bool IsBaseOnModelCreatingCall(ExpressionSyntax? expression) =>
            expression is InvocationExpressionSyntax invocation &&
            invocation.Expression is MemberAccessExpressionSyntax memberAccess &&
            memberAccess.Expression is BaseExpressionSyntax &&
            memberAccess.Name.Identifier.ValueText == "OnModelCreating";

        private static void AnalyzeInvocation(OperationAnalysisContext context)
        {
            var invocation = (IInvocationOperation)context.Operation;
            var method = invocation.TargetMethod;

            if (!GetNamespace(method.ContainingType).StartsWith(EntityFrameworkNamespace, System.StringComparison.Ordinal))
                return;

            switch (method.Name)
            {
                case "ToTable":
                    context.ReportDiagnostic(Diagnostic.Create(BannedFluentConfigurationCallRule, invocation.Syntax.GetLocation(),
                        method.Name, "the snake-case naming convention owns table names"));
                    break;

                case "HasData":
                    context.ReportDiagnostic(Diagnostic.Create(BannedFluentConfigurationCallRule, invocation.Syntax.GetLocation(),
                        method.Name, "seed data belongs to MockData or the seed services"));
                    break;

                case "HasColumnType":
                    if (IsInsidePropertyJsonHelper(context.ContainingSymbol))
                        return;

                    if (invocation.Arguments.Any(a => a.Value.ConstantValue.HasValue &&
                                                     a.Value.ConstantValue.Value is string columnType &&
                                                     string.Equals(columnType.Trim(), "jsonb", System.StringComparison.OrdinalIgnoreCase)))
                    {
                        context.ReportDiagnostic(Diagnostic.Create(HandWrittenJsonbColumnRule, invocation.Syntax.GetLocation()));
                    }
                    break;

                case "UseLazyLoadingProxies":
                    var enabledArgument = invocation.Arguments.FirstOrDefault(a => a.Parameter?.Type.SpecialType == SpecialType.System_Boolean);
                    var isDisabled = enabledArgument != null &&
                                     (!enabledArgument.Value.ConstantValue.HasValue ||
                                      enabledArgument.Value.ConstantValue.Value is false);

                    if (!isDisabled)
                        context.ReportDiagnostic(Diagnostic.Create(LazyLoadingProxiesEnabledRule, invocation.Syntax.GetLocation()));
                    break;
            }
        }

        private static bool IsInsidePropertyJsonHelper(ISymbol? containingSymbol) =>
            containingSymbol is IMethodSymbol method &&
            (method.Name == "PropertyJson" || method.Name == "PropertyJsonNeverNull");
    }
}
