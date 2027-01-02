using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Common.Cache;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Books;
using NzbDrone.Core.Books.Magazines;
using NzbDrone.Core.Books.Unlisted;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles.BookImport.Identification
{
    public interface IMakeUnlistedBooks
    {
        // The book for files of the library that no candidate fits, made from their own tags.
        // Null when this is switched off, or when the files do not name an author and a title.
        Edition FromTags(LocalEdition localEdition, bool addNewAuthors);

        bool IsOn { get; }
    }

    public class UnlistedBookService : IMakeUnlistedBooks
    {
        private static readonly HashSet<string> NoAuthor = new HashSet<string>
        {
            "unknown", "unknown author", "unbekannt", "unbekannter autor", "various", "various authors", "diverse", "diverse autoren", "anonymous", "anonym", "n a", "author", "autor"
        };

        private readonly IConfigService _configService;
        private readonly IAuthorService _authorService;
        private readonly IBookService _bookService;
        private readonly ICached<Dictionary<string, List<Author>>> _authorCache;
        private readonly Logger _logger;

        public UnlistedBookService(IConfigService configService,
                                   IAuthorService authorService,
                                   IBookService bookService,
                                   ICacheManager cacheManager,
                                   Logger logger)
        {
            _configService = configService;
            _authorService = authorService;
            _bookService = bookService;
            _authorCache = cacheManager.GetCache<Dictionary<string, List<Author>>>(GetType());
            _logger = logger;
        }

        public bool IsOn => _configService.AddUnlistedBooks;

        public Edition FromTags(LocalEdition localEdition, bool addNewAuthors)
        {
            if (!IsOn || localEdition.NewDownload || !localEdition.LocalBooks.Any())
            {
                return null;
            }

            var title = localEdition.LocalBooks.MostCommon(x => x.FileTrackInfo?.BookTitle)?.Trim();
            var authorName = GetAuthorName(localEdition.LocalBooks);

            if (title.IsNullOrWhiteSpace() || authorName == null || Magazine.Words(title).Count == 0)
            {
                _logger.Debug("The files name no author or no title, cannot add them as a book of their own: {0}", localEdition);
                return null;
            }

            var author = FindLibraryAuthor(authorName);

            if (author == null)
            {
                if (!addNewAuthors)
                {
                    return null;
                }

                author = UnlistedBook.NewAuthor(authorName);
            }

            var edition = UnlistedBook.NewEdition(author, title);

            // Another file of the same book, in another format, may have made it already
            var existing = _bookService.FindById(edition.ForeignEditionId);

            if (existing != null)
            {
                var existingEdition = existing.Editions.Value.FirstOrDefault(x => x.ForeignEditionId == edition.ForeignEditionId);

                if (existingEdition != null)
                {
                    existingEdition.Book = existing;
                    return existingEdition;
                }
            }

            edition.Isbn13 = localEdition.LocalBooks.MostCommon(x => x.FileTrackInfo?.Isbn);
            edition.Asin = localEdition.LocalBooks.MostCommon(x => x.FileTrackInfo?.Asin);
            edition.Language = localEdition.LocalBooks.MostCommon(x => x.FileTrackInfo?.Language);
            edition.Publisher = localEdition.LocalBooks.MostCommon(x => x.FileTrackInfo?.Publisher);

            var year = localEdition.LocalBooks.MostCommon(x => x.FileTrackInfo?.Year ?? 0);

            if (year > 0 && year < 9999)
            {
                edition.ReleaseDate = new DateTime((int)year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                edition.Book.Value.ReleaseDate = edition.ReleaseDate;
            }

            _logger.Debug("No metadata found for '{0}' by '{1}', adding it from the tags of the file under {2}",
                          title,
                          authorName,
                          author.Id > 0 ? author.Name : "a new author");

            return edition;
        }

        // "Rowling, Joanne K." is "Joanne K. Rowling". Of several authors the first is taken.
        private static string GetAuthorName(List<LocalBook> files)
        {
            var names = files.Select(x => x.FileTrackInfo?.Authors?.FirstOrDefault(a => a.IsNotNullOrWhiteSpace()))
                             .Where(x => x != null)
                             .ToList();

            if (!names.Any())
            {
                return null;
            }

            var name = names.MostCommon().Trim();

            if (name.Contains(','))
            {
                var split = name.Split(',', 2).Select(x => x.Trim()).ToList();

                if (!split[0].Contains(' ') && split[1].Length > 0)
                {
                    name = split[1] + " " + split[0];
                }
            }

            var folded = MatchText.Fold(name);

            return folded.Length < 2 || NoAuthor.Contains(folded) ? null : name;
        }

        // The author of that very name, or else the only one it can stand for: "Joanne K. Rowling" for "J. K. Rowling"
        private Author FindLibraryAuthor(string name)
        {
            var authors = _authorCache.Get("all",
                () => _authorService.GetAllAuthors()
                                    .Where(x => !x.IsMagazine())
                                    .GroupBy(x => MatchText.Fold(x.Name))
                                    .ToDictionary(x => x.Key, x => x.ToList()),
                TimeSpan.FromSeconds(30));

            if (authors.TryGetValue(MatchText.Fold(name), out var sameName))
            {
                // Prefer the author the metadata source knows over one made from files
                return sameName.OrderBy(x => x.IsUnlisted()).First();
            }

            var similar = authors.Values.SelectMany(x => x).Where(x => MatchText.IsSameAuthor(name, x.Name)).Take(2).ToList();

            return similar.Count == 1 ? similar[0] : null;
        }
    }
}
