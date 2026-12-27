using Microsoft.CodeAnalysis;
using System.Linq;

namespace Nullref.Analyzers.DesignRules
{
    /// <summary>
    /// Shared symbol checks for the design rule analyzers. Platform types are matched under the
    /// <c>Nullref.</c> root namespace.
    /// </summary>
    internal static class DesignRuleSymbols
    {
        internal const string Category = "Usage";

        private static readonly string[] PlatformRoots = { "Nullref" };

        internal static string GetNamespace(ISymbol symbol) =>
            symbol.ContainingNamespace?.ToDisplayString() ?? string.Empty;

        internal static bool IsInPlatformNamespace(ISymbol symbol, string relativeNamespace)
        {
            var ns = GetNamespace(symbol);
            return PlatformRoots.Any(root => ns == root + "." + relativeNamespace);
        }

        internal static bool IsInAnyPlatformNamespace(ISymbol symbol)
        {
            var ns = GetNamespace(symbol);
            return PlatformRoots.Any(root => ns == root || ns.StartsWith(root + ".", System.StringComparison.Ordinal));
        }

        internal static bool IsModelBasesNamespace(ISymbol symbol)
        {
            var ns = GetNamespace(symbol);
            return PlatformRoots.Any(root => ns.StartsWith(root + ".Common.ModelBases.Models", System.StringComparison.Ordinal));
        }

        internal static bool ImplementsPlatformInterface(ITypeSymbol type, string name, string relativeNamespace)
        {
            if (type.TypeKind == TypeKind.Interface && type.Name == name && IsInPlatformNamespace(type, relativeNamespace))
                return true;

            return type.AllInterfaces.Any(i => i.Name == name && IsInPlatformNamespace(i, relativeNamespace));
        }

        internal static bool IsEntity(ITypeSymbol type) =>
            ImplementsPlatformInterface(type, "IEntity", "EFCore.Extensions");

        internal static bool IsModel(ITypeSymbol type) =>
            ImplementsPlatformInterface(type, "IModel", "Common.ModelBases.Models");

        internal static bool IsSearchCriteria(ITypeSymbol type) =>
            ImplementsPlatformInterface(type, "ISearchCriteria", "Common.ModelBases.Models");

        internal static bool ImplementsValidatableObject(ITypeSymbol type) =>
            type.AllInterfaces.Any(i =>
                i.Name == "IValidatableObject" &&
                GetNamespace(i) == "System.ComponentModel.DataAnnotations");

        internal static bool IsModelIgnore(ITypeSymbol type) =>
            HasAttribute(type, "ModelIgnoreAttribute");

        /// <summary>Walks the base type chain for a class with the given name declared under a platform root namespace.</summary>
        internal static bool InheritsFromPlatformClass(ITypeSymbol type, string className)
        {
            for (var current = type.BaseType; current != null; current = current.BaseType)
            {
                if (current.Name == className && IsInAnyPlatformNamespace(current))
                    return true;
            }

            return false;
        }

        internal static bool InheritsFromServiceBase(ITypeSymbol type) =>
            InheritsFromPlatformClass(type, "ServiceBase");

        internal static bool InheritsFromRecurringJobBase(ITypeSymbol type) =>
            InheritsFromPlatformClass(type, "RecurringJobBase");

        internal static bool InheritsFrom(ITypeSymbol type, string className, string fullNamespace)
        {
            for (var current = type.BaseType; current != null; current = current.BaseType)
            {
                if (current.Name == className && GetNamespace(current) == fullNamespace)
                    return true;
            }

            return false;
        }

        internal static bool InheritsFromDbContext(ITypeSymbol type) =>
            InheritsFrom(type, "DbContext", "Microsoft.EntityFrameworkCore");

        internal static bool InheritsFromControllerBase(ITypeSymbol type)
        {
            for (var current = type.BaseType; current != null; current = current.BaseType)
            {
                if (current.Name == "ControllerBase" || current.Name == "Controller")
                    return true;
            }

            return false;
        }

        internal static bool HasAttribute(ISymbol symbol, string attributeName) =>
            symbol.GetAttributes().Any(a => a.AttributeClass?.Name == attributeName);

        internal static AttributeData? GetAttribute(ISymbol symbol, string attributeName) =>
            symbol.GetAttributes().FirstOrDefault(a => a.AttributeClass?.Name == attributeName);

        /// <summary>True when the type, or any base type, carries <c>[ReadOnly(true)]</c>, which is inherited at runtime.</summary>
        internal static bool IsReadOnlyType(ITypeSymbol type)
        {
            for (ITypeSymbol? current = type; current != null; current = current.BaseType)
            {
                var attribute = current.GetAttributes().FirstOrDefault(a =>
                    a.AttributeClass?.Name == "ReadOnlyAttribute" &&
                    GetNamespace(a.AttributeClass) == "System.ComponentModel");

                if (attribute != null)
                {
                    return attribute.ConstructorArguments.Length == 1 &&
                           attribute.ConstructorArguments[0].Value is bool isReadOnly &&
                           isReadOnly;
                }
            }

            return false;
        }

        internal static bool IsNullableValueType(ITypeSymbol type) =>
            type is INamedTypeSymbol named &&
            named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;

        internal static ITypeSymbol UnwrapNullable(ITypeSymbol type) =>
            type is INamedTypeSymbol named && named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T
                ? named.TypeArguments[0]
                : type;

        internal static bool IsGuid(ITypeSymbol type) =>
            type.Name == "Guid" && GetNamespace(type) == "System";

        /// <summary>Returns the element type of an array or a generic <c>IEnumerable&lt;T&gt;</c>, or null. Strings are not collections.</summary>
        internal static ITypeSymbol? GetCollectionElementType(ITypeSymbol type)
        {
            if (type.SpecialType == SpecialType.System_String)
                return null;

            if (type is IArrayTypeSymbol array)
                return array.ElementType;

            if (type is not INamedTypeSymbol named)
                return null;

            if (named.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)
                return named.TypeArguments[0];

            var enumerable = named.AllInterfaces.FirstOrDefault(i =>
                i.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T);

            return enumerable?.TypeArguments[0];
        }

        /// <summary>Yields the type, the element type of collections and arrays, and generic type arguments, recursively.</summary>
        internal static System.Collections.Generic.IEnumerable<ITypeSymbol> GetReferencedTypes(ITypeSymbol type)
        {
            yield return type;

            if (type is IArrayTypeSymbol array)
            {
                foreach (var inner in GetReferencedTypes(array.ElementType))
                    yield return inner;
            }
            else if (type is INamedTypeSymbol named && named.IsGenericType)
            {
                foreach (var argument in named.TypeArguments)
                {
                    foreach (var inner in GetReferencedTypes(argument))
                        yield return inner;
                }
            }
        }

        internal static Location GetLocation(ISymbol symbol) =>
            symbol.Locations.FirstOrDefault() ?? Location.None;
    }
}
