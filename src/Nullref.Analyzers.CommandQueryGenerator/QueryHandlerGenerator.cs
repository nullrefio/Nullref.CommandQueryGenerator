using Microsoft.CodeAnalysis;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Nullref.Analyzers.CommandQueryGenerator
{
    internal class QueryHandlerGenerator
    {
        private static readonly string AssemblyVersion = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version.ToString();
        private static readonly string AssemblyName = System.Reflection.Assembly.GetExecutingAssembly().GetName().Name;
        private static readonly string GeneratorAttributeCode = $"[System.CodeDom.Compiler.GeneratedCode(\"{AssemblyName}\", \"{AssemblyVersion}\")]";
        private static readonly string StepThruAttributeCode = $"[System.Diagnostics.DebuggerStepThrough]";
        private static readonly string ReturnNotNullCode = "[return: System.Diagnostics.CodeAnalysis.NotNull]";
        internal const string CommandsNamespaceSuffix = "Commands";
        internal const string QueriesNamespaceSuffix = "Queries";

        public QueryHandlerGenerator(string rootNamespace)
        {
            RootNamespace = rootNamespace;
        }

        private string RootNamespace { get; set; }

        public string Generate(INamedTypeSymbol typedSymbol, IMethodSymbol method)
        {
            //If the root namespace was not defined by attributes then calculate it
            if (string.IsNullOrEmpty(RootNamespace))
            {
                RootNamespace = string.Join(".", typedSymbol.ContainingNamespace
                    .ToString()
                    .Split(new char[] { '.' })
                    .Reverse()
                    .Skip(2)
                    .Reverse());
            }

            var code = new CodeWriter();
            GenerateQuery(code, typedSymbol, method);
            GenerateQueryHandler(code, typedSymbol, method);
            //GenerateEvents(code, typedSymbol, method);
            //GenerateAuditEvents(code, typedSymbol, method);
            return code.ToString();
        }

        private void GenerateQuery(CodeWriter code, INamedTypeSymbol typedSymbol, IMethodSymbol method)
        {
            var objectName = typedSymbol.StripServiceToObject();
            var returnType = method.ReturnType.UnwrapTaskType();
            var paramList = method.GetParamMap(typedSymbol);
            var mmap = method.GetMethodMap();

            var className = mmap.IsCommand ? mmap.Name + objectName + "Command" :
                                             mmap.Name + objectName + "Query";

            code.AppendLine($"namespace {typedSymbol.GetNamespaceCommandQuery(mmap)}");
            using (code.BeginScope())
            {
                code.AppendLine(GeneratorAttributeCode);
                code.AppendLine(StepThruAttributeCode);
                if (string.IsNullOrEmpty(returnType))
                    code.AppendLine($"public sealed class {className} : IRequest");
                else
                    code.AppendLine($"public sealed class {className} : IRequest<{returnType}>");

                using (code.BeginScope())
                {
                    code.AppendLine(StepThruAttributeCode);
                    code.StartLine();
                    code.Append($"public {className}(");
                    code.Append(string.Join(", ", paramList.Select(x => $"{x.Item1} {x.Item2}")));
                    code.Append(")");
                    code.AppendLine();
                    using (code.BeginScope())
                    {
                        var index = 0;
                        foreach (var x in paramList)
                        {
                            if (x.Item3?.IsValueType == false && x.Item3.SpecialType != SpecialType.System_String && x.Item3.CanBeIValidatableObject())
                            {
                                //If the parameter implements 'IValidatableObject' then call the validate method
                                //such that this does not need to be done manually on every method
                                var tempvar = $"__v_test_var{index}";
                                code.AppendLine($"if ({x.Item2} is System.ComponentModel.DataAnnotations.IValidatableObject {tempvar})");
                                code.AppendLine($"    {tempvar}.Validate();");
                                index++;
                            }
                        }

                        foreach (var x in paramList)
                        {
                            var extra = string.Empty;
                            if (x.Item3?.IsValueType == false)
                                extra = $" ?? throw new ArgumentNullException(nameof({x.Item2}))";
                            code.AppendLine($"this.{x.Item2.ToPascalCase()} = {x.Item2}{extra};");
                        }
                    }
                    code.AppendLine();

                    foreach (var p in paramList)
                        code.AppendLine($"public {p.Item1} {p.Item2.ToPascalCase()}" + " { get; }");
                }
            }
            code.AppendLine();
        }

        private void GenerateQueryHandler(CodeWriter code, INamedTypeSymbol typedSymbol, IMethodSymbol method)
        {
            var objectName = typedSymbol.StripServiceToObject();
            var returnType = method.ReturnType.UnwrapTaskType();
            var paramList = method.GetParamMap(typedSymbol);
            var mmap = method.GetMethodMap();

            var className = mmap.IsCommand ? mmap.Name + objectName + "Command" :
                                             mmap.Name + objectName + "Query";

            code.AppendLine("namespace " + typedSymbol.GetNamespaceCommandQuery(mmap));
            using (code.BeginScope())
            {
                code.AppendLine(GeneratorAttributeCode);
                code.AppendLine(StepThruAttributeCode);
                if (string.IsNullOrEmpty(returnType))
                    code.AppendLine($"internal sealed class {className}Handler : IRequestHandler<{className}> ");
                else
                    code.AppendLine($"internal sealed class {className}Handler : IRequestHandler<{className}, " + returnType + ">");

                var eventNamespace = typedSymbol.GetNamespaceEvents();
                using (code.BeginScope())
                {
                    code.AppendLine($"private readonly {typedSymbol.ContainingNamespace}.I{objectName}Service _service;");
                    if (mmap.IsCommand)
                        code.AppendLine("private readonly IMediator _mediator;");

                    code.AppendLine();
                    code.AppendLine(StepThruAttributeCode);
                    if (mmap.IsCommand)
                        code.AppendLine($"public {className}Handler({typedSymbol.ContainingNamespace}.I{objectName}Service service, IMediator mediator)");
                    else
                        code.AppendLine($"public {className}Handler({typedSymbol.ContainingNamespace}.I{objectName}Service service)");

                    using (code.BeginScope())
                    {
                        code.AppendLine("_service = service ?? throw new ArgumentNullException(nameof(service));");
                        if (mmap.IsCommand)
                            code.AppendLine("_mediator = mediator ?? throw new ArgumentNullException(nameof(mediator));");
                    }
                    code.AppendLine();

                    var returnSb = new StringBuilder();
                    returnSb.Append("_service." + method.Name + "(");
                    returnSb.Append(string.Join(", ", paramList.Select(x => $"request.{x.Item2.ToPascalCase()}")));
                    returnSb.Append(").ConfigureAwait(false);");

                    if (string.IsNullOrEmpty(returnType))
                    {
                        code.AppendLine(StepThruAttributeCode);
                        code.AppendLine(ReturnNotNullCode);
                        code.AppendLine($"public async Task<Unit> Handle({className} request, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))");
                        using (code.BeginScope())
                        {
                            code.AppendLine($"await {returnSb}");
                            //if (mmap.IsCommand && mmap.DoPublish)
                            //{
                            //    if (paramList.Count == 1)
                            //    {
                            //        var param1 = $"request.{paramList[0].Item2.ToPascalCase()}";
                            //        code.AppendLine($"await _mediator.Publish(new {eventNamespace}.{objectName}{mmap.Name}Event({param1}, new Nullref.Common.ModelBases.Models.IdResponseModel {{ Id = {param1} }}), cancellationToken);");
                            //    }
                            //    else
                            //        code.AppendLine($"await _mediator.Publish(new {eventNamespace}.{objectName}{mmap.Name}Event(" + string.Join(", ", paramList.Select(x => $"request.{x.Item2.ToPascalCase()}")) + "), cancellationToken);");
                            //}
                            code.AppendLine("return Unit.Value;");
                        }
                    }
                    else
                    {
                        code.AppendLine(StepThruAttributeCode);
                        code.AppendLine(ReturnNotNullCode);
                        code.AppendLine($"public async Task<{returnType}> Handle({className} request, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))");
                        using (code.BeginScope())
                        {
                            code.AppendLine($"var result = await {returnSb}");
                            //if (mmap.IsCommand && mmap.DoPublish)
                            //{
                            //    if (paramList.Count == 1 && paramList.First().Item1 != "System.Guid")
                            //        code.AppendLine($"await _mediator.Publish(new {eventNamespace}.{objectName}{mmap.Name}Event(result, " + string.Join(", ", paramList.Select(x => $"request.{x.Item2.ToPascalCase()}")) + "), cancellationToken);");
                            //    else
                            //        code.AppendLine($"await _mediator.Publish(new {eventNamespace}.{objectName}{mmap.Name}Event(result, null), cancellationToken);");
                            //}

                            if (returnType == "System.Guid" || returnType == "MediatR.Unit")
                                code.AppendLine("return result;");
                            else
                                code.AppendLine("return result ?? throw new NullReferenceException(nameof(result));");
                        }
                    }
                }
            }
        }

        private void GenerateEvents(CodeWriter code, INamedTypeSymbol typedSymbol, IMethodSymbol method)
        {
            var mmap = method.GetMethodMap();
            if (!mmap.IsCommand || !mmap.DoPublish) return;
            var objectName = typedSymbol.StripServiceToObject();
            var returnType = method.ReturnType.UnwrapTaskType();
            var paramList = method.GetParamMap(typedSymbol, true);

            code.AppendLine($"namespace {typedSymbol.GetNamespaceEvents()}");
            using (code.BeginScope())
            {
                var modelParam = paramList.Last();

                code.AppendLine(GeneratorAttributeCode);
                code.AppendLine(StepThruAttributeCode);
                if (paramList.Count == 1)
                    code.AppendLine($"internal sealed class {objectName}{mmap.Name}Event : {typedSymbol.GetNamespaceAuditing(this.RootNamespace)}.AuditModelBaseEvent<Nullref.Common.ModelBases.Models.IdResponseModel>");
                else
                    code.AppendLine($"internal sealed class {objectName}{mmap.Name}Event : {typedSymbol.GetNamespaceAuditing(this.RootNamespace)}.AuditModelBaseEvent<{modelParam.Item1}>");

                using (code.BeginScope())
                {
                    code.AppendLine($"public {objectName}{mmap.Name}Event(" + string.Join(", ", paramList.Select(x => $"{x.Item1} {x.Item2}")) + $")");
                    code.Indent().AppendLine(": base(" + string.Join(", ", paramList.Select(x => $"{x.Item2}")) + ")");

                    if (paramList.Count == 2 && paramList[0].Item1 == Extensions.FullyQualifiedGuidTypeName) //The second param must be a model
                    {
                        //If there is just an (id, model) then the base class handles these propeties
                        //there is no need to create them on this child class as well.
                        using (code.BeginScope())
                        {
                        }
                    }
                    else
                    {
                        using (code.BeginScope())
                        {
                            foreach (var p in paramList)
                                code.AppendLine($"{p.Item2.ToPascalCase()} = {p.Item2};");
                        }
                        code.AppendLine();

                        foreach (var p in paramList)
                            code.AppendLine($"public {p.Item1} {p.Item2.ToPascalCase()}" + " { get; }");
                    }
                }
            }
            code.AppendLine();
        }

        private void GenerateAuditEvents(CodeWriter code, INamedTypeSymbol typedSymbol, IMethodSymbol method)
        {
            var mmap = method.GetMethodMap();
            if (!mmap.IsCommand || !mmap.DoPublish) return;
            var objectName = typedSymbol.StripServiceToObject();
            var paramList = method.GetParamMap(typedSymbol, true);
            var modelParam = paramList.Last();

            var eventNamespace = typedSymbol.GetNamespaceEvents();
            var modelNamespace = typedSymbol.GetNamespaceAuditingEventHandlers(this.RootNamespace);
            code.AppendLine($"namespace {modelNamespace}");
            using (code.BeginScope())
            {
                code.AppendLine(GeneratorAttributeCode);
                code.AppendLine(StepThruAttributeCode);
                code.AppendLine($"internal sealed class {objectName}{mmap.Name}EventHandler : AbstractAuditNotificationHandler<{eventNamespace}.{objectName}{mmap.Name}Event, {objectName}{mmap.Name}AuditEvent>");
                using (code.BeginScope())
                {
                    code.AppendLine(StepThruAttributeCode);
                    code.AppendLine($"public {objectName}{mmap.Name}EventHandler(IAuditContext auditContext) : base(auditContext) " + "{ }");
                    code.AppendLine(StepThruAttributeCode);
                    code.AppendLine($"protected override {objectName}{mmap.Name}AuditEvent Convert({eventNamespace}.{objectName}{mmap.Name}Event notification)");
                    code.Indent().AppendLine("=> new(notification.Id, notification.Model);");
                }
                code.AppendLine();
                code.AppendLine(GeneratorAttributeCode);
                code.AppendLine(StepThruAttributeCode);
                code.AppendLine($"internal sealed class {objectName}{mmap.Name}AuditEvent : BaseAuditEvent<{modelParam.Item1}>");
                using (code.BeginScope())
                {
                    code.AppendLine(StepThruAttributeCode);
                    code.AppendLine($"public {objectName}{mmap.Name}AuditEvent(Guid id, {modelParam.Item1} model)");
                    code.Indent().AppendLine(": base(id, model) { }");
                }
                code.AppendLine();
            }
        }
    }

    internal sealed class MethodMap
    {
        public bool IsCommand { get; set; }
        public string Name { get; set; }
        public string ModelType { get; set; }
        public bool DoPublish { get; set; }
        public string RootNamespace { get; set; }
    }

    internal static class Extensions
    {
        //Parameter types are rendered with SymbolDisplayFormat.FullyQualifiedFormat, so comparisons must use that form
        internal const string FullyQualifiedGuidTypeName = "global::System.Guid";

        //If the type is wrapped in "Task" then strip it off to the real type name
        internal static string UnwrapTaskType(this ITypeSymbol type)
        {
            var t = type.ToString();
            const string taskPrefix = "System.Threading.Tasks.Task";
            if (t == taskPrefix) t = string.Empty;
            else if (t.StartsWith(taskPrefix) && type is INamedTypeSymbol namedType && namedType.IsGenericType)
            {
                var y = namedType.TypeArguments[0];
                t = y.ToString();
            }
            return t;
        }

        internal static string WrapReturn(this string returnType)
        {
            if (returnType == "System.Guid")
                returnType = "Nullref.Common.ModelBases.Models.IdResponseModel";
            return returnType;
        }

        //The service should be named I[Widget]Service, where "Widget" is the object name
        internal static string StripServiceToObject(this INamedTypeSymbol typedSymbol)
        {
            var t = typedSymbol.Name;
            if (t.StartsWith("I"))
                t = t.Substring(1, t.Length - 1);
            if (t.EndsWith("Service"))
                t = t.Substring(0, t.Length - 7);
            return t;
        }

        internal static List<Tuple<string, string, ITypeSymbol>> GetParamMap(this IMethodSymbol method, INamedTypeSymbol typedSymbol, bool doctored = false)
        {
            var parameters = method.Parameters;
            var mmap = method.GetMethodMap();
            var result = new List<Tuple<string, string, ITypeSymbol>>();
            parameters.ToList().ForEach(x => result.Add(new Tuple<string, string, ITypeSymbol>(x.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), x.Name, x.Type)));

            //NOTE: This needs to be cleaned up
            //The proper parameters need to be calculated properly when this condition is triggered
            if (doctored && result.Count == 1)
            {
                var objectName = mmap.ModelType ?? typedSymbol.StripServiceToObject() + "Model";
                //var objectName = typedSymbol.StripServiceToObject();
                var paramList2 = new List<Tuple<string, string, ITypeSymbol>>();
                if (!result.Any(x => x.Item1 == FullyQualifiedGuidTypeName))
                    paramList2.Add(new Tuple<string, string, ITypeSymbol>(FullyQualifiedGuidTypeName, "id", null));
                result.ToList().ForEach(x => paramList2.Add(x));
                //if (result.Count == 1 && !result.Any(x => x.Item2 == "model"))
                //    paramList2.Add(new Tuple<string, string>(objectName, "model"));
                if (result.Count == 1 && !result.Any(x => x.Item2 == "model"))
                    paramList2.Add(new Tuple<string, string, ITypeSymbol>("Nullref.Common.ModelBases.Models.IdResponseModel", "model", null));
                result = paramList2;
            }

            return result;
        }

        internal static string ToPascalCase(this string str)
        {
            if (string.IsNullOrEmpty(str)) return str;
            var a = str.ToCharArray();
            a[0] = char.ToUpper(a[0]);
            return new string(a);
        }

        internal static MethodMap GetMethodMap(this IMethodSymbol method)
        {
            var a = method.GetAttributes().FirstOrDefault(x => x.AttributeClass.Name == "CommandMethodAttribute" || x.AttributeClass.Name == "CommandMethod");
            if (a != null) return new MethodMap
            {
                IsCommand = true,
                Name = (a.ConstructorArguments.Length > 0 ? (string)a.ConstructorArguments[0].Value : null) ?? method.Name,
                DoPublish = a.ConstructorArguments.Length > 1 ? (bool)a.ConstructorArguments[1].Value : true,
                ModelType = (a.ConstructorArguments.Length > 2) ? a.ConstructorArguments[2].Value?.ToString() : null,
                RootNamespace = (a.ConstructorArguments.Length > 3) ? a.ConstructorArguments[3].Value?.ToString() : null,
            };
            a = method.GetAttributes().FirstOrDefault(x => x.AttributeClass.Name == "QueryMethodAttribute" || x.AttributeClass.Name == "QueryMethod");
            if (a != null) return new MethodMap
            {
                IsCommand = false,
                Name = (a.ConstructorArguments.Length > 0 ? (string)a.ConstructorArguments[0].Value : null) ?? method.Name,
                RootNamespace = (a.ConstructorArguments.Length > 1) ? a.ConstructorArguments[1].Value?.ToString() : null,
            };
            throw new Exception($"Unknown method type: {method.Name}, Attribute Count: {method.GetAttributes().Count()}");
        }

        //Calculate the namespace of the object type like ".API.Widget"
        internal static string GetNamespaceObjectType(this INamedTypeSymbol typedSymbol)
        {
            return string.Join(".", typedSymbol.ContainingNamespace
                .ToString()
                .Split(new char[] { '.' })
                .Reverse()
                .Skip(1)
                .Reverse());
        }

        //Calculate the "Auditing" namespace
        internal static string GetNamespaceAuditing(this INamedTypeSymbol typedSymbol, string rootNamespace)
        {
            if (string.IsNullOrEmpty(rootNamespace))
                return $"{typedSymbol.GetNamespaceObjectType()}.Auditing";
            else
                return $"{rootNamespace}.Auditing";
        }

        //Calculate the "Auditing.EventHandlers" namespace
        internal static string GetNamespaceAuditingEventHandlers(this INamedTypeSymbol typedSymbol, string rootNamespace)
            => typedSymbol.GetNamespaceAuditing(rootNamespace) + ".EventHandlers";

        //Calculate the "Models" namespace
        internal static string GetNamespaceModels(this INamedTypeSymbol typedSymbol)
            => typedSymbol.GetNamespaceObjectType() + ".Models";

        //Calculate the "Events" namespace
        internal static string GetNamespaceEvents(this INamedTypeSymbol typedSymbol)
            => typedSymbol.GetNamespaceObjectType() + ".Events";

        //Calculate the "Query" namespace
        internal static string GetNamespaceCommandQuery(this INamedTypeSymbol typedSymbol, MethodMap mmap)
            => typedSymbol.GetNamespaceObjectType() + "." + (mmap.IsCommand ? QueryHandlerGenerator.CommandsNamespaceSuffix : QueryHandlerGenerator.QueriesNamespaceSuffix);

        //Determines whether a value of the given type could ever satisfy an "is IValidatableObject" check.
        //Arrays and sealed types that don't implement the interface can never match, so emitting the
        //check for them is pointless (and for sealed classes the compiler rejects it with CS8121).
        internal static bool CanBeIValidatableObject(this ITypeSymbol typeSymbol)
        {
            if (typeSymbol == null)
                return false;

            //Array types (byte[], string[], etc.) never implement IValidatableObject
            if (typeSymbol.Kind == SymbolKind.ArrayType)
                return false;

            //If the type is sealed and does not implement the interface, the pattern match is impossible
            if (typeSymbol.IsSealed && !typeSymbol.AllInterfaces.Any(i => i.ToDisplayString() == "System.ComponentModel.DataAnnotations.IValidatableObject"))
                return false;

            //Otherwise it's possible (either it already implements it, or it's an unsealed/interface type
            //that a derived/runtime type could implement it on)
            return true;
        }
    }
}
