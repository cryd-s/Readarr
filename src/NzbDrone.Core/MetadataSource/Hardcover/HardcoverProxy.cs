using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;
using NzbDrone.Core.Books;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Exceptions;

namespace NzbDrone.Core.MetadataSource.Hardcover
{
    // The shelves and lists of the account the API token belongs to
    public interface IHardcoverListProxy
    {
        List<HardcoverListResource> GetLists();
        List<HardcoverUserBookResource> GetBooksWithStatus(IEnumerable<int> statusIds);
        List<HardcoverUserBookResource> GetListBooks(int listId);
    }

    public class HardcoverProxy : IMetadataProvider, IHardcoverListProxy
    {
        public const string ApiUrl = "https://api.hardcover.app/v1/graphql";

        private const int BooksPerPage = 25;
        private const int MaxBookPages = 40;

        // Enough to cover the editions people actually have, without making an author page too heavy
        private const int EditionsPerBook = 100;

        private const int ListPageSize = 100;
        private const int MaxListPages = 50;

        private const string ListBookFields =
            "edition_id book { id title canonical_id contributions(where: {contributor_role: {slug: {_eq: \"author\"}}}) { author { id name canonical_id } } }";

        private const string AuthorFields = "id name slug bio born_date death_date canonical_id alternate_names image { url }";

        private static readonly string BookFields =
            "id title slug description release_date rating ratings_count canonical_id cached_tags image { url } " +
            "contributions(where: {contributor_role: {slug: {_eq: \"author\"}}}) { author { " + AuthorFields + " } } " +
            "book_series { position details featured series { id name description } } " +
            "editions(order_by: {users_count: desc}, limit: " + EditionsPerBook + ") { " +
            "id title isbn_13 isbn_10 asin pages release_date edition_format edition_information physical_format reading_format_id users_count rating " +
            "language { code2 code3 language } publisher { name } image { url } }";

        private static readonly string AuthorQuery =
            "query Author($id: Int!) { authors(where: {id: {_eq: $id}}) { " + AuthorFields + " } }";

        // Books the author wrote, most read first, without merged duplicates and partial books
        private static readonly string AuthorBooksQuery =
            "query AuthorBooks($id: Int!, $limit: Int!, $offset: Int!) { authors(where: {id: {_eq: $id}}) { id " +
            "contributions(where: {contributable_type: {_eq: \"Book\"}, contributor_role: {slug: {_eq: \"author\"}}, " +
            "book: {canonical_id: {_is_null: true}, is_partial_book: {_eq: false}}}, " +
            "order_by: {book: {users_count: desc}}, limit: $limit, offset: $offset) { book { " + BookFields + " } } } }";

        private static readonly string BooksQuery =
            "query Books($ids: [Int!]!) { books(where: {id: {_in: $ids}}) { " + BookFields + " } }";

        private static readonly string AuthorsQuery =
            "query Authors($ids: [Int!]!) { authors(where: {id: {_in: $ids}}) { " + AuthorFields + " } }";

        private static readonly string SearchQuery =
            "query Search($query: String!, $type: String!, $perPage: Int!) { search(query: $query, query_type: $type, per_page: $perPage, page: 1) { ids } }";

        private static readonly string IsbnQuery =
            "query Isbn($value: String!) { editions(where: {_or: [{isbn_13: {_eq: $value}}, {isbn_10: {_eq: $value}}]}, limit: 5) { id book_id } }";

        private static readonly string AsinQuery =
            "query Asin($value: String!) { editions(where: {asin: {_eq: $value}}, limit: 5) { id book_id } }";

        private static readonly string EditionQuery =
            "query Edition($id: Int!) { editions(where: {id: {_eq: $id}}) { id book_id } }";

        private static readonly string MeQuery = "query Me { me { id username } }";

        private static readonly string ListsQuery =
            "query Lists($userId: Int!) { lists(where: {user_id: {_eq: $userId}}, order_by: {name: asc}, limit: 200) { id name books_count } }";

        private static readonly string StatusBooksQuery =
            "query StatusBooks($userId: Int!, $statuses: [Int!]!, $limit: Int!, $offset: Int!) { user_books(where: {user_id: {_eq: $userId}, status_id: {_in: $statuses}}, " +
            "order_by: {id: asc}, limit: $limit, offset: $offset) { " + ListBookFields + " } }";

