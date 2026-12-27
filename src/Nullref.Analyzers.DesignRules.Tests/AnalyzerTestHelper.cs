using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nullref.Analyzers.DesignRules.Tests
{
    /// <summary>
    /// Compiles a snippet together with stubs of the platform, EF Core and ASP.NET Core types the analyzers look for,
    /// runs one analyzer and returns the diagnostics reported in the snippet.
    /// </summary>
    internal static class AnalyzerTestHelper
    {
        private const string Stubs = """
            using System;
            using System.Collections.Generic;
            using System.ComponentModel.DataAnnotations;
            using System.Linq;
            using System.Threading;
            using System.Threading.Tasks;

            namespace Nullref.EFCore.Extensions
            {
                public interface IEntity { }

                [AttributeUsage(AttributeTargets.Property)]
                public sealed class PrimaryKeyExtendedAttribute : Attribute { public PrimaryKeyExtendedAttribute(bool clustered = true) { } }

                [AttributeUsage(AttributeTargets.Property)]
                public sealed class MaxLengthUnboundedAttribute : Attribute { }

                [AttributeUsage(AttributeTargets.Property)]
                public sealed class IndexedAttribute : Attribute { }

                [AttributeUsage(AttributeTargets.Class)]
                public sealed class ModelIgnoreAttribute : Attribute { }

                public abstract class TenantContextBase<TKey> : Microsoft.EntityFrameworkCore.DbContext { }
            }

            namespace Nullref.Common.DependencyInjection
            {
                public interface IServiceInstaller { }
            }

            namespace Nullref.Common.ModelBases.Models
            {
                public interface IModel { }

                public interface ISearchCriteria { }

                public abstract class PagingCriteriaModel : ISearchCriteria
                {
                    public int PageNumber { get; set; }
                }
            }

            namespace Nullref.Infrastructure
            {
                [AttributeUsage(AttributeTargets.Property)]
                public sealed class AutoTrimAttribute : Attribute { }

                [AttributeUsage(AttributeTargets.Class)]
                public sealed class ScopedLifetimeAttribute : Attribute { }

                [AttributeUsage(AttributeTargets.Class)]
                public sealed class SingletonLifetimeAttribute : Attribute { }

                [AttributeUsage(AttributeTargets.Method)]
                public sealed class QueryMethodAttribute : Attribute { }

                [AttributeUsage(AttributeTargets.Method)]
                public sealed class CommandMethodAttribute : Attribute { }

                public interface IDateService { DateTime CurrentDate { get; } }

                public interface ILogService { }

                public interface IServiceConfiguration
                {
                    IDateService DateService { get; }
                    ILogService LogService { get; }
                }

                public abstract class ServiceBase
                {
                    protected ServiceBase(IServiceConfiguration configuration) { }
                }

                public abstract class RecurringJobBase { }

                public abstract class ServiceInstallerBase : Nullref.Common.DependencyInjection.IServiceInstaller { }

                public static class ValidatableObjectExtensions
                {
                    public static void Validate(this IValidatableObject model) { }
                }
            }

            namespace Microsoft.EntityFrameworkCore
            {
                public class ModelBuilder { }

                public class DbContextOptionsBuilder { }

                public class DbSet<TEntity> where TEntity : class { }

                public abstract class DbContext
                {
                    protected virtual void OnModelCreating(ModelBuilder modelBuilder) { }
                    protected virtual void OnConfiguring(DbContextOptionsBuilder optionsBuilder) { }
                    public virtual int SaveChanges() => 0;
                    public virtual Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);
                }

                public interface IEntityTypeConfiguration<TEntity> where TEntity : class
                {
                    void Configure(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<TEntity> builder);
                }

                public static class ProxiesExtensions
                {
                    public static DbContextOptionsBuilder UseLazyLoadingProxies(this DbContextOptionsBuilder builder, bool useLazyLoadingProxies = true) => builder;
                }

                public static class EntityFrameworkQueryableExtensions
                {
                    public static Task<int> CountAsync<T>(this IQueryable<T> source, CancellationToken cancellationToken = default) => Task.FromResult(0);
                }
            }

            namespace Microsoft.EntityFrameworkCore.Metadata.Builders
            {
                public class PropertyBuilder
                {
                    public PropertyBuilder HasColumnType(string typeName) => this;
                }

                public class EntityTypeBuilder<TEntity> where TEntity : class
                {
                    public EntityTypeBuilder<TEntity> ToTable(string name) => this;
                    public EntityTypeBuilder<TEntity> HasData(params object[] data) => this;
                    public PropertyBuilder Property(string name) => new PropertyBuilder();
                }
            }

            namespace Microsoft.AspNetCore.Mvc
            {
                public abstract class ControllerBase { }

                public class ActionResult { }

                public sealed class ActionResult<TValue>
                {
                    public static implicit operator ActionResult<TValue>(TValue value) => new ActionResult<TValue>();
                    public static implicit operator ActionResult<TValue>(ActionResult result) => new ActionResult<TValue>();
                }

                public abstract class FileResult : ActionResult { }

                public class FileStreamResult : FileResult { }

                [AttributeUsage(AttributeTargets.Class)]
                public sealed class NonControllerAttribute : Attribute { }

                [AttributeUsage(AttributeTargets.Method)]
                public sealed class NonActionAttribute : Attribute { }

                public abstract class HttpMethodAttribute : Attribute
                {
                    protected HttpMethodAttribute() { }
                    protected HttpMethodAttribute(string template) { }
                }

                [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
                public sealed class HttpGetAttribute : HttpMethodAttribute { public HttpGetAttribute() { } public HttpGetAttribute(string template) : base(template) { } }

                [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
                public sealed class HttpPostAttribute : HttpMethodAttribute { public HttpPostAttribute() { } public HttpPostAttribute(string template) : base(template) { } }

                [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
                public sealed class HttpPutAttribute : HttpMethodAttribute { public HttpPutAttribute() { } public HttpPutAttribute(string template) : base(template) { } }

                [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
                public sealed class HttpPatchAttribute : HttpMethodAttribute { public HttpPatchAttribute() { } public HttpPatchAttribute(string template) : base(template) { } }

                [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
                public sealed class HttpDeleteAttribute : HttpMethodAttribute { public HttpDeleteAttribute() { } public HttpDeleteAttribute(string template) : base(template) { } }

                [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
                public sealed class RouteAttribute : Attribute { public RouteAttribute(string template) { } }

                [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
                public sealed class ConsumesAttribute : Attribute { public ConsumesAttribute(string contentType, params string[] otherContentTypes) { } }

                [AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property)]
                public sealed class FromQueryAttribute : Attribute { public string? Name { get; set; } }

                [AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property)]
                public sealed class FromRouteAttribute : Attribute { public string? Name { get; set; } }

                [AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property)]
                public sealed class FromBodyAttribute : Attribute { }

                [AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property)]
                public sealed class FromFormAttribute : Attribute { }

                [AttributeUsage(AttributeTargets.Parameter)]
                public sealed class FromServicesAttribute : Attribute { }
            }

            namespace Microsoft.AspNetCore.Http
            {
                public interface IFormFile { }

                public interface IFormFileCollection : IReadOnlyList<IFormFile> { }
            }

            namespace Microsoft.Extensions.Logging
            {
                public interface ILoggerFactory { }
            }

            namespace MediatR
            {
                public interface IRequest<out TResponse> { }

                public interface IRequest { }

                public interface ISender
                {
                    Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default);
                    Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default) where TRequest : IRequest;
                }

                public interface IMediator : ISender { }
            }
            """;

        private static readonly IReadOnlyList<MetadataReference> References = BuildReferences();

        private static readonly CSharpParseOptions ParseOptions = new CSharpParseOptions(LanguageVersion.Latest);

        private static IReadOnlyList<MetadataReference> BuildReferences()
        {
            var platformAssemblies = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
                .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);

            return platformAssemblies
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
                .ToList();
        }

        /// <summary>Returns the diagnostics the analyzer reports in <paramref name="source"/>, ordered by position.</summary>
        public static async Task<IReadOnlyList<Diagnostic>> GetDiagnosticsAsync(DiagnosticAnalyzer analyzer, string source)
        {
            var stubTree = CSharpSyntaxTree.ParseText(Stubs, ParseOptions, path: "Stubs.cs");
            var sourceTree = CSharpSyntaxTree.ParseText(source, ParseOptions, path: "Test.cs");

            var compilation = CSharpCompilation.Create(
                "DesignRulesTests",
                new[] { stubTree, sourceTree },
                References,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

            var compileErrors = compilation.GetDiagnostics()
                .Where(d => d.Severity == DiagnosticSeverity.Error)
                .Select(d => d.ToString())
                .ToList();
            Assert.True(compileErrors.Count == 0, "Test source does not compile:" + Environment.NewLine + string.Join(Environment.NewLine, compileErrors));

            var exceptions = new ConcurrentBag<Exception>();
            var options = new CompilationWithAnalyzersOptions(
                new AnalyzerOptions(ImmutableArray<AdditionalText>.Empty),
                onAnalyzerException: (exception, _, _) => exceptions.Add(exception),
                concurrentAnalysis: true,
                logAnalyzerExecutionTime: false);

            var diagnostics = await compilation
                .WithAnalyzers(ImmutableArray.Create(analyzer), options)
                .GetAnalyzerDiagnosticsAsync();

            Assert.True(exceptions.IsEmpty, "Analyzer threw: " + string.Join(Environment.NewLine, exceptions));
            Assert.DoesNotContain(diagnostics, d => d.Id == "AD0001");

            return diagnostics
                .Where(d => d.Location.SourceTree == sourceTree)
                .OrderBy(d => d.Location.SourceSpan.Start)
                .ThenByDescending(d => d.Location.SourceSpan.Length)
                .ToList();
        }

        /// <summary>Returns the ids of the reported diagnostics, ordered by position.</summary>
        public static async Task<string[]> GetIdsAsync(DiagnosticAnalyzer analyzer, string source) =>
            (await GetDiagnosticsAsync(analyzer, source)).Select(d => d.Id).ToArray();

        /// <summary>Returns the ids of the reported diagnostics with the identifier text at each location, ordered by position.</summary>
        public static async Task<string[]> GetIdsWithTextAsync(DiagnosticAnalyzer analyzer, string source) =>
            (await GetDiagnosticsAsync(analyzer, source))
                .Select(d => d.Id + ":" + d.Location.SourceTree!.GetText().ToString(d.Location.SourceSpan))
                .ToArray();
    }
}
