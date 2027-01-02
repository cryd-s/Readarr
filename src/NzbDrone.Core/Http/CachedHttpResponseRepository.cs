using System.Linq;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.Http
{
    public interface ICachedHttpResponseRepository : IBasicRepository<CachedHttpResponse>
    {
        CachedHttpResponse FindByUrl(string url);
    }

    public class CachedHttpResponseRepository : BasicRepository<CachedHttpResponse>, ICachedHttpResponseRepository
    {
        public CachedHttpResponseRepository(ICacheDatabase database,
                                            IEventAggregator eventAggregator)
            : base(database, eventAggregator)
        {
        }

        public CachedHttpResponse FindByUrl(string url)
        {
            // Two requests for the same address at the same time can both store their answer.
            // The newest one counts and the others are removed, instead of failing on them for good.
            var responses = Query(x => x.Url == url).OrderByDescending(x => x.LastRefresh).ToList();

            if (responses.Count > 1)
            {
                DeleteMany(responses.Skip(1).ToList());
            }

            return responses.FirstOrDefault();
        }
    }
}
