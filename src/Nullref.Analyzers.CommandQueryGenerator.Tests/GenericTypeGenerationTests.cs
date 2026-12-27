using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Nullref.Analyzers.CommandQueryGenerator.Tests
{
    [Trait("Category", "UnitTests")]
    public class GenericTypeGenerationTests
    {
        // Minimal stand-ins for what the generated code expects the consuming project to provide
        // (MediatR, plus a parameterless Validate() extension for IValidatableObject), so the generated
        // output can be fully compiled and asserted to be error free.
        private const string ConsumerStubs = @"
namespace MediatR
{
    public interface IRequest { }
    public interface IRequest<out TResponse> { }
    public interface IRequestHandler<in TRequest> { }
    public interface IRequestHandler<in TRequest, TResponse> { }
    public interface IMediator { }
    public readonly struct Unit { public static readonly Unit Value = default; }
}

public static class ValidatableObjectStubExtensions
{
    public static void Validate(this System.ComponentModel.DataAnnotations.IValidatableObject obj) { }
}
";

        private static readonly IReadOnlyList<MetadataReference> References = BuildReferences();

        private static IReadOnlyList<MetadataReference> BuildReferences()
        {
            var platformAssemblies = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
                .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);

            return platformAssemblies
                .Append(typeof(CommandQueryCodeGenerator).Assembly.Location)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
                .ToList();
        }

        private sealed record GeneratorResult(string Source, IReadOnlyList<Diagnostic> GeneratorDiagnostics, IReadOnlyList<Diagnostic> CompileErrors);

        private static GeneratorResult RunGenerator(string source)
        {
            var compilation = CSharpCompilation.Create(
                "TestAssembly",
                new[] { CSharpSyntaxTree.ParseText(source), CSharpSyntaxTree.ParseText(ConsumerStubs) },
                References,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

            GeneratorDriver driver = CSharpGeneratorDriver.Create(new CommandQueryCodeGenerator());
            driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var generatorDiagnostics);

            var generatedSource = string.Join(
                Environment.NewLine,
                driver.GetRunResult().Results.SelectMany(r => r.GeneratedSources).Select(s => s.SourceText.ToString()));

            var compileErrors = outputCompilation.GetDiagnostics()
                .Where(d => d.Severity == DiagnosticSeverity.Error)
                .ToList();

            return new GeneratorResult(generatedSource, generatorDiagnostics, compileErrors);
        }

        private static void AssertCompilesCleanly(GeneratorResult result)
        {
            Assert.Empty(result.GeneratorDiagnostics);
            Assert.True(
                result.CompileErrors.Count == 0,
                "Generated code failed to compile:" + Environment.NewLine
                    + string.Join(Environment.NewLine, result.CompileErrors) + Environment.NewLine
                    + result.Source);
        }

        private const string GenericListSource = @"
using Nullref.Analyzers.CommandQueryGenerator;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace MyCompany.App.Widget
{
    public interface IWidgetService
    {
        [QueryMethod]
        Task<List<Guid>> GetIdsAsync();

        [CommandMethod]
        Task DoSomethingAsync(List<Guid> ids);
    }
}
";

        [Fact]
        public void GeneratedCode_ReturnTypeList_ShouldIncludeGenericArgument()
        {
            var result = RunGenerator(GenericListSource);

            AssertCompilesCleanly(result);
            Assert.Contains("IRequest<System.Collections.Generic.List<System.Guid>>", result.Source);
            Assert.DoesNotContain("IRequest<List>", result.Source);
            Assert.DoesNotContain("Task<List>", result.Source);
        }

        [Fact]
        public void GeneratedCode_ParameterTypeList_ShouldIncludeGenericArgument()
        {
            var result = RunGenerator(GenericListSource);

            AssertCompilesCleanly(result);
            Assert.Matches(@"List<[^>]*Guid>\s+ids", result.Source);
            Assert.DoesNotContain("List ids", result.Source);
        }

        private const string ByteArraySource = @"
using Nullref.Analyzers.CommandQueryGenerator;
using System;
using System.Threading.Tasks;

namespace MyCompany.App.Widget
{
    public interface IWidgetService
    {
        [CommandMethod]
        Task Create(Guid creditReviewId, Guid datasetDefinitionId, string fileName, byte[] fileData);
    }
}
";

        [Fact]
        public void GeneratedCode_ByteArrayParameter_ShouldRenderArrayTypeAndCompile()
        {
            var result = RunGenerator(ByteArraySource);

            AssertCompilesCleanly(result);
            Assert.Contains("byte[] fileData", result.Source);
            Assert.DoesNotContain("fileData is System.ComponentModel.DataAnnotations.IValidatableObject", result.Source);
            Assert.DoesNotContain("fileName is System.ComponentModel.DataAnnotations.IValidatableObject", result.Source);
        }

        private const string SealedClassSource = @"
using Nullref.Analyzers.CommandQueryGenerator;
using System.Threading.Tasks;

namespace MyCompany.App.Widget
{
    public sealed class WidgetOptions { }

    public interface IWidgetService
    {
        [CommandMethod]
        Task Configure(WidgetOptions options);
    }
}
";

        [Fact]
        public void GeneratedCode_SealedNonValidatableParameter_ShouldNotEmitImpossibleIsPattern()
        {
            var result = RunGenerator(SealedClassSource);

            // A sealed class that doesn't implement IValidatableObject can never match, and the compiler rejects the check (CS8121)
            AssertCompilesCleanly(result);
            Assert.DoesNotContain("options is System.ComponentModel.DataAnnotations.IValidatableObject", result.Source);
        }

        private const string ValidatableModelSource = @"
using Nullref.Analyzers.CommandQueryGenerator;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;

namespace MyCompany.App.Widget
{
    public sealed class WidgetModel : IValidatableObject
    {
        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) { yield break; }
    }

    public interface IWidgetService
    {
        [CommandMethod]
        Task Save(WidgetModel model);
    }
}
";

        [Fact]
        public void GeneratedCode_ValidatableParameter_ShouldStillEmitValidation()
        {
            var result = RunGenerator(ValidatableModelSource);

            AssertCompilesCleanly(result);
            Assert.Contains("model is System.ComponentModel.DataAnnotations.IValidatableObject", result.Source);
            Assert.Contains("global::MyCompany.App.Widget.WidgetModel model", result.Source);
        }
    }
}
