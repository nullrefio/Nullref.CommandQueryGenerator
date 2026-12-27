using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using System.Collections.Immutable;
using System.Linq;
using static Nullref.Analyzers.DesignRules.DesignRuleSymbols;

namespace Nullref.Analyzers.DesignRules
{
    /// <summary>
    /// Enforces the dependency injection and background work rules of the platform standard (§13, §22):
    /// service installers and recurring jobs.
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class HostingDesignAnalyzer : DiagnosticAnalyzer
    {
        public const string ServiceInstallerConstructorId = "NR0099";
        public const string RecurringJobUsesTenantContextId = "NR0102";

        private static readonly DiagnosticDescriptor ServiceInstallerConstructorRule = new DiagnosticDescriptor(
            id: ServiceInstallerConstructorId,
            title: "Service installers must have only a parameterless constructor",
            messageFormat: "Service installer '{0}' must have only a parameterless constructor",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "IServiceInstaller and ServiceInstallerBase types are created by the dependency injection bootstrapper before the container exists, so they can only have a parameterless constructor.");

        private static readonly DiagnosticDescriptor RecurringJobUsesTenantContextRule = new DiagnosticDescriptor(
            id: RecurringJobUsesTenantContextId,
            title: "Recurring jobs must not use a tenant context",
            messageFormat: "Recurring job '{0}' must not use tenant context '{1}'; queue a tenant-scoped task per tenant instead",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Warning,
            isEnabledByDefault: true,
            description: "A recurring job is a dispatcher that runs outside any tenant. It lists the tenants and queues one tenant-scoped BaseTask per tenant; it never touches a TenantContextBase-derived context itself.");

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
            ImmutableArray.Create(ServiceInstallerConstructorRule, RecurringJobUsesTenantContextRule);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterSymbolAction(AnalyzeNamedType, SymbolKind.NamedType);
            context.RegisterSymbolAction(AnalyzeMember, SymbolKind.Field, SymbolKind.Property, SymbolKind.Method);
            context.RegisterOperationAction(AnalyzeOperation, OperationKind.Invocation, OperationKind.ObjectCreation);
        }

        private static void AnalyzeNamedType(SymbolAnalysisContext context)
        {
            var type = (INamedTypeSymbol)context.Symbol;
            if (type.TypeKind != TypeKind.Class || type.IsAbstract || !IsServiceInstaller(type))
                return;

            foreach (var constructor in type.InstanceConstructors.Where(c => !c.IsImplicitlyDeclared && c.Parameters.Length > 0))
                context.ReportDiagnostic(Diagnostic.Create(ServiceInstallerConstructorRule, GetLocation(constructor), type.Name));
        }

        private static void AnalyzeMember(SymbolAnalysisContext context)
        {
            var member = context.Symbol;
            if (member.IsImplicitlyDeclared)
                return;

            var job = GetContainingRecurringJob(member);
            if (job == null)
                return;

            switch (member)
            {
                case IFieldSymbol field:
                    ReportTenantContext(context, job, field.Type, GetLocation(field));
                    break;
                case IPropertySymbol property:
                    ReportTenantContext(context, job, property.Type, GetLocation(property));
                    break;
                case IMethodSymbol method when method.MethodKind == MethodKind.Constructor || method.MethodKind == MethodKind.Ordinary:
                    foreach (var parameter in method.Parameters)
                        ReportTenantContext(context, job, parameter.Type, GetLocation(parameter));
                    break;
            }
        }

        private static void AnalyzeOperation(OperationAnalysisContext context)
        {
            var type = context.Operation.Type;
            if (type == null)
                return;

            var job = GetContainingRecurringJob(context.ContainingSymbol);
            if (job == null)
                return;

            var tenantContext = FindTenantContext(type);
            if (tenantContext != null)
            {
                context.ReportDiagnostic(Diagnostic.Create(RecurringJobUsesTenantContextRule, context.Operation.Syntax.GetLocation(),
                    job.Name, tenantContext.Name));
            }
        }

        private static void ReportTenantContext(SymbolAnalysisContext context, INamedTypeSymbol job, ITypeSymbol type, Location location)
        {
            var tenantContext = FindTenantContext(type);
            if (tenantContext != null)
                context.ReportDiagnostic(Diagnostic.Create(RecurringJobUsesTenantContextRule, location, job.Name, tenantContext.Name));
        }

        private static bool IsServiceInstaller(INamedTypeSymbol type) =>
            type.AllInterfaces.Any(i => i.Name == "IServiceInstaller" && IsInAnyPlatformNamespace(i)) ||
            InheritsFromPlatformClass(type, "ServiceInstallerBase");

        private static INamedTypeSymbol? GetContainingRecurringJob(ISymbol symbol)
        {
            for (var type = symbol as INamedTypeSymbol ?? symbol.ContainingType; type != null; type = type.ContainingType)
            {
                if (InheritsFromRecurringJobBase(type))
                    return type;
            }

            return null;
        }

        /// <summary>Returns the type, element type or generic argument that is (or derives from) TenantContextBase, or null.</summary>
        private static ITypeSymbol? FindTenantContext(ITypeSymbol type) =>
            GetReferencedTypes(type).FirstOrDefault(IsTenantContext);

        private static bool IsTenantContext(ITypeSymbol type) =>
            (type.Name == "TenantContextBase" && IsInAnyPlatformNamespace(type)) ||
            InheritsFromPlatformClass(type, "TenantContextBase");
    }
}
