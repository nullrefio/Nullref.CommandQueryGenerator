using System.Threading.Tasks;
using Xunit;
using static Nullref.Analyzers.DesignRules.Tests.AnalyzerTestHelper;

namespace Nullref.Analyzers.DesignRules.Tests
{
    public class ControllerDesignAnalyzerTests
    {
        private const string Usings = """
            using System;
            using System.Collections.Generic;
            using System.ComponentModel.DataAnnotations;
            using System.Threading.Tasks;
            using MediatR;
            using Microsoft.AspNetCore.Http;
            using Microsoft.AspNetCore.Mvc;
            using Microsoft.Extensions.Logging;
            using Nullref.Common.ModelBases.Models;

            public abstract class AppControllerBase : ControllerBase
            {
                protected readonly IMediator _mediator;

                protected AppControllerBase(ILoggerFactory loggerFactory, IMediator mediator)
                {
                    _mediator = mediator;
                }
            }

            public class JobModel : IModel { public Guid Id { get; set; } }
            public class JobCreateModel : IModel { public string? Title { get; set; } }
            public class JobListQueryModel : PagingCriteriaModel, IModel { public string? Status { get; set; } }
            public class JobStatusQueryModel : PagingCriteriaModel, IModel { public Guid JobId { get; set; } }
            public class NotAModel { }
            public interface IJobService { }

            public class GetJobQuery : IRequest<JobModel> { public GetJobQuery(Guid id) { } }
            public class DeleteJobCommand : IRequest { public DeleteJobCommand(Guid id) { } }

            """;

        private static Task<string[]> Analyze(string source) =>
            GetIdsWithTextAsync(new ControllerDesignAnalyzer(), Usings + source);

        private static string Controller(string members) => """
            [Route("api/v{version:apiVersion}/job")]
            public class JobController : AppControllerBase
            {
                public JobController(ILoggerFactory loggerFactory, IMediator mediator) : base(loggerFactory, mediator) { }

            """ + members + """

            }
            """;

        [Fact]
        public async Task CompliantController_ReportsNothing()
        {
            var ids = await Analyze("""
                [Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
                public class JobController : AppControllerBase
                {
                    public JobController(ILoggerFactory loggerFactory, IMediator mediator) : base(loggerFactory, mediator) { }

                    internal const string ControllerMainPath = "job";
                    internal const string StatusEventPath = "status-event";

                    [HttpGet]
                    public Task<ActionResult<List<JobModel>>> Get([FromQuery, Required] JobListQueryModel model) => throw new NotImplementedException();

                    [HttpGet($"{{{nameof(jobId)}:guid}}")]
                    public async Task<ActionResult<JobModel>> GetJob([FromRoute, Required] Guid jobId) => await _mediator.Send(new GetJobQuery(jobId));

                    [HttpGet($"{{{nameof(jobId)}:guid}}/{StatusEventPath}")]
                    public Task<ActionResult<JobModel>> GetStatus([FromRoute, Required] Guid jobId, [FromQuery, Required] JobListQueryModel model) => throw new NotImplementedException();

                    [HttpGet("export.csv")]
                    public Task<FileStreamResult> GetFile([FromQuery, Required] JobListQueryModel model) => throw new NotImplementedException();

                    [HttpPost]
                    public Task<ActionResult<JobModel>> Create([FromBody, Required] JobCreateModel model) => throw new NotImplementedException();

                    [HttpPost("bulk")]
                    public Task<ActionResult> CreateNoReturn([FromBody, Required] List<JobCreateModel> models, [FromQuery, Required] List<Guid> ids) => throw new NotImplementedException();

                    [HttpPost("queue")]
                    public Task<ActionResult<JobModel>> QueueImport([FromQuery, Required] string source, [FromServices] IJobService service) => throw new NotImplementedException();

                    [HttpPost("upload")]
                    [Consumes("multipart/form-data")]
                    public Task<ActionResult<JobModel>> Upload([Required] IFormFile file) => throw new NotImplementedException();

                    [HttpPut($"{{{nameof(jobId)}:guid}}")]
                    public Task<ActionResult<JobModel>> Update([FromRoute, Required] Guid jobId, [FromBody, Required] JobCreateModel model) => throw new NotImplementedException();

                    [HttpPut("execute")]
                    public Task<ActionResult<JobModel>> ExecuteRecalculation() => throw new NotImplementedException();

                    [HttpDelete($"{{{nameof(jobId)}:guid}}")]
                    public async Task<ActionResult> Delete([FromRoute, Required] Guid jobId)
                    {
                        await _mediator.Send(new DeleteJobCommand(jobId));
                        return new ActionResult();
                    }

                    public string HelperWithoutVerb(NotAModel model) => string.Empty;
                }
                """);

            Assert.Empty(ids);
        }

