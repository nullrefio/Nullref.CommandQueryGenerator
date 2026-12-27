using System.Linq;
using System.Threading.Tasks;
using Xunit;
using static Nullref.Analyzers.DesignRules.Tests.AnalyzerTestHelper;

namespace Nullref.Analyzers.DesignRules.Tests
{
    public class HostingDesignAnalyzerTests
    {
        private const string Usings = """
            using System;
            using System.Collections.Generic;
            using Microsoft.EntityFrameworkCore;
            using Nullref.Common.DependencyInjection;
            using Nullref.EFCore.Extensions;
            using Nullref.Infrastructure;

            public class TenantDataContext : TenantContextBase<Guid> { }
            public class AdminDataContext : DbContext { }

            public interface ITenantDatabaseService
            {
                TenantDataContext GetContext(Guid tenantId);
                AdminDataContext GetAdminContext();
            }

            """;

        private static Task<string[]> Analyze(string source) =>
            GetIdsWithTextAsync(new HostingDesignAnalyzer(), Usings + source);

        [Fact]
        public async Task CompliantInstallersAndJobs_ReportNothing()
        {
            var ids = await Analyze("""
                public class DatabaseInstaller : IServiceInstaller
                {
                    public DatabaseInstaller() { }
                }

                public class CacheInstaller : ServiceInstallerBase { }

                public abstract class SharedInstaller : ServiceInstallerBase
                {
                    protected SharedInstaller(string name) { }
                }

                public class PruneOldDataJob : RecurringJobBase
                {
                    private readonly ITenantDatabaseService _databases;

                    public PruneOldDataJob(ITenantDatabaseService databases)
                    {
                        _databases = databases;
                    }

                    public void Process()
                    {
                        var admin = _databases.GetAdminContext();
                    }
                }

                public class PruneOldDataTask
                {
                    private readonly TenantDataContext _context;

                    public PruneOldDataTask(ITenantDatabaseService databases, Guid tenantId)
                    {
                        _context = databases.GetContext(tenantId);
                    }
                }
                """);

            Assert.Empty(ids);
        }

        [Fact]
        public async Task InstallerWithConstructorParameters_ReportsDS0099()
        {
            var ids = await Analyze("""
                public class DatabaseInstaller : IServiceInstaller
                {
                    public DatabaseInstaller() { }

                    public DatabaseInstaller(string connectionString) { }
                }

                public class CacheInstaller : ServiceInstallerBase
                {
                    public CacheInstaller(ITenantDatabaseService databases) { }
                }

                public class NotAnInstaller
                {
                    public NotAnInstaller(string name) { }
                }
                """);

            Assert.Equal(new[] { "NR0099:DatabaseInstaller", "NR0099:CacheInstaller" }, ids);
        }

        [Fact]
        public async Task InstallerWithPrimaryConstructor_ReportsDS0099()
        {
            var ids = await Analyze("""
                public class DatabaseInstaller(string connectionString) : IServiceInstaller
                {
                    public string ConnectionString => connectionString;
                }
                """);

            Assert.Equal(new[] { "NR0099" }, ids.Select(id => id.Split(':')[0]).ToArray());
        }

        [Fact]
        public async Task RecurringJobUsingTenantContext_ReportsDS0102()
        {
            var ids = await Analyze("""
                public abstract class PlatformRecurringJobBase : RecurringJobBase { }

                public class PruneOldDataJob : PlatformRecurringJobBase
                {
                    private readonly TenantDataContext _context;
                    private readonly ITenantDatabaseService _databases;

                    public PruneOldDataJob(TenantDataContext context, ITenantDatabaseService databases)
                    {
                        _context = context;
                        _databases = databases;
                    }

                    public List<TenantDataContext> Contexts { get; } = new();

                    public void Process(Guid tenantId)
                    {
                        var context = _databases.GetContext(tenantId);
                        var created = new TenantDataContext();
                    }
                }
                """);

            Assert.Equal(new[]
            {
                "NR0102:_context",
                "NR0102:context",
                "NR0102:Contexts",
                "NR0102:new()",
                "NR0102:_databases.GetContext(tenantId)",
                "NR0102:new TenantDataContext()",
            }, ids);
        }
    }
}
