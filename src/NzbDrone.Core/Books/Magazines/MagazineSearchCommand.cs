using NzbDrone.Core.Messaging.Commands;

namespace NzbDrone.Core.Books.Magazines
{
    // Looks on the indexers for new issues of every monitored magazine
    public class MagazineSearchCommand : Command
    {
        public override bool SendUpdatesToClient => true;
    }
}
