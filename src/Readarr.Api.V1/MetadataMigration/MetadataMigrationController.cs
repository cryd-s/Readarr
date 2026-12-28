using System.Collections.Generic;
using Microsoft.AspNetCore.Mvc;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.MetadataSource.Migration;
using Readarr.Http;

namespace Readarr.Api.V1.MetadataMigration
{
    public class ApplyMetadataMigrationResource
    {
        public List<int> AuthorIds { get; set; }
    }

    [V1ApiController("metadatamigration")]
    public class MetadataMigrationController : Controller
    {
        private readonly IMetadataMigrationService _migrationService;
        private readonly IManageCommandQueue _commandQueueManager;

        public MetadataMigrationController(IMetadataMigrationService migrationService, IManageCommandQueue commandQueueManager)
        {
            _migrationService = migrationService;
            _commandQueueManager = commandQueueManager;
        }

        [HttpGet]
        [Produces("application/json")]
        public MetadataMigrationState GetState()
        {
            return _migrationService.GetState();
        }

        [HttpPost("preview")]
        [Produces("application/json")]
        public object Preview()
        {
            _commandQueueManager.Push(new PreviewMetadataMigrationCommand(), CommandPriority.Normal, CommandTrigger.Manual);

            return new { };
        }

        [HttpPost("apply")]
        [Consumes("application/json")]
        [Produces("application/json")]
        public object Apply([FromBody] ApplyMetadataMigrationResource resource)
        {
            _commandQueueManager.Push(new ApplyMetadataMigrationCommand { AuthorIds = resource?.AuthorIds ?? new List<int>() }, CommandPriority.Normal, CommandTrigger.Manual);

            return new { };
        }
    }
}
