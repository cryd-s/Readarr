using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Threading;
using NLog;
using NzbDrone.Common.Cache;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;
using NzbDrone.Core.Books;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Http;
using NzbDrone.Core.MetadataSource.BookInfo;

namespace NzbDrone.Core.MetadataSource.OpenLibrary
{
    public class OpenLibraryProxy : IMetadataProvider
    {
        private const string SearchFields = "key,title,author_key,author_name,first_publish_year,ratings_average,ratings_count,edition_count," +
                                            "editions,editions.key,editions.title,editions.language,editions.isbn,editions.publisher,editions.publish_date,editions.cover_i";

        private const string StatsFields = "key,first_publish_year,ratings_average,ratings_count,edition_count";

        private const int PageSize = 1000;
        private const int SearchPageSize = 100;
        private const int MaxPages = 20;

        // Open Library asks identified clients to stay under three requests a second
        private static readonly TimeSpan RateLimit = TimeSpan.FromMilliseconds(400);
        private static readonly TimeSpan RecentSearchLifetime = TimeSpan.FromMinutes(10);

        private static readonly TimeSpan ShortCache = TimeSpan.FromMinutes(30);
        private static readonly TimeSpan EditionCache = TimeSpan.FromDays(3);
        private static readonly TimeSpan SeriesCache = TimeSpan.FromDays(30);

        private readonly IHttpClient _httpClient;
        private readonly ICachedHttpResponseService _cachedHttpClient;
        private readonly ICached<string> _recentSearches;
        private readonly IPreferredMetadataLanguage _preferredLanguage;
        private readonly IMetadataDbLinker _dbLinker;
        private readonly Logger _logger;

        public OpenLibraryProxy(IHttpClient httpClient,
                                ICachedHttpResponseService cachedHttpClient,
                                ICacheManager cacheManager,
                                IPreferredMetadataLanguage preferredLanguage,
                                IMetadataDbLinker dbLinker,
                                Logger logger)
        {
            _httpClient = httpClient;
            _cachedHttpClient = cachedHttpClient;
            _recentSearches = cacheManager.GetCache<string>(GetType(), "recentSearches");
            _preferredLanguage = preferredLanguage;
            _dbLinker = dbLinker;
            _logger = logger;
        }

        public MetadataProviderType Type => MetadataProviderType.OpenLibrary;

        public HashSet<string> GetChangedAuthors(DateTime startTime)
        {
            return null;
        }

        public Author GetAuthorInfo(string foreignAuthorId, bool useCache = true)
        {
            _logger.Debug("Getting author details from Open Library for {0}", foreignAuthorId);

            // Built fresh on every call because callers change the returned author.
            // Repeated calls are cheap: the responses behind it are cached.
            return FetchAuthorWithBooks(foreignAuthorId, useCache);
        }

        public Author GetAuthorSummary(string foreignAuthorId)
        {
            var metadata = OpenLibraryMapper.MapAuthor(FetchAuthor(foreignAuthorId, false));

            return new Author
            {
                Metadata = metadata,
                CleanName = Parser.Parser.CleanAuthorName(metadata.Name),
                Books = new List<Book>(),
                Series = new List<Series>()
            };
        }

        public Tuple<string, Book, List<AuthorMetadata>> GetBookInfo(string foreignBookId)
        {
            _logger.Debug("Getting book details from Open Library for {0}", foreignBookId);

            var work = FetchWork(foreignBookId);
            var workId = OpenLibraryMapper.ToId(work.Key);

            var authorIds = work.Authors?
                .Select(x => OpenLibraryMapper.ToId(x?.Author?.Key))
                .Where(x => x != null)
                .Distinct()
                .ToList() ?? new List<string>();

            if (!authorIds.Any())
            {
                throw new BookInfoException($"Open Library lists no author for {workId}");
            }

            var stats = Search($"key:/works/{workId}", StatsFields, 1, 1, true).Docs.FirstOrDefault();
            var book = OpenLibraryMapper.MapWork(work, stats, FetchEditions(workId));

            if (!book.Editions.Value.Any())
            {
                throw new BookNotFoundException(foreignBookId);
            }

            var authors = authorIds.Select(x => OpenLibraryMapper.MapAuthor(FetchAuthor(x, true))).ToList();

            MapSeries(new List<Tuple<Book, OpenLibraryWorkResource>> { Tuple.Create(book, work) });

            return Tuple.Create(authors[0].ForeignAuthorId, book, authors);
        }