        [Fact]
        public async Task ControllerNotDerivingFromAppControllerBase_ReportsDS0088()
        {
            var ids = await Analyze("""
                public class JobController : ControllerBase { }

                public abstract class SharedControllerBase : ControllerBase { }

                [NonController]
                public class NotAController : ControllerBase { }

                public class PlainClass { }

                public class StatusController : AppControllerBase
                {
                    public StatusController(ILoggerFactory loggerFactory, IMediator mediator) : base(loggerFactory, mediator) { }
                }
                """);

            Assert.Equal(new[] { "NR0088:JobController" }, ids);
        }

        [Fact]
        public async Task ActionNameNotMatchingVerb_ReportsDS0090()
        {
            var ids = await Analyze(Controller("""
                    [HttpGet]
                    public Task<ActionResult<JobModel>> Fetch() => throw new NotImplementedException();

                    [HttpGet("a")]
                    public Task<ActionResult<JobModel>> Getaway() => throw new NotImplementedException();

                    [HttpPost]
                    public Task<ActionResult<JobModel>> Update() => throw new NotImplementedException();

                    [HttpPut]
                    public Task<ActionResult<JobModel>> Create() => throw new NotImplementedException();

                    [HttpPatch]
                    public Task<ActionResult<JobModel>> UpdateStatus() => throw new NotImplementedException();

                    [HttpDelete]
                    public Task<ActionResult<JobModel>> Remove() => throw new NotImplementedException();

                    [HttpPost("execute")]
                    public Task<ActionResult<JobModel>> Execute() => throw new NotImplementedException();
                """));

            Assert.Equal(new[] { "NR0090:Fetch", "NR0090:Getaway", "NR0090:Update", "NR0090:Create", "NR0090:Remove" }, ids);
        }

        [Fact]
        public async Task ActionWithWrongReturnType_ReportsDS0091()
        {
            var ids = await Analyze(Controller("""
                    [HttpGet("a")]
                    public Task<ActionResult> Get() => throw new NotImplementedException();

                    [HttpGet("b")]
                    public Task<JobModel> GetModel() => throw new NotImplementedException();

                    [HttpGet("c")]
                    public ActionResult<JobModel> GetSync() => throw new NotImplementedException();

                    [HttpDelete]
                    public Task<ActionResult<JobModel>> Delete() => throw new NotImplementedException();

                    [HttpPost]
                    public Task<ActionResult<JobModel>> CreateNoReturn() => throw new NotImplementedException();

                    [HttpGet("d")]
                    public Task<ActionResult> GetNoReturn() => throw new NotImplementedException();

                    [HttpGet("e")]
                    public Task<ActionResult<FileStreamResult>> GetFile() => throw new NotImplementedException();
                """));

            Assert.Equal(new[] { "NR0091:Get", "NR0091:GetModel", "NR0091:GetSync", "NR0091:Delete", "NR0091:CreateNoReturn" }, ids);
        }

        [Fact]
        public async Task ControllerInjectingServices_ReportsDS0092()
        {
            var ids = await Analyze("""
                [Route("api/v{version:apiVersion}/job")]
                public class JobController : AppControllerBase
                {
                    public JobController(ILoggerFactory loggerFactory, IMediator mediator, IJobService jobService, NotAModel context)
                        : base(loggerFactory, mediator) { }
                }
                """);

            Assert.Equal(new[] { "NR0092:jobService", "NR0092:context" }, ids);
        }

        [Fact]
        public async Task ActionWithNonModelParameter_ReportsDS0094()
        {
            var ids = await Analyze(Controller("""
                    [HttpPost]
                    public Task<ActionResult<JobModel>> Create([FromBody, Required] NotAModel model, [FromQuery, Required] List<NotAModel> items) => throw new NotImplementedException();

                    [HttpGet("a")]
                    public Task<ActionResult<JobModel>> Get([FromBody, Required] JobListQueryModel model) => throw new NotImplementedException();

                    [HttpGet("b")]
                    public Task<ActionResult<JobModel>> GetOther([FromQuery, Required] JobListQueryModel model, [FromQuery, Required] string name, [FromQuery, Required] Guid? id, [FromQuery, Required] List<Guid> ids, [FromServices] NotAModel service) => throw new NotImplementedException();
                """));

            Assert.Equal(new[] { "NR0094:model", "NR0094:items", "NR0094:model" }, ids);
        }

        [Fact]
        public async Task SearchCriteriaWithoutFromQueryOnGet_ReportsDS0094()
        {
            var ids = await Analyze(Controller("""
                    [HttpGet]
                    public Task<ActionResult<JobModel>> Get([Required] JobListQueryModel model) => throw new NotImplementedException();
                """));

            Assert.Equal(new[] { "NR0094:model" }, ids);
        }

