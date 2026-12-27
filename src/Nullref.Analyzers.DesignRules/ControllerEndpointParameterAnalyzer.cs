using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace Nullref.Analyzers.DesignRules
{
    /// <summary>
    /// Ensures every parameter on a REST controller endpoint is decorated with
    /// [Required] and exactly one of [FromQuery], [FromBody], or [FromRoute].
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class ControllerEndpointParameterAnalyzer : DiagnosticAnalyzer
    {
        public const string MissingRequiredAttributeId = "NR0001";
        public const string MissingBindingAttributeId = "NR0002";
        public const string MissingSwaggerOperationAttributeId = "NR0003";
        public const string FromBodyOnGetAttributeId = "NR0004";
        public const string MultipleFromBodyAttributeId = "NR0005";
        public const string FromBodyOnValueTypeAttributeId = "NR0006";
        public const string EnumNameMissingConstantsSuffixId = "NR0007";
        public const string StringPropertyMissingMaxLengthId = "NR0008";
        public const string NonNullableValueTypePropertyMissingRequiredId = "NR0009";
        public const string DateTimePropertyOnModelId = "NR0010";
        public const string LocalDatePropertyMissingLocalDateRangeId = "NR0011";
        public const string LocalDateTimePropertyMissingLocalDateTimeRangeId = "NR0012";
        public const string SearchablePropertyMustBeStringId = "NR0013";
        public const string ReferenceModelMissingInterfaceId = "NR0014";
        public const string NonNullableStringPropertyMissingRequiredId = "NR0015";
        public const string NullableStringPropertyMustNotHaveRequiredId = "NR0016";
        public const string NullableValueTypePropertyMustNotHaveRequiredId = "NR0017";
        public const string NotificationMissingExplicitConstructorId = "NR0018";
        public const string ScopedLifetimeConstructorParameterMustBeInterfaceId = "NR0019";
        public const string TaskItemMissingScopedLifetimeId = "NR0020";
        public const string RecurringJobMissingScopedLifetimeId = "NR0021";
        public const string ModelMissingValidatableObjectId = "NR0022";
        public const string SearchCriteriaMissingValidatableObjectId = "NR0023";
        public const string ControllerMissingRouteAttributeId = "NR0024";
        public const string NonNullableValueTypePropertyMissingRequiredOnModelId = "NR0025";
        public const string ServiceBaseMissingScopedLifetimeId = "NR0026";
        public const string ToStringOverrideMissingExcludeFromCodeCoverageId = "NR0027";
        public const string ExecuteUpdateUsageId = "NR0028";
        public const string ExecuteDeleteUsageId = "NR0029";
        public const string HttpClientInConstructorId = "NR0030";
        public const string ILoggerGenericInConstructorId = "NR0031";

        private const string Category = "Usage";

        private static readonly DiagnosticDescriptor MissingRequiredRule = new DiagnosticDescriptor(
            id: MissingRequiredAttributeId,
            title: "Endpoint parameter missing [Required]",
            messageFormat: "Parameter '{0}' on endpoint '{1}' must be decorated with [Required]",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "All parameters on controller endpoint methods must be marked with the [Required] attribute.");

        private static readonly DiagnosticDescriptor MissingBindingRule = new DiagnosticDescriptor(
            id: MissingBindingAttributeId,
            title: "Endpoint parameter missing a binding attribute",
            messageFormat: "Parameter '{0}' on endpoint '{1}' must be decorated with [FromQuery], [FromBody], or [FromRoute]",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "All parameters on controller endpoint methods must have one binding attribute: [FromQuery], [FromBody], [FromForm], or [FromRoute].");

        private static readonly DiagnosticDescriptor MissingSwaggerOperationRule = new DiagnosticDescriptor(
            id: MissingSwaggerOperationAttributeId,
            title: "Endpoint missing [SwaggerOperation]",
            messageFormat: "Endpoint '{0}' must be decorated with [SwaggerOperation]",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "All controller endpoint methods must be decorated with the [SwaggerOperation] attribute.");

        private static readonly DiagnosticDescriptor FromBodyOnGetRule = new DiagnosticDescriptor(
            id: FromBodyOnGetAttributeId,
            title: "[FromBody] is not allowed on a GET endpoint parameter",
            messageFormat: "Parameter '{0}' on GET endpoint '{1}' cannot be decorated with [FromBody]",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "GET requests do not support a request body. Remove [FromBody] or change the HTTP verb.");

        private static readonly DiagnosticDescriptor MultipleFromBodyRule = new DiagnosticDescriptor(
            id: MultipleFromBodyAttributeId,
            title: "Multiple [FromBody] parameters on endpoint",
            messageFormat: "Parameter '{0}' on endpoint '{1}' - only one parameter per endpoint may be decorated with [FromBody]",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "ASP.NET Core only supports a single [FromBody] parameter per endpoint. Wrap multiple values in a single model class.");

        private static readonly DiagnosticDescriptor FromBodyOnValueTypeRule = new DiagnosticDescriptor(
            id: FromBodyOnValueTypeAttributeId,
            title: "[FromBody] parameter must be a reference type",
            messageFormat: "Parameter '{0}' on endpoint '{1}' is a value type ('{2}') and cannot be decorated with [FromBody]",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "[FromBody] deserialises the request body into an object and requires a reference type. Use a class to wrap the value instead.");

        private static readonly DiagnosticDescriptor EnumNameMissingConstantsSuffixRule = new DiagnosticDescriptor(
            id: EnumNameMissingConstantsSuffixId,
            title: "Enum name must end with 'Constants'",
            messageFormat: "Enum '{0}' must have a name ending with 'Constants'",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "All enum type names must end with the suffix 'Constants' to follow the project naming convention.");

        private static readonly DiagnosticDescriptor StringPropertyMissingMaxLengthRule = new DiagnosticDescriptor(
            id: StringPropertyMissingMaxLengthId,
            title: "IEntity string property missing max-length annotation",
            messageFormat: "String property '{0}' on '{1}' must be decorated with [MaxLength] or [MaxLengthUnbounded]",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "All string properties on types that implement IEntity must declare a maximum length using [MaxLength] or [MaxLengthUnbounded] so that the database column size is explicitly constrained.");

        private static readonly DiagnosticDescriptor NonNullableValueTypePropertyMissingRequiredRule = new DiagnosticDescriptor(
            id: NonNullableValueTypePropertyMissingRequiredId,
            title: "IEntity non-nullable value type property missing [Required]",
            messageFormat: "Non-nullable value type property '{0}' on '{1}' must be decorated with [Required]",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "All non-nullable value type properties on types that implement IEntity must be marked with [Required] to ensure the value is explicitly provided and persisted correctly.");

        private static readonly DiagnosticDescriptor DateTimePropertyOnModelRule = new DiagnosticDescriptor(
            id: DateTimePropertyOnModelId,
            title: "IModel property must not use DateTime",
            messageFormat: "Property '{0}' on '{1}' uses DateTime; use NodaTime.LocalDate or NodaTime.LocalDateTime instead of DateTime",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Types that implement IModel must not use DateTime or DateTime?. Use NodaTime.LocalDate for date-only values and NodaTime.LocalDateTime for date-and-time values.");

        private static readonly DiagnosticDescriptor LocalDatePropertyMissingLocalDateRangeRule = new DiagnosticDescriptor(
            id: LocalDatePropertyMissingLocalDateRangeId,
            title: "IModel LocalDate property missing [LocalDateRange]",
            messageFormat: "Property '{0}' on '{1}' is of type LocalDate or LocalDate? and must be decorated with [LocalDateRange]",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "All LocalDate and LocalDate? properties on types that implement IModel must be annotated with [LocalDateRange] to define valid date boundaries.");

        private static readonly DiagnosticDescriptor LocalDateTimePropertyMissingLocalDateTimeRangeRule = new DiagnosticDescriptor(
            id: LocalDateTimePropertyMissingLocalDateTimeRangeId,
            title: "IModel LocalDateTime property missing [LocalDateTimeRange]",
            messageFormat: "Property '{0}' on '{1}' is of type LocalDateTime or LocalDateTime? and must be decorated with [LocalDateTimeRange]",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "All LocalDateTime and LocalDateTime? properties on types that implement IModel must be annotated with [LocalDateTimeRange] to define valid date-time boundaries.");

        private static readonly DiagnosticDescriptor SearchablePropertyMustBeStringRule = new DiagnosticDescriptor(
            id: SearchablePropertyMustBeStringId,
            title: "[Searchable] property must be of type string",
            messageFormat: "Property '{0}' on '{1}' is marked with [Searchable] but is of type '{2}'; [Searchable] properties must be of type string",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Only string properties may be marked with [Searchable] on types that implement IModel.");

        private static readonly DiagnosticDescriptor ReferenceModelMissingInterfaceRule = new DiagnosticDescriptor(
            id: ReferenceModelMissingInterfaceId,
            title: "Class ending with 'ReferenceModel' must implement IReferenceModel",
            messageFormat: "Class '{0}' has a name ending with 'ReferenceModel' but does not implement Nullref.Common.ModelBases.Models.IReferenceModel",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Any class whose name ends with 'ReferenceModel' must implement Nullref.Common.ModelBases.Models.IReferenceModel to enforce the reference model contract.");

        private static readonly DiagnosticDescriptor NonNullableStringPropertyMissingRequiredRule = new DiagnosticDescriptor(
            id: NonNullableStringPropertyMissingRequiredId,
            title: "IModel non-nullable string property missing [Required]",
            messageFormat: "Non-nullable string property '{0}' on '{1}' must be decorated with [Required]",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Non-nullable string properties on types that implement IModel must be marked with [Required] to ensure the value is explicitly provided.");

        private static readonly DiagnosticDescriptor NullableStringPropertyMustNotHaveRequiredRule = new DiagnosticDescriptor(
            id: NullableStringPropertyMustNotHaveRequiredId,
            title: "IModel nullable string property must not have [Required]",
            messageFormat: "Nullable string property '{0}' on '{1}' must not be decorated with [Required]",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Nullable string properties (string?) on types that implement IModel must not be marked with [Required] because the value is intentionally optional.");

        private static readonly DiagnosticDescriptor NullableValueTypePropertyMustNotHaveRequiredRule = new DiagnosticDescriptor(
            id: NullableValueTypePropertyMustNotHaveRequiredId,
            title: "Nullable value type property must not have [Required]",
            messageFormat: "Nullable value type property '{0}' on '{1}' of type '{2}' must not be decorated with [Required]",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Nullable value type properties (e.g. int?, bool?, DateTime?) must not be marked with [Required] because the value is intentionally optional.");

        private static readonly DiagnosticDescriptor NotificationMissingExplicitConstructorRule = new DiagnosticDescriptor(
            id: NotificationMissingExplicitConstructorId,
            title: "INotification type must have an explicit constructor",
            messageFormat: "Type '{0}' implements INotification but has no explicit constructor; all INotification types must have a hand-written constructor",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Types that implement MediatR.INotification must define at least one explicit constructor. Relying on the compiler-generated default constructor is not allowed.");

        private static readonly DiagnosticDescriptor ScopedLifetimeConstructorParameterMustBeInterfaceRule = new DiagnosticDescriptor(
            id: ScopedLifetimeConstructorParameterMustBeInterfaceId,
            title: "[ScopedLifetime] constructor parameter must be an interface or approved class",
            messageFormat: "Constructor parameter '{0}' of type '{1}' in '{2}' must be an interface, inherit from ContextBase or DbContext, or implement ISettings",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Classes decorated with [ScopedLifetime] must only inject interfaces, ContextBase or DbContext derived types, or ISettings implementations into their constructors.");

        private static readonly DiagnosticDescriptor TaskItemMissingScopedLifetimeRule = new DiagnosticDescriptor(
            id: TaskItemMissingScopedLifetimeId,
            title: "ITaskItem type must be decorated with [ScopedLifetime] and the name must end with 'Task'",
            messageFormat: "Type '{0}' implements ITaskItem but is not decorated with [ScopedLifetime]",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "All types that implement Nullref.Common.TaskQueue.ITaskItem must be decorated with the [ScopedLifetime] attribute.");

        private static readonly DiagnosticDescriptor RecurringJobMissingScopedLifetimeRule = new DiagnosticDescriptor(
            id: RecurringJobMissingScopedLifetimeId,
            title: "IRecurringJob type must be decorated with [ScopedLifetime] and the name must end with 'Job'",
            messageFormat: "Type '{0}' implements IRecurringJob but is not decorated with [ScopedLifetime]",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "All types that implement Nullref.Common.TaskQueue.IRecurringJob must be decorated with the [ScopedLifetime] attribute.");

        private static readonly DiagnosticDescriptor ModelMissingValidatableObjectRule = new DiagnosticDescriptor(
            id: ModelMissingValidatableObjectId,
            title: "IModel type must implement IValidatableObject",
            messageFormat: "Type '{0}' implements IModel but does not implement System.ComponentModel.DataAnnotations.IValidatableObject",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "All types that implement IModel must also implement System.ComponentModel.DataAnnotations.IValidatableObject to support validation, unless the type is defined in the Nullref.Common.ModelBases.Models namespace.");

        private static readonly DiagnosticDescriptor SearchCriteriaMissingValidatableObjectRule = new DiagnosticDescriptor(
            id: SearchCriteriaMissingValidatableObjectId,
            title: "ISearchCriteria type must implement IValidatableObject",
            messageFormat: "Type '{0}' implements ISearchCriteria but does not implement System.ComponentModel.DataAnnotations.IValidatableObject",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "All types that implement ISearchCriteria must also implement System.ComponentModel.DataAnnotations.IValidatableObject to support validation, unless the type is defined in the Nullref.Common.ModelBases.Models namespace.");

        private static readonly DiagnosticDescriptor ControllerMissingRouteAttributeRule = new DiagnosticDescriptor(
            id: ControllerMissingRouteAttributeId,
            title: "Controller missing [Route] attribute",
            messageFormat: "Controller '{0}' must be decorated with [Route]",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "All controllers must be decorated with the [Route] attribute to explicitly define their URL prefix.");

        private static readonly DiagnosticDescriptor NonNullableValueTypePropertyMissingRequiredOnModelRule = new DiagnosticDescriptor(
            id: NonNullableValueTypePropertyMissingRequiredOnModelId,
            title: "IModel non-nullable value type property missing [Required]",
            messageFormat: "Non-nullable value type property '{0}' on '{1}' must be decorated with [Required]",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "All non-nullable value type properties on types that implement IModel must be marked with [Required] to ensure the value is explicitly provided.");

        private static readonly DiagnosticDescriptor ServiceBaseMissingScopedLifetimeRule = new DiagnosticDescriptor(
            id: ServiceBaseMissingScopedLifetimeId,
            title: "ServiceBase-derived type must be decorated with [ScopedLifetime] or [NoLifetime]",
            messageFormat: "Type '{0}' inherits from ServiceBase but is not decorated with [ScopedLifetime] or [NoLifetime]",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "All classes that inherit from ServiceBase must be decorated with the [ScopedLifetime] or [NoLifetime] attribute.");

        private static readonly DiagnosticDescriptor ToStringOverrideMissingExcludeFromCodeCoverageRule = new DiagnosticDescriptor(
            id: ToStringOverrideMissingExcludeFromCodeCoverageId,
            title: "IModel ToString() override missing [ExcludeFromCodeCoverage]",
            messageFormat: "ToString() override on '{0}' must be decorated with [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "All ToString() overrides on types that implement IModel must be decorated with [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage] to exclude them from code coverage metrics.");

        private static readonly DiagnosticDescriptor ExecuteUpdateUsageRule = new DiagnosticDescriptor(
            id: ExecuteUpdateUsageId,
            title: "Do not use ExecuteUpdate directly",
            messageFormat: "Use 'Nullref.Common.EFFunctional.FunctionalExtensions.Update' instead of 'EntityFrameworkQueryableExtensions.ExecuteUpdate'",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Direct calls to EntityFrameworkQueryableExtensions.ExecuteUpdate are not allowed. Use Nullref.Common.EFFunctional.FunctionalExtensions.Update instead.");

        private static readonly DiagnosticDescriptor ExecuteDeleteUsageRule = new DiagnosticDescriptor(
            id: ExecuteDeleteUsageId,
            title: "Do not use ExecuteDelete directly",
            messageFormat: "Use 'Nullref.Common.EFFunctional.FunctionalExtensions.Delete' instead of 'EntityFrameworkQueryableExtensions.ExecuteDelete'",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Direct calls to EntityFrameworkQueryableExtensions.ExecuteDelete are not allowed. Use Nullref.Common.EFFunctional.FunctionalExtensions.Delete instead.");

        private static readonly DiagnosticDescriptor HttpClientInConstructorRule = new DiagnosticDescriptor(
            id: HttpClientInConstructorId,
            title: "HttpClient must not be injected via constructor, use IHttpClientFactory instead",
            messageFormat: "Constructor parameter '{0}' in '{1}' is of type HttpClient; inject IHttpClientFactory instead",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "HttpClient must not be injected directly into constructors. Use IHttpClientFactory to create HttpClient instances instead.");

        private static readonly DiagnosticDescriptor ILoggerGenericInConstructorRule = new DiagnosticDescriptor(
            id: ILoggerGenericInConstructorId,
            title: "ILogger<T> must not be injected via constructor; use ILogger instead",
            messageFormat: "Constructor parameter '{0}' in '{1}' uses ILogger<T>; inject the non-generic ILogger instead",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "ILogger<T> must not be injected directly into constructors. Use the non-generic ILogger (Microsoft.Extensions.Logging.ILogger) instead.");

        // Attribute short names used for HTTP verb detection
        private static readonly HashSet<string> HttpVerbAttributeNames = new HashSet<string>
        {
            "HttpGetAttribute",
            "HttpPostAttribute",
            "HttpPutAttribute",
            "HttpDeleteAttribute",
            "HttpPatchAttribute",
            "HttpHeadAttribute",
            "HttpOptionsAttribute"
        };

        // Attribute short names that satisfy the binding requirement
        private static readonly HashSet<string> BindingAttributeNames = new HashSet<string>
        {
            "FromQueryAttribute",
            "FromBodyAttribute",
            "FromFormAttribute",
            "FromRouteAttribute"
        };

        [Flags]
        private enum InterfaceFlags
        {
            None = 0,
            IEntity = 1,
            IModel = 2,
            IReferenceModel = 4,
            INotification = 8,
            ITaskItem = 16,
            IRecurringJob = 32,
            IValidatableObject = 64,
            ISearchCriteria = 128
        }

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
            ImmutableArray.Create(MissingRequiredRule, MissingBindingRule, MissingSwaggerOperationRule, FromBodyOnGetRule, MultipleFromBodyRule, FromBodyOnValueTypeRule, EnumNameMissingConstantsSuffixRule, StringPropertyMissingMaxLengthRule, NonNullableValueTypePropertyMissingRequiredRule, DateTimePropertyOnModelRule, LocalDatePropertyMissingLocalDateRangeRule, LocalDateTimePropertyMissingLocalDateTimeRangeRule, SearchablePropertyMustBeStringRule, ReferenceModelMissingInterfaceRule, NonNullableStringPropertyMissingRequiredRule, NullableStringPropertyMustNotHaveRequiredRule, NullableValueTypePropertyMustNotHaveRequiredRule, NotificationMissingExplicitConstructorRule, ScopedLifetimeConstructorParameterMustBeInterfaceRule, TaskItemMissingScopedLifetimeRule, RecurringJobMissingScopedLifetimeRule, ModelMissingValidatableObjectRule, SearchCriteriaMissingValidatableObjectRule, ControllerMissingRouteAttributeRule, NonNullableValueTypePropertyMissingRequiredOnModelRule, ServiceBaseMissingScopedLifetimeRule, ToStringOverrideMissingExcludeFromCodeCoverageRule, ExecuteUpdateUsageRule, ExecuteDeleteUsageRule, HttpClientInConstructorRule, ILoggerGenericInConstructorRule);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterSymbolAction(AnalyzeMethod, SymbolKind.Method);
            context.RegisterSymbolAction(AnalyzeNamedType, SymbolKind.NamedType);
            context.RegisterSymbolAction(AnalyzeProperty, SymbolKind.Property);
            context.RegisterOperationAction(AnalyzeInvocation, OperationKind.Invocation);
        }

        private static void AnalyzeMethod(SymbolAnalysisContext context)
        {
            var method = (IMethodSymbol)context.Symbol;

            // Only ordinary, public methods are candidates for endpoints
            if (method.MethodKind != MethodKind.Ordinary ||
                method.DeclaredAccessibility != Accessibility.Public)
            {
                return;
            }

            if (method.Name == "ToString" &&
                method.IsOverride &&
                method.Parameters.Length == 0 &&
                method.ContainingType != null &&
                ImplementsIModel(method.ContainingType) &&
                !HasMethodAttribute(method, "ExcludeFromCodeCoverageAttribute"))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    ToStringOverrideMissingExcludeFromCodeCoverageRule,
                    method.Locations.FirstOrDefault(),
                    method.ContainingType.Name));
            }

            // Containing type must inherit from ControllerBase
            if (!InheritsFromControllerBase(method.ContainingType))
                return;

            // Method must be annotated with an HTTP verb attribute
            if (!HasHttpVerbAttribute(method))
                return;

            if (!HasMethodAttribute(method, "SwaggerOperationAttribute"))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    MissingSwaggerOperationRule,
                    method.Locations.FirstOrDefault(),
                    method.Name));
            }

            var isGetMethod = HasMethodAttribute(method, "HttpGetAttribute");

            var fromBodyParameters = method.Parameters
                .Where(p => p.Type.Name != "CancellationToken" && HasAttribute(p, "FromBodyAttribute"))
                .ToList();

            if (fromBodyParameters.Count > 1)
            {
                foreach (var fromBodyParameter in fromBodyParameters)
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        MultipleFromBodyRule,
                        fromBodyParameter.Locations.FirstOrDefault(),
                        fromBodyParameter.Name,
                        method.Name));
                }
            }

            foreach (var parameter in method.Parameters)
            {
                // ASP.NET Core automatically binds CancellationToken – skip it
                if (parameter.Type.Name == "CancellationToken")
                    continue;

                var location = parameter.Locations.FirstOrDefault();
                if (location == null)
                    continue;

                if (isGetMethod && HasAttribute(parameter, "FromBodyAttribute"))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        FromBodyOnGetRule,
                        location,
                        parameter.Name,
                        method.Name));
                }

                if (parameter.Type.IsValueType && HasAttribute(parameter, "FromBodyAttribute"))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        FromBodyOnValueTypeRule,
                        location,
                        parameter.Name,
                        method.Name,
                        parameter.Type.Name));
                }

                if (!HasAttribute(parameter, "RequiredAttribute"))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        MissingRequiredRule,
                        location,
                        parameter.Name,
                        method.Name));
                }

                if (!HasAnyAttribute(parameter, BindingAttributeNames))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        MissingBindingRule,
                        location,
                        parameter.Name,
                        method.Name));
                }
            }
        }

        private static void AnalyzeProperty(SymbolAnalysisContext context)
        {
            var property = (IPropertySymbol)context.Symbol;

            if (!IsNullableValueType(property.Type))
                return;

            if (HasPropertyAttribute(property, "RequiredAttribute"))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    NullableValueTypePropertyMustNotHaveRequiredRule,
                    property.Locations.FirstOrDefault(),
                    property.Name,
                    property.ContainingType.Name,
                    property.Type.Name));
            }
        }

        private static void AnalyzeNamedType(SymbolAnalysisContext context)
        {
            var namedType = (INamedTypeSymbol)context.Symbol;

            if (namedType.TypeKind == TypeKind.Enum)
            {
                if (!namedType.Name.EndsWith("Constants"))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        EnumNameMissingConstantsSuffixRule,
                        namedType.Locations.FirstOrDefault(),
                        namedType.Name));
                }
                return;
            }

            if (namedType.TypeKind != TypeKind.Class)
                return;

            var interfaceFlags = GetInterfaceFlags(namedType);

            if ((interfaceFlags & InterfaceFlags.IEntity) != 0)
            {
                // Filter properties once instead of iterating all members multiple times
                var properties = namedType.GetMembers().OfType<IPropertySymbol>().ToList();
                foreach (var member in properties)
                {
                    if (member.Type.SpecialType == SpecialType.System_String)
                    {
                        if (!HasPropertyAttribute(member, "MaxLengthAttribute") &&
                            !HasPropertyAttribute(member, "MaxLengthUnboundedAttribute"))
                        {
                            context.ReportDiagnostic(Diagnostic.Create(
                                StringPropertyMissingMaxLengthRule,
                                member.Locations.FirstOrDefault(),
                                member.Name,
                                namedType.Name));
                        }
                    }

                    if (IsNonNullableValueType(member.Type) &&
                        !HasPropertyAttribute(member, "RequiredAttribute"))
                    {
                        context.ReportDiagnostic(Diagnostic.Create(
                            NonNullableValueTypePropertyMissingRequiredRule,
                            member.Locations.FirstOrDefault(),
                            member.Name,
                            namedType.Name));
                    }
                }
            }

            if ((interfaceFlags & InterfaceFlags.IModel) != 0)
            {
                var properties = namedType.GetMembers().OfType<IPropertySymbol>().ToList();
                foreach (var member in properties)
                {
                    if (IsDateTimeType(member.Type))
                    {
                        context.ReportDiagnostic(Diagnostic.Create(
                            DateTimePropertyOnModelRule,
                            member.Locations.FirstOrDefault(),
                            member.Name,
                            namedType.Name));
                    }

                    if (IsLocalDateType(member.Type) &&
                        !HasPropertyAttribute(member, "LocalDateRangeAttribute"))
                    {
                        context.ReportDiagnostic(Diagnostic.Create(
                            LocalDatePropertyMissingLocalDateRangeRule,
                            member.Locations.FirstOrDefault(),
                            member.Name,
                            namedType.Name));
                    }

                    if (IsLocalDateTimeType(member.Type) &&
                        !HasPropertyAttribute(member, "LocalDateTimeRangeAttribute"))
                    {
                        context.ReportDiagnostic(Diagnostic.Create(
                            LocalDateTimePropertyMissingLocalDateTimeRangeRule,
                            member.Locations.FirstOrDefault(),
                            member.Name,
                            namedType.Name));
                    }

                    if (HasPropertyAttributeInNamespace(member, "SearchableAttribute", "Nullref.Common.TextToQuery") &&
                        member.Type.SpecialType != SpecialType.System_String)
                    {
                        context.ReportDiagnostic(Diagnostic.Create(
                            SearchablePropertyMustBeStringRule,
                            member.Locations.FirstOrDefault(),
                            member.Name,
                            namedType.Name,
                            member.Type.Name));
                    }

                    if (member.DeclaredAccessibility == Accessibility.Public &&
                        IsNonNullableValueType(member.Type) &&
                        !HasPropertyAttribute(member, "RequiredAttribute"))
                    {
                        context.ReportDiagnostic(Diagnostic.Create(
                            NonNullableValueTypePropertyMissingRequiredOnModelRule,
                            member.Locations.FirstOrDefault(),
                            member.Name,
                            namedType.Name));
                    }

                    if (member.Type.SpecialType == SpecialType.System_String)
                    {
                        if (member.DeclaredAccessibility == Accessibility.Public &&
                            member.NullableAnnotation == NullableAnnotation.NotAnnotated &&
                            !HasPropertyAttribute(member, "RequiredAttribute"))
                        {
                            context.ReportDiagnostic(Diagnostic.Create(
                                NonNullableStringPropertyMissingRequiredRule,
                                member.Locations.FirstOrDefault(),
                                member.Name,
                                namedType.Name));
                        }

                        if (member.NullableAnnotation == NullableAnnotation.Annotated &&
                            HasPropertyAttribute(member, "RequiredAttribute"))
                        {
                            context.ReportDiagnostic(Diagnostic.Create(
                                NullableStringPropertyMustNotHaveRequiredRule,
                                member.Locations.FirstOrDefault(),
                                member.Name,
                                namedType.Name));
                        }
                    }
                }

                var modelNamespace = namedType.ContainingNamespace?.ToDisplayString() ?? string.Empty;
                if (!modelNamespace.StartsWith("Nullref.Common.ModelBases.Models") &&
                    (interfaceFlags & InterfaceFlags.IValidatableObject) == 0)
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        ModelMissingValidatableObjectRule,
                        namedType.Locations.FirstOrDefault(),
                        namedType.Name));
                }
            }

            if (namedType.Name.EndsWith("ReferenceModel") && (interfaceFlags & InterfaceFlags.IReferenceModel) == 0)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    ReferenceModelMissingInterfaceRule,
                    namedType.Locations.FirstOrDefault(),
                    namedType.Name));
            }

            if ((interfaceFlags & InterfaceFlags.ISearchCriteria) != 0)
            {
                var searchCriteriaNamespace = namedType.ContainingNamespace?.ToDisplayString() ?? string.Empty;
                if (!searchCriteriaNamespace.StartsWith("Nullref.Common.ModelBases.Models") &&
                    (interfaceFlags & InterfaceFlags.IValidatableObject) == 0)
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        SearchCriteriaMissingValidatableObjectRule,
                        namedType.Locations.FirstOrDefault(),
                        namedType.Name));
                }
            }

            if ((interfaceFlags & InterfaceFlags.INotification) != 0 &&
                namedType.InstanceConstructors.All(c => c.IsImplicitlyDeclared))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    NotificationMissingExplicitConstructorRule,
                    namedType.Locations.FirstOrDefault(),
                    namedType.Name));
            }

            if (HasNamedTypeAttribute(namedType, "ScopedLifetimeAttribute"))
            {
                foreach (var constructor in namedType.InstanceConstructors.Where(c => !c.IsImplicitlyDeclared))
                {
                    foreach (var parameter in constructor.Parameters)
                    {
                        if (!IsAllowedConstructorParameterType(parameter.Type))
                        {
                            context.ReportDiagnostic(Diagnostic.Create(
                                ScopedLifetimeConstructorParameterMustBeInterfaceRule,
                                parameter.Locations.FirstOrDefault(),
                                parameter.Name,
                                parameter.Type.Name,
                                namedType.Name));
                        }
                    }
                }
            }

            if ((interfaceFlags & InterfaceFlags.ITaskItem) != 0 && !namedType.IsAbstract && namedType.Name.EndsWith("Task") && !HasNamedTypeAttribute(namedType, "ScopedLifetimeAttribute"))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    TaskItemMissingScopedLifetimeRule,
                    namedType.Locations.FirstOrDefault(),
                    namedType.Name));
            }

            if ((interfaceFlags & InterfaceFlags.IRecurringJob) != 0 && !namedType.IsAbstract && namedType.Name.EndsWith("Job") && !HasNamedTypeAttribute(namedType, "ScopedLifetimeAttribute"))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    RecurringJobMissingScopedLifetimeRule,
                    namedType.Locations.FirstOrDefault(),
                    namedType.Name));
            }

            if (!namedType.IsAbstract && InheritsFromServiceBase(namedType) && !HasNamedTypeAttribute(namedType, "ScopedLifetimeAttribute") && !HasNamedTypeAttribute(namedType, "NoLifetimeAttribute"))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    ServiceBaseMissingScopedLifetimeRule,
                    namedType.Locations.FirstOrDefault(),
                    namedType.Name));
            }

            if (!namedType.IsAbstract && InheritsFromControllerBase(namedType))
            {
                if (!HasNamedTypeAttribute(namedType, "RouteAttribute"))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        ControllerMissingRouteAttributeRule,
                        namedType.Locations.FirstOrDefault(),
                        namedType.Name));
                }
            }

            foreach (var constructor in namedType.InstanceConstructors.Where(c => !c.IsImplicitlyDeclared))
            {
                foreach (var parameter in constructor.Parameters)
                {
                    if (parameter.Type.Name == "HttpClient" &&
                        parameter.Type.ContainingNamespace?.ToDisplayString() == "System.Net.Http")
                    {
                        context.ReportDiagnostic(Diagnostic.Create(
                            HttpClientInConstructorRule,
                            parameter.Locations.FirstOrDefault(),
                            parameter.Name,
                            namedType.Name));
                    }

                    if (parameter.Type is INamedTypeSymbol loggerType &&
                        loggerType.TypeArguments.Length == 1 &&
                        loggerType.Name == "ILogger" &&
                        loggerType.ContainingNamespace?.ToDisplayString() == "Microsoft.Extensions.Logging")
                    {
                        context.ReportDiagnostic(Diagnostic.Create(
                            ILoggerGenericInConstructorRule,
                            parameter.Locations.FirstOrDefault(),
                            parameter.Name,
                            namedType.Name));
                    }
                }
            }
        }

        private static void AnalyzeInvocation(OperationAnalysisContext context)
        {
            var invocation = (IInvocationOperation)context.Operation;
            var method = invocation.TargetMethod;

            if (method.ContainingType.Name != "EntityFrameworkQueryableExtensions" ||
                method.ContainingType.ContainingNamespace?.ToDisplayString() != "Microsoft.EntityFrameworkCore")
                return;

            if (method.Name == "ExecuteUpdate")
            {
                if (context.ContainingSymbol is IMethodSymbol containingMethod &&
                    containingMethod.Name == "Update" &&
                    containingMethod.ContainingType.Name == "FunctionalExtensions" &&
                    containingMethod.ContainingType.ContainingNamespace?.ToDisplayString() == "Nullref.Common.EFFunctional")
                    return;

                context.ReportDiagnostic(Diagnostic.Create(
                    ExecuteUpdateUsageRule,
                    invocation.Syntax.GetLocation()));
            }
            else if (method.Name == "ExecuteDelete")
            {
                if (context.ContainingSymbol is IMethodSymbol containingMethod &&
                    containingMethod.Name == "Delete" &&
                    containingMethod.ContainingType.Name == "FunctionalExtensions" &&
                    containingMethod.ContainingType.ContainingNamespace?.ToDisplayString() == "Nullref.Common.EFFunctional")
                    return;

                context.ReportDiagnostic(Diagnostic.Create(
                    ExecuteDeleteUsageRule,
                    invocation.Syntax.GetLocation()));
            }
        }

        /// <summary>
        /// Walks the inheritance chain looking for ControllerBase or Controller.
        /// This correctly handles intermediate base classes like AppControllerBase.
        /// </summary>
        private static bool InheritsFromControllerBase(INamedTypeSymbol type)
        {
            var current = type.BaseType;
            while (current != null)
            {
                if (current.Name == "ControllerBase" || current.Name == "Controller")
                    return true;

                current = current.BaseType;
            }

            return false;
        }

        // Not cached: a static symbol-keyed cache would root every compilation for the analyzer's lifetime (RS1008),
        // and Roslyn already caches AllInterfaces on the symbol, so the walk below is cheap.
        private static InterfaceFlags GetInterfaceFlags(INamedTypeSymbol type)
        {
            var flags = InterfaceFlags.None;
            foreach (var iface in type.AllInterfaces)
            {
                var ns = iface.ContainingNamespace?.ToDisplayString();
                switch (iface.Name)
                {
                    case "IEntity" when ns == "Nullref.EFCore.Extensions":
                        flags |= InterfaceFlags.IEntity;
                        break;
                    case "IModel" when ns == "Nullref.Common.ModelBases.Models":
                        flags |= InterfaceFlags.IModel;
                        break;
                    case "IReferenceModel" when ns == "Nullref.Common.ModelBases.Models":
                        flags |= InterfaceFlags.IReferenceModel;
                        break;
                    case "INotification" when ns == "MediatR":
                        flags |= InterfaceFlags.INotification;
                        break;
                    case "ITaskItem" when ns == "Nullref.Common.TaskQueue":
                        flags |= InterfaceFlags.ITaskItem;
                        break;
                    case "IRecurringJob" when ns == "Nullref.Common.TaskQueue":
                        flags |= InterfaceFlags.IRecurringJob;
                        break;
                    case "IValidatableObject" when ns == "System.ComponentModel.DataAnnotations":
                        flags |= InterfaceFlags.IValidatableObject;
                        break;
                    case "ISearchCriteria" when ns == "Nullref.Common.ModelBases.Models":
                        flags |= InterfaceFlags.ISearchCriteria;
                        break;
                }
            }

            return flags;
        }

        private static bool ImplementsIEntity(INamedTypeSymbol type) =>
            (GetInterfaceFlags(type) & InterfaceFlags.IEntity) != 0;

        private static bool ImplementsIModel(INamedTypeSymbol type) =>
            (GetInterfaceFlags(type) & InterfaceFlags.IModel) != 0;

        private static bool ImplementsIReferenceModel(INamedTypeSymbol type) =>
            (GetInterfaceFlags(type) & InterfaceFlags.IReferenceModel) != 0;

        private static bool ImplementsINotification(INamedTypeSymbol type) =>
            (GetInterfaceFlags(type) & InterfaceFlags.INotification) != 0;

        private static bool HasNamedTypeAttribute(INamedTypeSymbol type, string attributeName) =>
            type.GetAttributes().Any(a => a.AttributeClass?.Name == attributeName);

        private static bool IsAllowedConstructorParameterType(ITypeSymbol type)
        {
            if (type.TypeKind == TypeKind.Interface)
                return true;

            if (type is INamedTypeSymbol named &&
                named.Name == "Lazy" &&
                named.ContainingNamespace?.ToDisplayString() == "System")
                return true;

            if (type.TypeKind != TypeKind.Class)
                return true;

            if (type is not INamedTypeSymbol namedType)
                return true;

            return InheritsFromContextBase(namedType) || ImplementsISettings(namedType);
        }

        private static bool InheritsFromContextBase(INamedTypeSymbol type)
        {
            var current = type.BaseType;
            while (current != null)
            {
                if (current.Name == "ContextBase" || current.Name == "DbContext" || current.Name == "MongoContext")
                    return true;
                current = current.BaseType;
            }
            return false;
        }

        private static bool InheritsFromServiceBase(INamedTypeSymbol type) =>
            DesignRuleSymbols.InheritsFromServiceBase(type);

        private static bool ImplementsISettings(INamedTypeSymbol type) =>
            type.AllInterfaces.Any(i =>
                i.Name == "ISettings" &&
                DesignRuleSymbols.IsInAnyPlatformNamespace(i));

        private static bool ImplementsITaskItem(INamedTypeSymbol type) =>
            (GetInterfaceFlags(type) & InterfaceFlags.ITaskItem) != 0;

        private static bool ImplementsIRecurringJob(INamedTypeSymbol type) =>
            (GetInterfaceFlags(type) & InterfaceFlags.IRecurringJob) != 0;

        private static bool ImplementsIValidatableObject(INamedTypeSymbol type) =>
            (GetInterfaceFlags(type) & InterfaceFlags.IValidatableObject) != 0;

        private static bool ImplementsISearchCriteria(INamedTypeSymbol type) =>
            (GetInterfaceFlags(type) & InterfaceFlags.ISearchCriteria) != 0;

        private static bool IsDateTimeType(ITypeSymbol type)
        {
            if (type.SpecialType == SpecialType.System_DateTime)
                return true;

            // DateTime? (Nullable<DateTime>)
            return type is INamedTypeSymbol named &&
                   named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T &&
                   named.TypeArguments.Length == 1 &&
                   named.TypeArguments[0].SpecialType == SpecialType.System_DateTime;
        }

        private static bool IsLocalDateType(ITypeSymbol type)
        {
            // LocalDate
            if (type.Name == "LocalDate" &&
                type.ContainingNamespace?.ToDisplayString() == "NodaTime")
                return true;

            // LocalDate? (Nullable<LocalDate>)
            return type is INamedTypeSymbol named &&
                   named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T &&
                   named.TypeArguments.Length == 1 &&
                   named.TypeArguments[0].Name == "LocalDate" &&
                   named.TypeArguments[0].ContainingNamespace?.ToDisplayString() == "NodaTime";
        }

        private static bool IsLocalDateTimeType(ITypeSymbol type)
        {
            // LocalDateTime
            if (type.Name == "LocalDateTime" &&
                type.ContainingNamespace?.ToDisplayString() == "NodaTime")
                return true;

            // LocalDateTime? (Nullable<LocalDateTime>)
            return type is INamedTypeSymbol named &&
                   named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T &&
                   named.TypeArguments.Length == 1 &&
                   named.TypeArguments[0].Name == "LocalDateTime" &&
                   named.TypeArguments[0].ContainingNamespace?.ToDisplayString() == "NodaTime";
        }

        private static bool HasPropertyAttribute(IPropertySymbol property, string attributeName) =>
            property.GetAttributes().Any(a => a.AttributeClass?.Name == attributeName);

        private static bool HasPropertyAttributeInNamespace(IPropertySymbol property, string attributeName, string namespaceName) =>
            property.GetAttributes().Any(a =>
                a.AttributeClass?.Name == attributeName &&
                a.AttributeClass.ContainingNamespace?.ToDisplayString() == namespaceName);

        private static bool IsNonNullableValueType(ITypeSymbol type)
        {
            if (!type.IsValueType)
                return false;

            // Nullable<T> (e.g. int?, Guid?) is a value type but is nullable – exclude it
            return !(type is INamedTypeSymbol named &&
                     named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T);
        }

        private static bool IsNullableValueType(ITypeSymbol type) =>
            type is INamedTypeSymbol named &&
            named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;

        private static bool HasHttpVerbAttribute(IMethodSymbol method) =>
            method.GetAttributes().Any(a => a.AttributeClass?.Name is string name && HttpVerbAttributeNames.Contains(name));

        private static bool HasMethodAttribute(IMethodSymbol method, string attributeName) =>
            method.GetAttributes().Any(a => a.AttributeClass?.Name == attributeName);

        private static bool HasAttribute(IParameterSymbol parameter, string attributeName) =>
            parameter.GetAttributes().Any(a => a.AttributeClass?.Name == attributeName);

        private static bool HasAnyAttribute(IParameterSymbol parameter, HashSet<string> attributeNames) =>
            parameter.GetAttributes().Any(a => a.AttributeClass?.Name is string name && attributeNames.Contains(name));
    }
}
