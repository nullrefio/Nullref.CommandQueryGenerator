using System.Threading.Tasks;
using Xunit;
using static Nullref.Analyzers.DesignRules.Tests.AnalyzerTestHelper;

namespace Nullref.Analyzers.DesignRules.Tests
{
    public class ModelDesignAnalyzerTests
    {
        private const string Usings = """
            using System;
            using System.Collections.Generic;
            using System.ComponentModel;
            using System.ComponentModel.DataAnnotations;
            using Microsoft.AspNetCore.Mvc;
            using Nullref.Common.ModelBases.Models;
            using Nullref.EFCore.Extensions;
            using Nullref.Infrastructure;

            public enum JobStatusConstants
            {
                Draft = 1,
            }

            public enum OtherConstants
            {
                None = 0,
            }

            public class Job : IEntity { }

            """;

        private static Task<string[]> Analyze(string source) =>
            GetIdsWithTextAsync(new ModelDesignAnalyzer(), Usings + source);

        [Fact]
        public async Task CompliantModels_ReportNothing()
        {
            var ids = await Analyze("""
                [ReadOnly(true)]
                public class JobListModel : IModel
                {
                    public Guid JobId { get; internal set; }

                    [MaxLength(200)]
                    public string Title { get; internal set; } = "";

                    [EnumDataType(typeof(JobStatusConstants))]
                    public JobStatusConstants Status { get; internal set; }

                    public string Summary => Title;
                }

                public class JobCreateModel : IModel, IValidatableObject
                {
                    [Required, AutoTrim, MaxLength(200)]
                    public string Title { get; set; } = "";

                    [EnumDataType(typeof(JobStatusConstants))]
                    public JobStatusConstants? Status { get; set; }

                    public List<Guid> DisciplineIds { get; set; } = [];

                    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => [];
                }

                public class JobListQueryModel : PagingCriteriaModel, IModel
                {
                }

                public class JobsController : ControllerBase
                {
                    [HttpPost]
                    public JobListModel Create(JobCreateModel model)
                    {
                        model.Validate();
                        var title = model.Title;
                        var other = "  x  ".Trim();
                        return new JobListModel();
                    }
                }
                """);

            Assert.Empty(ids);
        }

        [Fact]
        public async Task TrimOnAutoTrimProperty_ReportsDS0076()
        {
            var ids = await Analyze("""
                public class JobCreateModel : IModel, IValidatableObject
                {
                    [AutoTrim, MaxLength(200)]
                    public string? Title { get; set; }

                    [MaxLength(200)]
                    public string? Other { get; set; }

                    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => [];
                }

                public static class JobLogic
                {
                    public static string Use(JobCreateModel model)
                    {
                        var a = model.Title!.Trim();
                        var b = model.Title?.Trim();
                        var c = model.Other?.Trim();
                        return a + b + c;
                    }
                }
                """);

            Assert.Equal(new[] { "NR0076:model.Title!.Trim()", "NR0076:.Trim()" }, ids);
        }

        [Fact]
        public async Task ModelReferencingEntity_ReportsDS0078()
        {
            var ids = await Analyze("""
                public class JobModel : IModel
                {
                    public Job? Job { get; set; }

                    public List<Job> Jobs { get; set; } = [];

                    public Dictionary<Guid, Job[]> JobsById { get; set; } = new();
                }

                public interface IJobView : IModel
                {
                    Job Job { get; }
                }
                """);

            Assert.Equal(new[] { "NR0078:Job", "NR0078:Jobs", "NR0078:JobsById", "NR0078:Job" }, ids);
        }

        [Theory]
        [InlineData("public string Title { get; set; } = \"\";")]
        [InlineData("[MaxLengthUnbounded] public string Title { get; set; } = \"\";")]
        [InlineData("public string? Title { get; internal set; }")]
        public async Task ModelStringWithoutMaxLength_ReportsDS0079(string property)
        {
            var ids = await Analyze("public class JobModel : IModel { " + property + " }");

            Assert.Equal(new[] { "NR0079:Title" }, ids);
        }

        [Theory]
        [InlineData("public JobStatusConstants Status { get; set; }")]
        [InlineData("public JobStatusConstants? Status { get; set; }")]
        [InlineData("[EnumDataType(typeof(OtherConstants))] public JobStatusConstants Status { get; set; }")]
        public async Task ModelEnumWithoutMatchingEnumDataType_ReportsDS0080(string property)
        {
            var ids = await Analyze("public class JobModel : IModel { " + property + " }");

            Assert.Equal(new[] { "NR0080:Status" }, ids);
        }

        [Fact]
        public async Task ReadOnlyModelPublicSetter_ReportsDS0082()
        {
            var ids = await Analyze("""
                [ReadOnly(true)]
                public class JobBaseModel : IModel
                {
                    public Guid JobId { get; set; }
                }

                public class JobDetailModel : JobBaseModel
                {
                    public Guid DisciplineId { get; init; }

                    public Guid OwnerId { get; private set; }
                }

                [ReadOnly(false)]
                public class JobEditModel : IModel
                {
                    public Guid JobId { get; set; }
                }
                """);

            Assert.Equal(new[] { "NR0082:JobId", "NR0082:DisciplineId" }, ids);
        }

        [Fact]
        public async Task ReadOnlyModelAsInput_ReportsDS0083()
        {
            var ids = await Analyze("""
                [ReadOnly(true)]
                public class JobListModel : IModel
                {
                    public Guid JobId { get; internal set; }
                }

                public class JobsController : ControllerBase
                {
                    [HttpPost]
                    public void Create(JobListModel model) { }

                    [HttpGet]
                    public void Get(Guid id) { }

                    public void NotAnAction(JobListModel model) { }
                }

                public class JobQueries
                {
                    [QueryMethod]
                    public void Find(List<JobListModel> models) { }
                }
                """);

            Assert.Equal(new[] { "NR0083:model", "NR0083:models" }, ids);
        }

        [Fact]
        public async Task AutoTrimOnNonValidatableType_ReportsDS0084()
        {
            var ids = await Analyze("""
                public class JobCreateModel : IModel
                {
                    [AutoTrim, MaxLength(200)]
                    public string Title { get; set; } = "";
                }
                """);

            Assert.Equal(new[] { "NR0084:Title" }, ids);
        }

        [Fact]
        public async Task QueryModelWithoutIModel_ReportsDS0085()
        {
            var ids = await Analyze("""
                public class JobListQueryModel : PagingCriteriaModel
                {
                }

                public class JobSearchModel : ISearchCriteria
                {
                }
                """);

            Assert.Equal(new[] { "NR0085:JobListQueryModel", "NR0085:JobSearchModel" }, ids);
        }
    }
}
