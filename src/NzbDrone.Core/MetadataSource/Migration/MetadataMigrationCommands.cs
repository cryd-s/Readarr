using System.Collections.Generic;
using NzbDrone.Core.Messaging.Commands;

namespace NzbDrone.Core.MetadataSource.Migration
{
    // Works out which author and books of the configured metadata source each Goodreads author corresponds to.
    // Changes nothing.
    public class PreviewMetadataMigrationCommand : Command
    {
        public override bool SendUpdatesToClient => true;
        public override bool UpdateScheduledTask => false;
    }

    // Moves the chosen authors to the ids found by the preview
    public class ApplyMetadataMigrationCommand : Command
    {
        public ApplyMetadataMigrationCommand()
        {
            AuthorIds = new List<int>();
        }

        public List<int> AuthorIds { get; set; }

        public override bool SendUpdatesToClient => true;
        public override bool UpdateScheduledTask => false;
    }
}