        public List<Book> SearchForNewBook(string title, string author, bool getAllEditions = true)
        {
            var query = MetadataSearchQuery.Parse(title);

            if (!query.IsValid || query.Term.IsNullOrWhiteSpace())
            {
                return new List<Book>();
            }

            string q;

            // Open Library shows the edition in this language for each work it finds. Lookups by
            // ISBN, ASIN or edition id name one exact edition and must not be steered away from it.
            var language = query.Prefix == "isbn" || query.Prefix == "asin" || query.Prefix == "edition" ? null : _preferredLanguage.TwoLetterCode;
            var language3 = language == null ? null : _preferredLanguage.ThreeLetterCode;

            switch (query.Prefix)
            {
                case "author":
                    q = $"author_key:{query.Term}";
                    break;
                case "work":
                    q = $"key:/works/{query.Term}";
                    break;
                case "edition":
                    q = $"edition_key:{query.Term}";
                    break;
                case "isbn":
                    q = $"isbn:{query.Term.Replace("-", string.Empty)}";
                    break;
                case "asin":
                    q = $"id_amazon:{query.Term}";
                    break;
                default:
                    q = author.IsNotNullOrWhiteSpace() ? $"{query.Term} {author}" : query.Term;
                    break;
            }

            var books = new List<Book>();

            // A search someone is waiting for is kept for a while, because the search box asks again
            // for the same words. A library scan asks for thousands of different titles once, and
            // keeping those would only fill the cache.
            foreach (var doc in Search(q, SearchFields, 1, 20, MetadataRequestContext.IsInteractive, language).Docs)
            {
                var book = OpenLibraryMapper.MapSearchDoc(doc, language3);

                if (book == null)
                {
                    continue;
                }

                _dbLinker.Link(book, OpenLibraryMapper.MapAuthor(OpenLibraryMapper.ToId(doc.AuthorKey[0]), doc.AuthorName?.FirstOrDefault()));
                books.Add(book);
            }

            return books;
        }

        public List<Book> SearchByIsbn(string isbn)
        {
            return SearchForNewBook($"isbn:{isbn}", null);
        }

        public List<Book> SearchByAsin(string asin)
        {
            return SearchForNewBook($"asin:{asin}", null);
        }

        public List<Author> SearchForNewAuthor(string title)
        {
            if (title.IsNullOrWhiteSpace())
            {
                return new List<Author>();
            }

            var request = BuildRequest("search/authors.json");
            request.Url = request.Url.AddQueryParam("q", title.Trim()).AddQueryParam("limit", 20);

            var result = Get<OpenLibrarySearchResource<OpenLibraryAuthorSearchDoc>>(request, null);

            return (result?.Docs ?? new List<OpenLibraryAuthorSearchDoc>())
                .Where(x => x.Key != null && x.Name.IsNotNullOrWhiteSpace())
                .Select(x =>
                {
                    var metadata = OpenLibraryMapper.MapAuthor(x);

                    return new Author { Metadata = metadata, CleanName = Parser.Parser.CleanAuthorName(metadata.Name) };
                })
                .ToList();
        }

        private Author FetchAuthorWithBooks(string foreignAuthorId, bool useCache)
        {
            var metadata = OpenLibraryMapper.MapAuthor(FetchAuthor(foreignAuthorId, useCache));
            var authorId = metadata.ForeignAuthorId;

            var works = FetchAuthorWorks(authorId, useCache)
                .Where(x => x?.Key != null && x.Title.IsNotNullOrWhiteSpace())
                .Where(x => OpenLibraryMapper.GetPrimaryAuthorId(x) == authorId)
                .DistinctBy(x => x.Key)
                .ToList();

            var stats = FetchAuthorStats(authorId, useCache);

            _logger.Debug("Open Library lists {0} works for {1}, getting their editions", works.Count, metadata.Name);

            var mapped = new List<Tuple<Book, OpenLibraryWorkResource>>();

            foreach (var work in works)
            {
                var workId = OpenLibraryMapper.ToId(work.Key);
                stats.TryGetValue(workId, out var workStats);

                // A work nobody has catalogued an edition of cannot be matched to a file or a release
                if (workStats?.EditionCount == 0)
                {
                    continue;
                }

                var book = OpenLibraryMapper.MapWork(work, workStats, FetchEditions(workId));

                if (book.Editions.Value.Any())
                {
                    book.AuthorMetadata = metadata;
                    mapped.Add(Tuple.Create(book, work));
                }
            }

            return new Author
            {
                Metadata = metadata,
                CleanName = Parser.Parser.CleanAuthorName(metadata.Name),
                Books = mapped.Select(x => x.Item1).ToList(),
                Series = MapSeries(mapped)
            };
        }

