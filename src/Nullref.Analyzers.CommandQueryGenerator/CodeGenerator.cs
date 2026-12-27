using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;

namespace Nullref.Analyzers.CommandQueryGenerator
{
    [Generator]
    public class CommandQueryCodeGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
#if DEBUG
            //if (!System.Diagnostics.Debugger.IsAttached)
            //{
            //    System.Diagnostics.Debugger.Launch();
            //}
#endif

            // Pipeline Stage 1: Get root namespace attribute (rarely changes)
            var rootNamespaceProvider = context.CompilationProvider
                .Select((compilation, _) => ExtractRootNamespace(compilation));

            // Pipeline Stage 2: Find interfaces with attributed methods (filtered early)
            var interfacesProvider = context.SyntaxProvider
                .CreateSyntaxProvider(
                    predicate: (node, _) => IsInterfaceDeclaration(node),
                    transform: (ctx, _) => GetInterfaceSymbol(ctx))
                .Where(symbol => symbol != null);

            // Pipeline Stage 3: Combine root namespace with interfaces
            var combinedProvider = interfacesProvider
                .Combine(rootNamespaceProvider)
                .Select((pair, _) => new InterfaceWithNamespace(pair.Left, pair.Right));

            // Pipeline Stage 4: Collect methods per interface (with caching via value equality)
            var methodsProvider = combinedProvider
                .Select((data, _) => ExtractMethodsForInterface(data))
                .Where(data => data.HasValue && data.Value.Methods.Length > 0);