        private static readonly string ListBooksQuery =
            "query ListBooks($listId: Int!, $limit: Int!, $offset: Int!) { list_books(where: {list_id: {_eq: $listId}}, " +
            "order_by: {id: asc}, limit: $limit, offset: $offset) { " + ListBookFields + " } }";

        // Hardcover allows 60 requests a minute. Background work stays at 50, which leaves room
        // for searches someone is waiting for; those get a lane of their own.
        private static readonly TimeSpan RateLimit = TimeSpan.FromMilliseconds(1200);
        private static readonly TimeSpan InteractiveRateLimit = TimeSpan.FromMilliseconds(500);

        // The free plan allows 5,000 requests a day. A library scan alone can use all of them, after
        // which nothing works until the next day. Background work therefore stops early and leaves
        // the rest for searches someone is waiting for. The count is written to the settings every
        // few requests, so a restart continues where the day stood instead of starting at zero.
        public const int DailyLimit = 5000;
        public const int ReservedForInteractive = 500;
        public const int SaveCountEvery = 20;

        private static readonly object QuotaLock = new object();
        private static DateTime _quotaDay = DateTime.MinValue;
        private static int _usedToday;
        private static bool _quotaWarned;

        private readonly IHttpClient _httpClient;
        private readonly IConfigService _configService;
        private readonly IMetadataDbLinker _dbLinker;
        private readonly Logger _logger;

        public HardcoverProxy(IHttpClient httpClient, IConfigService configService, IMetadataDbLinker dbLinker, Logger logger)
        {
            _httpClient = httpClient;
            _configService = configService;
            _dbLinker = dbLinker;
            _logger = logger;
        }

        public static int UsedToday
        {
            get
            {
                lock (QuotaLock)
                {
                    return _quotaDay == DateTime.UtcNow.Date ? _usedToday : 0;
                }
            }
        }

        public static void ResetDailyCount(int used = 0)
        {
            lock (QuotaLock)
            {
                _quotaDay = DateTime.UtcNow.Date;
                _usedToday = used;
                _quotaWarned = false;
            }
        }

        // Every request sent counts against the allowance, a repeated one included. Only the first
        // attempt of a lookup can be refused; one that is under way is finished.
        // As after a start of the application: the next request reads the saved count
        public static void ForgetDailyCount()
        {
            lock (QuotaLock)
            {
                _quotaDay = DateTime.MinValue;
                _usedToday = 0;
                _quotaWarned = false;
            }
        }

        private void CountRequest(bool retry = false)
        {
            lock (QuotaLock)
            {
                var today = DateTime.UtcNow.Date;

                if (_quotaDay != today)
                {
                    // First request after a start: carry on from the saved count. Up to SaveCountEvery
                    // requests may have been sent since it was saved, so assume they all were.
                    var saved = _quotaDay == DateTime.MinValue ? ReadSavedCount(today) : null;

                    _quotaDay = today;
                    _usedToday = saved.HasValue ? saved.Value + SaveCountEvery : 0;
                    _quotaWarned = false;
                }

                if (retry)
                {
                    Count();
                    return;
                }

                if (!MetadataRequestContext.IsInteractive && _usedToday >= DailyLimit - ReservedForInteractive)
                {
                    if (!_quotaWarned)
                    {
                        _quotaWarned = true;
                        _logger.Warn("{0} of Hardcover's {1} daily requests are used. Background lookups pause until tomorrow (UTC); searches keep working.", _usedToday, DailyLimit);
                    }

                    throw new HardcoverException("Hardcover's daily request allowance is nearly used up; background lookups pause until tomorrow.");
                }

                Count();
            }
        }

        private void Count()
        {
            _usedToday++;

            if (_usedToday % SaveCountEvery == 0)
            {
                try
                {
                    _configService.HardcoverRequestCount = FormattableString.Invariant($"{_quotaDay:yyyy-MM-dd}:{_usedToday}");
                }
                catch (Exception ex)
                {
                    _logger.Debug(ex, "Could not save the Hardcover request count");
                }
            }
        }

        private int? ReadSavedCount(DateTime today)
        {
            try
            {
                var parts = (_configService.HardcoverRequestCount ?? string.Empty).Split(':');

                if (parts.Length == 2 && parts[0] == today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) && int.TryParse(parts[1], out var used) && used >= 0)
                {
                    return used;
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Could not read the Hardcover request count");
            }

            return null;
        }

        public MetadataProviderType Type => MetadataProviderType.Hardcover;

        public HashSet<string> GetChangedAuthors(DateTime startTime)
        {
            return null;
        }

