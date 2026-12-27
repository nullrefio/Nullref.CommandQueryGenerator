using System.Threading.Tasks;
using Xunit;
using static Nullref.Analyzers.DesignRules.Tests.AnalyzerTestHelper;

namespace Nullref.Analyzers.DesignRules.Tests
{
    public class DataContextDesignAnalyzerTests
    {
        private const string Usings = """
            using System.Threading;
            using System.Threading.Tasks;
            using Microsoft.EntityFrameworkCore;
            using Microsoft.EntityFrameworkCore.Metadata.Builders;

            public class Job { }

            """;

        private static Task<string[]> Analyze(string source) =>
            GetIdsWithTextAsync(new DataContextDesignAnalyzer(), Usings + source);

        [Fact]
        public async Task CompliantContextAndConfiguration_ReportsNothing()
        {
            var ids = await Analyze("""
                internal class JobConfiguration : IEntityTypeConfiguration<Job>
                {
                    public void Configure(EntityTypeBuilder<Job> builder)
                    {
                        builder.Property("Title").HasColumnType("varchar(200)");
                    }
                }

                public abstract class ConfigurationBase<T> : IEntityTypeConfiguration<T> where T : class
                {
                    public abstract void Configure(EntityTypeBuilder<T> builder);
                }

                public class JobsContext : DbContext
                {
                    public virtual DbSet<Job> Job { get; protected set; } = null!;

                    public virtual DbSet<Job> __DataMigration { get; protected set; } = null!;

                    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
                    {
                        optionsBuilder.UseLazyLoadingProxies(false);
                    }

                    protected override void OnModelCreating(ModelBuilder modelBuilder)
                    {
                        ApplyConventions(modelBuilder);
                        base.OnModelCreating(modelBuilder);
                    }

                    public override int SaveChanges() => base.SaveChanges();

                    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => base.SaveChangesAsync(cancellationToken);

                    private static void ApplyConventions(ModelBuilder modelBuilder) { }
                }
                """);

            Assert.Empty(ids);
        }

        [Fact]
        public async Task PublicConfiguration_ReportsDS0049()
        {
            var ids = await Analyze("""
                public class JobConfiguration : IEntityTypeConfiguration<Job>
                {
                    public void Configure(EntityTypeBuilder<Job> builder) { }
                }
                """);

            Assert.Equal(new[] { "NR0049:JobConfiguration" }, ids);
        }

        [Fact]
        public async Task ToTableAndHasData_ReportDS0050()
        {
            var ids = await Analyze("""
                internal class JobConfiguration : IEntityTypeConfiguration<Job>
                {
                    public void Configure(EntityTypeBuilder<Job> builder)
                    {
                        builder.ToTable("jobs");
                        builder.HasData(new Job());
                    }
                }
                """);

            Assert.Equal(new[] { "NR0050:builder.ToTable(\"jobs\")", "NR0050:builder.HasData(new Job())" }, ids);
        }

        [Fact]
        public async Task HandWrittenJsonbColumn_ReportsDS0052()
        {
            var ids = await Analyze("""
                internal class JobConfiguration : IEntityTypeConfiguration<Job>
                {
                    public void Configure(EntityTypeBuilder<Job> builder)
                    {
                        builder.Property("Payload").HasColumnType("jsonb");
                    }
                }
                """);

            Assert.Equal(new[] { "NR0052:builder.Property(\"Payload\").HasColumnType(\"jsonb\")" }, ids);
        }

        [Fact]
        public async Task JsonbInsidePropertyJsonHelper_ReportsNothing()
        {
            var ids = await Analyze("""
                internal static class JsonExtensions
                {
                    public static void PropertyJson<T>(this EntityTypeBuilder<T> builder, string name) where T : class
                    {
                        builder.Property(name).HasColumnType("jsonb");
                    }
                }
                """);

            Assert.Empty(ids);
        }

        [Theory]
        [InlineData("optionsBuilder.UseLazyLoadingProxies();")]
        [InlineData("optionsBuilder.UseLazyLoadingProxies(true);")]
        public async Task LazyLoadingEnabled_ReportsDS0053(string call)
        {
            var ids = await Analyze("""
                public class JobsContext : DbContext
                {
                    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
                    {
                """ + call + """

                    }
                }
                """);

            Assert.Equal(new[] { "NR0053:" + call.TrimEnd(';') }, ids);
        }

        [Theory]
        [InlineData("public DbSet<Job> Job { get; protected set; } = null!;", "NR0054:Job")]
        [InlineData("public virtual DbSet<Job> Job { get; set; } = null!;", "NR0054:Job")]
        [InlineData("public virtual DbSet<Job> Jobs { get; protected set; } = null!;", "NR0054:Jobs")]
        [InlineData("internal virtual DbSet<Job> Job { get; set; } = null!;", "NR0054:Job")]
        public async Task InvalidDbSet_ReportsDS0054(string property, string expected)
        {
            var ids = await Analyze("public class JobsContext : DbContext { " + property + " }");

            Assert.Equal(new[] { expected }, ids);
        }

        [Fact]
        public async Task OnlySaveChangesOverridden_ReportsDS0055()
        {
            var ids = await Analyze("""
                public class JobsContext : DbContext
                {
                    public override int SaveChanges() => base.SaveChanges();
                }

                public class AsyncOnlyContext : DbContext
                {
                    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => base.SaveChangesAsync(cancellationToken);
                }
                """);

            Assert.Equal(new[] { "NR0055:SaveChanges", "NR0055:SaveChangesAsync" }, ids);
        }

        [Theory]
        [InlineData("{ base.OnModelCreating(modelBuilder); Configure(modelBuilder); }")]
        [InlineData("{ Configure(modelBuilder); }")]
        [InlineData("=> Configure(modelBuilder);")]
        public async Task BaseOnModelCreatingNotLast_ReportsDS0056(string body)
        {
            var ids = await Analyze("""
                public class JobsContext : DbContext
                {
                    protected override void OnModelCreating(ModelBuilder modelBuilder)
                """ + body + """

                    private static void Configure(ModelBuilder modelBuilder) { }
                }
                """);

            Assert.Equal(new[] { "NR0056:OnModelCreating" }, ids);
        }

        [Fact]
        public async Task ExpressionBodiedBaseOnModelCreating_ReportsNothing()
        {
            var ids = await Analyze("""
                public class JobsContext : DbContext
                {
                    protected override void OnModelCreating(ModelBuilder modelBuilder) => base.OnModelCreating(modelBuilder);
                }
                """);

            Assert.Empty(ids);
        }
    }
}
