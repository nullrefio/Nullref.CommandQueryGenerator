using Microsoft.CodeAnalysis;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using static Nullref.Analyzers.DesignRules.Tests.AnalyzerTestHelper;

namespace Nullref.Analyzers.DesignRules.Tests
{
    public class ServiceDesignAnalyzerTests
    {
        private const string Usings = """
            using System;
            using System.Collections.Generic;
            using System.ComponentModel.DataAnnotations;
            using System.Linq;
            using System.Threading.Tasks;
            using Microsoft.EntityFrameworkCore;
            using Nullref.Common.ModelBases.Models;
            using Nullref.Infrastructure;

            public class JobCreateModel : IModel, IValidatableObject
            {
                public string? Title { get; set; }

                public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => [];
            }

            public interface IOtherService { }

            """;

        private static Task<string[]> Analyze(string source) =>
            GetIdsWithTextAsync(new ServiceDesignAnalyzer(), Usings + source);

        private static string Service(string members, string constructor = "public JobService(IServiceConfiguration configuration) : base(configuration) { }") => $$"""
            public class JobService : ServiceBase
            {
                {{constructor}}

                {{members}}
            }
            """;

        [Fact]
        public async Task CompliantService_ReportsNothing()
        {
            var ids = await Analyze("""
                public interface IJobService
                {
                    Task<Guid> Create(JobCreateModel model);
                }

                [ScopedLifetime]
                public class JobService : ServiceBase, IJobService, IDisposable
                {
                    private readonly IServiceConfiguration _configuration;

                    public JobService(IServiceConfiguration configuration, IOtherService other) : base(configuration)
                    {
                        _configuration = configuration;
                    }

                    public Task<Guid> Create(JobCreateModel model)
                    {
                        model.Validate();
                        var created = _configuration.DateService.CurrentDate;
                        Func<string?> fallback = () => null;
                        return Task.FromResult(Guid.NewGuid());
                    }

                    public Task<string> Get(Guid id) => Task.FromResult("job");

                    public void Dispose() { }

                    public override string ToString() => "JobService";

                    private Task<string?> FindAsync() => Task.FromResult<string?>(null);

                    private static DateTime StaticNow() => DateTime.UtcNow;
                }

                public class PlainHelper
                {
                    public DateTime Now() => DateTime.UtcNow;

                    public int Count(IQueryable<int> query) => query.Skip(1).Take(2).Count();
                }
                """);

            Assert.Empty(ids);
        }

        [Fact]
        public async Task AsyncSuffix_ReportsDS0059()
        {
            var ids = await Analyze(Service("public Task<string> GetAsync(Guid id) => Task.FromResult(\"x\");"));

            Assert.Equal(new[] { "NR0059:GetAsync" }, ids);
        }

        [Fact]
        public async Task FeatureNameRepeated_ReportsDS0060()
        {
            var ids = await Analyze(Service("public Task<string> GetJob(Guid id) => Task.FromResult(\"x\");"));

            Assert.Equal(new[] { "NR0060:GetJob" }, ids);
        }

        [Theory]
        [InlineData("public JobService(IOtherService other, IServiceConfiguration configuration) : base(configuration) { }")]
        [InlineData("public JobService() : base(null!) { }")]
        public async Task ServiceConfigurationNotFirst_ReportsDS0061(string constructor)
        {
            var ids = await Analyze(Service("", constructor));

            Assert.Equal(new[] { "NR0061:JobService" }, ids);
        }

        [Fact]
        public async Task BundleDependencyReinjected_ReportsDS0062()
        {
            var ids = await Analyze("""
                public class Worker
                {
                    public Worker(IServiceConfiguration configuration, IDateService dateService, IOtherService other) { }
                }
                """);

            Assert.Equal(new[] { "NR0062:dateService" }, ids);
        }

        [Theory]
        [InlineData("{ var title = model.Title; model.Validate(); return Task.CompletedTask; }")]
        [InlineData("{ return Task.CompletedTask; }")]
        [InlineData("=> Task.CompletedTask;")]
        public async Task ModelNotValidatedFirst_ReportsDS0065(string body)
        {
            var ids = await Analyze(Service("public Task Create(JobCreateModel model) " + body));

            Assert.Equal(new[] { "NR0065:model" }, ids);
        }

        [Fact]
        public async Task EveryModelValidatedFirst_ReportsNothing()
        {
            var ids = await Analyze(Service("""
                public Task Update(JobCreateModel model, JobCreateModel other)
                {
                    model.Validate();
                    other.Validate();
                    return Task.CompletedTask;
                }
                """));

            Assert.Empty(ids);
        }

        [Fact]
        public async Task SecondModelNotValidated_ReportsDS0065ForThatModel()
        {
            var ids = await Analyze(Service("""
                public Task Update(JobCreateModel model, JobCreateModel other)
                {
                    model.Validate();
                    return Task.CompletedTask;
                }
                """));

            Assert.Equal(new[] { "NR0065:other" }, ids);
        }

        [Fact]
        public async Task DateTimeUtcNowWhereDateServiceIsReachable_ReportsDS0067()
        {
            var ids = await Analyze(Service("public Task<DateTime> Now() => Task.FromResult(DateTime.UtcNow);") + """

                public class Exporter
                {
                    private readonly IDateService _dateService;

                    public Exporter(IDateService dateService) { _dateService = dateService; }

                    public DateTime Stamp() => DateTime.UtcNow;
                }
                """);

            Assert.Equal(new[] { "NR0067:DateTime.UtcNow", "NR0067:DateTime.UtcNow" }, ids);
        }

        [Fact]
        public async Task NullReturningServiceMethod_ReportsDS0068Warning()
        {
            var diagnostics = await GetDiagnosticsAsync(new ServiceDesignAnalyzer(), Usings + Service("""
                public JobCreateModel? Find(Guid id)
                {
                    return null;
                }

                public string Name(Guid id)
                {
                    Func<string?> fallback = () => { return null; };
                    return default!;
                }
                """));

            Assert.Equal(new[] { "NR0068", "NR0068", "NR0068" }, diagnostics.Select(d => d.Id));
            Assert.All(diagnostics, d => Assert.Equal(DiagnosticSeverity.Warning, d.Severity));
        }

        [Fact]
        public async Task NullableTaskResult_ReportsDS0068()
        {
            var ids = await Analyze(Service("public Task<JobCreateModel?> Find(Guid id) => Task.FromResult<JobCreateModel?>(new JobCreateModel());"));

            Assert.Equal(new[] { "NR0068:Find" }, ids);
        }
    }
}
