using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Books;
using NzbDrone.Core.Books.Calibre;
using NzbDrone.Core.MediaCover;

namespace NzbDrone.Core.MetadataSource.OpenLibrary
{
    public static class OpenLibraryMapper
    {
        public const string SiteUrl = "https://openlibrary.org";
        private const string CoverUrl = "https://covers.openlibrary.org";

        private static readonly Regex YearRegex = new Regex(@"\b(1[0-9]{3}|20[0-9]{2})\b", RegexOptions.Compiled);
        private static readonly Regex EbookRegex = new Regex(@"e-?book|kindle|epub|electronic|digital", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly string[] DateFormats =
        {
            "yyyy-MM-dd", "yyyy-MM", "MMMM d, yyyy", "MMM d, yyyy", "d MMMM yyyy", "d MMM yyyy", "MMMM yyyy", "MMM yyyy", "yyyy"
        };

        // "/authors/OL25712A" -> "OL25712A"
        public static string ToId(string key)
        {
            return key.IsNullOrWhiteSpace() ? null : key.Trim().TrimEnd('/').Split('/').Last();
        }

        public static AuthorMetadata MapAuthor(OpenLibraryAuthorResource resource)
        {
            var id = ToId(resource.Key);
            var metadata = MapAuthor(id, resource.Name);

            metadata.Overview = resource.Bio;
            metadata.Aliases = resource.AlternateNames?.Where(x => x.IsNotNullOrWhiteSpace()).Distinct().ToList() ?? new List<string>();
            metadata.Born = ParseDate(resource.BirthDate);
            metadata.Died = ParseDate(resource.DeathDate);
            metadata.Status = resource.DeathDate.IsNotNullOrWhiteSpace() ? AuthorStatusType.Ended : AuthorStatusType.Continuing;

            var photo = resource.Photos?.FirstOrDefault(x => x > 0) ?? 0;

            metadata.Images.Clear();

            if (photo > 0)
            {
                metadata.Images.Add(new MediaCover.MediaCover { Url = $"{CoverUrl}/a/id/{photo}-L.jpg", CoverType = MediaCoverTypes.Poster });
            }

            return metadata;
        }

        // Author as far as a search result describes them
        public static AuthorMetadata MapAuthor(string id, string name)
        {
            var metadata = new AuthorMetadata
            {
                ForeignAuthorId = id,
                TitleSlug = id,
                Name = (name ?? string.Empty).CleanSpaces(),
                Ratings = new Ratings { Votes = 0, Value = 0 },
                Status = AuthorStatusType.Continuing
            };

            metadata.SortName = metadata.Name.ToLower();
            metadata.NameLastFirst = metadata.Name.ToLastFirst();
            metadata.SortNameLastFirst = metadata.NameLastFirst.ToLower();

            // default=false answers 404 instead of a blank picture when the author has no photo
            metadata.Images.Add(new MediaCover.MediaCover { Url = $"{CoverUrl}/a/olid/{id}-L.jpg?default=false", CoverType = MediaCoverTypes.Poster });
            metadata.Links.Add(new Links { Url = $"{SiteUrl}/authors/{id}", Name = "Open Library" });

            return metadata;
        }

        public static AuthorMetadata MapAuthor(OpenLibraryAuthorSearchDoc doc)
        {
            var metadata = MapAuthor(ToId(doc.Key), doc.Name);

            metadata.Born = ParseDate(doc.BirthDate);
            metadata.Died = ParseDate(doc.DeathDate);
            metadata.Status = doc.DeathDate.IsNotNullOrWhiteSpace() ? AuthorStatusType.Ended : AuthorStatusType.Continuing;
            metadata.Ratings = MapRatings(doc.RatingsAverage, doc.RatingsCount);

            if (doc.TopWork.IsNotNullOrWhiteSpace())
            {
                metadata.Overview = doc.WorkCount > 1 ? $"Author of {doc.TopWork} and {doc.WorkCount - 1} other works." : $"Author of {doc.TopWork}.";
            }

            return metadata;
        }

        public static string GetPrimaryAuthorId(OpenLibraryWorkResource work)
        {
            return ToId(work.Authors?.FirstOrDefault(x => x?.Author?.Key != null)?.Author.Key);
        }

        // stats is the search record of the work, which is the only place ratings are listed in bulk
        public static Book MapWork(OpenLibraryWorkResource work, OpenLibrarySearchDoc stats, IEnumerable<OpenLibraryEditionResource> editions)
        {
            var id = ToId(work.Key);
            var ratings = MapRatings(stats?.RatingsAverage, stats?.RatingsCount);

            var book = new Book
            {
                ForeignBookId = id,
                TitleSlug = id,
                Title = work.Title.CleanSpaces(),
                CleanTitle = Parser.Parser.CleanAuthorName(work.Title),
                Genres = work.Subjects?.Where(x => x.IsNotNullOrWhiteSpace()).Take(10).ToList() ?? new List<string>(),
                RelatedBooks = new List<int>(),
                Ratings = ratings,
                AnyEditionOk = true,
                SeriesLinks = new List<SeriesBookLink>()
            };

            book.Links.Add(new Links { Url = $"{SiteUrl}/works/{id}", Name = "Open Library" });

            var mapped = (editions ?? Enumerable.Empty<OpenLibraryEditionResource>())
                .Where(x => x?.Key != null && x.Title.IsNotNullOrWhiteSpace())
                .Select(x => MapEdition(x, work, ratings))
                .DistinctBy(x => x.ForeignEditionId)
                .ToList();

            // Open Library has no per edition popularity, so put the edition that describes the work best first
            // and monitor that one. Later ties on rating are then resolved in the same order.
            mapped = mapped.OrderByDescending(x => ScoreEdition(x, book.Title)).ThenBy(x => x.ForeignEditionId, StringComparer.Ordinal).ToList();

            if (mapped.Any())
            {
                mapped[0].Monitored = true;
            }

            book.Editions = mapped;
            book.ReleaseDate = GetReleaseDate(work.FirstPublishDate, stats?.FirstPublishYear, mapped);

            return book;
        }

        public static Edition MapEdition(OpenLibraryEditionResource resource, OpenLibraryWorkResource work, Ratings ratings)
        {
            var id = ToId(resource.Key);

            var edition = new Edition
            {
                ForeignEditionId = id,
                TitleSlug = id,
                Title = resource.Title.CleanSpaces(),
                Isbn13 = GetIsbn13(resource.Isbn13, resource.Isbn10),
                Asin = GetAsin(resource),
                Language = ToId(resource.Languages?.FirstOrDefault()?.Key),
                Overview = resource.Description.IsNotNullOrWhiteSpace() ? resource.Description : work?.Description,
                Format = resource.PhysicalFormat,
                IsEbook = resource.PhysicalFormat.IsNotNullOrWhiteSpace() && EbookRegex.IsMatch(resource.PhysicalFormat),
                Disambiguation = resource.EditionName,
                Publisher = resource.Publishers?.FirstOrDefault(),
                PageCount = Math.Max(0, resource.NumberOfPages ?? 0),
                ReleaseDate = ParseDate(resource.PublishDate),
                Ratings = new Ratings { Votes = ratings.Votes, Value = ratings.Value }
            };

            AddCover(edition, resource.Covers?.FirstOrDefault(x => x > 0) ?? work?.Covers?.FirstOrDefault(x => x > 0));
            edition.Links.Add(new Links { Url = $"{SiteUrl}/books/{id}", Name = "Open Library" });

            return edition;
        }

        // A search result: the work with the one edition that matched best
        public static Book MapSearchDoc(OpenLibrarySearchDoc doc, string preferredLanguage = null)
        {
            var searchEdition = doc.Editions?.Docs?.FirstOrDefault(x => x?.Key != null);
            var authorId = ToId(doc.AuthorKey?.FirstOrDefault());

            if (doc.Key == null || doc.Title.IsNullOrWhiteSpace() || searchEdition == null || authorId == null)
            {
                return null;
            }

            var id = ToId(doc.Key);
            var editionId = ToId(searchEdition.Key);
            var ratings = MapRatings(doc.RatingsAverage, doc.RatingsCount);

            var edition = new Edition
            {
                ForeignEditionId = editionId,
                TitleSlug = editionId,
                Title = (searchEdition.Title.IsNotNullOrWhiteSpace() ? searchEdition.Title : doc.Title).CleanSpaces(),
                Isbn13 = GetIsbn13(searchEdition.Isbn, searchEdition.Isbn),
                Language = searchEdition.Language?.FirstOrDefault(),
                Publisher = searchEdition.Publisher?.FirstOrDefault(),
                ReleaseDate = ParseDate(searchEdition.PublishDate?.FirstOrDefault()),
                Ratings = new Ratings { Votes = ratings.Votes, Value = ratings.Value },
                Monitored = true
            };

            AddCover(edition, searchEdition.CoverId);
            edition.Links.Add(new Links { Url = $"{SiteUrl}/books/{editionId}", Name = "Open Library" });

            var book = new Book
            {
                ForeignBookId = id,
                TitleSlug = id,
                Title = doc.Title.CleanSpaces(),
                CleanTitle = Parser.Parser.CleanAuthorName(doc.Title),
                Genres = new List<string>(),
                RelatedBooks = new List<int>(),
                Ratings = ratings,
                AnyEditionOk = true,
                SeriesLinks = new List<SeriesBookLink>(),
                Editions = new List<Edition> { edition }
            };

            // The work's own title is in whatever language it was first catalogued in. When the edition
            // is in the language the library wants, its title is the one people will recognise.
            if (preferredLanguage != null && edition.Language.CanonicalizeLanguage() == preferredLanguage && edition.Title.IsNotNullOrWhiteSpace())
            {
                book.Title = edition.Title;
                book.CleanTitle = Parser.Parser.CleanAuthorName(edition.Title);
            }

            book.ReleaseDate = GetReleaseDate(null, doc.FirstPublishYear, book.Editions.Value);
            book.Links.Add(new Links { Url = $"{SiteUrl}/works/{id}", Name = "Open Library" });

            return book;
        }

        public static Ratings MapRatings(double? average, int? count)
        {
            return new Ratings
            {
                Votes = Math.Max(0, count ?? 0),
                Value = count > 0 && average > 0 ? Math.Round((decimal)average.Value, 2) : 0
            };
        }

        // Open Library dates are free text: "1989", "June 1, 2010", "Nov 1989", "2010-06-01"
        public static DateTime? ParseDate(string value)
        {
            if (value.IsNullOrWhiteSpace())
            {
                return null;
            }

            value = value.Trim();

            if (DateTime.TryParseExact(value, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var exact))
            {
                return exact;
            }

            var year = YearRegex.Match(value);

            return year.Success ? new DateTime(int.Parse(year.Value), 1, 1, 0, 0, 0, DateTimeKind.Utc) : null;
        }

        public static string GetIsbn13(IEnumerable<string> isbn13, IEnumerable<string> isbn10)
        {
            var direct = isbn13?.Select(Clean).FirstOrDefault(x => x.Length == 13);

            if (direct != null)
            {
                return direct;
            }

            var ten = isbn10?.Select(Clean).FirstOrDefault(x => x.Length == 10);

            if (ten == null)
            {
                return null;
            }

            var body = "978" + ten.Substring(0, 9);

            if (!body.All(char.IsDigit))
            {
                return null;
            }

            var sum = body.Select((c, i) => (c - '0') * (i % 2 == 0 ? 1 : 3)).Sum();

            return body + ((10 - (sum % 10)) % 10);
        }

        private static string Clean(string isbn)
        {
            return new string((isbn ?? string.Empty).Where(c => char.IsDigit(c) || c == 'X' || c == 'x').ToArray()).ToUpperInvariant();
        }

        private static string GetAsin(OpenLibraryEditionResource resource)
        {
            if (resource.Identifiers == null)
            {
                return null;
            }

            foreach (var key in new[] { "amazon", "amazon.com", "amazon.co.uk", "amazon.de" })
            {
                if (resource.Identifiers.TryGetValue(key, out var values))
                {
                    var asin = values?.FirstOrDefault(x => x.IsNotNullOrWhiteSpace());

                    if (asin != null)
                    {
                        return asin.Trim();
                    }
                }
            }

            return null;
        }

        private static void AddCover(Edition edition, long? coverId)
        {
            if (coverId > 0)
            {
                edition.Images.Add(new MediaCover.MediaCover { Url = $"{CoverUrl}/b/id/{coverId}-L.jpg", CoverType = MediaCoverTypes.Cover });
            }
        }

        private static int ScoreEdition(Edition edition, string workTitle)
        {
            var score = 0;

            // Same title as the work means same language as the work in nearly every case
            if (string.Equals(edition.Title, workTitle, StringComparison.InvariantCultureIgnoreCase))
            {
                score += 8;
            }

            score += edition.Isbn13.IsNotNullOrWhiteSpace() ? 4 : 0;
            score += edition.Images.Any() ? 2 : 0;
            score += edition.PageCount > 0 ? 1 : 0;

            return score;
        }

        private static DateTime? GetReleaseDate(string firstPublishDate, int? firstPublishYear, List<Edition> editions)
        {
            var parsed = ParseDate(firstPublishDate);

            if (parsed.HasValue)
            {
                return parsed;
            }

            var dates = editions.Where(x => x.ReleaseDate.HasValue).Select(x => x.ReleaseDate.Value).ToList();

            // An edition from the first year usually knows the day, the search index only the year
            if (firstPublishYear > 0)
            {
                var sameYear = dates.Where(x => x.Year == firstPublishYear && (x.Month != 1 || x.Day != 1)).ToList();

                return sameYear.Any() ? sameYear.Min() : new DateTime(firstPublishYear.Value, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            }

            return dates.Any() ? dates.Min() : null;
        }
    }
}
