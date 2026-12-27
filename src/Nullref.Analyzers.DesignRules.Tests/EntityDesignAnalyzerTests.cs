using System.Threading.Tasks;
using Xunit;
using static Nullref.Analyzers.DesignRules.Tests.AnalyzerTestHelper;

namespace Nullref.Analyzers.DesignRules.Tests
{
    public class EntityDesignAnalyzerTests
    {
        private const string Usings = """
            using System;
            using System.Collections.Generic;
            using System.ComponentModel.DataAnnotations;
            using System.ComponentModel.DataAnnotations.Schema;
            using Nullref.EFCore.Extensions;

            """;

        private const string Discipline = """

            public class Discipline : IEntity
            {
                [PrimaryKeyExtended(clustered: false)]
                public Guid Id { get; internal set; } = Guid.NewGuid();
            }
            """;

        private static Task<string[]> Analyze(string source) =>
            GetIdsWithTextAsync(new EntityDesignAnalyzer(), Usings + source);

        [Fact]
        public async Task CompliantEntity_ReportsNothing()
        {
            var ids = await Analyze("""
                public class Discipline : IEntity
                {
                    [PrimaryKeyExtended(clustered: false)]
                    public Guid Id { get; internal set; } = Guid.NewGuid();

                    public virtual List<Job> JobList { get; set; } = [];

                    public virtual ICollection<Job> ArchivedJobList { get; set; } = [];
                }

                public class Job : IEntity
                {
                    public readonly struct MaxLengthValues
                    {
                        public const int Title = 200;
                    }

                    [PrimaryKeyExtended(clustered: false)]
                    public Guid Id { get; internal set; } = Guid.NewGuid();

                    [Required, MaxLength(MaxLengthValues.Title)]
                    public string Title { get; set; } = "";

                    [MaxLengthUnbounded]
                    public string? Notes { get; set; }

                    [Indexed]
                    public Guid DisciplineId { get; set; }

                    public virtual Discipline Discipline { get; set; } = null!;

                    [Required]
                    public List<string> Tags { get; set; } = [];

                    public List<string>? OptionalTags { get; set; }

                    [Required]
                    public JobPayload Payload { get; set; } = new();

                    public byte[] RowVersion { get; set; } = [];

                    [NotMapped]
                    public List<string> Computed => Tags;
                }

                [ModelIgnore]
                public class JobPayload
                {
                    public readonly struct MaxLengthValues
                    {
                        public const int Code = 20;
                    }

                    [MaxLength(MaxLengthValues.Code)]
                    public string Code { get; set; } = "";

                    [MaxLengthUnbounded]
                    public string? Body { get; set; }
                }
                """);

            Assert.Empty(ids);
        }

        [Theory]
        [InlineData("public int Id { get; set; }")]
        [InlineData("[PrimaryKeyExtended] public int Id { get; internal set; }")]
        [InlineData("[PrimaryKeyExtended] public Guid Id { get; set; }")]
        [InlineData("[PrimaryKeyExtended] public Guid Id { get; }")]
        [InlineData("public Guid Id { get; internal set; }")]
        [InlineData("[PrimaryKeyExtended] public Guid JobId { get; init; }")]
        public async Task InvalidPrimaryKey_ReportsDS0032(string property)
        {
            var ids = await Analyze("public class Job : IEntity { " + property + " }");

            var id = Assert.Single(ids);
            Assert.StartsWith("NR0032:", id);
        }

        [Fact]
        public async Task KeyAttribute_ReportsDS0033()
        {
            var ids = await Analyze("""
                public class Job : IEntity
                {
                    [Key, PrimaryKeyExtended(clustered: false)]
                    public Guid Id { get; internal set; }
                }
                """);

            Assert.Equal(new[] { "NR0033:Id" }, ids);
        }

        [Fact]
        public async Task MaxLengthWithoutMaxLengthValuesStruct_ReportsDS0034AndDS0035()
        {
            var ids = await Analyze("""
                public class Job : IEntity
                {
                    [PrimaryKeyExtended(clustered: false)]
                    public Guid Id { get; internal set; }

                    [MaxLength(200)]
                    public string Title { get; set; } = "";
                }
                """);

            Assert.Equal(new[] { "NR0034:Job", "NR0035:200" }, ids);
        }

        [Fact]
        public async Task MaxLengthValuesStructNotReadOnly_ReportsDS0034()
        {
            var ids = await Analyze("""
                public class Job : IEntity
                {
                    public struct MaxLengthValues
                    {
                        public const int Title = 200;
                    }

                    [PrimaryKeyExtended(clustered: false)]
                    public Guid Id { get; internal set; }

                    [MaxLength(MaxLengthValues.Title)]
                    public string Title { get; set; } = "";
                }
                """);

            Assert.Equal(new[] { "NR0034:Job" }, ids);
        }