        private OpenLibraryAuthorResource FetchAuthor(string foreignAuthorId, bool useCache)
        {
            var id = foreignAuthorId;

            // Merged authors point at the record they were merged into
            for (var i = 0; i < 5; i++)
            {
                var author = Get<OpenLibraryAuthorResource>(BuildRequest($"authors/{id}.json"), ShortCache, useCache);

                if (author == null)
                {
                    throw new AuthorNotFoundException(foreignAuthorId);
                }

                if (author.Type?.Key == "/type/redirect" && author.Location.IsNotNullOrWhiteSpace())
                {
                    id = OpenLibraryMapper.ToId(author.Location);
                    continue;
                }

                if (author.Type?.Key == "/type/delete" || author.Name.IsNullOrWhiteSpace())
                {
                    throw new AuthorNotFoundException(foreignAuthorId);
                }

                author.Key ??= $"/authors/{id}";

                return author;
            }

            throw new AuthorNotFoundException(foreignAuthorId);
        }

        private OpenLibraryWorkResource FetchWork(string foreignBookId)
        {
            var id = foreignBookId;

            for (var i = 0; i < 5; i++)
            {
                var work = Get<OpenLibraryWorkResource>(BuildRequest($"works/{id}.json"), ShortCache);

                if (work == null)
                {
                    throw new BookNotFoundException(foreignBookId);
                }

                if (work.Type?.Key == "/type/redirect" && work.Location.IsNotNullOrWhiteSpace())
                {
                    id = OpenLibraryMapper.ToId(work.Location);
                    continue;
                }

                if (work.Type?.Key == "/type/delete" || work.Title.IsNullOrWhiteSpace())
                {
                    throw new BookNotFoundException(foreignBookId);
                }

                work.Key ??= $"/works/{id}";

                return work;
            }

            throw new BookNotFoundException(foreignBookId);
        }

        private List<OpenLibraryWorkResource> FetchAuthorWorks(string authorId, bool useCache)
        {
            var works = new List<OpenLibraryWorkResource>();

            for (var page = 0; page < MaxPages; page++)
            {
                var request = BuildRequest($"authors/{authorId}/works.json");
                request.Url = request.Url.AddQueryParam("limit", PageSize).AddQueryParam("offset", page * PageSize);

                var result = Get<OpenLibraryListResource<OpenLibraryWorkResource>>(request, ShortCache, useCache);

                if (result?.Entries == null || !result.Entries.Any())
                {
                    break;
                }

                works.AddRange(result.Entries);

                if (works.Count >= result.Size)
                {
                    break;
                }
            }

            return works;
        }

        private Dictionary<string, OpenLibrarySearchDoc> FetchAuthorStats(string authorId, bool useCache)
        {
            var stats = new Dictionary<string, OpenLibrarySearchDoc>();

            for (var page = 1; page <= MaxPages; page++)
            {
                var result = Search($"author_key:{authorId}", StatsFields, page, SearchPageSize, useCache);

                foreach (var doc in result.Docs.Where(x => x.Key != null))
                {
                    stats[OpenLibraryMapper.ToId(doc.Key)] = doc;
                }

                if (!result.Docs.Any() || page * SearchPageSize >= result.NumFound)
                {
                    break;
                }
            }

            return stats;
        }

        private List<OpenLibraryEditionResource> FetchEditions(string workId)
        {
            var request = BuildRequest($"works/{workId}/editions.json");
            request.Url = request.Url.AddQueryParam("limit", PageSize);

            // One request per work, so an author costs as many requests as they have works.
            // Editions rarely change, which makes a long cache the difference between minutes and seconds.
            var result = Get<OpenLibraryListResource<OpenLibraryEditionResource>>(request, EditionCache);

            return result?.Entries ?? new List<OpenLibraryEditionResource>();
        }

        private OpenLibrarySearchResource<OpenLibrarySearchDoc> Search(string query, string fields, int page, int limit, bool useCache, string language = null)
        {
            var request = BuildRequest("search.json");

            request.Url = request.Url
                .AddQueryParam("q", query)
                .AddQueryParam("fields", fields)
                .AddQueryParam("page", page)
                .AddQueryParam("limit", limit);

            if (language.IsNotNullOrWhiteSpace())
            {
                request.Url = request.Url.AddQueryParam("lang", language);
            }

            OpenLibrarySearchResource<OpenLibrarySearchDoc> result;

            if (useCache)
            {
                result = Get<OpenLibrarySearchResource<OpenLibrarySearchDoc>>(request, ShortCache);
            }
            else
            {
                // A library scan asks the same thing again and again (every book of an author ends in
                // a search for that author). Those answers are kept in memory for a few minutes.
                var key = request.Url.FullUri;
                var recent = _recentSearches.Find(key);

                if (recent != null)
                {
                    result = JsonSerializer.Deserialize<OpenLibrarySearchResource<OpenLibrarySearchDoc>>(recent);
                }
                else
                {
                    result = Get<OpenLibrarySearchResource<OpenLibrarySearchDoc>>(request, null);

                    if (result != null)
                    {
                        _recentSearches.ClearExpired();
                        _recentSearches.Set(key, JsonSerializer.Serialize(result), RecentSearchLifetime);
                    }
                }
            }

            result ??= new OpenLibrarySearchResource<OpenLibrarySearchDoc>();
            result.Docs ??= new List<OpenLibrarySearchDoc>();

            return result;
        }

