using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.RegularExpressions;
using static Nullref.Analyzers.DesignRules.DesignRuleSymbols;

namespace Nullref.Analyzers.DesignRules
{
    /// <summary>
    /// Enforces the API controller rules of the platform standard (§14, §15, §9) on ASP.NET Core controllers.
    /// An action is a public instance method of a controller that carries an HTTP verb attribute.
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class ControllerDesignAnalyzer : DiagnosticAnalyzer
    {
        public const string ControllerMissingAppControllerBaseId = "NR0088";
        public const string ActionNameVerbMismatchId = "NR0090";
        public const string ActionReturnTypeId = "NR0091";
        public const string ControllerConstructorDependencyId = "NR0092";
        public const string ActionParameterTypeId = "NR0094";
        public const string RouteNotLowercaseKebabId = "NR0095";
        public const string QueryModelRedeclaresRouteParameterId = "NR0096";
        public const string MultipartActionMissingConsumesId = "NR0098";

        private const string MvcNamespace = "Microsoft.AspNetCore.Mvc";
        private const string AppControllerBaseName = "AppControllerBase";
        private const string MultipartFormData = "multipart/form-data";

        private static readonly Dictionary<string, string[]> ActionPrefixesByVerbAttribute = new Dictionary<string, string[]>
        {
            ["HttpGetAttribute"] = new[] { "Get" },
            ["HttpPostAttribute"] = new[] { "Create", "Queue", "Execute", "Upload" },
            ["HttpPutAttribute"] = new[] { "Update", "Execute", "Upload" },
            ["HttpPatchAttribute"] = new[] { "Update" },
            ["HttpDeleteAttribute"] = new[] { "Delete" },
        };

        private static readonly HashSet<string> HttpVerbAttributeNames = new HashSet<string>
        {
            "HttpGetAttribute",
            "HttpPostAttribute",
            "HttpPutAttribute",
            "HttpPatchAttribute",
            "HttpDeleteAttribute",
            "HttpHeadAttribute",
            "HttpOptionsAttribute",
        };

        private static readonly HashSet<string> RouteTemplateAttributeNames = new HashSet<string>(HttpVerbAttributeNames) { "RouteAttribute" };

        private static readonly HashSet<string> AllowedConstructorParameterTypes = new HashSet<string> { "ILoggerFactory", "IMediator" };

        private static readonly Regex RouteTokenPattern = new Regex(@"\{[^{}]*\}|\[[^\[\]]*\]", RegexOptions.CultureInvariant);

        private static readonly Regex KebabSegmentPattern = new Regex(@"^[a-z0-9]+(?:[-.][a-z0-9]+)*$", RegexOptions.CultureInvariant);

        private static readonly DiagnosticDescriptor ControllerMissingAppControllerBaseRule = new DiagnosticDescriptor(
            id: ControllerMissingAppControllerBaseId,
            title: "Controller must derive from AppControllerBase",
            messageFormat: "Controller '{0}' must derive from AppControllerBase",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Every controller derives from the platform's AppControllerBase, which supplies the logger, the mediator and the shared [Authorize], [ApiController], [Consumes], [Produces] and [ResponseCache] attributes.");

        private static readonly DiagnosticDescriptor ActionNameVerbMismatchRule = new DiagnosticDescriptor(
            id: ActionNameVerbMismatchId,
            title: "Action name must start with the prefix for its HTTP verb",
            messageFormat: "Action '{0}' is {1} and its name must start with {2}",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Action names are contractual: DefaultApiResponses maps the prefix to the documented responses. GET actions start with Get, POST with Create, Queue, Execute or Upload, PUT with Update, Execute or Upload, PATCH with Update, and DELETE with Delete.");

        private static readonly DiagnosticDescriptor ActionReturnTypeRule = new DiagnosticDescriptor(
            id: ActionReturnTypeId,
            title: "Action must return Task<ActionResult<T>> or Task<ActionResult>",
            messageFormat: "Action '{0}' must return {1}",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Actions return Task<ActionResult<T>> with Ok(result). Actions named *NoReturn and Delete actions return Task<ActionResult> with NoContent(). File downloads may return Task<FileStreamResult> or another FileResult.");

        private static readonly DiagnosticDescriptor ControllerConstructorDependencyRule = new DiagnosticDescriptor(
            id: ControllerConstructorDependencyId,
            title: "Controllers inject only ILoggerFactory and IMediator",
            messageFormat: "Controller '{0}' must not inject '{1}' ({2}); controllers take only ILoggerFactory and IMediator and send requests through MediatR",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Controllers use MediatR (IMediator.Send) only. They never inject services or a DbContext directly.");

        private static readonly DiagnosticDescriptor ActionParameterTypeRule = new DiagnosticDescriptor(
            id: ActionParameterTypeId,
            title: "Action parameter must be an IModel or ISearchCriteria",
            messageFormat: "Action '{0}' parameter '{1}' {2}",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Reference-type action parameters must implement IModel or ISearchCriteria (strings, value types, IFormFile and [FromServices] parameters are exempt). ISearchCriteria parameters of [HttpGet] actions are bound with [FromQuery].");

        private static readonly DiagnosticDescriptor RouteNotLowercaseKebabRule = new DiagnosticDescriptor(
            id: RouteNotLowercaseKebabId,
            title: "Routes must be lowercase kebab-case",
            messageFormat: "Route '{0}' must be lowercase kebab-case",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Route templates on [Route] and HTTP verb attributes, and controller route constants (const strings named *Path or *Route), use lowercase kebab-case segments such as 'status-event'. Route parameters ({id:guid}) and tokens ([controller]) are not checked.");

        private static readonly DiagnosticDescriptor QueryModelRedeclaresRouteParameterRule = new DiagnosticDescriptor(
            id: QueryModelRedeclaresRouteParameterId,
            title: "Query model must not redeclare a route parameter",
            messageFormat: "Query model parameter '{0}' of action '{1}' has property '{2}.{3}', which redeclares route parameter '{4}'",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "A [FromQuery] model never redeclares a [FromRoute] parameter. Route parameters and query models are passed as separate constructor arguments to the request.");

        private static readonly DiagnosticDescriptor MultipartActionMissingConsumesRule = new DiagnosticDescriptor(
            id: MultipartActionMissingConsumesId,
            title: "Multipart upload action must declare [Consumes(\"multipart/form-data\")]",
            messageFormat: "Action '{0}' takes form data and must be decorated with [Consumes(\"multipart/form-data\")]",
            category: Category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "An action with an IFormFile, IFormFileCollection or [FromForm] parameter needs [Consumes(\"multipart/form-data\")]; otherwise the JSON [Consumes] inherited from AppControllerBase applies.");

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
            ImmutableArray.Create(ControllerMissingAppControllerBaseRule, ActionNameVerbMismatchRule, ActionReturnTypeRule, ControllerConstructorDependencyRule, ActionParameterTypeRule, RouteNotLowercaseKebabRule, QueryModelRedeclaresRouteParameterRule, MultipartActionMissingConsumesRule);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterSymbolAction(AnalyzeNamedType, SymbolKind.NamedType);
            context.RegisterSymbolAction(AnalyzeField, SymbolKind.Field);
            context.RegisterSyntaxNodeAction(AnalyzeRouteAttribute, SyntaxKind.Attribute);
        }

        private static void AnalyzeNamedType(SymbolAnalysisContext context)
        {
            var type = (INamedTypeSymbol)context.Symbol;
            if (!IsController(type))
                return;

            if (!type.IsAbstract && type.Name != AppControllerBaseName && !InheritsFromAppControllerBase(type))
                context.ReportDiagnostic(Diagnostic.Create(ControllerMissingAppControllerBaseRule, GetLocation(type), type.Name));

            foreach (var constructor in type.InstanceConstructors.Where(c => !c.IsImplicitlyDeclared))
            {
                foreach (var parameter in constructor.Parameters.Where(p => !AllowedConstructorParameterTypes.Contains(p.Type.Name)))
                {
                    context.ReportDiagnostic(Diagnostic.Create(ControllerConstructorDependencyRule, GetLocation(parameter),
                        type.Name, parameter.Name, parameter.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
                }
            }

            foreach (var action in type.GetMembers().OfType<IMethodSymbol>().Where(IsAction))
            {
                AnalyzeActionName(context, action);
                AnalyzeActionReturnType(context, action);
                AnalyzeActionParameters(context, action);
                AnalyzeRouteParameterRedeclaration(context, action);
                AnalyzeMultipartConsumes(context, action);
            }
        }

        private static void AnalyzeActionName(SymbolAnalysisContext context, IMethodSymbol action)
        {
            var verbs = action.GetAttributes()
                .Select(a => a.AttributeClass?.Name)
                .Where(name => name != null && ActionPrefixesByVerbAttribute.ContainsKey(name))
                .Distinct()
                .ToList();

            if (verbs.Count == 0)
                return;

            var prefixes = verbs.SelectMany(v => ActionPrefixesByVerbAttribute[v!]).Distinct().ToList();
            if (prefixes.Any(prefix => StartsWithWord(action.Name, prefix)))
                return;

            var verbText = string.Join("/", verbs.Select(v => v!.Substring("Http".Length, v.Length - "Http".Length - "Attribute".Length).ToUpperInvariant()));
            var prefixText = string.Join(", ", prefixes.Select(p => "'" + p + "'"));
            context.ReportDiagnostic(Diagnostic.Create(ActionNameVerbMismatchRule, GetLocation(action), action.Name, "HTTP " + verbText, prefixText));
        }

        private static void AnalyzeActionReturnType(SymbolAnalysisContext context, IMethodSymbol action)
        {
            var expectsNoContent = action.Name.EndsWith("NoReturn", StringComparison.Ordinal) || StartsWithWord(action.Name, "Delete");
            var result = GetTaskResultType(action.ReturnType);

            if (expectsNoContent)
            {
                if (result != null && IsMvcType(result, "ActionResult") && !((INamedTypeSymbol)result).IsGenericType)
                    return;

                context.ReportDiagnostic(Diagnostic.Create(ActionReturnTypeRule, GetLocation(action), action.Name, "Task<ActionResult>"));
                return;
            }

            if (result != null && (IsGenericActionResult(result) || IsFileResult(result)))
                return;

            context.ReportDiagnostic(Diagnostic.Create(ActionReturnTypeRule, GetLocation(action), action.Name, "Task<ActionResult<T>>"));
        }

        private static void AnalyzeActionParameters(SymbolAnalysisContext context, IMethodSymbol action)
        {
            var isGetAction = action.GetAttributes().Any(a => a.AttributeClass?.Name == "HttpGetAttribute");

            foreach (var parameter in action.Parameters)
            {
                if (HasAttribute(parameter, "FromServicesAttribute"))
                    continue;

                var type = UnwrapNullable(parameter.Type);

                if (isGetAction && IsSearchCriteria(type) && !HasAttribute(parameter, "FromQueryAttribute"))
                {
                    context.ReportDiagnostic(Diagnostic.Create(ActionParameterTypeRule, GetLocation(parameter),
                        action.Name, parameter.Name, "is an ISearchCriteria on an [HttpGet] action and must be bound with [FromQuery]"));
                    continue;
                }

                if (IsModel(type) || IsSearchCriteria(type))
                    continue;

                var inner = UnwrapNullable(GetCollectionElementType(type) ?? type);
                if (IsAllowedScalarParameterType(inner) || IsModel(inner))
                    continue;

                context.ReportDiagnostic(Diagnostic.Create(ActionParameterTypeRule, GetLocation(parameter),
                    action.Name, parameter.Name,
                    "of type '" + parameter.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat) + "' must be an IModel or ISearchCriteria"));
            }
        }

        private static void AnalyzeRouteParameterRedeclaration(SymbolAnalysisContext context, IMethodSymbol action)
        {
            var routeParameterNames = action.Parameters
                .Select(p => (Parameter: p, Attribute: GetAttribute(p, "FromRouteAttribute")))
                .Where(x => x.Attribute != null)
                .Select(x => GetBindingName(x.Attribute!) ?? x.Parameter.Name)
                .ToList();

            if (routeParameterNames.Count == 0)
                return;

            foreach (var parameter in action.Parameters.Where(p => HasAttribute(p, "FromQueryAttribute")))
            {
                var type = UnwrapNullable(parameter.Type);
                if (type.IsValueType || type.SpecialType == SpecialType.System_String || GetCollectionElementType(type) != null)
                    continue;

                foreach (var property in GetPublicInstanceProperties(type))
                {
                    var routeName = routeParameterNames.FirstOrDefault(n => string.Equals(n, property.Name, StringComparison.OrdinalIgnoreCase));
                    if (routeName != null)
                    {
                        context.ReportDiagnostic(Diagnostic.Create(QueryModelRedeclaresRouteParameterRule, GetLocation(parameter),
                            parameter.Name, action.Name, type.Name, property.Name, routeName));
                    }
                }
            }
        }

        private static void AnalyzeMultipartConsumes(SymbolAnalysisContext context, IMethodSymbol action)
        {
            var takesFormData = action.Parameters.Any(p =>
                HasAttribute(p, "FromFormAttribute") ||
                IsFormFile(UnwrapNullable(p.Type)) ||
                (GetCollectionElementType(p.Type) is ITypeSymbol element && IsFormFile(element)));

            if (!takesFormData)
                return;

            var consumesMultipart = action.GetAttributes()
                .Where(a => a.AttributeClass?.Name == "ConsumesAttribute")
                .SelectMany(GetStringArguments)
                .Any(contentType => string.Equals(contentType, MultipartFormData, StringComparison.OrdinalIgnoreCase));

            if (!consumesMultipart)
                context.ReportDiagnostic(Diagnostic.Create(MultipartActionMissingConsumesRule, GetLocation(action), action.Name));
        }

        private static void AnalyzeField(SymbolAnalysisContext context)
        {
            var field = (IFieldSymbol)context.Symbol;
            if (IsInvalidRouteConstant(field))
                context.ReportDiagnostic(Diagnostic.Create(RouteNotLowercaseKebabRule, GetLocation(field), (string)field.ConstantValue!));
        }

        private static void AnalyzeRouteAttribute(SyntaxNodeAnalysisContext context)
        {
            var attribute = (AttributeSyntax)context.Node;
            var templateArgument = attribute.ArgumentList?.Arguments.FirstOrDefault(a => a.NameEquals == null && a.NameColon == null);
            if (templateArgument == null)
                return;

            if (!(attribute.Parent is AttributeListSyntax list) || list.Target != null)
                return;

            if (!(context.SemanticModel.GetSymbolInfo(attribute, context.CancellationToken).Symbol is IMethodSymbol constructor) ||
                !RouteTemplateAttributeNames.Contains(constructor.ContainingType.Name) ||
                GetNamespace(constructor.ContainingType) != MvcNamespace ||
                constructor.Parameters.Length == 0 ||
                constructor.Parameters[0].Type.SpecialType != SpecialType.System_String)
            {
                return;
            }

            var target = list.Parent is MemberDeclarationSyntax member ? context.SemanticModel.GetDeclaredSymbol(member, context.CancellationToken) : null;
            var controller = target as INamedTypeSymbol ?? target?.ContainingType;
            if (controller == null || !IsController(controller))
                return;

            var constant = context.SemanticModel.GetConstantValue(templateArgument.Expression, context.CancellationToken);
            if (!constant.HasValue || !(constant.Value is string template) || IsLowercaseKebabRoute(template))
                return;

            // A route constant that is itself invalid is reported at its declaration, so don't report every attribute that uses it.
            var usesInvalidConstant = templateArgument.Expression.DescendantNodesAndSelf()
                .Where(n => n is IdentifierNameSyntax || n is MemberAccessExpressionSyntax)
                .Select(n => context.SemanticModel.GetSymbolInfo(n, context.CancellationToken).Symbol)
                .OfType<IFieldSymbol>()
                .Any(IsInvalidRouteConstant);

            if (!usesInvalidConstant)
                context.ReportDiagnostic(Diagnostic.Create(RouteNotLowercaseKebabRule, templateArgument.Expression.GetLocation(), template));
        }

        private static bool IsInvalidRouteConstant(IFieldSymbol field) =>
            field.IsConst &&
            field.ConstantValue is string value &&
            (field.Name.EndsWith("Path", StringComparison.Ordinal) || field.Name.EndsWith("Route", StringComparison.Ordinal)) &&
            IsController(field.ContainingType) &&
            !IsLowercaseKebabRoute(value);

        /// <summary>Route parameters and tokens are replaced by a neutral segment; every remaining literal segment must be lowercase kebab-case.</summary>
        internal static bool IsLowercaseKebabRoute(string template)
        {
            var normalized = RouteTokenPattern.Replace(template, "x");
            if (normalized.StartsWith("~/", StringComparison.Ordinal))
                normalized = normalized.Substring(2);

            return normalized
                .Split('/')
                .Where(segment => segment.Length > 0)
                .All(segment => KebabSegmentPattern.IsMatch(segment));
        }

        private static bool IsController(INamedTypeSymbol type) =>
            type.TypeKind == TypeKind.Class &&
            InheritsFrom(type, "ControllerBase", MvcNamespace) &&
            !HasAttribute(type, "NonControllerAttribute");

        private static bool InheritsFromAppControllerBase(INamedTypeSymbol type)
        {
            for (var current = type.BaseType; current != null; current = current.BaseType)
            {
                if (current.Name == AppControllerBaseName)
                    return true;
            }

            return false;
        }

        private static bool IsAction(IMethodSymbol method) =>
            method.MethodKind == MethodKind.Ordinary &&
            method.DeclaredAccessibility == Accessibility.Public &&
            !method.IsStatic &&
            IsController(method.ContainingType) &&
            !HasAttribute(method, "NonActionAttribute") &&
            method.GetAttributes().Any(a => a.AttributeClass != null && HttpVerbAttributeNames.Contains(a.AttributeClass.Name));

        /// <summary>True when <paramref name="name"/> is <paramref name="prefix"/> or continues with a new PascalCase word.</summary>
        private static bool StartsWithWord(string name, string prefix) =>
            name.StartsWith(prefix, StringComparison.Ordinal) &&
            (name.Length == prefix.Length || !char.IsLower(name[prefix.Length]));

        private static ITypeSymbol? GetTaskResultType(ITypeSymbol returnType) =>
            returnType is INamedTypeSymbol named &&
            named.IsGenericType &&
            named.Name == "Task" &&
            GetNamespace(named) == "System.Threading.Tasks"
                ? named.TypeArguments[0]
                : null;

        private static bool IsMvcType(ITypeSymbol type, string name) =>
            type is INamedTypeSymbol && type.Name == name && GetNamespace(type) == MvcNamespace;

        private static bool IsGenericActionResult(ITypeSymbol type) =>
            IsMvcType(type, "ActionResult") && ((INamedTypeSymbol)type).IsGenericType;

        private static bool IsFileResult(ITypeSymbol type) =>
            IsMvcType(type, "FileResult") || InheritsFrom(type, "FileResult", MvcNamespace);

        private static bool IsFormFile(ITypeSymbol type) =>
            (type.Name == "IFormFile" || type.Name == "IFormFileCollection") && GetNamespace(type) == "Microsoft.AspNetCore.Http";

        private static bool IsAllowedScalarParameterType(ITypeSymbol type) =>
            type.IsValueType ||
            type.SpecialType == SpecialType.System_String ||
            type.TypeKind == TypeKind.TypeParameter ||
            IsFormFile(type);

        private static string? GetBindingName(AttributeData attribute) =>
            attribute.NamedArguments.FirstOrDefault(a => a.Key == "Name").Value.Value as string;

        private static IEnumerable<IPropertySymbol> GetPublicInstanceProperties(ITypeSymbol type)
        {
            var seen = new HashSet<string>();
            for (ITypeSymbol? current = type; current != null; current = current.BaseType)
            {
                foreach (var property in current.GetMembers().OfType<IPropertySymbol>())
                {
                    if (!property.IsStatic && !property.IsIndexer && property.DeclaredAccessibility == Accessibility.Public && seen.Add(property.Name))
                        yield return property;
                }
            }
        }

        private static IEnumerable<string> GetStringArguments(AttributeData attribute)
        {
            foreach (var argument in attribute.ConstructorArguments)
            {
                if (argument.Kind == TypedConstantKind.Array)
                {
                    foreach (var item in argument.Values)
                    {
                        if (item.Value is string arrayValue)
                            yield return arrayValue;
                    }
                }
                else if (argument.Value is string value)
                {
                    yield return value;
                }
            }
        }
    }
}