        [Theory]
        [InlineData("HttpPost", "Create")]
        [InlineData("HttpPut", "Update")]
        [InlineData("HttpPatch", "Update")]
        [InlineData("HttpDelete", "Delete")]
        public async Task SearchCriteriaWithoutFromQueryOnNonGet_IsAllowed(string verb, string name)
        {
            var ids = await Analyze(Controller($$"""
                    [{{verb}}]
                    public Task<ActionResult<JobModel>> {{name}}([FromBody, Required] JobListQueryModel model) => throw new NotImplementedException();
                """));

            Assert.DoesNotContain(ids, id => id.StartsWith("NR0094"));
        }

        [Fact]
        public async Task RouteNotLowercaseKebab_ReportsDS0095()
        {
            var ids = await Analyze("""
                [Route("api/Jobs")]
                public class JobController : AppControllerBase
                {
                    public JobController(ILoggerFactory loggerFactory, IMediator mediator) : base(loggerFactory, mediator) { }

                    internal const string StatusPath = "statusEvent";
                    internal const string HistoryPath = "history";
                    internal const string Title = "Not A Route";

                    [HttpGet("Status_Event")]
                    public Task<ActionResult<JobModel>> Get() => throw new NotImplementedException();

                    [HttpGet(StatusPath)]
                    public Task<ActionResult<JobModel>> GetStatus() => throw new NotImplementedException();

                    [HttpGet($"{{id:guid}}/{HistoryPath}/{{version:apiVersion}}/[action]")]
                    public Task<ActionResult<JobModel>> GetHistory() => throw new NotImplementedException();
                }

                [Route("Not/A/Controller")]
                public class NotAController : Attribute { }
                """);

            Assert.Equal(new[] { "NR0095:\"api/Jobs\"", "NR0095:StatusPath", "NR0095:\"Status_Event\"" }, ids);
        }

        [Fact]
        public async Task QueryModelRedeclaringRouteParameter_ReportsDS0096()
        {
            var ids = await Analyze(Controller("""
                    [HttpGet("{jobId:guid}/status")]
                    public Task<ActionResult<JobModel>> GetStatus([FromRoute, Required] Guid jobId, [FromQuery, Required] JobStatusQueryModel query) => throw new NotImplementedException();

                    [HttpGet("{id:guid}/named")]
                    public Task<ActionResult<JobModel>> GetNamed([FromRoute(Name = "jobId"), Required] Guid id, [FromQuery, Required] JobStatusQueryModel named) => throw new NotImplementedException();

                    [HttpGet("{id:guid}/other")]
                    public Task<ActionResult<JobModel>> GetOther([FromRoute, Required] Guid id, [FromQuery, Required] JobStatusQueryModel fine) => throw new NotImplementedException();

                    [HttpGet("{pageNumber:int}/paged")]
                    public Task<ActionResult<JobModel>> GetPaged([FromRoute, Required] int pageNumber, [FromQuery, Required] JobListQueryModel inherited) => throw new NotImplementedException();
                """));

            Assert.Equal(new[] { "NR0096:query", "NR0096:named", "NR0096:inherited" }, ids);
        }

        [Fact]
        public async Task FormDataActionWithoutMultipartConsumes_ReportsDS0098()
        {
            var ids = await Analyze(Controller("""
                    [HttpPost("a")]
                    public Task<ActionResult<JobModel>> Upload([Required] IFormFile file) => throw new NotImplementedException();

                    [HttpPost("b")]
                    public Task<ActionResult<JobModel>> CreateFromForm([FromForm, Required] JobCreateModel model) => throw new NotImplementedException();

                    [HttpPost("c")]
                    public Task<ActionResult<JobModel>> UploadMany([Required] List<IFormFile> files) => throw new NotImplementedException();

                    [HttpPost("d")]
                    [Consumes("application/json")]
                    public Task<ActionResult<JobModel>> UploadJson([Required] IFormFileCollection files) => throw new NotImplementedException();

                    [HttpPost("e")]
                    [Consumes("application/json", "Multipart/Form-Data")]
                    public Task<ActionResult<JobModel>> UploadEither([Required] IFormFile file) => throw new NotImplementedException();

                    [HttpPost("f")]
                    [Consumes("multipart/form-data")]
                    public Task<ActionResult<JobModel>> UploadMultipart([Required] IFormFile file) => throw new NotImplementedException();
                """));

            Assert.Equal(new[] { "NR0098:Upload", "NR0098:CreateFromForm", "NR0098:UploadMany", "NR0098:UploadJson" }, ids);
        }
    }
}
