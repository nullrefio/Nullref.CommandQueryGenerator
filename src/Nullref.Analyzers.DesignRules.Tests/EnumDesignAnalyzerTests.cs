using System.Threading.Tasks;
using Xunit;
using static Nullref.Analyzers.DesignRules.Tests.AnalyzerTestHelper;

namespace Nullref.Analyzers.DesignRules.Tests
{
    public class EnumDesignAnalyzerTests
    {
        private static Task<string[]> Analyze(string source) =>
            GetIdsWithTextAsync(new EnumDesignAnalyzer(), source);

        [Fact]
        public async Task CompliantEnum_ReportsNothing()
        {
            var ids = await Analyze("""
                public enum JobStatusConstants
                {
                    Draft = 1,
                    Open = 2,
                    Closed = 10,
                }

                public enum ExplicitIntConstants : int
                {
                    None = 0,
                }
                """);

            Assert.Empty(ids);
        }

        [Fact]
        public async Task MemberWithoutValue_ReportsDS0044()
        {
            var ids = await Analyze("""
                public enum JobStatusConstants
                {
                    Draft = 1,
                    Open,
                }
                """);

            Assert.Equal(new[] { "NR0044:Open" }, ids);
        }

        [Theory]
        [InlineData("byte")]
        [InlineData("long")]
        [InlineData("short")]
        public async Task NonIntUnderlyingType_ReportsDS0045(string underlyingType)
        {
            var ids = await Analyze("public enum JobStatusConstants : " + underlyingType + " { Draft = 1 }");

            Assert.Equal(new[] { "NR0045:JobStatusConstants" }, ids);
        }

        [Fact]
        public async Task ReusedValue_ReportsDS0046OnLaterMembers()
        {
            var ids = await Analyze("""
                public enum JobStatusConstants
                {
                    Draft = 1,
                    Open = 1,
                    Pending = Draft,
                    Closed = 2,
                }
                """);

            Assert.Equal(new[] { "NR0046:Open", "NR0046:Pending" }, ids);
        }
    }
}
