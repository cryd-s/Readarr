using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Books;
using NzbDrone.Core.MediaCover;
using NzbDrone.Core.MetadataSource.OpenLibrary;

namespace NzbDrone.Core.MetadataSource.Hardcover
{
    public static class HardcoverMapper
    {
        public const string SiteUrl = "https://hardcover.app";

        private const int EbookFormat = 4;

        public static AuthorMetadata MapAuthor(HardcoverAuthorResource resource)
        {
            var id = ForeignIds.ToHardcover(resource.Id);

            var metadata = new AuthorMetadata
            {
                ForeignAuthorId = id,
                TitleSlug = id,
                Name = (resource.Name ?? string.Empty).CleanSpaces(),
                Overview = resource.Bio,
                Born = ParseDate(resource.BornDate),
                Died = ParseDate(resource.DeathDate),
                Status = resource.DeathDate.IsNotNullOrWhiteSpace() ? AuthorStatusType.Ended : AuthorStatusType.Continuing,
                Aliases = GetStrings(resource.AlternateNames),
                Ratings = new Ratings { Votes = 0, Value = 0 }
            };

            metadata.SortName = metadata.Name.ToLower();
            metadata.NameLastFirst = metadata.Name.ToLastFirst();
            metadata.SortNameLastFirst = metadata.NameLastFirst.ToLower();

            if (resource.Image?.Url.IsNotNullOrWhiteSpace() == true)
            {
                metadata.Images.Add(new MediaCover.MediaCover { Url = resource.Image.Url, CoverType = MediaCoverTypes.Poster });
            }

            if (resource.Slug.IsNotNullOrWhiteSpace())
            {
                metadata.Links.Add(new Links { Url = $"{SiteUrl}/authors/{resource.Slug}", Name = "Hardcover" });
            }

            return metadata;
        }

        // The author a book is filed under: the first one credited as author
        public static HardcoverAuthorResource GetPrimaryAuthor(HardcoverBookResource book)
        {
            return book.Contributions?.Select(x => x?.Author).FirstOrDefault(x => x != null && x.Name.IsNotNullOrWhiteSpace());
        }

        public static Book MapBook(HardcoverBookResource resource)
        {
            var id = ForeignIds.ToHardcover(resource.Id);
            var ratings = new Ratings { Votes = Math.Max(0, resource.RatingsCount ?? 0), Value = GetDecimal(resource.Rating) };

            var book = new Book
            {
                ForeignBookId = id,
                TitleSlug = id,
                Title = (resource.Title ?? string.Empty).CleanSpaces(),
                CleanTitle = Parser.Parser.CleanAuthorName(resource.Title ?? string.Empty),
                ReleaseDate = ParseDate(resource.ReleaseDate),
                Genres = GetGenres(resource.CachedTags),
                RelatedBooks = new List<int>(),
                Ratings = ratings,
                AnyEditionOk = true,
                SeriesLinks = new List<SeriesBookLink>()
            };

            if (resource.Slug.IsNotNullOrWhiteSpace())
            {
                book.Links.Add(new Links { Url = $"{SiteUrl}/books/{resource.Slug}", Name = "Hardcover" });
            }

            // Most read edition first; that one is monitored
            var editions = (resource.Editions ?? new List<HardcoverEditionResource>())
                .Where(x => x != null && x.Id > 0)
                .OrderByDescending(x => x.UsersCount ?? 0)
                .ThenBy(x => x.Id)
                .Select(x => MapEdition(x, resource, ratings))
                .DistinctBy(x => x.ForeignEditionId)
                .ToList();

            if (editions.Any())
            {
                editions[0].Monitored = true;
            }

            book.Editions = editions;

            if (!book.ReleaseDate.HasValue)
            {
                var dates = editions.Where(x => x.ReleaseDate.HasValue).Select(x => x.ReleaseDate.Value).ToList();
                book.ReleaseDate = dates.Any() ? dates.Min() : null;
            }

            return book;
        }

        public static Edition MapEdition(HardcoverEditionResource resource, HardcoverBookResource book, Ratings bookRatings)
        {
            var id = ForeignIds.ToHardcover(resource.Id);
            var rating = GetDecimal(resource.Rating);

            var edition = new Edition
            {
                ForeignEditionId = id,
                TitleSlug = id,
                Title = (resource.Title.IsNotNullOrWhiteSpace() ? resource.Title : book.Title ?? string.Empty).CleanSpaces(),
                Isbn13 = OpenLibraryMapper.GetIsbn13(new[] { resource.Isbn13 }, new[] { resource.Isbn10 }),
                Asin = resource.Asin.IsNotNullOrWhiteSpace() ? resource.Asin.Trim() : null,
                Language = resource.Language?.Code3 ?? resource.Language?.Code2 ?? resource.Language?.Language,
                Overview = book.Description,
                Format = resource.EditionFormat.IsNotNullOrWhiteSpace() ? resource.EditionFormat : resource.PhysicalFormat,
                IsEbook = resource.ReadingFormatId == EbookFormat,
                Disambiguation = resource.EditionInformation,
                Publisher = resource.Publisher?.Name,
                PageCount = Math.Max(0, resource.Pages ?? 0),
                ReleaseDate = ParseDate(resource.ReleaseDate),

                // Votes carries the number of readers, which is what ranks editions of one book
                Ratings = new Ratings { Votes = Math.Max(0, resource.UsersCount ?? 0), Value = rating > 0 ? rating : bookRatings.Value }
            };

            var image = resource.Image?.Url.IsNotNullOrWhiteSpace() == true ? resource.Image.Url : book.Image?.Url;

            if (image.IsNotNullOrWhiteSpace())
            {
                edition.Images.Add(new MediaCover.MediaCover { Url = image, CoverType = MediaCoverTypes.Cover });
            }

            if (book.Slug.IsNotNullOrWhiteSpace())
            {
                edition.Links.Add(new Links { Url = $"{SiteUrl}/books/{book.Slug}/editions/{resource.Id}", Name = "Hardcover" });
            }

            return edition;
        }

