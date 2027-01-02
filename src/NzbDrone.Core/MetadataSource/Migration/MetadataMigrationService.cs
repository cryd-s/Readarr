using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Instrumentation.Extensions;
using NzbDrone.Core.Backup;
using NzbDrone.Core.Books;
using NzbDrone.Core.Books.Calibre;
using NzbDrone.Core.Books.Commands;
using NzbDrone.Core.Books.Magazines;
using NzbDrone.Core.Books.Unlisted;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Profiles.Metadata;

namespace NzbDrone.Core.MetadataSource.Migration
{
    public interface IMetadataMigrationService
    {
        MetadataMigrationState GetState();
    }

    // Authors added before this fork carry Goodreads ids, and the server that answers for those only knows
    // what it has cached. This moves such authors to the configured metadata source: it finds the same author
    // there, pairs up the books and editions, and rewrites the ids in place. Files, history, monitoring and
    // paths hang on the database rows, which stay, so they are kept. A refresh then brings the new metadata.
    public class MetadataMigrationService : IMetadataMigrationService,
        IExecute<PreviewMetadataMigrationCommand>,
        IExecute<ApplyMetadataMigrationCommand>
    {
        private const int MaxCandidates = 3;

        private readonly Dictionary<MetadataProviderType, IMetadataProvider> _providers;
        private readonly IConfigService _configService;
        private readonly IAuthorService _authorService;
        private readonly IBookService _bookService;
        private readonly IEditionService _editionService;
        private readonly IAuthorMetadataRepository _authorMetadataRepository;
        private readonly IMediaFileService _mediaFileService;
        private readonly IMetadataProfileService _metadataProfileService;
        private readonly IBackupService _backupService;
        private readonly IManageCommandQueue _commandQueueManager;
        private readonly Logger _logger;

        private readonly object _lock = new object();
        private MetadataMigrationState _state = new MetadataMigrationState();

        public MetadataMigrationService(IEnumerable<IMetadataProvider> providers,
                                        IConfigService configService,
                                        IAuthorService authorService,
                                        IBookService bookService,
                                        IEditionService editionService,
                                        IAuthorMetadataRepository authorMetadataRepository,
                                        IMediaFileService mediaFileService,
                                        IMetadataProfileService metadataProfileService,
                                        IBackupService backupService,
                                        IManageCommandQueue commandQueueManager,
                                        Logger logger)
        {
            _providers = providers.ToDictionary(x => x.Type);
            _configService = configService;
            _authorService = authorService;
            _bookService = bookService;
            _editionService = editionService;
            _authorMetadataRepository = authorMetadataRepository;
            _mediaFileService = mediaFileService;
            _metadataProfileService = metadataProfileService;
            _backupService = backupService;
            _commandQueueManager = commandQueueManager;
            _logger = logger;
        }

        public MetadataMigrationState GetState()
        {
            var remaining = GetGoodreadsAuthors().Count;

            lock (_lock)
            {
                return new MetadataMigrationState
                {
                    Running = _state.Running,
                    Applying = _state.Applying,
                    Target = _state.Items.Any() || _state.Running ? _state.Target : _configService.MetadataProvider,
                    Total = _state.Total,
                    Done = _state.Done,
                    Remaining = remaining,
                    Finished = _state.Finished,
                    Message = _state.Message,
                    Items = _state.Items.ToList()
                };
            }
        }

        public void Execute(PreviewMetadataMigrationCommand message)
        {
            var target = _configService.MetadataProvider;
            var authors = GetGoodreadsAuthors();

            lock (_lock)
            {
                if (_state.Running)
                {
                    return;
                }

                _state = new MetadataMigrationState { Target = target, Total = authors.Count };

                if (target == MetadataProviderType.Goodreads)
                {
                    _state.Message = "Choose Open Library or Hardcover as metadata source first; that is where the library is moved to.";
                    _state.Finished = DateTime.UtcNow;
                    return;
                }

                _state.Running = true;
            }

            try
            {
                var provider = _providers[target];

                foreach (var author in authors)
                {
                    _logger.ProgressInfo("Looking up {0} at {1}", author.Name, target);

                    var item = new MetadataMigrationItem
                    {
                        AuthorId = author.Id,
                        AuthorName = author.Name,
                        ForeignAuthorId = author.ForeignAuthorId
                    };

                    try
                    {
                        Plan(item, author, provider);
                    }
                    catch (Exception ex)
                    {
                        _logger.Warn(ex, "Could not look up {0} at {1}: {2}", author.Name, target, ex.Message);
                        item.Status = MetadataMigrationStatus.Failed;
                        item.Message = ex.Message;
                    }

                    lock (_lock)
                    {
                        _state.Items.Add(item);
                        _state.Done++;
                    }
                }
            }
            finally
            {
                lock (_lock)
                {
                    _state.Running = false;
                    _state.Finished = DateTime.UtcNow;
                }
            }
        }

        public void Execute(ApplyMetadataMigrationCommand message)
        {
            List<MetadataMigrationItem> items;

            lock (_lock)
            {
                if (_state.Running)
                {
                    return;
                }

                items = _state.Items.Where(x => x.Status == MetadataMigrationStatus.Matched && message.AuthorIds.Contains(x.AuthorId)).ToList();

                if (!items.Any())
                {
                    return;
                }

                _state.Running = true;
                _state.Applying = true;
                _state.Total = items.Count;
                _state.Done = 0;
                _state.Message = null;
            }

            var migrated = new List<int>();

            try
            {
                // Everything below can be undone by restoring this backup
                _backupService.Backup(BackupType.Manual);

                foreach (var item in items)
                {
                    _logger.ProgressInfo("Moving {0} to {1}", item.AuthorName, item.NewForeignAuthorId);

                    try
                    {
                        Apply(item);
                        item.Status = MetadataMigrationStatus.Migrated;
                        item.Message = null;
                        migrated.Add(item.AuthorId);
                    }
                    catch (Exception ex)
                    {
                        _logger.Error(ex, "Could not move {0} to {1}: {2}", item.AuthorName, item.NewForeignAuthorId, ex.Message);
                        item.Status = MetadataMigrationStatus.Failed;
                        item.Message = ex.Message;
                    }

                    lock (_lock)
                    {
                        _state.Done++;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Moving the library to another metadata source was stopped: {0}", ex.Message);

                lock (_lock)
                {
                    _state.Message = ex.Message;
                }
            }
            finally
            {
                lock (_lock)
                {
                    _state.Running = false;
                    _state.Applying = false;
                    _state.Finished = DateTime.UtcNow;
                }

                if (migrated.Any())
                {
                    _commandQueueManager.Push(new BulkRefreshAuthorCommand(migrated));
                }
            }
        }

        private List<Author> GetGoodreadsAuthors()
        {
            return _authorService.GetAllAuthors()
                .Where(x => !x.IsMagazine() && !x.IsUnlisted() && ForeignIds.GetProvider(x.ForeignAuthorId) == MetadataProviderType.Goodreads)
                .OrderBy(x => x.Name)
                .ToList();
        }

        private void Plan(MetadataMigrationItem item, Author author, IMetadataProvider provider)
        {
            var books = _bookService.GetBooksByAuthorMetadataId(author.AuthorMetadataId);
            var editions = _editionService.GetEditionsByAuthor(author.Id).ToLookup(x => x.BookId);
            var editionsWithFiles = _mediaFileService.GetFilesByAuthor(author.Id).Where(x => x.EditionId > 0).Select(x => x.EditionId).ToHashSet();

            item.BookCount = books.Count;

            MetadataMigrationItem best = null;

            foreach (var candidate in FindCandidates(author, books, editions, provider))
            {
                var remote = provider.GetAuthorInfo(candidate);

                var attempt = new MetadataMigrationItem
                {
                    NewForeignAuthorId = remote.Metadata.Value.ForeignAuthorId,
                    NewAuthorName = remote.Metadata.Value.Name
                };

                MatchBooks(attempt, books, editions, editionsWithFiles, GetRemoteBooks(remote, author.MetadataProfileId));

                if (best == null || attempt.MatchedBookCount > best.MatchedBookCount)
                {
                    best = attempt;
                }

                // Good enough: no need to load the works of every namesake
                if (best.MatchedBookCount * 2 >= books.Count)
                {
                    break;
                }
            }

            // A shared name alone is not proof, at least one book has to agree
            if (best == null || (books.Any() && best.MatchedBookCount == 0))
            {
                item.Status = MetadataMigrationStatus.NotFound;
                item.Message = best == null
                    ? $"No author with this name or with the ISBN of one of these books at {provider.Type}"
                    : $"{provider.Type} knows an author with this name, but none of these books";
                item.UnmatchedBooks = books.Select(x => x.Title).ToList();

                return;
            }

            item.NewForeignAuthorId = best.NewForeignAuthorId;
            item.NewAuthorName = best.NewAuthorName;
            item.MatchedBookCount = best.MatchedBookCount;
            item.UnmatchedBooks = best.UnmatchedBooks;
            item.UnmatchedBooksWithFiles = best.UnmatchedBooksWithFiles;
            item.Books = best.Books;
            item.Editions = best.Editions;

            if (_authorService.FindById(item.NewForeignAuthorId) != null)
            {
                item.Status = MetadataMigrationStatus.AlreadyInLibrary;
                item.Message = $"{item.NewAuthorName} [{item.NewForeignAuthorId}] is already in the library as an author of their own. Remove one of the two to continue.";

                return;
            }

            item.Status = MetadataMigrationStatus.Matched;
        }

        // Ids of the authors in the new source that could be this one, most likely first
        private List<string> FindCandidates(Author author, List<Book> books, ILookup<int, Edition> editions, IMetadataProvider provider)
        {
            var result = provider.SearchForNewAuthor(author.Name)
                .Where(x => SameName(x.Metadata?.Value?.Name, author.Name))
                .Select(x => x.Metadata.Value.ForeignAuthorId)
                .Distinct()
                .Take(MaxCandidates)
                .ToList();

            if (result.Any())
            {
                return result;
            }

            // The name is spelled differently there (initials, transliteration): an ISBN leads to the author as well
            var isbns = books.SelectMany(x => editions[x.Id])
                .OrderByDescending(x => x.Monitored)
                .Select(x => x.Isbn13)
                .Where(x => x.IsNotNullOrWhiteSpace())
                .Distinct()
                .Take(2);

            foreach (var isbn in isbns)
            {
                var id = provider.SearchByIsbn(isbn).FirstOrDefault()?.AuthorMetadata?.Value?.ForeignAuthorId;

                if (id.IsNotNullOrWhiteSpace())
                {
                    result.Add(id);
                    break;
                }
            }

            return result;
        }

        // The books of the author in the new source: those the author's metadata profile lets through, which
        // are the ones a refresh keeps, and the others. FilterBooks thins out the editions of the books it is
        // given, so the complete lists are noted first.
        private List<RemoteBook> GetRemoteBooks(Author remote, int metadataProfileId)
        {
            var all = (remote.Books?.Value ?? new List<Book>())
                .Select(x => new RemoteBook { Book = x, Editions = x.Editions?.Value?.ToList() ?? new List<Edition>() })
                .ToList();

            var allowed = _metadataProfileService.FilterBooks(remote, metadataProfileId) ?? new List<Book>();

            foreach (var remoteBook in all)
            {
                remoteBook.Allowed = allowed.Contains(remoteBook.Book);
                remoteBook.AllowedEditions = remoteBook.Allowed
                    ? (remoteBook.Book.Editions?.Value ?? new List<Edition>()).Select(x => x.ForeignEditionId).ToHashSet()
                    : new HashSet<string>();
            }

            // The best known work first: it is the one meant when two share a title or an ISBN
            return all.OrderByDescending(x => x.Book.Ratings?.Popularity ?? 0).ToList();
        }

        private void MatchBooks(MetadataMigrationItem item, List<Book> books, ILookup<int, Edition> editions, HashSet<int> editionsWithFiles, List<RemoteBook> remoteBooks)
        {
            var byIsbn = new Dictionary<string, RemoteBook>();
            var byAsin = new Dictionary<string, RemoteBook>(StringComparer.OrdinalIgnoreCase);
            var byTitle = new Dictionary<string, RemoteBook>();

            foreach (var remoteBook in remoteBooks)
            {
                AddIfNew(byTitle, CleanTitle(remoteBook.Book.Title), remoteBook);

                foreach (var edition in remoteBook.Editions)
                {
                    AddIfNew(byIsbn, edition.Isbn13, remoteBook);
                    AddIfNew(byAsin, edition.Asin, remoteBook);
                    AddIfNew(byTitle, CleanTitle(edition.Title), remoteBook);
                }
            }

            var used = new HashSet<RemoteBook>();

            // Books with files choose first: they are the ones that must not lose their match to a namesake
            foreach (var book in books.OrderByDescending(x => editions[x.Id].Any(e => editionsWithFiles.Contains(e.Id))))
            {
                var local = editions[book.Id].ToList();
                var hasFiles = local.Any(x => editionsWithFiles.Contains(x.Id));

                bool Free(RemoteBook x) => x != null && !used.Contains(x);

                var found = local.Select(x => Find(byIsbn, x.Isbn13)).FirstOrDefault(Free) ??
                            local.Select(x => Find(byAsin, x.Asin)).FirstOrDefault(Free) ??
                            local.Select(x => x.Title).Prepend(book.Title).Select(x => Find(byTitle, CleanTitle(x))).FirstOrDefault(Free) ??
                            remoteBooks.Where(x => Free(x) && SameTitle(x.Book.Title, book.Title))
                                .OrderByDescending(x => CleanTitle(x.Book.Title).FuzzyMatch(CleanTitle(book.Title)))
                                .FirstOrDefault();

                // A refresh keeps a book with files or one added by hand whatever the profile says. Any other
                // book whose counterpart the profile filters out would be removed by it, so it is left as it is
                // and reported. Looking for a second-best counterpart instead pairs up different books.
                if (found != null && !found.Allowed && !hasFiles && book.AddOptions?.AddType != BookAddType.Manual)
                {
                    found = null;
                }

                var match = found?.Book;

                // A book that is in the library under the new id already cannot be given that id a second time
                if (match == null || _bookService.FindById(match.ForeignBookId) != null)
                {
                    item.UnmatchedBooks.Add(book.Title);

                    if (hasFiles)
                    {
                        item.UnmatchedBooksWithFiles++;
                    }

                    continue;
                }

                used.Add(found);
                item.MatchedBookCount++;
                item.Books[book.Id] = match.ForeignBookId;

                MatchEditions(item, local, editionsWithFiles, found);
            }
        }

        private static void MatchEditions(MetadataMigrationItem item, List<Edition> local, HashSet<int> editionsWithFiles, RemoteBook remote)
        {
            var free = remote.Editions.Where(x => x.ForeignEditionId.IsNotNullOrWhiteSpace()).DistinctBy(x => x.ForeignEditionId).ToList();
            var open = new List<Edition>();

            foreach (var edition in local)
            {
                var match = free.FirstOrDefault(x => edition.Isbn13.IsNotNullOrWhiteSpace() && x.Isbn13 == edition.Isbn13) ??
                            free.FirstOrDefault(x => edition.Asin.IsNotNullOrWhiteSpace() && string.Equals(x.Asin, edition.Asin, StringComparison.OrdinalIgnoreCase));

                if (match == null)
                {
                    open.Add(edition);
                    continue;
                }

                free.Remove(match);
                item.Editions[edition.Id] = match.ForeignEditionId;
            }

            // An edition that holds files or is the monitored one must survive the next refresh, which removes
            // editions the source does not list. Without a shared ISBN it takes over the closest edition there is.
            foreach (var edition in open.Where(x => x.Monitored || editionsWithFiles.Contains(x.Id)).OrderByDescending(x => editionsWithFiles.Contains(x.Id)))
            {
                var language = edition.Language.CanonicalizeLanguage();

                var match = free.OrderByDescending(x => (remote.AllowedEditions.Contains(x.ForeignEditionId) ? 8 : 0) +
                                                        (language != null && x.Language.CanonicalizeLanguage() == language ? 4 : 0) +
                                                        (x.IsEbook == edition.IsEbook ? 2 : 0) +
                                                        (x.Monitored ? 1 : 0))
                    .FirstOrDefault();

                if (match == null)
                {
                    break;
                }

                free.Remove(match);
                item.Editions[edition.Id] = match.ForeignEditionId;
            }
        }

        private void Apply(MetadataMigrationItem item)
        {
            var author = _authorService.GetAuthor(item.AuthorId);

            if (author.ForeignAuthorId != item.ForeignAuthorId)
            {
                throw new InvalidOperationException("The author has changed since the preview. Run the preview again.");
            }

            if (_authorService.FindById(item.NewForeignAuthorId) != null)
            {
                throw new InvalidOperationException($"[{item.NewForeignAuthorId}] is already in the library as an author of their own.");
            }

            // Editions first and the author last: should a step fail, the author still counts as not moved
            var editions = _editionService.GetEditionsByAuthor(author.Id);
            var moved = new List<Edition>();

            foreach (var edition in editions)
            {
                if (!item.Editions.TryGetValue(edition.Id, out var newId))
                {
                    continue;
                }

                if (edition.ForeignEditionId != newId)
                {
                    if (_editionService.GetEditionByForeignEditionId(newId) != null)
                    {
                        continue;
                    }

                    edition.ForeignEditionId = newId;
                }

                moved.Add(edition);
            }

            _editionService.UpdateMany(moved);

            // Files on an edition that found no counterpart go to one that did, so they stay with their book
            var movedIds = moved.Select(x => x.Id).ToHashSet();
            var movedByBook = moved.ToLookup(x => x.BookId);
            var bookOfEdition = editions.ToDictionary(x => x.Id, x => x.BookId);
            var files = _mediaFileService.GetFilesByAuthor(author.Id)
                .Where(x => x.EditionId > 0 && !movedIds.Contains(x.EditionId) && bookOfEdition.ContainsKey(x.EditionId))
                .ToList();
            var rehomed = new List<BookFile>();

            foreach (var file in files)
            {
                var bookId = bookOfEdition[file.EditionId];
                var target = movedByBook[bookId].FirstOrDefault(x => x.Monitored) ?? movedByBook[bookId].FirstOrDefault();

                if (target != null && item.Books.ContainsKey(bookId))
                {
                    file.EditionId = target.Id;
                    rehomed.Add(file);
                }
            }

            if (rehomed.Any())
            {
                _mediaFileService.Update(rehomed);
            }

            var books = _bookService.GetBooksByAuthorMetadataId(author.AuthorMetadataId);
            var changedBooks = new List<Book>();

            foreach (var book in books)
            {
                if (item.Books.TryGetValue(book.Id, out var newId) && book.ForeignBookId != newId && _bookService.FindById(newId) == null)
                {
                    book.ForeignBookId = newId;
                    changedBooks.Add(book);
                }
            }

            _bookService.UpdateMany(changedBooks);

            var metadata = _authorMetadataRepository.Get(author.AuthorMetadataId);
            var known = _authorMetadataRepository.FindById(new List<string> { item.NewForeignAuthorId }).FirstOrDefault();

            if (known == null)
            {
                metadata.ForeignAuthorId = item.NewForeignAuthorId;
                _authorMetadataRepository.Update(metadata);
            }
            else
            {
                // The new source's author is on record already, as co-author of somebody else's book.
                // The author and all their books continue under that record.
                books.ForEach(x => x.AuthorMetadataId = known.Id);
                _bookService.UpdateMany(books);

                author.AuthorMetadataId = known.Id;
                author.Metadata = known;
                _authorService.UpdateAuthor(author);
            }
        }

        private static void AddIfNew(Dictionary<string, RemoteBook> index, string key, RemoteBook book)
        {
            if (key.IsNotNullOrWhiteSpace() && !index.ContainsKey(key))
            {
                index.Add(key, book);
            }
        }

        private static RemoteBook Find(Dictionary<string, RemoteBook> index, string key)
        {
            return key.IsNotNullOrWhiteSpace() && index.TryGetValue(key, out var book) ? book : null;
        }

        private class RemoteBook
        {
            public Book Book { get; set; }
            public List<Edition> Editions { get; set; }
            public bool Allowed { get; set; }
            public HashSet<string> AllowedEditions { get; set; }
        }

        private static string CleanTitle(string title)
        {
            return title.IsNullOrWhiteSpace() ? null : title.RemoveBracketsAndContents().CleanAuthorName();
        }

        private static bool SameName(string a, string b)
        {
            return a.IsNotNullOrWhiteSpace() && b.IsNotNullOrWhiteSpace() && a.CleanAuthorName().FuzzyMatch(b.CleanAuthorName()) >= 0.8;
        }

        // "Dune (Dune Chronicles #1)" and "Dune" are the same book
        private static bool SameTitle(string a, string b)
        {
            var first = CleanTitle(a);
            var second = CleanTitle(b);

            if (first.IsNullOrWhiteSpace() || second.IsNullOrWhiteSpace())
            {
                return false;
            }

            if (first.FuzzyMatch(second) >= 0.8)
            {
                return true;
            }

            // With and without subtitle. A single word is not enough for that: "Dune" is also how
            // "Dune: The Graphic Novel" begins.
            var firstMain = CleanTitle(a.Split(':')[0]);
            var secondMain = CleanTitle(b.Split(':')[0]);

            var words = a.Split(':')[0].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Length;

            return firstMain.IsNotNullOrWhiteSpace() && firstMain == secondMain && words > 1 &&
                   (first.StartsWith(second) || second.StartsWith(first));
        }
    }
}