        [Theory]
        [InlineData("[MaxLength(MaxLengthValues.Other)]", "NR0035:MaxLengthValues.Other")]
        [InlineData("[MaxLength(SharedLimits.Title)]", "NR0035:SharedLimits.Title")]
        [InlineData("[MaxLength(MaxLengthValues.Title + 1)]", "NR0035:MaxLengthValues.Title + 1")]
        [InlineData("[MaxLength]", "NR0035:MaxLength")]
        public async Task MaxLengthNotFromOwnConstant_ReportsDS0035(string attribute, string expected)
        {
            var ids = await Analyze($$"""
                public static class SharedLimits
                {
                    public const int Title = 200;
                }

                public class Job : IEntity
                {
                    public readonly struct MaxLengthValues
                    {
                        public const int Title = 200;
                        public const int Other = 10;
                    }

                    [PrimaryKeyExtended(clustered: false)]
                    public Guid Id { get; internal set; }

                    {{attribute}}
                    public string Title { get; set; } = "";
                }
                """);

            Assert.Equal(new[] { expected }, ids);
        }

        [Fact]
        public async Task MaxLengthFromBaseEntityConstant_ReportsNothingForDS0035()
        {
            var ids = await Analyze("""
                public abstract class NamedEntity : IEntity
                {
                    public readonly struct MaxLengthValues
                    {
                        public const int Name = 100;
                    }

                    [PrimaryKeyExtended(clustered: false)]
                    public Guid Id { get; internal set; }

                    [MaxLength(MaxLengthValues.Name)]
                    public string Name { get; set; } = "";
                }
                """);

            Assert.Empty(ids);
        }

        [Fact]
        public async Task ModelIgnoreStringWithoutMaxLength_ReportsDS0036()
        {
            var ids = await Analyze("""
                [ModelIgnore]
                public class JobPayload
                {
                    public string Code { get; set; } = "";

                    [MaxLengthUnbounded]
                    public string? Body { get; set; }
                }
                """);

            Assert.Equal(new[] { "NR0036:Code" }, ids);
        }

        [Theory]
        [InlineData("[ForeignKey(nameof(DisciplineId))]", "NR0037:Discipline")]
        [InlineData("[InverseProperty(\"JobList\")]", "NR0037:Discipline")]
        public async Task RelationshipAnnotation_ReportsDS0037(string attribute, string expected)
        {
            var ids = await Analyze($$"""
                public class Job : IEntity
                {
                    [PrimaryKeyExtended(clustered: false)]
                    public Guid Id { get; internal set; }

                    [Indexed]
                    public Guid DisciplineId { get; set; }

                    {{attribute}}
                    public virtual Discipline Discipline { get; set; } = null!;
                }
                """ + Discipline);

            Assert.Equal(new[] { expected }, ids);
        }

        [Fact]
        public async Task NonVirtualNavigations_ReportDS0038()
        {
            var ids = await Analyze("""
                public class Job : IEntity
                {
                    [PrimaryKeyExtended(clustered: false)]
                    public Guid Id { get; internal set; }

                    [Indexed]
                    public Guid DisciplineId { get; set; }

                    public Discipline Discipline { get; set; } = null!;

                    public List<Discipline> DisciplineList { get; set; } = [];
                }
                """ + Discipline);

            Assert.Equal(new[] { "NR0038:Discipline", "NR0038:DisciplineList" }, ids);
        }

        [Theory]
        [InlineData("public virtual List<Discipline> Disciplines { get; set; } = [];", "NR0039:Disciplines")]
        [InlineData("public virtual IEnumerable<Discipline> DisciplineList { get; set; } = [];", "NR0039:DisciplineList")]
        [InlineData("public virtual HashSet<Discipline> DisciplineList { get; set; } = [];", "NR0039:DisciplineList")]
        public async Task InvalidCollectionNavigation_ReportsDS0039(string property, string expected)
        {
            var ids = await Analyze("""
                public class Job : IEntity
                {
                    [PrimaryKeyExtended(clustered: false)]
                    public Guid Id { get; internal set; }

                """ + property + """

                }
                """ + Discipline);

            Assert.Equal(new[] { expected }, ids);
        }

        [Fact]
        public async Task ForeignKeyWithoutIndexed_ReportsDS0040Warning()
        {
            var diagnostics = await GetDiagnosticsAsync(new EntityDesignAnalyzer(), Usings + """
                public class Job : IEntity
                {
                    [PrimaryKeyExtended(clustered: false)]
                    public Guid Id { get; internal set; }

                    public Guid? DisciplineId { get; set; }

                    public virtual Discipline? Discipline { get; set; }

                    public Guid ExternalId { get; set; }
                }
                """ + Discipline);

            var diagnostic = Assert.Single(diagnostics);
            Assert.Equal("NR0040", diagnostic.Id);
            Assert.Equal(Microsoft.CodeAnalysis.DiagnosticSeverity.Warning, diagnostic.Severity);
            Assert.Contains("DisciplineId", diagnostic.GetMessage());
        }

        [Fact]
        public async Task NonNullableJsonAndArrayWithoutRequired_ReportsDS0042()
        {
            var ids = await Analyze("""
                public class Job : IEntity
                {
                    [PrimaryKeyExtended(clustered: false)]
                    public Guid Id { get; internal set; }

                    public List<string> Tags { get; set; } = [];

                    public Guid[] Ids { get; set; } = [];

                    public JobPayload Payload { get; set; } = new();

                    public JobPayload? OptionalPayload { get; set; }
                }

                [ModelIgnore]
                public class JobPayload
                {
                }
                """);

            Assert.Equal(new[] { "NR0042:Tags", "NR0042:Ids", "NR0042:Payload" }, ids);
        }

    }
}
