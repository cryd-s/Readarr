using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Common.Cache;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Books.Events;
using NzbDrone.Core.IndexerSearch;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.Books.Magazines
{
    public interface IMagazineService
    {
        // The magazine and issue a release belongs to, or null when it is no issue of a magazine in the library.
        // The issue is added to the library when it is not there yet.
        RemoteBook Map(ReleaseInfo release);

        // The issue a finished download holds, found from the name of the download
        Book GetIssue(Author magazine, string releaseTitle);
    }

    public class MagazineService : IMagazineService,
        IExecute<MagazineSearchCommand>,
        IHandle<AuthorAddedEvent>,
        IHandle<AuthorDeletedEvent>
    {
        // Issues older than this before the magazine was added are listed, but not downloaded on their own
        public const int WantedDaysBeforeAdded = 45;

        // Issues older than this before the magazine was added are left out
        public const int ListedDaysBeforeAdded = 365;

        private readonly IAuthorService _authorService;
        private readonly IBookService _bookService;
        private readonly IManageCommandQueue _commandQueueManager;
        private readonly ICached<List<Author>> _magazineCache;
        private readonly Logger _logger;

        public MagazineService(IAuthorService authorService,
                               IBookService bookService,
                               IManageCommandQueue commandQueueManager,
                               ICacheManager cacheManager,
                               Logger logger)
        {
            _authorService = authorService;
            _bookService = bookService;
            _commandQueueManager = commandQueueManager;
            _magazineCache = cacheManager.GetCache<List<Author>>(GetType());
            _logger = logger;
        }

        public RemoteBook Map(ReleaseInfo release)
        {
            if (release?.Title == null)
            {
                return null;
            }

            // The longest name wins, so "Men's Health Germany" is not taken for an issue of "Men's Health"
            foreach (var magazine in GetMagazines().OrderByDescending(x => Magazine.Words(x.Name).Count))
            {
                var published = release.PublishDate > DateTime.MinValue ? release.PublishDate : (DateTime?)null;
                var issue = MagazineIssueParser.Parse(release.Title, magazine.Name, published);

                if (issue == null)
                {
                    continue;
                }

                var book = GetOrAddIssue(magazine, issue);

                if (book == null)
                {
                    return null;
                }

                var quality = QualityParser.ParseQuality(release.Title, null, release.Categories);

                if (quality.Quality == Quality.Unknown)
                {
                    // Magazines come as PDF unless the release says otherwise
                    quality.Quality = Quality.PDF;
                }

                return new RemoteBook
                {
                    Release = release,
                    Author = magazine,
                    Books = new List<Book> { book },
                    ParsedBookInfo = new ParsedBookInfo
                    {
                        AuthorName = magazine.Name,
                        BookTitle = book.Title,
                        Quality = quality,
                        ReleaseTitle = release.Title,
                        ReleaseGroup = Parser.Parser.ParseReleaseGroup(release.Title)
                    }
                };
            }

            return null;
        }

        public Book GetIssue(Author magazine, string releaseTitle)
        {
            if (!magazine.IsMagazine() || releaseTitle.IsNullOrWhiteSpace())
            {
                return null;
            }

            var issue = MagazineIssueParser.Parse(releaseTitle, magazine.Name) ?? MagazineIssueParser.Parse(releaseTitle, magazine.Name, DateTime.UtcNow);

            return issue == null ? null : GetOrAddIssue(magazine, issue, true);
        }

        private Book GetOrAddIssue(Author magazine, MagazineIssue issue, bool always = false)
        {
            var foreignId = Magazine.GetIssueId(magazine.ForeignAuthorId, issue.Key);
            var existing = _bookService.FindById(foreignId);

            if (existing != null)
            {
                return existing;
            }

            if (!always && issue.Date < magazine.Added.AddDays(-ListedDaysBeforeAdded))
            {
                _logger.Debug("Issue {0} is too old to be listed", issue.Title);
                return null;
            }

            var wanted = always || issue.Date >= magazine.Added.AddDays(-WantedDaysBeforeAdded);

            var book = new Book
            {
                AuthorMetadataId = magazine.AuthorMetadataId,
                ForeignBookId = foreignId,
                ForeignEditionId = foreignId,
                TitleSlug = foreignId,
                Title = issue.Title,
                CleanTitle = Parser.Parser.CleanAuthorName(issue.Title),
                ReleaseDate = issue.Date,
                Monitored = wanted && magazine.Monitored,
                AnyEditionOk = true,
                Added = DateTime.UtcNow,
                LastInfoSync = DateTime.UtcNow,
                Ratings = new Ratings(),
                Links = new List<Links>(),
                Genres = new List<string>(),
                RelatedBooks = new List<int>(),
                Editions = new List<Edition>
                {
                    new Edition
                    {
                        ForeignEditionId = foreignId,
                        TitleSlug = foreignId,
                        Title = issue.Title,
                        Format = Magazine.Disambiguation,
                        IsEbook = true,
                        ReleaseDate = issue.Date,
                        Monitored = true,
                        Ratings = new Ratings(),
                        Images = new List<MediaCover.MediaCover>(),
                        Links = new List<Links>()
                    }
                }
            };

            _logger.Info("New issue of {0}: {1}{2}", magazine.Name, issue.Title, book.Monitored ? string.Empty : " (older issue, not downloaded on its own)");

            _bookService.AddBook(book, false);

            return _bookService.FindById(foreignId);
        }

        private List<Author> GetMagazines()
        {
            return _magazineCache.Get("all", () => _authorService.GetAllAuthors().Where(x => x.IsMagazine()).ToList(), TimeSpan.FromSeconds(30));
        }

        public void Execute(MagazineSearchCommand message)
        {
            _magazineCache.Clear();

            foreach (var magazine in GetMagazines().Where(x => x.Monitored))
            {
                _commandQueueManager.Push(new AuthorSearchCommand { AuthorId = magazine.Id });
            }
        }

        public void Handle(AuthorAddedEvent message)
        {
            _magazineCache.Clear();

            if (message.Author.IsMagazine() && message.Author.Monitored)
            {
                _commandQueueManager.Push(new AuthorSearchCommand { AuthorId = message.Author.Id });
            }
        }

        public void Handle(AuthorDeletedEvent message)
        {
            _magazineCache.Clear();
        }
    }
}