        public Author GetAuthorSummary(string foreignAuthorId)
        {
            var metadata = HardcoverMapper.MapAuthor(FetchAuthor(foreignAuthorId));

            return new Author
            {
                Metadata = metadata,
                CleanName = Parser.Parser.CleanAuthorName(metadata.Name),
                Books = new List<Book>(),
                Series = new List<Series>()
            };
        }

        public Author GetAuthorInfo(string foreignAuthorId, bool useCache = true)
        {
            _logger.Debug("Getting author details from Hardcover for {0}", foreignAuthorId);

            var resource = FetchAuthor(foreignAuthorId);
            var metadata = HardcoverMapper.MapAuthor(resource);
            var mapped = new List<Tuple<Book, HardcoverBookResource>>();

            for (var page = 0; page < MaxBookPages; page++)
            {
                var data = Execute(AuthorBooksQuery, new { id = resource.Id, limit = BooksPerPage, offset = page * BooksPerPage });
                var contributions = data.Authors?.FirstOrDefault()?.Contributions ?? new List<HardcoverContributionResource>();

                foreach (var bookResource in contributions.Select(x => x?.Book).Where(x => x != null && x.Title.IsNotNullOrWhiteSpace()))
                {
                    // A book belongs to the first author credited, like everywhere else in the application
                    if (HardcoverMapper.GetPrimaryAuthor(bookResource)?.Id != resource.Id || mapped.Any(x => x.Item2.Id == bookResource.Id))
                    {
                        continue;
                    }

                    var book = HardcoverMapper.MapBook(bookResource);

                    if (book.Editions.Value.Any())
                    {
                        book.AuthorMetadata = metadata;
                        mapped.Add(Tuple.Create(book, bookResource));
                    }
                }

                if (contributions.Count < BooksPerPage)
                {
                    break;
                }
            }

            return new Author
            {
                Metadata = metadata,
                CleanName = Parser.Parser.CleanAuthorName(metadata.Name),
                Books = mapped.Select(x => x.Item1).ToList(),
                Series = HardcoverMapper.MapSeries(mapped)
            };
        }

        public Tuple<string, Book, List<AuthorMetadata>> GetBookInfo(string foreignBookId)
        {
            _logger.Debug("Getting book details from Hardcover for {0}", foreignBookId);

            if (!ForeignIds.TryParseHardcover(foreignBookId, out var id))
            {
                throw new BookNotFoundException(foreignBookId);
            }

            HardcoverBookResource resource = null;

            // A merged book points at the one it was merged into
            for (var i = 0; i < 5; i++)
            {
                resource = Execute(BooksQuery, new { ids = new[] { id } }).Books?.FirstOrDefault();

                if (resource?.CanonicalId == null)
                {
                    break;
                }

                id = resource.CanonicalId.Value;
            }

            if (resource == null || resource.Title.IsNullOrWhiteSpace())
            {
                throw new BookNotFoundException(foreignBookId);
            }

            var book = HardcoverMapper.MapBook(resource);

            var authors = (resource.Contributions ?? new List<HardcoverContributionResource>())
                .Select(x => x?.Author)
                .Where(x => x != null && x.Name.IsNotNullOrWhiteSpace())
                .DistinctBy(x => x.Id)
                .Select(HardcoverMapper.MapAuthor)
                .ToList();

            if (!book.Editions.Value.Any() || !authors.Any())
            {
                throw new BookNotFoundException(foreignBookId);
            }

            HardcoverMapper.MapSeries(new[] { Tuple.Create(book, resource) });

            return Tuple.Create(authors[0].ForeignAuthorId, book, authors);
        }

