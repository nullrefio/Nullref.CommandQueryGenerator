using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using System.Collections.Immutable;
using System.Linq;
using static Nullref.Analyzers.DesignRules.DesignRuleSymbols;

namespace Nullref.Analyzers.DesignRules
{
    /// <summary>
    /// Enforces the UI / wire model rules of the platform standard (§9) on types that implement IModel or ISearchCriteria.
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class ModelDesignAnalyzer : DiagnosticAnalyzer
    {
        public const string TrimOnAutoTrimPropertyId = "NR0076";
        public const string ModelReferencesEntityId = "NR0078";
        public const string ModelStringMissingMaxLengthId = "NR0079";
        public const string ModelEnumMissingEnumDataTypeId = "NR0080";
        public const string ReadOnlyModelPublicSetterId = "NR0082";
        public const string ReadOnlyModelUsedAsInputId = "NR0083";
        public const string AutoTrimOnNonValidatableTypeId = "NR0084";
        public const string QueryModelMissingIModelId = "NR0085";

        private static readonly string[] HttpVerbAttributeNames =
        {
            "HttpGetAttribute", "HttpPostAttribute", "HttpPutAttribute", "HttpDeleteAttribute",
            "HttpPatchAttribute", "HttpHeadAttribute", "HttpOptionsAttribute"
        };

        private static readonly DiagnosticDescriptor TrimOnAutoTrimPropertyRule = new DiagnosticDescriptor(
            id: TrimOnAutoTrimPropertyId,
            title: "Do not trim an [AutoTrim] property",
            messageFormat: "'{0}.{1}' is marked [AutoTrim] and is already trimmed by Validate(); do not call Trim() on it",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "MDL-01: a property marked [AutoTrim] is already trimmed by model.Validate(). Use the value as is.");

        private static readonly DiagnosticDescriptor ModelReferencesEntityRule = new DiagnosticDescriptor(
            id: ModelReferencesEntityId,
            title: "Model must not reference an entity type",
            messageFormat: "Property '{0}' on model '{1}' references entity type '{2}'; map it to a model instead",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Types that implement IModel must not expose IEntity types, directly or through collections and generic arguments. Entities never travel on the wire.");

        private static readonly DiagnosticDescriptor ModelStringMissingMaxLengthRule = new DiagnosticDescriptor(
            id: ModelStringMissingMaxLengthId,
            title: "IModel string property missing [MaxLength]",
            messageFormat: "String property '{0}' on model '{1}' must be decorated with [MaxLength(...)] reusing the entity constant; [MaxLengthUnbounded] is for entities only",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Every settable string property on an IModel must carry [MaxLength], reusing the entity constant such as [MaxLength(DbEntity.Job.MaxLengthValues.Title)]. [MaxLengthUnbounded] is not allowed on models.");

        private static readonly DiagnosticDescriptor ModelEnumMissingEnumDataTypeRule = new DiagnosticDescriptor(
            id: ModelEnumMissingEnumDataTypeId,
            title: "IModel enum property missing [EnumDataType]",
            messageFormat: "Enum property '{0}' on model '{1}' must be decorated with [EnumDataType(typeof({2}))]",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Every settable enum property on an IModel must carry [EnumDataType(typeof(X))] naming its own enum type.");

        private static readonly DiagnosticDescriptor ReadOnlyModelPublicSetterRule = new DiagnosticDescriptor(
            id: ReadOnlyModelPublicSetterId,
            title: "[ReadOnly(true)] model setters must be internal",
            messageFormat: "Property '{0}' on read-only model '{1}' must have an internal setter or none",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Output-only models are [ReadOnly(true)] with '{ get; internal set; }', so only mappers can build them.");

        private static readonly DiagnosticDescriptor ReadOnlyModelUsedAsInputRule = new DiagnosticDescriptor(
            id: ReadOnlyModelUsedAsInputId,
            title: "[ReadOnly(true)] model must not be used as input",
            messageFormat: "Parameter '{0}' of '{1}' uses read-only output model '{2}' as input",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "A [ReadOnly(true)] model is output only and is never accepted as a controller action parameter or a [QueryMethod]/[CommandMethod] parameter.");

        private static readonly DiagnosticDescriptor AutoTrimOnNonValidatableTypeRule = new DiagnosticDescriptor(
            id: AutoTrimOnNonValidatableTypeId,
            title: "[AutoTrim] requires an IValidatableObject type",
            messageFormat: "Property '{0}' is marked [AutoTrim] but '{1}' does not implement IValidatableObject",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "[AutoTrim] is applied by Validate(), so it is only allowed on types that implement System.ComponentModel.DataAnnotations.IValidatableObject.");

        private static readonly DiagnosticDescriptor QueryModelMissingIModelRule = new DiagnosticDescriptor(
            id: QueryModelMissingIModelId,
            title: "Query model must implement IModel",
            messageFormat: "Query model '{0}' must implement IModel",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Types that implement ISearchCriteria or derive from PagingCriteriaModel are API models and must implement IModel.");

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
            ImmutableArray.Create(TrimOnAutoTrimPropertyRule, ModelReferencesEntityRule, ModelStringMissingMaxLengthRule, ModelEnumMissingEnumDataTypeRule, ReadOnlyModelPublicSetterRule, ReadOnlyModelUsedAsInputRule, AutoTrimOnNonValidatableTypeRule, QueryModelMissingIModelRule);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterSymbolAction(AnalyzeNamedType, SymbolKind.NamedType);
            context.RegisterSymbolAction(AnalyzeMethod, SymbolKind.Method);
            context.RegisterOperationAction(AnalyzeInvocation, OperationKind.Invocation);
        }

        private static void AnalyzeNamedType(SymbolAnalysisContext context)
        {
            var type = (INamedTypeSymbol)context.Symbol;
            if (type.TypeKind != TypeKind.Class && type.TypeKind != TypeKind.Interface)
                return;

            var properties = type.GetMembers()
                .OfType<IPropertySymbol>()
                .Where(p => !p.IsStatic && !p.IsImplicitlyDeclared)
                .ToList();

            if (type.TypeKind == TypeKind.Class && !ImplementsValidatableObject(type))
            {
                foreach (var property in properties.Where(p => HasAttribute(p, "AutoTrimAttribute")))
                {
                    context.ReportDiagnostic(Diagnostic.Create(AutoTrimOnNonValidatableTypeRule, GetLocation(property), property.Name, type.Name));
                }
            }

            if (IsModelBasesNamespace(type))
                return;

            var isModel = IsModel(type);

            if (type.TypeKind == TypeKind.Class &&
                !isModel &&
                (IsSearchCriteria(type) || InheritsFromPlatformClass(type, "PagingCriteriaModel")))
            {
                context.ReportDiagnostic(Diagnostic.Create(QueryModelMissingIModelRule, GetLocation(type), type.Name));
            }

            if (!isModel)
                return;

            var isReadOnlyModel = type.TypeKind == TypeKind.Class && IsReadOnlyType(type);

            foreach (var property in properties)
            {
                var location = GetLocation(property);

                var entityType = GetReferencedTypes(property.Type).FirstOrDefault(t => t.TypeKind != TypeKind.TypeParameter && IsEntity(t));
                if (entityType != null)
                {
                    context.ReportDiagnostic(Diagnostic.Create(ModelReferencesEntityRule, location, property.Name, type.Name, entityType.Name));
                }

                if (type.TypeKind != TypeKind.Class ||
                    property.DeclaredAccessibility != Accessibility.Public ||
                    property.SetMethod == null)
                {
                    continue;
                }

                if (property.Type.SpecialType == SpecialType.System_String && !HasAttribute(property, "MaxLengthAttribute"))
                {
                    context.ReportDiagnostic(Diagnostic.Create(ModelStringMissingMaxLengthRule, location, property.Name, type.Name));
                }

                var enumType = UnwrapNullable(property.Type);
                if (enumType.TypeKind == TypeKind.Enum && !HasMatchingEnumDataType(property, enumType))
                {
                    context.ReportDiagnostic(Diagnostic.Create(ModelEnumMissingEnumDataTypeRule, location, property.Name, type.Name, enumType.Name));
                }

                if (isReadOnlyModel &&
                    property.SetMethod.DeclaredAccessibility != Accessibility.Internal &&
                    property.SetMethod.DeclaredAccessibility != Accessibility.Private)
                {
                    context.ReportDiagnostic(Diagnostic.Create(ReadOnlyModelPublicSetterRule, location, property.Name, type.Name));
                }
            }
        }

        private static void AnalyzeMethod(SymbolAnalysisContext context)
        {
            var method = (IMethodSymbol)context.Symbol;
            if (method.MethodKind != MethodKind.Ordinary || method.ContainingType == null)
                return;

            var isControllerAction =
                method.DeclaredAccessibility == Accessibility.Public &&
                InheritsFromControllerBase(method.ContainingType) &&
                HttpVerbAttributeNames.Any(name => HasAttribute(method, name));

            var isCqrsMethod = HasAttribute(method, "QueryMethodAttribute") || HasAttribute(method, "CommandMethodAttribute");

            if (!isControllerAction && !isCqrsMethod)
                return;

            foreach (var parameter in method.Parameters)
            {
                var readOnlyType = GetReferencedTypes(parameter.Type).FirstOrDefault(t => t.TypeKind == TypeKind.Class && IsReadOnlyType(t));
                if (readOnlyType != null)
                {
                    context.ReportDiagnostic(Diagnostic.Create(ReadOnlyModelUsedAsInputRule, GetLocation(parameter), parameter.Name, method.Name, readOnlyType.Name));
                }
            }
        }

        private static void AnalyzeInvocation(OperationAnalysisContext context)
        {
            var invocation = (IInvocationOperation)context.Operation;
            if (invocation.TargetMethod.Name != "Trim" || invocation.TargetMethod.ContainingType.SpecialType != SpecialType.System_String)
                return;

            var receiver = invocation.Instance;

            // model.Name?.Trim(): the receiver is the conditional access target
            if (receiver is IConditionalAccessInstanceOperation)
            {
                var parent = invocation.Parent;
                while (parent != null && parent is not IConditionalAccessOperation)
                    parent = parent.Parent;

                receiver = (parent as IConditionalAccessOperation)?.Operation;
            }

            while (receiver is IConversionOperation conversion)
                receiver = conversion.Operand;

            if (receiver is IPropertyReferenceOperation propertyReference && HasAttribute(propertyReference.Property, "AutoTrimAttribute"))
            {
                context.ReportDiagnostic(Diagnostic.Create(TrimOnAutoTrimPropertyRule, invocation.Syntax.GetLocation(),
                    propertyReference.Property.ContainingType.Name, propertyReference.Property.Name));
            }
        }

        private static bool HasMatchingEnumDataType(IPropertySymbol property, ITypeSymbol enumType)
        {
            var attribute = GetAttribute(property, "EnumDataTypeAttribute");
            return attribute != null &&
                   attribute.ConstructorArguments.Length == 1 &&
                   attribute.ConstructorArguments[0].Value is ITypeSymbol declared &&
                   SymbolEqualityComparer.Default.Equals(declared, enumType);
        }
    }
}
