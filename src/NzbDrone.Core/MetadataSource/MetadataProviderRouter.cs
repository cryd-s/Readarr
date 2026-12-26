using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Common.Http;
using NzbDrone.Core.Books;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.MetadataSource.BookInfo;
using NzbDrone.Core.MetadataSource.Goodreads;

namespace NzbDrone.Core.MetadataSource
{
    // Single entry point for metadata. Anything that already has an id goes back to the provider
    // that issued the id, so a library can hold items from several providers. Searches for new
    // items go to the provider chosen in the settings.
    public class MetadataProviderRouter : IProvideAuthorInfo, IProvideBookInfo, ISearchForNewBook, ISearchForNewAuthor, ISearchForNewEntity
    {
        private readonly Dictionary<MetadataProviderType, IMetadataProvider> _providers;
        private readonly IConfigService _configService;
        private readonly Logger _logger;

        public MetadataProviderRouter(IEnumerable<IMetadataProvider> providers, IConfigService configService, Logger logger)
        {
            _providers = providers.ToDictionary(x => x.Type);
            _configService = configService;
            _logger = logger;
        }

        public Author GetAuthorInfo(string readarrId, bool useCache = true)
        {
            return ForId(readarrId).GetAuthorInfo(readarrId, useCache);
        }

        public Author GetAuthorSummary(string readarrId)
        {
            return ForId(readarrId).GetAuthorSummary(readarrId);
        }

        public HashSet<string> GetChangedAuthors(DateTime startTime)
        {
            // Only the Goodreads server can report changes, and its answer says nothing about authors
            // from other providers. Null makes the caller fall back to refreshing by age.
            return null;
        }

        public Tuple<string, Book, List<AuthorMetadata>> GetBookInfo(string id)
        {
            return ForId(id).GetBookInfo(id);
        }

        public List<Book> SearchForNewBook(string title, string author, bool getAllEditions = true)
        {
            return Search(title, x => x.SearchForNewBook(title, author, getAllEditions));
        }

        public List<Book> SearchByIsbn(string isbn)
        {
            return Search(isbn, x => x.SearchByIsbn(isbn));
        }

        public List<Book> SearchByAsin(string asin)
        {
            return Search(asin, x => x.SearchByAsin(asin));
        }

        public List<Book> SearchByGoodreadsBookId(int goodreadsId, bool getAllEditions)
        {
            return Search(goodreadsId.ToString(), x => x.SearchForNewBook($"edition:{goodreadsId}", null, getAllEditions), _providers[MetadataProviderType.Goodreads]);
        }

        public List<Author> SearchForNewAuthor(string title)
        {
            return Search(title, x => x.SearchForNewAuthor(title));
        }

        public List<object> SearchForNewEntity(string title)
        {
            var books = SearchForNewBook(title, null, false);

            var result = new List<object>();

            foreach (var book in books)
            {
                var author = book.Author.Value;

                if (!result.Contains(author))
                {
                    result.Add(author);
                }

                result.Add(book);
            }

            return result;
        }

        private IMetadataProvider ForId(string foreignId)
        {
            return _providers[ForeignIds.GetProvider(foreignId)];
        }

        private IMetadataProvider ForSearch(string query)
        {
            // "work:OL453735W" names its provider, anything else uses the configured one
            var parsed = MetadataSearchQuery.Parse(query);

            if (parsed.IsIdLookup && parsed.Prefix != "isbn" && parsed.Prefix != "asin")
            {
                var provider = ForeignIds.GetProvider(parsed.Term);

                if (provider != MetadataProviderType.Goodreads)
                {
                    return _providers[provider];
                }
            }

            return _providers[_configService.MetadataProvider];
        }

        private List<T> Search<T>(string query, Func<IMetadataProvider, List<T>> search, IMetadataProvider provider = null)
        {
            provider ??= ForSearch(query);

            try
            {
                return search(provider) ?? new List<T>();
            }
            catch (HttpException ex)
            {
                _logger.Warn(ex, ex.Message);
                throw new GoodreadsException("Search for '{0}' failed. Unable to communicate with {1}.", ex, query, provider.Type);
            }
            catch (Exception ex) when (ex is not BookInfoException && ex is not GoodreadsException && ex is not AuthorNotFoundException && ex is not BookNotFoundException)
            {
                _logger.Warn(ex, ex.Message);
                throw new GoodreadsException("Search for '{0}' failed. Invalid response received from {1}.", ex, query, provider.Type);
            }
        }
    }
}