        // Builds the series of the given books and links both sides
        public static List<Series> MapSeries(IEnumerable<Tuple<Book, HardcoverBookResource>> books)
        {
            var result = new Dictionary<int, Series>();

            foreach (var item in books)
            {
                var links = (item.Item2.BookSeries ?? new List<HardcoverBookSeriesResource>())
                    .Where(x => x?.Series != null && x.Series.Name.IsNotNullOrWhiteSpace())
                    .OrderByDescending(x => x.Featured)
                    .ToList();

                for (var i = 0; i < links.Count; i++)
                {
                    var link = links[i];

                    if (!result.TryGetValue(link.Series.Id, out var series))
                    {
                        series = new Series
                        {
                            ForeignSeriesId = ForeignIds.ToHardcover(link.Series.Id),
                            Title = link.Series.Name.CleanSpaces(),
                            Description = link.Series.Description,
                            LinkItems = new List<SeriesBookLink>()
                        };

                        result[link.Series.Id] = series;
                    }

                    if (series.LinkItems.Value.Any(x => x.Book.Value == item.Item1))
                    {
                        continue;
                    }

                    var position = GetDouble(link.Position);

                    var seriesLink = new SeriesBookLink
                    {
                        Book = item.Item1,
                        Series = series,
                        Position = link.Details.IsNotNullOrWhiteSpace() ? link.Details : position?.ToString(CultureInfo.InvariantCulture),
                        IsPrimary = i == 0
                    };

                    series.LinkItems.Value.Add(seriesLink);
                    item.Item1.SeriesLinks.Value.Add(seriesLink);
                }
            }

            foreach (var series in result.Values)
            {
                var ordered = series.LinkItems.Value
                    .OrderBy(x => double.TryParse(x.Position, NumberStyles.Float, CultureInfo.InvariantCulture, out var position) ? position : double.MaxValue)
                    .ToList();

                for (var i = 0; i < ordered.Count; i++)
                {
                    ordered[i].SeriesPosition = i + 1;
                }

                series.LinkItems = ordered;
            }

            return result.Values.ToList();
        }

        public static List<int> GetIds(JsonElement ids)
        {
            var result = new List<int>();

            if (ids.ValueKind != JsonValueKind.Array)
            {
                return result;
            }

            foreach (var item in ids.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out var number))
                {
                    result.Add(number);
                }
                else if (item.ValueKind == JsonValueKind.String && int.TryParse(item.GetString(), out var parsed))
                {
                    result.Add(parsed);
                }
            }

            return result.Distinct().ToList();
        }

        public static DateTime? ParseDate(string value)
        {
            if (value.IsNullOrWhiteSpace())
            {
                return null;
            }

            return DateTime.TryParseExact(value.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var date)
                ? date
                : OpenLibraryMapper.ParseDate(value);
        }

        private static decimal GetDecimal(JsonElement value)
        {
            var number = GetDouble(value);

            return number > 0 ? Math.Round((decimal)number.Value, 2) : 0;
        }

        private static double? GetDouble(JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number))
            {
                return number;
            }

            if (value.ValueKind == JsonValueKind.String && double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
            {
                return parsed;
            }

            return null;
        }

        private static List<string> GetStrings(JsonElement value)
        {
            if (value.ValueKind != JsonValueKind.Array)
            {
                return new List<string>();
            }

            return value.EnumerateArray()
                .Where(x => x.ValueKind == JsonValueKind.String)
                .Select(x => x.GetString())
                .Where(x => x.IsNotNullOrWhiteSpace())
                .Distinct()
                .ToList();
        }

        // cached_tags groups tags by kind: { "Genre": [ { "tag": "Fantasy", ... } ], "Mood": [ ... ] }
        private static List<string> GetGenres(JsonElement cachedTags)
        {
            if (cachedTags.ValueKind != JsonValueKind.Object ||
                !cachedTags.TryGetProperty("Genre", out var genres) ||
                genres.ValueKind != JsonValueKind.Array)
            {
                return new List<string>();
            }

            return genres.EnumerateArray()
                .Select(x => x.ValueKind == JsonValueKind.Object && x.TryGetProperty("tag", out var tag) && tag.ValueKind == JsonValueKind.String ? tag.GetString() : null)
                .Where(x => x.IsNotNullOrWhiteSpace())
                .Distinct()
                .Take(10)
                .ToList();
        }
    }
}
