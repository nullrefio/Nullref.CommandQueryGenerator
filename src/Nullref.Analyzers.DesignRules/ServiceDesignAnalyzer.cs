using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using static Nullref.Analyzers.DesignRules.DesignRuleSymbols;

namespace Nullref.Analyzers.DesignRules
{
    /// <summary>
    /// Enforces the service layer rules of the platform standard (§8, §11, §12, §13) on types that derive
    /// from the codebase-defined ServiceBase.
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class ServiceDesignAnalyzer : DiagnosticAnalyzer
    {
        public const string ServiceMethodAsyncSuffixId = "NR0059";
        public const string ServiceMethodVerboseNameId = "NR0060";
        public const string ServiceConfigurationNotFirstParameterId = "NR0061";
        public const string ConfigurationBundleDependencyReinjectedId = "NR0062";
        public const string ModelNotValidatedFirstId = "NR0065";
        public const string DateTimeUtcNowWithDateServiceId = "NR0067";
        public const string ServiceMethodReturnsNullId = "NR0068";

        private static readonly string[] ConfigurationBundleNames = { "IServiceConfiguration", "IRecurringJobConfiguration" };
        private static readonly string[] DateSourceTypeNames = { "IDateService", "IServiceConfiguration", "IRecurringJobConfiguration" };

        private static readonly DiagnosticDescriptor ServiceMethodAsyncSuffixRule = new DiagnosticDescriptor(
            id: ServiceMethodAsyncSuffixId,
            title: "Service method must not use the 'Async' suffix",
            messageFormat: "Service method '{0}.{1}' must not end with 'Async'",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Service methods are named with the bare verb (Get, Create, Update, Delete, Upsert). Everything is async, so the suffix says nothing. Framework overrides and third-party interface implementations are exempt.");

        private static readonly DiagnosticDescriptor ServiceMethodVerboseNameRule = new DiagnosticDescriptor(
            id: ServiceMethodVerboseNameId,
            title: "Service method must not repeat the feature name",
            messageFormat: "Service method '{0}.{1}' must not repeat the feature name '{2}'",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Service method names must not repeat the type they belong to; JobService.GetJob should be JobService.Get. Framework overrides and third-party interface implementations are exempt.");

        private static readonly DiagnosticDescriptor ServiceConfigurationNotFirstParameterRule = new DiagnosticDescriptor(
            id: ServiceConfigurationNotFirstParameterId,
            title: "IServiceConfiguration must be the first constructor parameter",
            messageFormat: "The first constructor parameter of '{0}' must be IServiceConfiguration",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Services take IServiceConfiguration as the first constructor argument, because test helpers build services by reflection over the IServiceConfiguration-first constructor.");

        private static readonly DiagnosticDescriptor ConfigurationBundleDependencyReinjectedRule = new DiagnosticDescriptor(
            id: ConfigurationBundleDependencyReinjectedId,
            title: "Do not inject a dependency the configuration bundle already provides",
            messageFormat: "Constructor parameter '{0}' in '{1}' is already provided by '{2}.{3}'; use it from the configuration bundle instead",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "A constructor that takes IServiceConfiguration or IRecurringJobConfiguration must not also inject anything the bundle already exposes. Add a new shared dependency to the bundle instead.");

        private static readonly DiagnosticDescriptor ModelNotValidatedFirstRule = new DiagnosticDescriptor(
            id: ModelNotValidatedFirstId,
            title: "Service method must validate its model first",
            messageFormat: "Service method '{0}' must call '{1}.Validate()' as its first statement",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "A public service method that takes an IModel or ISearchCriteria must call model.Validate() before anything else; it applies [AutoTrim], runs DataAnnotations and throws RequestValidationException.");

        private static readonly DiagnosticDescriptor DateTimeUtcNowWithDateServiceRule = new DiagnosticDescriptor(
            id: DateTimeUtcNowWithDateServiceId,
            title: "Use IDateService.CurrentDate instead of DateTime.UtcNow",
            messageFormat: "Use IDateService.CurrentDate instead of DateTime.UtcNow in '{0}'",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Where an IDateService is reachable (services derived from ServiceBase, recurring jobs, or types holding an IDateService, IServiceConfiguration or IRecurringJobConfiguration), the current time comes from IDateService.CurrentDate so tests can control the clock.");

        private static readonly DiagnosticDescriptor ServiceMethodReturnsNullRule = new DiagnosticDescriptor(
            id: ServiceMethodReturnsNullId,
            title: "Service method must not return null",
            messageFormat: "Service method '{0}' must not return null; throw (for example ThrowIfNotFound) or return an empty value",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Warning,
            isEnabledByDefault: true,
            description: "Services never return null. Throw EntityNotFoundException through the ThrowIf* helpers, or return an empty value through NeverNull()/OrEmpty().");

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
            ImmutableArray.Create(ServiceMethodAsyncSuffixRule, ServiceMethodVerboseNameRule, ServiceConfigurationNotFirstParameterRule, ConfigurationBundleDependencyReinjectedRule, ModelNotValidatedFirstRule, DateTimeUtcNowWithDateServiceRule, ServiceMethodReturnsNullRule);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterSymbolAction(AnalyzeNamedType, SymbolKind.NamedType);
            context.RegisterOperationBlockAction(AnalyzeOperationBlock);
            context.RegisterOperationAction(AnalyzePropertyReference, OperationKind.PropertyReference);
            context.RegisterOperationAction(AnalyzeReturn, OperationKind.Return);
        }

        private static void AnalyzeNamedType(SymbolAnalysisContext context)
        {
            var type = (INamedTypeSymbol)context.Symbol;
            if (type.TypeKind != TypeKind.Class)
                return;

            var constructors = type.InstanceConstructors.Where(c => !c.IsImplicitlyDeclared).ToList();

            foreach (var constructor in constructors)
                AnalyzeConfigurationBundleParameters(context, type, constructor);

            if (!InheritsFromServiceBase(type))
                return;

            foreach (var constructor in constructors)
            {
                if (constructor.Parameters.Length == 0 || !IsInterfaceNamed(constructor.Parameters[0].Type, "IServiceConfiguration"))
                    context.ReportDiagnostic(Diagnostic.Create(ServiceConfigurationNotFirstParameterRule, GetLocation(constructor), type.Name));
            }

            var featureName = type.Name.EndsWith("Service", System.StringComparison.Ordinal)
                ? type.Name.Substring(0, type.Name.Length - "Service".Length)
                : string.Empty;

            foreach (var method in type.GetMembers().OfType<IMethodSymbol>().Where(m => IsServiceApiMethod(type, m)))
            {
                var location = GetLocation(method);

                if (method.Name.EndsWith("Async", System.StringComparison.Ordinal))
                    context.ReportDiagnostic(Diagnostic.Create(ServiceMethodAsyncSuffixRule, location, type.Name, method.Name));

                if (featureName.Length > 0 && method.Name.IndexOf(featureName, System.StringComparison.Ordinal) >= 0)
                    context.ReportDiagnostic(Diagnostic.Create(ServiceMethodVerboseNameRule, location, type.Name, method.Name, featureName));

                if (IsNullableReturnType(method.ReturnType))
                    context.ReportDiagnostic(Diagnostic.Create(ServiceMethodReturnsNullRule, location, method.Name));
            }
        }

        private static void AnalyzeConfigurationBundleParameters(SymbolAnalysisContext context, INamedTypeSymbol type, IMethodSymbol constructor)
        {
            if (constructor.Parameters.Length < 2)
                return;

            var bundle = constructor.Parameters[0].Type;
            if (bundle.TypeKind != TypeKind.Interface || !ConfigurationBundleNames.Contains(bundle.Name))
                return;

            var bundleProperties = new[] { bundle }
                .Concat(bundle.AllInterfaces)
                .SelectMany(t => t.GetMembers().OfType<IPropertySymbol>())
                .ToList();

            foreach (var parameter in constructor.Parameters.Skip(1))
            {
                var provided = bundleProperties.FirstOrDefault(p => SymbolEqualityComparer.Default.Equals(p.Type, parameter.Type));
                if (provided != null)
                {
                    context.ReportDiagnostic(Diagnostic.Create(ConfigurationBundleDependencyReinjectedRule, GetLocation(parameter),
                        parameter.Name, type.Name, bundle.Name, provided.Name));
                }
            }
        }

        private static void AnalyzeOperationBlock(OperationBlockAnalysisContext context)
        {
            if (context.OwningSymbol is not IMethodSymbol method ||
                method.ContainingType == null ||
                !IsServiceApiMethod(method.ContainingType, method) ||
                !InheritsFromServiceBase(method.ContainingType))
            {
                return;
            }

            var modelParameters = method.Parameters.Where(p => IsModel(p.Type) || IsSearchCriteria(p.Type)).ToList();
            if (modelParameters.Count == 0)
                return;

            var body = context.OperationBlocks.OfType<IMethodBodyOperation>().Select(b => b.BlockBody ?? b.ExpressionBody).FirstOrDefault()
                       ?? context.OperationBlocks.OfType<IBlockOperation>().FirstOrDefault();
            if (body == null)
                return;

            // Only the leading run of 'x.Validate();' statements counts as validating first
            var validated = new HashSet<IParameterSymbol>(SymbolEqualityComparer.Default);
            foreach (var statement in body.Operations)
            {
                if (statement is not IExpressionStatementOperation { Operation: IInvocationOperation invocation } ||
                    invocation.TargetMethod.Name != "Validate")
                {
                    break;
                }

                var receiver = invocation.Instance ??
                               (invocation.TargetMethod.IsExtensionMethod && invocation.Arguments.Length > 0 ? invocation.Arguments[0].Value : null);

                while (receiver is IConversionOperation conversion)
                    receiver = conversion.Operand;

                if (receiver is IParameterReferenceOperation parameterReference)
                    validated.Add(parameterReference.Parameter);
            }

            foreach (var parameter in modelParameters.Where(p => !validated.Contains(p)))
            {
                context.ReportDiagnostic(Diagnostic.Create(ModelNotValidatedFirstRule, GetLocation(parameter), method.Name, parameter.Name));
            }
        }

        private static void AnalyzePropertyReference(OperationAnalysisContext context)
        {
            var reference = (IPropertyReferenceOperation)context.Operation;
            if (reference.Property.Name != "UtcNow" || reference.Property.ContainingType.SpecialType != SpecialType.System_DateTime)
                return;

            // Static members, field initialisers and property initialisers cannot reach the instance IDateService
            if (context.ContainingSymbol is not IMethodSymbol method || method.IsStatic || method.ContainingType == null)
                return;

            if (HasReachableDateService(method.ContainingType))
            {
                context.ReportDiagnostic(Diagnostic.Create(DateTimeUtcNowWithDateServiceRule, reference.Syntax.GetLocation(), method.ContainingType.Name));
            }
        }

        private static void AnalyzeReturn(OperationAnalysisContext context)
        {
            var returnOperation = (IReturnOperation)context.Operation;
            if (context.ContainingSymbol is not IMethodSymbol method ||
                method.ContainingType == null ||
                !IsServiceApiMethod(method.ContainingType, method) ||
                !InheritsFromServiceBase(method.ContainingType) ||
                !IsNullValue(returnOperation.ReturnedValue))
            {
                return;
            }

            // A return inside a lambda or local function does not return from the service method
            for (var parent = returnOperation.Parent; parent != null; parent = parent.Parent)
            {
                if (parent is IAnonymousFunctionOperation || parent is ILocalFunctionOperation)
                    return;
            }

            context.ReportDiagnostic(Diagnostic.Create(ServiceMethodReturnsNullRule, returnOperation.Syntax.GetLocation(), method.Name));
        }

        /// <summary>
        /// Public, ordinary, non-override methods declared on the service. Framework overrides and implementations of
        /// interfaces declared outside the compilation (third-party signatures) are excluded.
        /// </summary>
        private static bool IsServiceApiMethod(INamedTypeSymbol type, IMethodSymbol method)
        {
            if (method.MethodKind != MethodKind.Ordinary ||
                method.IsImplicitlyDeclared ||
                method.IsOverride ||
                method.IsStatic ||
                method.DeclaredAccessibility != Accessibility.Public ||
                method.ExplicitInterfaceImplementations.Length > 0)
            {
                return false;
            }

            foreach (var externalInterface in type.AllInterfaces.Where(i => !i.Locations.Any(l => l.IsInSource)))
            {
                foreach (var member in externalInterface.GetMembers())
                {
                    if (SymbolEqualityComparer.Default.Equals(type.FindImplementationForInterfaceMember(member), method))
                        return false;
                }
            }

            return true;
        }

        private static bool IsNullableReturnType(ITypeSymbol returnType)
        {
            if (returnType.NullableAnnotation == NullableAnnotation.Annotated || IsNullableValueType(returnType))
                return true;

            if (returnType is INamedTypeSymbol named &&
                named.TypeArguments.Length == 1 &&
                (named.Name == "Task" || named.Name == "ValueTask") &&
                GetNamespace(named) == "System.Threading.Tasks")
            {
                var result = named.TypeArguments[0];
                return result.NullableAnnotation == NullableAnnotation.Annotated || IsNullableValueType(result);
            }

            return false;
        }

        private static bool IsNullValue(IOperation? value)
        {
            while (value is IConversionOperation conversion)
                value = conversion.Operand;

            if (value is ILiteralOperation literal)
                return literal.ConstantValue.HasValue && literal.ConstantValue.Value == null;

            return value is IDefaultValueOperation defaultValue &&
                   defaultValue.Type != null &&
                   (defaultValue.Type.IsReferenceType || IsNullableValueType(defaultValue.Type));
        }

        private static bool HasReachableDateService(INamedTypeSymbol type)
        {
            if (InheritsFromServiceBase(type) || InheritsFromRecurringJobBase(type))
                return true;

            for (INamedTypeSymbol? current = type; current != null; current = current.BaseType)
            {
                foreach (var member in current.GetMembers())
                {
                    if (member.IsStatic)
                        continue;

                    var memberType = member switch
                    {
                        IFieldSymbol field => field.Type,
                        IPropertySymbol property => property.Type,
                        _ => null
                    };

                    if (memberType != null && memberType.TypeKind == TypeKind.Interface && DateSourceTypeNames.Contains(memberType.Name))
                        return true;
                }
            }

            return false;
        }

        private static bool IsInterfaceNamed(ITypeSymbol type, string name) =>
            type.TypeKind == TypeKind.Interface && type.Name == name;
    }
}