        public List<Book> SearchForNewBook(string title, string author, bool getAllEditions = true)
        {
            var query = MetadataSearchQuery.Parse(title);

            if (!query.IsValid || query.Term.IsNullOrWhiteSpace())
            {
                return new List<Book>();
            }

            List<int> ids;

            switch (query.Prefix)
            {
                case "author":
                    if (!ForeignIds.TryParseHardcover(query.Term, out var authorId))
                    {
                        return new List<Book>();
                    }

                    var data = Execute(AuthorBooksQuery, new { id = authorId, limit = BooksPerPage, offset = 0 });

                    return MapBooks(data.Authors?.FirstOrDefault()?.Contributions?.Select(x => x?.Book), null);
                case "work":
                    ids = ForeignIds.TryParseHardcover(query.Term, out var bookId) ? new List<int> { bookId } : new List<int>();
                    break;
                case "edition":
                    ids = ForeignIds.TryParseHardcover(query.Term, out var editionId)
                        ? GetBookIds(Execute(EditionQuery, new { id = editionId }))
                        : new List<int>();
                    break;
                case "isbn":
                    ids = GetBookIds(Execute(IsbnQuery, new { value = query.Term.Replace("-", string.Empty) }));
                    break;
                case "asin":
                    ids = GetBookIds(Execute(AsinQuery, new { value = query.Term }));
                    break;
                default:
                    var text = author.IsNotNullOrWhiteSpace() ? $"{query.Term} {author}" : query.Term;
                    ids = HardcoverMapper.GetIds(Execute(SearchQuery, new { query = text, type = "Book", perPage = 20 }).Search?.Ids ?? default);
                    break;
            }

            if (!ids.Any())
            {
                return new List<Book>();
            }

            return MapBooks(Execute(BooksQuery, new { ids }).Books, ids);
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

            var ids = HardcoverMapper.GetIds(Execute(SearchQuery, new { query = title.Trim(), type = "Author", perPage = 20 }).Search?.Ids ?? default);

            if (!ids.Any())
            {
                return new List<Author>();
            }

            return (Execute(AuthorsQuery, new { ids }).Authors ?? new List<HardcoverAuthorResource>())
                .Where(x => x != null && x.CanonicalId == null && x.Name.IsNotNullOrWhiteSpace())
                .OrderBy(x => ids.IndexOf(x.Id))
                .Select(x =>
                {
                    var metadata = HardcoverMapper.MapAuthor(x);

                    return new Author { Metadata = metadata, CleanName = Parser.Parser.CleanAuthorName(metadata.Name) };
                })
                .ToList();
        }

        public List<HardcoverListResource> GetLists()
        {
            return Execute(ListsQuery, new { userId = GetUserId() }).Lists?.Where(x => x != null).ToList() ?? new List<HardcoverListResource>();
        }

        public List<HardcoverUserBookResource> GetBooksWithStatus(IEnumerable<int> statusIds)
        {
            var statuses = statusIds.Distinct().ToList();

            if (!statuses.Any())
            {
                return new List<HardcoverUserBookResource>();
            }

            var userId = GetUserId();

            return GetPages(offset => Execute(StatusBooksQuery, new { userId, statuses, limit = ListPageSize, offset }).UserBooks);
        }

        public List<HardcoverUserBookResource> GetListBooks(int listId)
        {
            return GetPages(offset => Execute(ListBooksQuery, new { listId, limit = ListPageSize, offset }).ListBooks);
        }

        private int GetUserId()
        {
            var user = Execute(MeQuery, new { }).Me?.FirstOrDefault();

            if (user == null || user.Id <= 0)
            {
                throw new HardcoverException("Hardcover did not say which account the API token belongs to.");
            }

            return user.Id;
        }

        private static List<HardcoverUserBookResource> GetPages(Func<int, List<HardcoverUserBookResource>> getPage)
        {
            var result = new List<HardcoverUserBookResource>();

            for (var page = 0; page < MaxListPages; page++)
            {
                var items = getPage(page * ListPageSize) ?? new List<HardcoverUserBookResource>();

                result.AddRange(items.Where(x => x?.Book != null));

                if (items.Count < ListPageSize)
                {
                    break;
                }
            }

            return result;
        }

        private static List<int> GetBookIds(HardcoverData data)
        {
            return data.Editions?.Select(x => x.BookId).Where(x => x > 0).Distinct().ToList() ?? new List<int>();
        }

        private List<Book> MapBooks(IEnumerable<HardcoverBookResource> resources, List<int> order)
        {
            var books = new List<Book>();

            var candidates = (resources ?? Enumerable.Empty<HardcoverBookResource>())
                .Where(x => x != null && x.CanonicalId == null && x.Title.IsNotNullOrWhiteSpace())
                .DistinctBy(x => x.Id);

            if (order != null)
            {
                candidates = candidates.Where(x => order.Contains(x.Id)).OrderBy(x => order.IndexOf(x.Id));
            }

            foreach (var resource in candidates)
            {
                var author = HardcoverMapper.GetPrimaryAuthor(resource);
                var book = HardcoverMapper.MapBook(resource);

                if (author == null || !book.Editions.Value.Any())
                {
                    continue;
                }

                HardcoverMapper.MapSeries(new[] { Tuple.Create(book, resource) });
                _dbLinker.Link(book, HardcoverMapper.MapAuthor(author));
                books.Add(book);
            }

            return books;
        }

