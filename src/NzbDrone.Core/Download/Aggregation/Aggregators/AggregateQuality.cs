using System.Linq;
using NLog;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.Download.Aggregation.Aggregators
{
    public class AggregateQuality : IAggregateRemoteBook
    {
        private readonly Logger _logger;

        public AggregateQuality(Logger logger)
        {
            _logger = logger;
        }

        public RemoteBook Aggregate(RemoteBook remoteBook)
        {
            var profile = remoteBook.Author?.QualityProfile?.Value;
            var parsedQuality = remoteBook.ParsedBookInfo?.Quality;
            var title = remoteBook.Release?.Title ?? remoteBook.ParsedBookInfo?.ReleaseTitle;

            if (profile == null || parsedQuality == null)
            {
                return remoteBook;
            }

            // A multi-format pack contains every listed format, so judge it by the best one the profile wants
            // instead of whichever format happens to be named first in the title.
            var qualities = QualityParser.ParseEbookQualities(title);

            if (qualities.Count < 2)
            {
                return remoteBook;
            }

            var best = qualities
                .Select(q => new { Quality = q, Index = profile.GetIndex(q) })
                .Where(x => profile.Items[x.Index.Index].Allowed)
                .OrderByDescending(x => x.Index.Index)
                .FirstOrDefault();

            if (best != null && best.Quality != parsedQuality.Quality)
            {
                _logger.Debug("Release lists multiple formats ({0}), using {1} instead of {2}", string.Join(", ", qualities), best.Quality, parsedQuality.Quality);
                parsedQuality.Quality = best.Quality;
            }

            return remoteBook;
        }
    }
}