        private List<Series> MapSeries(List<Tuple<Book, OpenLibraryWorkResource>> books)
        {
            var result = new Dictionary<string, Series>();

            foreach (var item in books)
            {
                var book = item.Item1;
                var primary = true;

                foreach (var link in item.Item2.Series ?? new List<OpenLibrarySeriesLink>())
                {
                    var seriesId = OpenLibraryMapper.ToId(link?.Series?.Key);

                    if (seriesId == null)
                    {
                        continue;
                    }

                    if (!result.TryGetValue(seriesId, out var series))
                    {
                        var resource = Get<OpenLibrarySeriesResource>(BuildRequest($"series/{seriesId}.json"), SeriesCache);

                        if (resource == null || resource.Name.IsNullOrWhiteSpace())
                        {
                            continue;
                        }

                        series = new Series
                        {
                            ForeignSeriesId = seriesId,
                            Title = resource.Name.CleanSpaces(),
                            Description = resource.Description,
                            LinkItems = new List<SeriesBookLink>()
                        };

                        result[seriesId] = series;
                    }

                    var seriesLink = new SeriesBookLink
                    {
                        Book = book,
                        Series = series,
                        Position = link.Position,
                        IsPrimary = primary
                    };

                    series.LinkItems.Value.Add(seriesLink);
                    book.SeriesLinks.Value.Add(seriesLink);
                    primary = false;
                }
            }

            foreach (var series in result.Values)
            {
                var ordered = series.LinkItems.Value
                    .OrderBy(x => double.TryParse(x.Position, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var position) ? position : double.MaxValue)
                    .ToList();

                for (var i = 0; i < ordered.Count; i++)
                {
                    ordered[i].SeriesPosition = i + 1;
                }

                series.LinkItems = ordered;
            }

            return result.Values.ToList();
        }

        private static HttpRequest BuildRequest(string route)
        {
            var request = new HttpRequestBuilder(OpenLibraryMapper.SiteUrl + "/{route}")
                .SetSegment("route", route)
                .Accept(HttpAccept.Json)
                .Build();

            request.AllowAutoRedirect = true;
            request.SuppressHttpError = true;
            request.RateLimit = RateLimit;
            request.RateLimitKey = MetadataRequestContext.IsInteractive ? "openlibrary-interactive" : "openlibrary";

            return request;
        }

        // Null means Open Library does not know the thing that was asked for
        private T Get<T>(HttpRequest request, TimeSpan? cacheFor, bool useCache = true)
            where T : class
        {
            for (var attempt = 0; attempt < 5; attempt++)
            {
                var response = cacheFor.HasValue
                    ? _cachedHttpClient.Get(request, useCache, cacheFor.Value)
                    : _httpClient.Get(request);

                // 422 is Open Library's answer to a search it cannot parse, such as a title of "-"
                if (response.StatusCode == HttpStatusCode.NotFound || response.StatusCode == HttpStatusCode.UnprocessableEntity)
                {
                    return null;
                }

                if (response.StatusCode == HttpStatusCode.TooManyRequests || response.StatusCode == HttpStatusCode.ServiceUnavailable)
                {
                    var seconds = 10 * (attempt + 1);

                    if (response.Headers.ContainsKey("Retry-After") && int.TryParse(response.Headers["Retry-After"], out var retryAfter))
                    {
                        seconds = Math.Clamp(retryAfter, 1, 120);
                    }

                    _logger.Info("Open Library asked us to slow down, waiting {0}s", seconds);
                    Thread.Sleep(TimeSpan.FromSeconds(seconds));
                    continue;
                }

                if (response.HasHttpError)
                {
                    throw new HttpException(request, response);
                }

                return JsonSerializer.Deserialize<T>(response.Content);
            }

            throw new BookInfoException("Open Library kept rejecting requests for {0}", request.Url);
        }
    }
}