            // Pipeline Stage 5: Generate source for each interface
            context.RegisterSourceOutput(methodsProvider, (spc, interfaceDataNullable) =>
            {
                if (interfaceDataNullable.HasValue)
                {
                    GenerateSource(spc, interfaceDataNullable.Value);
                }
            });
        }

        private static string ExtractRootNamespace(Compilation compilation)
        {
            var rootAtt = compilation.Assembly
                .GetAttributes()
                .FirstOrDefault(x => x.AttributeClass?.Name == nameof(CommandQueryRootnamespaceAttribute));

            if (rootAtt != null && rootAtt.ConstructorArguments.Length > 0)
            {
                return rootAtt.ConstructorArguments[0].Value as string;
            }

            return null;
        }

        private static bool IsInterfaceDeclaration(SyntaxNode node)
        {
            // Quick syntax-only check (no semantic model needed)
            return node is InterfaceDeclarationSyntax interfaceDecl
                && interfaceDecl.Members.Count > 0;
        }

        private static INamedTypeSymbol GetInterfaceSymbol(GeneratorSyntaxContext context)
        {
            var interfaceDecl = (InterfaceDeclarationSyntax)context.Node;
            var symbol = context.SemanticModel.GetDeclaredSymbol(interfaceDecl);

            if (symbol == null)
                return null;

            // Filter: only interfaces with attributed methods
            var hasAttributedMethods = symbol
                .GetMembers()
                .OfType<IMethodSymbol>()
                .Any(m => HasCommandOrQueryAttribute(m));

            return hasAttributedMethods ? symbol : null;
        }

        private static bool HasCommandOrQueryAttribute(IMethodSymbol method)
        {
            return method.GetAttributes().Any(a =>
            {
                var name = a.AttributeClass?.Name;
                return name == nameof(CommandMethodAttribute) ||
                       name == "CommandMethod" ||
                       name == "QueryMethod" ||
                       name == "QueryMethodAttribute";
            });
        }

        private static InterfaceGenerationData? ExtractMethodsForInterface(InterfaceWithNamespace data)
        {
            var typeSymbol = data.InterfaceSymbol;

            var methods = typeSymbol
                .GetMembers()
                .OfType<IMethodSymbol>()
                .Where(m => HasCommandOrQueryAttribute(m))
                .Select(m => CreateMethodData(m))
                .ToImmutableArray();

            if (methods.Length == 0)
                return null;

            var objectName = typeSymbol.StripServiceToObject();

            return new InterfaceGenerationData(
                objectName,
                typeSymbol,
                methods,
                data.RootNamespace
            );
        }

        private static MethodGenerationData CreateMethodData(IMethodSymbol method)
        {
            // Create a value-based representation for caching
            var parameters = method.Parameters
                .Select(p => new ParameterData(p.Name, p.Type.ToDisplayString(), p.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)))
                .ToImmutableArray();

            return new MethodGenerationData(
                method.Name,
                method.ReturnType.ToDisplayString(),
                parameters,
                method
            );
        }

        private static void GenerateSource(SourceProductionContext context, InterfaceGenerationData interfaceData)
        {
            try
            {
                var gsource = new StringBuilder();
                gsource.AppendLine("// <auto-generated />");
                gsource.AppendLine($"// Generator: {nameof(CommandQueryCodeGenerator)}");
                gsource.AppendLine("#nullable enable");

                gsource.AppendLine("using MediatR;");
                gsource.AppendLine("using System;");
                gsource.AppendLine("using System.Threading.Tasks;");
                gsource.AppendLine($"using {interfaceData.TypeSymbol.GetNamespaceModels()};");
                gsource.AppendLine($"using {interfaceData.TypeSymbol.GetNamespaceEvents()};");
                gsource.AppendLine();
                gsource.AppendLine("//The base namespaces are added to ensure that they exist in the target project even if no objects are declared within them.");
                gsource.AppendLine($"namespace {interfaceData.TypeSymbol.GetNamespaceObjectType()}.{QueryHandlerGenerator.CommandsNamespaceSuffix}" + " { }");
                gsource.AppendLine($"namespace {interfaceData.TypeSymbol.GetNamespaceObjectType()}.{QueryHandlerGenerator.QueriesNamespaceSuffix}" + " { }");
                gsource.AppendLine($"namespace {interfaceData.TypeSymbol.GetNamespaceModels()}" + " { }");
                gsource.AppendLine($"namespace {interfaceData.TypeSymbol.GetNamespaceEvents()}" + " { }");
                gsource.AppendLine();

                var generator = new QueryHandlerGenerator(interfaceData.RootNamespace);

                foreach (var methodData in interfaceData.Methods)
                {
                    gsource.AppendLine(generator.Generate(interfaceData.TypeSymbol, methodData.MethodSymbol));
                }

                gsource.AppendLine("#nullable disable");

                context.AddSource($"{interfaceData.ObjectName}-cqrs.g.cs", gsource.ToString());
            }
            catch (Exception ex)
            {
                var errorSource = new StringBuilder();
                errorSource.AppendLine($"//ERROR: {ex.ToString().Replace("\r", " ").Replace("\n", " ")}");
                context.AddSource($"{interfaceData.ObjectName}-cqrs-error.g.cs", errorSource.ToString());

                context.ReportDiagnostic(Diagnostic.Create(
                    new DiagnosticDescriptor(
                        "NRCQ0001",
                        "Error",
                        $"Code generation failed: {ex.Message}",
                        "CodeGeneration",
                        DiagnosticSeverity.Error,
                        true),
                    null));
            }
        }
    }

    // Value-based types for incremental caching (equality by value, not reference)
    internal readonly struct InterfaceWithNamespace
    {
        public InterfaceWithNamespace(INamedTypeSymbol interfaceSymbol, string rootNamespace)
        {
            InterfaceSymbol = interfaceSymbol;
            RootNamespace = rootNamespace;
        }

        public INamedTypeSymbol InterfaceSymbol { get; }
        public string RootNamespace { get; }
    }

    internal readonly struct InterfaceGenerationData
    {
        public InterfaceGenerationData(
            string objectName,
            INamedTypeSymbol typeSymbol,
            ImmutableArray<MethodGenerationData> methods,
            string rootNamespace)
        {
            ObjectName = objectName;
            TypeSymbol = typeSymbol;
            Methods = methods;
            RootNamespace = rootNamespace;
        }

        public string ObjectName { get; }
        public INamedTypeSymbol TypeSymbol { get; }
        public ImmutableArray<MethodGenerationData> Methods { get; }
        public string RootNamespace { get; }
    }

    internal readonly struct MethodGenerationData : IEquatable<MethodGenerationData>
    {
        public MethodGenerationData(
            string name,
            string returnType,
            ImmutableArray<ParameterData> parameters,
            IMethodSymbol methodSymbol)
        {
            Name = name;
            ReturnType = returnType;
            Parameters = parameters;
            MethodSymbol = methodSymbol;
        }

        public string Name { get; }
        public string ReturnType { get; }
        public ImmutableArray<ParameterData> Parameters { get; }
        public IMethodSymbol MethodSymbol { get; } // Not used in equality

        public bool Equals(MethodGenerationData other)
        {
            return Name == other.Name
                && ReturnType == other.ReturnType
                && Parameters.SequenceEqual(other.Parameters);
        }

        public override bool Equals(object obj)
        {
            return obj is MethodGenerationData other && Equals(other);
        }

        public override int GetHashCode()
        {
            var hash = Name.GetHashCode();
            hash = (hash * 397) ^ ReturnType.GetHashCode();
            hash = (hash * 397) ^ Parameters.Length;
            return hash;
        }
    }

    internal readonly struct ParameterData : IEquatable<ParameterData>
    {
        public ParameterData(string name, string fullType, string typeName)
        {
            Name = name;
            FullType = fullType;
            TypeName = typeName;
        }

        public string Name { get; }
        public string FullType { get; }
        public string TypeName { get; }

        public bool Equals(ParameterData other)
        {
            return Name == other.Name && FullType == other.FullType;
        }

        public override bool Equals(object obj)
        {
            return obj is ParameterData other && Equals(other);
        }

        public override int GetHashCode()
        {
            return (Name.GetHashCode() * 397) ^ FullType.GetHashCode();
        }
    }
}
