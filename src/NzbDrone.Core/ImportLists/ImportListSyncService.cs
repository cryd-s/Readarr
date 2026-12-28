using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NLog;
using NzbDrone.Common.Cache;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Instrumentation.Extensions;
using NzbDrone.Core.Books;
using NzbDrone.Core.Books.Commands;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.ImportLists.Exclusions;
using NzbDrone.Core.IndexerSearch;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.MetadataSource.Goodreads;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.ImportLists
{
    public class ImportListSyncService : IExecute<ImportListSyncCommand>
    {
        private readonly IImportListFactory _importListFactory;
        private readonly IImportListExclusionService _importListExclusionService;
        private readonly IFetchAndParseImportList _listFetcherAndParser;
        private readonly IGoodreadsProxy _goodreadsProxy;
        private readonly IGoodreadsSearchProxy _goodreadsSearchProxy;
        private readonly IProvideBookInfo _bookInfoProxy;
        private readonly IAuthorService _authorService;
        private readonly IBookService _bookService;
        private readonly IEditionService _editionService;
        private readonly IAddAuthorService _addAuthorService;
        private readonly IAddBookService _addBookService;
        private readonly IEventAggregator _eventAggregator;
        private readonly IManageCommandQueue _commandQueueManager;
        private readonly IConfigService _configService;
        private readonly ISearchForNewBook _bookSearch;
        private readonly ISearchForNewAuthor _authorSearch;
        private readonly Logger _logger;

        // What a list item turned out to be in the configured metadata source: book, edition and author id,
        // or an empty array when nothing matched. Saves asking again at every sync.
        private readonly ICached<string[]> _translated = new Cached<string[]>();

        public ImportListSyncService(IImportListFactory importListFactory,
                                     IImportListExclusionService importListExclusionService,
                                     IFetchAndParseImportList listFetcherAndParser,
                                     IGoodreadsProxy goodreadsProxy,
                                     IGoodreadsSearchProxy goodreadsSearchProxy,
                                     IProvideBookInfo bookInfoProxy,
                                     IAuthorService authorService,
                                     IBookService bookService,
                                     IEditionService editionService,
                                     IAddAuthorService addAuthorService,
                                     IAddBookService addBookService,
                                     IEventAggregator eventAggregator,
                                     IManageCommandQueue commandQueueManager,
                                     IConfigService configService,
                                     ISearchForNewBook bookSearch,
                                     ISearchForNewAuthor authorSearch,
                                     Logger logger)
        {
            _importListFactory = importListFactory;
            _importListExclusionService = importListExclusionService;
            _listFetcherAndParser = listFetcherAndParser;
            _goodreadsProxy = goodreadsProxy;
            _goodreadsSearchProxy = goodreadsSearchProxy;
            _bookInfoProxy = bookInfoProxy;
            _authorService = authorService;
            _bookService = bookService;
            _editionService = editionService;
            _addAuthorService = addAuthorService;
            _addBookService = addBookService;
            _eventAggregator = eventAggregator;
            _commandQueueManager = commandQueueManager;
            _configService = configService;
            _bookSearch = bookSearch;
            _authorSearch = authorSearch;
            _logger = logger;
        }

        private List<Book> SyncAll()
        {
            if (_importListFactory.AutomaticAddEnabled().Empty())
            {
                _logger.Debug("No import lists with automatic add enabled");

                return new List<Book>();
            }

            _logger.ProgressInfo("Starting Import List Sync");

            var listItems = _listFetcherAndParser.Fetch().ToList();

            return ProcessListItems(listItems);
        }

        private List<Book> SyncList(ImportListDefinition definition)
        {
            _logger.ProgressInfo($"Starting Import List Refresh for List {definition.Name}");

            var listItems = _listFetcherAndParser.FetchSingleList(definition).ToList();

            return ProcessListItems(listItems);
        }

        private List<Book> ProcessListItems(List<ImportListItemInfo> items)
        {
            var processed = new List<Book>();
            var authorsToAdd = new List<Author>();
            var booksToAdd = new List<Book>();

            if (items.Count == 0)
            {
                _logger.ProgressInfo("No list items to process");

                return new List<Book>();
            }

            _logger.ProgressInfo("Processing {0} list items", items.Count);

            var reportNumber = 1;

            var listExclusions = _importListExclusionService.All();
            var translate = _configService.MetadataProvider != MetadataProviderType.Goodreads;
            var notFound = 0;

            foreach (var report in items)
            {
                _logger.ProgressTrace("Processing list item {0}/{1}", reportNumber, items.Count);

                reportNumber++;

                if (translate && !Translate(report))
                {
                    notFound++;
                    continue;
                }

                var importList = _importListFactory.Get(report.ImportListId);

                if (report.Book.IsNotNullOrWhiteSpace() || report.EditionGoodreadsId.IsNotNullOrWhiteSpace())
                {
                    if (!translate && (report.EditionGoodreadsId.IsNullOrWhiteSpace() || report.AuthorGoodreadsId.IsNullOrWhiteSpace() || report.BookGoodreadsId.IsNullOrWhiteSpace()))
                    {
                        MapBookReport(report);
                    }

                    ProcessBookReport(importList, report, listExclusions, booksToAdd, authorsToAdd);
                }
                else if (report.Author.IsNotNullOrWhiteSpace() || report.AuthorGoodreadsId.IsNotNullOrWhiteSpace())
                {
                    if (!translate && report.AuthorGoodreadsId.IsNullOrWhiteSpace())
                    {
                        MapAuthorReport(report);
                    }

                    ProcessAuthorReport(importList, report, listExclusions, authorsToAdd);
                }
            }

            var addedAuthors = _addAuthorService.AddAuthors(authorsToAdd, false);
            var addedBooks = _addBookService.AddBooks(booksToAdd, false);

            var message = string.Format($"Import List Sync Completed. Items found: {items.Count}, Authors added: {authorsToAdd.Count}, Books added: {booksToAdd.Count}");

            if (notFound > 0)
            {
                message += $", Not found at {_configService.MetadataProvider}: {notFound}";
            }

            _logger.ProgressInfo(message);

            var toRefresh = addedAuthors.Select(x => x.Id).Concat(addedBooks.Select(x => x.Author.Value.Id)).Distinct().ToList();
            if (toRefresh.Any())
            {
                _commandQueueManager.Push(new BulkRefreshAuthorCommand(toRefresh, true));
            }

            return processed;
        }

        // Lists name their items with the ids of one source, mostly Goodreads. New items are to come from the
        // configured source, so an item with another id is looked up there by title and author instead.
        // Returns false when the item cannot be used.
        private bool Translate(ImportListItemInfo report)
        {
            var isBook = report.Book.IsNotNullOrWhiteSpace() || report.BookGoodreadsId.IsNotNullOrWhiteSpace() || report.EditionGoodreadsId.IsNotNullOrWhiteSpace();

            return isBook ? TranslateBook(report) : TranslateAuthor(report);
        }

        private bool IsFromConfiguredSource(string foreignId)
        {
            return foreignId.IsNotNullOrWhiteSpace() && ForeignIds.GetProvider(foreignId) == _configService.MetadataProvider;
        }

        private bool TranslateBook(ImportListItemInfo report)
        {
            // Ids of the configured source, from a Hardcover list or another instance of this application, work as they are
            if (IsFromConfiguredSource(report.BookGoodreadsId) && IsFromConfiguredSource(report.AuthorGoodreadsId) &&
                (report.EditionGoodreadsId.IsNullOrWhiteSpace() || IsFromConfiguredSource(report.EditionGoodreadsId)))
            {
                return true;
            }

            // Already in the library, under the id the list uses or under the same title
            var edition = report.EditionGoodreadsId.IsNotNullOrWhiteSpace() ? _editionService.GetEditionByForeignEditionId(report.EditionGoodreadsId) : null;
            var existing = edition?.Book?.Value ?? (report.BookGoodreadsId.IsNotNullOrWhiteSpace() ? _bookService.FindById(report.BookGoodreadsId) : null);

            if (existing == null && report.Book.IsNotNullOrWhiteSpace() && report.Author.IsNotNullOrWhiteSpace())
            {
                var author = _authorService.FindByName(report.Author);

                if (author != null)
                {
                    existing = _bookService.FindByTitle(author.AuthorMetadataId, report.Book);
                }
            }

            if (existing != null)
            {
                report.BookGoodreadsId = existing.ForeignBookId;
                report.EditionGoodreadsId = edition?.ForeignEditionId ?? existing.Editions?.Value?.FirstOrDefault(x => x.Monitored)?.ForeignEditionId;
                report.AuthorGoodreadsId = existing.AuthorMetadata.Value.ForeignAuthorId;
                report.Author ??= existing.AuthorMetadata.Value.Name;
                report.Book ??= existing.Title;

                return true;
            }

            if (report.Book.IsNullOrWhiteSpace())
            {
                _logger.Debug("List item {0} has a Goodreads id but no title, it cannot be looked up at {1}", report.EditionGoodreadsId ?? report.BookGoodreadsId, _configService.MetadataProvider);
                return false;
            }

            var key = $"book|{_configService.MetadataProvider}|{report.Author}|{report.Book}".ToLowerInvariant();
            var ids = _translated.Find(key);

            if (ids == null)
            {
                Book match;

                try
                {
                    match = _bookSearch.SearchForNewBook(report.Book, report.Author, false)
                        .FirstOrDefault(x => SameTitle(x.Title, report.Book) && (report.Author.IsNullOrWhiteSpace() || SameName(x.AuthorMetadata?.Value?.Name, report.Author)));
                }
                catch (Exception ex)
                {
                    // Not remembered: the source may answer at the next sync
                    _logger.Warn(ex, "Could not look up list item {0} - {1} at {2}", report.Author, report.Book, _configService.MetadataProvider);
                    return false;
                }

                if (match == null)
                {
                    ids = Array.Empty<string>();
                    _translated.Set(key, ids, TimeSpan.FromDays(1));
                }
                else
                {
                    var matchedEdition = match.Editions?.Value?.FirstOrDefault(x => x.Monitored) ?? match.Editions?.Value?.FirstOrDefault();

                    ids = new[] { match.ForeignBookId, matchedEdition?.ForeignEditionId, match.AuthorMetadata.Value.ForeignAuthorId, match.AuthorMetadata.Value.Name };
                    _translated.Set(key, ids, TimeSpan.FromDays(7));
                }
            }

            if (ids.Length == 0)
            {
                _logger.Debug("List item {0} - {1} was not found at {2}", report.Author, report.Book, _configService.MetadataProvider);
                return false;
            }

            _logger.Trace("Mapped list item {0} - {1} to [{2}]", report.Author, report.Book, ids[0]);

            report.BookGoodreadsId = ids[0];
            report.EditionGoodreadsId = ids[1];
            report.AuthorGoodreadsId = ids[2];
            report.Author = ids[3];

            return true;
        }

        private bool TranslateAuthor(ImportListItemInfo report)
        {
            if (IsFromConfiguredSource(report.AuthorGoodreadsId))
            {
                return true;
            }

            var existing = report.AuthorGoodreadsId.IsNotNullOrWhiteSpace() ? _authorService.FindById(report.AuthorGoodreadsId) : null;

            if (existing == null && report.Author.IsNotNullOrWhiteSpace())
            {
                existing = _authorService.FindByName(report.Author);
            }

            if (existing != null)
            {
                report.AuthorGoodreadsId = existing.ForeignAuthorId;
                report.Author ??= existing.Name;

                return true;
            }

            if (report.Author.IsNullOrWhiteSpace())
            {
                return false;
            }

            var key = $"author|{_configService.MetadataProvider}|{report.Author}".ToLowerInvariant();
            var ids = _translated.Find(key);

            if (ids == null)
            {
                Author match;

                try
                {
                    match = _authorSearch.SearchForNewAuthor(report.Author).FirstOrDefault(x => SameName(x.Metadata?.Value?.Name, report.Author));
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Could not look up list item {0} at {1}", report.Author, _configService.MetadataProvider);
                    return false;
                }

                ids = match == null ? Array.Empty<string>() : new[] { match.Metadata.Value.ForeignAuthorId, match.Metadata.Value.Name };
                _translated.Set(key, ids, TimeSpan.FromDays(match == null ? 1 : 7));
            }

            if (ids.Length == 0)
            {
                _logger.Debug("List item {0} was not found at {1}", report.Author, _configService.MetadataProvider);
                return false;
            }

            report.AuthorGoodreadsId = ids[0];
            report.Author = ids[1];

            return true;
        }

        private static bool SameName(string a, string b)
        {
            if (a.IsNullOrWhiteSpace() || b.IsNullOrWhiteSpace())
            {
                return false;
            }

            return a.CleanAuthorName().FuzzyMatch(b.CleanAuthorName()) >= 0.8;
        }

        // "Dune (Dune Chronicles #1)" and "Dune" are the same book; so are a title with and without its subtitle
        private static bool SameTitle(string a, string b)
        {
            if (a.IsNullOrWhiteSpace() || b.IsNullOrWhiteSpace())
            {
                return false;
            }

            var first = a.RemoveBracketsAndContents().CleanAuthorName();
            var second = b.RemoveBracketsAndContents().CleanAuthorName();

            if (first.IsNullOrWhiteSpace() || second.IsNullOrWhiteSpace())
            {
                return false;
            }

            if (first.FuzzyMatch(second) >= 0.8)
            {
                return true;
            }

            var firstMain = a.RemoveBracketsAndContents().Split(':')[0].CleanAuthorName();
            var secondMain = b.RemoveBracketsAndContents().Split(':')[0].CleanAuthorName();

            return firstMain.IsNotNullOrWhiteSpace() && secondMain.IsNotNullOrWhiteSpace() && firstMain.FuzzyMatch(secondMain) >= 0.9 &&
                   (first.StartsWith(second) || second.StartsWith(first));
        }

        private void MapBookReport(ImportListItemInfo report)
        {
            if (report.AuthorGoodreadsId.IsNotNullOrWhiteSpace() && report.BookGoodreadsId.IsNotNullOrWhiteSpace())
            {
                return;
            }

            if (report.EditionGoodreadsId.IsNotNullOrWhiteSpace() && int.TryParse(report.EditionGoodreadsId, out var goodreadsId))
            {
                // check the local DB
                var edition = _editionService.GetEditionByForeignEditionId(report.EditionGoodreadsId);

                if (edition != null)
                {
                    var book = edition.Book.Value;
                    report.BookGoodreadsId = book.ForeignBookId;
                    report.Book = edition.Title;
                    report.Author ??= book.AuthorMetadata.Value.Name;
                    report.AuthorGoodreadsId ??= book.AuthorMetadata.Value.ForeignAuthorId;
                    return;
                }

                try
                {
                    var remoteBook = _goodreadsProxy.GetBookInfo(report.EditionGoodreadsId);

                    _logger.Trace($"Mapped {report.EditionGoodreadsId} to [{remoteBook.ForeignBookId}] {remoteBook.Title}");

                    report.BookGoodreadsId = remoteBook.ForeignBookId;
                    report.Book = remoteBook.Title;
                    report.Author ??= remoteBook.AuthorMetadata.Value.Name;
                    report.AuthorGoodreadsId ??= remoteBook.AuthorMetadata.Value.ForeignAuthorId;
                }
                catch (BookNotFoundException)
                {
                    _logger.Debug($"Nothing found for edition [{report.EditionGoodreadsId}]");
                    report.EditionGoodreadsId = null;
                }
            }
            else if (report.BookGoodreadsId.IsNotNullOrWhiteSpace())
            {
                var mappedBook = _bookInfoProxy.GetBookInfo(report.BookGoodreadsId);

                report.BookGoodreadsId = mappedBook.Item2.ForeignBookId;
                report.Book = mappedBook.Item2.Title;
                report.AuthorGoodreadsId = mappedBook.Item3.First().ForeignAuthorId;
            }
            else
            {
                var mappedBook = _goodreadsSearchProxy.Search($"{report.Book} {report.Author}").FirstOrDefault();

                if (mappedBook == null)
                {
                    _logger.Trace($"Nothing found for {report.Author} - {report.Book}");
                    return;
                }

                _logger.Trace($"Mapped Book {report.Book} by Author {report.Author} to [{mappedBook.WorkId}] {mappedBook.BookTitleBare}");

                report.BookGoodreadsId = mappedBook.WorkId.ToString();
                report.Book = mappedBook.BookTitleBare;
                report.Author ??= mappedBook.Author.Name;
                report.AuthorGoodreadsId ??= mappedBook.Author.Id.ToString();
                report.EditionGoodreadsId = mappedBook.BookId.ToString();
            }
        }

        private void ProcessBookReport(ImportListDefinition importList, ImportListItemInfo report, List<ImportListExclusion> listExclusions, List<Book> booksToAdd, List<Author> authorsToAdd)
        {
            // Check to see if book in DB
            var existingBook = _bookService.FindById(report.BookGoodreadsId);

            // Check to see if book excluded
            var excludedBook = listExclusions.SingleOrDefault(s => s.ForeignId == report.BookGoodreadsId);

            // Check to see if author excluded
            var excludedAuthor = listExclusions.SingleOrDefault(s => s.ForeignId == report.AuthorGoodreadsId);

            if (excludedBook != null)
            {
                _logger.Debug("{0} [{1}] Rejected due to list exclusion", report.EditionGoodreadsId, report.Book);
                return;
            }

            if (excludedAuthor != null)
            {
                _logger.Debug("{0} [{1}] Rejected due to list exclusion for parent author", report.EditionGoodreadsId, report.Book);
                return;
            }

            if (existingBook != null)
            {
                _logger.Debug("{0} [{1}] Rejected, Book Exists in DB.  Ensuring Book and Author monitored.", report.EditionGoodreadsId, report.Book);

                if (importList.ShouldMonitorExisting && importList.ShouldMonitor != ImportListMonitorType.None)
                {
                    if (!existingBook.Monitored)
                    {
                        _bookService.SetBookMonitored(existingBook.Id, true);

                        if (importList.ShouldMonitor == ImportListMonitorType.SpecificBook)
                        {
                            _commandQueueManager.Push(new BookSearchCommand(new List<int> { existingBook.Id }));
                        }
                    }

                    var existingAuthor = existingBook.Author.Value;
                    var doSearch = false;

                    if (importList.ShouldMonitor == ImportListMonitorType.EntireAuthor)
                    {
                        if (existingAuthor.Books.Value.Any(x => !x.Monitored))
                        {
                            doSearch = true;
                            _bookService.SetMonitored(existingAuthor.Books.Value.Select(x => x.Id), true);
                        }
                    }

                    if (!existingAuthor.Monitored)
                    {
                        doSearch = true;
                        existingAuthor.Monitored = true;
                        _authorService.UpdateAuthor(existingAuthor);
                    }

                    if (doSearch)
                    {
                        _commandQueueManager.Push(new MissingBookSearchCommand(existingAuthor.Id));
                    }
                }

                return;
            }

            // Append Book if not already in DB or already on add list
            if (booksToAdd.All(s => s.ForeignBookId != report.BookGoodreadsId))
            {
                var monitored = importList.ShouldMonitor != ImportListMonitorType.None;

                var toAddAuthor = new Author
                {
                    Monitored = monitored,
                    MonitorNewItems = importList.MonitorNewItems,
                    RootFolderPath = importList.RootFolderPath,
                    QualityProfileId = importList.ProfileId,
                    MetadataProfileId = importList.MetadataProfileId,
                    Tags = importList.Tags,
                    AddOptions = new AddAuthorOptions
                    {
                        SearchForMissingBooks = importList.ShouldSearch,
                        Monitored = monitored,
                        Monitor = monitored ? MonitorTypes.All : MonitorTypes.None
                    }
                };

                if (report.AuthorGoodreadsId != null && report.Author != null)
                {
                    toAddAuthor = ProcessAuthorReport(importList, report, listExclusions, authorsToAdd);
                }

                var toAdd = new Book
                {
                    ForeignBookId = report.BookGoodreadsId,
                    Monitored = monitored,
                    AnyEditionOk = true,
                    Editions = new List<Edition>(),
                    Author = toAddAuthor,
                    AddOptions = new AddBookOptions
                    {
                        // Only search for new book for existing authors
                        // New author searches are triggered by SearchForMissingBooks
                        SearchForNewBook = importList.ShouldSearch && toAddAuthor.Id > 0
                    }
                };

                if (report.EditionGoodreadsId.IsNotNullOrWhiteSpace())
                {
                    toAdd.Editions.Value.Add(new Edition
                    {
                        ForeignEditionId = report.EditionGoodreadsId,
                        Monitored = true
                    });
                }

                if (importList.ShouldMonitor == ImportListMonitorType.SpecificBook && toAddAuthor.AddOptions != null)
                {
                    Debug.Assert(toAddAuthor.Id == 0, "new author added but ID is not 0");
                    toAddAuthor.AddOptions.BooksToMonitor.Add(toAdd.ForeignBookId);
                }

                booksToAdd.Add(toAdd);
            }
        }

        private void MapAuthorReport(ImportListItemInfo report)
        {
            var mappedBook = _goodreadsSearchProxy.Search(report.Author).FirstOrDefault();

            if (mappedBook == null)
            {
                _logger.Trace($"Nothing found for {report.Author}");
                return;
            }

            _logger.Trace($"Mapped {report.Author} to [{mappedBook.Author.Name}]");

            report.Author = mappedBook.Author.Name;
            report.AuthorGoodreadsId = mappedBook.Author.Id.ToString();
        }

        private Author ProcessAuthorReport(ImportListDefinition importList, ImportListItemInfo report, List<ImportListExclusion> listExclusions, List<Author> authorsToAdd)
        {
            if (report.AuthorGoodreadsId == null)
            {
                return null;
            }

            // Check to see if author in DB
            var existingAuthor = _authorService.FindById(report.AuthorGoodreadsId);

            // Check to see if author excluded
            var excludedAuthor = listExclusions.SingleOrDefault(s => s.ForeignId == report.AuthorGoodreadsId);

            // Check to see if author in import
            var existingImportAuthor = authorsToAdd.Find(i => i.ForeignAuthorId == report.AuthorGoodreadsId);

            if (excludedAuthor != null)
            {
                _logger.Debug("{0} [{1}] Rejected due to list exclusion", report.AuthorGoodreadsId, report.Author);
                return null;
            }

            if (existingAuthor != null)
            {
                _logger.Debug("{0} [{1}] Rejected, Author Exists in DB.  Ensuring Author monitored", report.AuthorGoodreadsId, report.Author);

                if (importList.ShouldMonitorExisting && !existingAuthor.Monitored)
                {
                    existingAuthor.Monitored = true;
                    _authorService.UpdateAuthor(existingAuthor);
                }

                return existingAuthor;
            }

            if (existingImportAuthor != null)
            {
                _logger.Debug("{0} [{1}] Rejected, Author Exists in Import.", report.AuthorGoodreadsId, report.Author);

                return existingImportAuthor;
            }

            var monitored = importList.ShouldMonitor != ImportListMonitorType.None;

            var toAdd = new Author
            {
                Metadata = new AuthorMetadata
                {
                    ForeignAuthorId = report.AuthorGoodreadsId,
                    Name = report.Author
                },
                Monitored = monitored,
                MonitorNewItems = importList.MonitorNewItems,
                RootFolderPath = importList.RootFolderPath,
                QualityProfileId = importList.ProfileId,
                MetadataProfileId = importList.MetadataProfileId,
                Tags = importList.Tags,
                AddOptions = new AddAuthorOptions
                {
                    SearchForMissingBooks = importList.ShouldSearch,
                    Monitored = monitored,
                    Monitor = monitored ? MonitorTypes.All : MonitorTypes.None
                }
            };

            authorsToAdd.Add(toAdd);

            return toAdd;
        }

        public void Execute(ImportListSyncCommand message)
        {
            var processed = message.DefinitionId.HasValue ? SyncList(_importListFactory.Get(message.DefinitionId.Value)) : SyncAll();

            _eventAggregator.PublishEvent(new ImportListSyncCompleteEvent(processed));
        }
    }
}