        private HardcoverAuthorResource FetchAuthor(string foreignAuthorId)
        {
            if (!ForeignIds.TryParseHardcover(foreignAuthorId, out var id))
            {
                throw new AuthorNotFoundException(foreignAuthorId);
            }

            // A merged author points at the one it was merged into
            for (var i = 0; i < 5; i++)
            {
                var author = Execute(AuthorQuery, new { id }).Authors?.FirstOrDefault();

                if (author == null || author.Name.IsNullOrWhiteSpace())
                {
                    break;
                }

                if (author.CanonicalId == null)
                {
                    return author;
                }

                id = author.CanonicalId.Value;
            }

            throw new AuthorNotFoundException(foreignAuthorId);
        }

        private HardcoverData Execute(string query, object variables)
        {
            var token = (_configService.HardcoverApiToken ?? string.Empty).Trim();

            if (token.IsNullOrWhiteSpace())
            {
                throw new HardcoverException("No Hardcover API token is set. Add one under Settings > Metadata.");
            }

            // Hardcover shows the token with the "Bearer " prefix already attached
            if (!token.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                token = "Bearer " + token;
            }

            CountRequest();

            var body = JsonSerializer.Serialize(new { query, variables });

            for (var attempt = 0; attempt < 5; attempt++)
            {
                if (attempt > 0)
                {
                    CountRequest(true);
                }

                var request = new HttpRequestBuilder(ApiUrl)
                    .Accept(HttpAccept.Json)
                    .SetHeader("Content-Type", "application/json")
                    .SetHeader("Authorization", token)
                    .Build();

                request.Method = HttpMethod.Post;
                request.SetContent(body);
                request.ContentSummary = query.Substring(0, query.IndexOf('{')).Trim();
                request.SuppressHttpError = true;
                request.RateLimit = MetadataRequestContext.IsInteractive ? InteractiveRateLimit : RateLimit;
                request.RateLimitKey = MetadataRequestContext.IsInteractive ? "hardcover-interactive" : "hardcover";

                var response = _httpClient.Execute(request);

                if (response.StatusCode == HttpStatusCode.TooManyRequests || response.StatusCode == HttpStatusCode.ServiceUnavailable)
                {
                    var seconds = 10 * (attempt + 1);

                    if (response.Headers.ContainsKey("Retry-After") && int.TryParse(response.Headers["Retry-After"], out var retryAfter))
                    {
                        seconds = Math.Clamp(retryAfter, 1, 120);
                    }

                    _logger.Info("Hardcover asked us to slow down, waiting {0}s", seconds);
                    Thread.Sleep(TimeSpan.FromSeconds(seconds));
                    continue;
                }

                if (response.StatusCode == HttpStatusCode.Unauthorized)
                {
                    throw new HardcoverException("Hardcover rejected the API token. It may have expired; create a new one in your Hardcover account settings.");
                }

                HardcoverResponse<HardcoverData> result;

                try
                {
                    result = JsonSerializer.Deserialize<HardcoverResponse<HardcoverData>>(response.Content);
                }
                catch (JsonException) when (response.HasHttpError)
                {
                    throw new HttpException(request, response);
                }

                var error = GetError(result);

                if (error != null || response.HasHttpError || result?.Data == null)
                {
                    throw new HardcoverException("Hardcover request failed ({0}): {1}", (int)response.StatusCode, error ?? "no data returned");
                }

                return result.Data;
            }

            throw new HardcoverException("Hardcover kept rejecting requests, the rate limit may be used up for today.");
        }

        // GraphQL reports errors as { errors: [ { message } ] }, the gateway as { error } or { errors: [ "..." ], message }
        private static string GetError(HardcoverResponse<HardcoverData> result)
        {
            if (result == null)
            {
                return "empty response";
            }

            if (result.Errors.ValueKind == JsonValueKind.Array && result.Errors.GetArrayLength() > 0)
            {
                var first = result.Errors[0];

                if (first.ValueKind == JsonValueKind.Object && first.TryGetProperty("message", out var message))
                {
                    return message.ToString();
                }

                return result.Message.ValueKind == JsonValueKind.String ? result.Message.GetString() : first.ToString();
            }

            if (result.Error.ValueKind == JsonValueKind.String)
            {
                return result.Error.GetString();
            }

            return null;
        }
    }
}
