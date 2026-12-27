using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using System.Collections.Immutable;
using System.Linq;
using static Nullref.Analyzers.DesignRules.DesignRuleSymbols;

namespace Nullref.Analyzers.DesignRules
{
    /// <summary>
    /// Enforces the entity rules of the platform standard (§3) on types that implement IEntity and on
    /// [ModelIgnore] JSON payload classes.
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class EntityDesignAnalyzer : DiagnosticAnalyzer
    {
        public const string PrimaryKeyShapeId = "NR0032";
        public const string KeyAttributeOnEntityId = "NR0033";
        public const string MissingMaxLengthValuesStructId = "NR0034";
        public const string MaxLengthNotFromMaxLengthValuesId = "NR0035";
        public const string ModelIgnoreStringMissingMaxLengthId = "NR0036";
        public const string RelationshipAnnotationOnEntityId = "NR0037";
        public const string NavigationPropertyNotVirtualId = "NR0038";
        public const string CollectionNavigationShapeId = "NR0039";
        public const string ForeignKeyMissingIndexedId = "NR0040";
        public const string JsonOrArrayPropertyMissingRequiredId = "NR0042";

        private static readonly DiagnosticDescriptor PrimaryKeyShapeRule = new DiagnosticDescriptor(
            id: PrimaryKeyShapeId,
            title: "Entity primary key must be a Guid with [PrimaryKeyExtended] and an internal setter",
            messageFormat: "Primary key '{0}' on '{1}' must be a Guid decorated with [PrimaryKeyExtended] and declared with an 'internal set'",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Entity primary keys must be a Guid, decorated with [PrimaryKeyExtended(clustered: false)], and have an internal setter. Another assembly that needs to set the key does it through a constructor.");

        private static readonly DiagnosticDescriptor KeyAttributeOnEntityRule = new DiagnosticDescriptor(
            id: KeyAttributeOnEntityId,
            title: "[Key] is not allowed on entities",
            messageFormat: "Property '{0}' on '{1}' must not be decorated with [Key]; use [PrimaryKeyExtended] instead",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Entities declare their primary key with [PrimaryKeyExtended], never with [Key].");

        private static readonly DiagnosticDescriptor MissingMaxLengthValuesStructRule = new DiagnosticDescriptor(
            id: MissingMaxLengthValuesStructId,
            title: "Entity must declare a nested 'public readonly struct MaxLengthValues'",
            messageFormat: "'{0}' has [MaxLength] string properties and must declare a nested 'public readonly struct MaxLengthValues'",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Every entity and [ModelIgnore] payload class with length-limited strings must declare its own nested 'public readonly struct MaxLengthValues' holding one constant per property.");

        private static readonly DiagnosticDescriptor MaxLengthNotFromMaxLengthValuesRule = new DiagnosticDescriptor(
            id: MaxLengthNotFromMaxLengthValuesId,
            title: "[MaxLength] must use the matching MaxLengthValues constant",
            messageFormat: "[MaxLength] on '{0}' in '{1}' must use the constant 'MaxLengthValues.{0}'",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "The [MaxLength] argument on an entity or [ModelIgnore] property must be the constant named after the property in the type's own MaxLengthValues struct. Magic numbers and shared constants are not allowed.");

        private static readonly DiagnosticDescriptor ModelIgnoreStringMissingMaxLengthRule = new DiagnosticDescriptor(
            id: ModelIgnoreStringMissingMaxLengthId,
            title: "[ModelIgnore] string property missing max-length annotation",
            messageFormat: "String property '{0}' on [ModelIgnore] type '{1}' must be decorated with [MaxLength] or [MaxLengthUnbounded]",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "JSON payload classes marked [ModelIgnore] still carry [MaxLength] or [MaxLengthUnbounded] on every string property.");

        private static readonly DiagnosticDescriptor RelationshipAnnotationOnEntityRule = new DiagnosticDescriptor(
            id: RelationshipAnnotationOnEntityId,
            title: "Relationships must not be configured with annotations on entities",
            messageFormat: "Property '{0}' on '{1}' must not be decorated with [{2}]; configure the relationship in the entity's configuration class",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Relationships are configured only in IEntityTypeConfiguration classes, never with [ForeignKey] or [InverseProperty] on the entity.");

        private static readonly DiagnosticDescriptor NavigationPropertyNotVirtualRule = new DiagnosticDescriptor(
            id: NavigationPropertyNotVirtualId,
            title: "Navigation property must be virtual",
            messageFormat: "Navigation property '{0}' on '{1}' must be virtual",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Reference and collection navigation properties on entities must be declared virtual.");

        private static readonly DiagnosticDescriptor CollectionNavigationShapeRule = new DiagnosticDescriptor(
            id: CollectionNavigationShapeId,
            title: "Collection navigation must be named '{Entity}List' and typed ICollection<T> or List<T>",
            messageFormat: "Collection navigation '{0}' on '{1}' must have a name ending in 'List' and be typed ICollection<T> or List<T>",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Collection navigation properties are named '{Entity}List', typed ICollection<T> or List<T>, and initialised with '= []'.");

        private static readonly DiagnosticDescriptor ForeignKeyMissingIndexedRule = new DiagnosticDescriptor(
            id: ForeignKeyMissingIndexedId,
            title: "Foreign key property missing [Indexed]",
            messageFormat: "Foreign key '{0}' on '{1}' must be decorated with [Indexed]",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Warning,
            isEnabledByDefault: true,
            description: "Every foreign key Guid that backs a navigation property must be decorated with [Indexed].");

        private static readonly DiagnosticDescriptor JsonOrArrayPropertyMissingRequiredRule = new DiagnosticDescriptor(
            id: JsonOrArrayPropertyMissingRequiredId,
            title: "Non-nullable jsonb or array property missing [Required]",
            messageFormat: "Non-nullable jsonb or array property '{0}' on '{1}' must be decorated with [Required]",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "A non-nullable collection or [ModelIgnore]-typed property on an entity is stored as a jsonb or array column and must be marked [Required]. It pairs with PropertyJsonNeverNull.");

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
            ImmutableArray.Create(PrimaryKeyShapeRule, KeyAttributeOnEntityRule, MissingMaxLengthValuesStructRule, MaxLengthNotFromMaxLengthValuesRule, ModelIgnoreStringMissingMaxLengthRule, RelationshipAnnotationOnEntityRule, NavigationPropertyNotVirtualRule, CollectionNavigationShapeRule, ForeignKeyMissingIndexedRule, JsonOrArrayPropertyMissingRequiredRule);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterSymbolAction(AnalyzeNamedType, SymbolKind.NamedType);
            context.RegisterSyntaxNodeAction(AnalyzeAttribute, SyntaxKind.Attribute);
        }

        private static void AnalyzeNamedType(SymbolAnalysisContext context)
        {
            var type = (INamedTypeSymbol)context.Symbol;
            if (type.TypeKind != TypeKind.Class)
                return;

            var isEntity = IsEntity(type);
            var isModelIgnore = IsModelIgnore(type);
            if (!isEntity && !isModelIgnore)
                return;

            var properties = type.GetMembers()
                .OfType<IPropertySymbol>()
                .Where(p => !p.IsStatic && !p.IsImplicitlyDeclared)
                .ToList();

            if (properties.Any(p => p.Type.SpecialType == SpecialType.System_String && HasAttribute(p, "MaxLengthAttribute")) &&
                !HasMaxLengthValuesStruct(type))
            {
                context.ReportDiagnostic(Diagnostic.Create(MissingMaxLengthValuesStructRule, GetLocation(type), type.Name));
            }

            if (!isEntity)
            {
                foreach (var property in properties)
                {
                    if (property.Type.SpecialType == SpecialType.System_String &&
                        !HasAttribute(property, "MaxLengthAttribute") &&
                        !HasAttribute(property, "MaxLengthUnboundedAttribute"))
                    {
                        context.ReportDiagnostic(Diagnostic.Create(ModelIgnoreStringMissingMaxLengthRule, GetLocation(property), property.Name, type.Name));
                    }
                }

                return;
            }

            foreach (var property in properties)
                AnalyzeEntityProperty(context, type, property);
        }

        private static void AnalyzeEntityProperty(SymbolAnalysisContext context, INamedTypeSymbol entity, IPropertySymbol property)
        {
            var location = GetLocation(property);

            foreach (var attribute in property.GetAttributes())
            {
                var attributeClass = attribute.AttributeClass;
                if (attributeClass == null)
                    continue;

                var attributeNamespace = GetNamespace(attributeClass);
                if (attributeClass.Name == "KeyAttribute" && attributeNamespace == "System.ComponentModel.DataAnnotations")
                {
                    context.ReportDiagnostic(Diagnostic.Create(KeyAttributeOnEntityRule, location, property.Name, entity.Name));
                }
                else if ((attributeClass.Name == "ForeignKeyAttribute" || attributeClass.Name == "InversePropertyAttribute") &&
                         attributeNamespace == "System.ComponentModel.DataAnnotations.Schema")
                {
                    var shortName = attributeClass.Name.Substring(0, attributeClass.Name.Length - "Attribute".Length);
                    context.ReportDiagnostic(Diagnostic.Create(RelationshipAnnotationOnEntityRule, location, property.Name, entity.Name, shortName));
                }
            }

            if (HasAttribute(property, "NotMappedAttribute"))
                return;

            var isPrimaryKey = HasAttribute(property, "PrimaryKeyExtendedAttribute") || property.Name == "Id";
            if (isPrimaryKey &&
                (!IsGuid(property.Type) ||
                 !HasAttribute(property, "PrimaryKeyExtendedAttribute") ||
                 property.SetMethod == null ||
                 property.SetMethod.DeclaredAccessibility != Accessibility.Internal))
            {
                context.ReportDiagnostic(Diagnostic.Create(PrimaryKeyShapeRule, location, property.Name, entity.Name));
            }

            var isVirtual = property.IsVirtual || property.IsOverride || property.IsAbstract;
            var elementType = GetCollectionElementType(property.Type);

            if (IsEntity(property.Type) && property.Type.TypeKind == TypeKind.Class)
            {
                if (property.SetMethod != null && !isVirtual)
                    context.ReportDiagnostic(Diagnostic.Create(NavigationPropertyNotVirtualRule, location, property.Name, entity.Name));
            }
            else if (elementType != null && IsEntity(elementType))
            {
                if (property.SetMethod != null && !isVirtual)
                    context.ReportDiagnostic(Diagnostic.Create(NavigationPropertyNotVirtualRule, location, property.Name, entity.Name));

                if (!property.Name.EndsWith("List", System.StringComparison.Ordinal) || !IsListOrICollection(property.Type))
                    context.ReportDiagnostic(Diagnostic.Create(CollectionNavigationShapeRule, location, property.Name, entity.Name));
            }
            else if (property.NullableAnnotation == NullableAnnotation.NotAnnotated &&
                     ((elementType != null && !IsByteArray(property.Type)) || IsModelIgnore(property.Type)) &&
                     !HasAttribute(property, "RequiredAttribute"))
            {
                context.ReportDiagnostic(Diagnostic.Create(JsonOrArrayPropertyMissingRequiredRule, location, property.Name, entity.Name));
            }

            if (!isPrimaryKey &&
                IsGuid(UnwrapNullable(property.Type)) &&
                property.Name.Length > 2 &&
                property.Name.EndsWith("Id", System.StringComparison.Ordinal) &&
                HasEntityNavigation(entity, property.Name.Substring(0, property.Name.Length - 2)) &&
                !HasAttribute(property, "IndexedAttribute"))
            {
                context.ReportDiagnostic(Diagnostic.Create(ForeignKeyMissingIndexedRule, location, property.Name, entity.Name));
            }
        }

        private static void AnalyzeAttribute(SyntaxNodeAnalysisContext context)
        {
            var attribute = (AttributeSyntax)context.Node;

            // Cheap syntactic filter before asking the semantic model
            if (attribute.Name.ToString().IndexOf("MaxLength", System.StringComparison.Ordinal) < 0)
                return;

            if (attribute.Parent?.Parent is not PropertyDeclarationSyntax propertyDeclaration)
                return;

            var constructor = context.SemanticModel.GetSymbolInfo(attribute, context.CancellationToken).Symbol as IMethodSymbol;
            if (constructor?.ContainingType.Name != "MaxLengthAttribute")
                return;

            var property = context.SemanticModel.GetDeclaredSymbol(propertyDeclaration, context.CancellationToken);
            if (property == null)
                return;

            var owner = property.ContainingType;
            if (!IsEntity(owner) && !IsModelIgnore(owner))
                return;

            var lengthArgument = attribute.ArgumentList?.Arguments.FirstOrDefault(a => a.NameEquals == null);
            if (lengthArgument != null &&
                context.SemanticModel.GetSymbolInfo(lengthArgument.Expression, context.CancellationToken).Symbol is IFieldSymbol field &&
                field.IsConst &&
                field.Name == property.Name &&
                field.ContainingType?.Name == "MaxLengthValues" &&
                IsSelfOrBase(owner, field.ContainingType.ContainingType))
            {
                return;
            }

            var location = lengthArgument?.GetLocation() ?? attribute.GetLocation();
            context.ReportDiagnostic(Diagnostic.Create(MaxLengthNotFromMaxLengthValuesRule, location, property.Name, owner.Name));
        }

        private static bool HasMaxLengthValuesStruct(INamedTypeSymbol type) =>
            type.GetTypeMembers("MaxLengthValues").Any(t =>
                t.TypeKind == TypeKind.Struct &&
                t.IsReadOnly &&
                t.DeclaredAccessibility == Accessibility.Public);

        private static bool IsListOrICollection(ITypeSymbol type)
        {
            if (type is not INamedTypeSymbol named || !named.IsGenericType)
                return false;

            var definition = named.OriginalDefinition;
            return (definition.Name == "List" || definition.Name == "ICollection") &&
                   GetNamespace(definition) == "System.Collections.Generic";
        }

        private static bool IsByteArray(ITypeSymbol type) =>
            type is IArrayTypeSymbol array && array.ElementType.SpecialType == SpecialType.System_Byte;

        private static bool HasEntityNavigation(INamedTypeSymbol entity, string navigationName)
        {
            for (INamedTypeSymbol? current = entity; current != null; current = current.BaseType)
            {
                if (current.GetMembers(navigationName).OfType<IPropertySymbol>().Any(p => IsEntity(p.Type)))
                    return true;
            }

            return false;
        }

        private static bool IsSelfOrBase(INamedTypeSymbol type, INamedTypeSymbol? candidate)
        {
            if (candidate == null)
                return false;

            for (INamedTypeSymbol? current = type; current != null; current = current.BaseType)
            {
                if (SymbolEqualityComparer.Default.Equals(current.OriginalDefinition, candidate.OriginalDefinition))
                    return true;
            }

            return false;
        }
    }
}
