using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Books;
using NzbDrone.Core.MetadataSource.Hardcover;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MetadataSource.Hardcover
{
    // books.json is written by hand from Hardcover's published schema, it is not a recorded response
    [TestFixture]
    public class HardcoverMapperFixture : CoreTest
    {
        private static HardcoverBookResource LoadBook(int id)
        {
            var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "Files", "Hardcover", "books.json");
            var response = JsonSerializer.Deserialize<HardcoverResponse<HardcoverData>>(File.ReadAllText(path));

            return response.Data.Books.Single(x => x.Id == id);
        }

        [Test]
        public void should_map_book()
        {
            var book = HardcoverMapper.MapBook(LoadBook(427578));

            book.ForeignBookId.Should().Be("hc-427578");
            book.TitleSlug.Should().Be("hc-427578");
            book.Title.Should().Be("Project Hail Mary");
            book.ReleaseDate.Should().Be(new DateTime(2021, 5, 4, 0, 0, 0, DateTimeKind.Utc));
            book.Ratings.Votes.Should().Be(18234);
            book.Ratings.Value.Should().Be(4.52m);
            book.Genres.Should().Equal("Science fiction", "Fiction");
            book.Links.Should().ContainSingle().Which.Url.Should().Be("https://hardcover.app/books/project-hail-mary");
        }

        [Test]
        public void should_monitor_most_read_edition()
        {
            var editions = HardcoverMapper.MapBook(LoadBook(427578)).Editions.Value;

            editions.Should().HaveCount(2);
            editions.Count(x => x.Monitored).Should().Be(1);
            editions.First().ForeignEditionId.Should().Be("hc-30405275");
            editions.First().Monitored.Should().BeTrue();
        }

        [Test]
        public void should_map_edition()
        {
            var edition = HardcoverMapper.MapBook(LoadBook(427578)).Editions.Value.Single(x => x.ForeignEditionId == "hc-30405274");

            edition.Title.Should().Be("Project Hail Mary");
            edition.Isbn13.Should().Be("9780593135204");
            edition.Asin.Should().BeNull();
            edition.Language.Should().Be("eng");
            edition.Publisher.Should().Be("Ballantine Books");
            edition.PageCount.Should().Be(476);
            edition.Format.Should().Be("Hardcover");
            edition.IsEbook.Should().BeFalse();
            edition.Overview.Should().StartWith("A lone astronaut");
            edition.Ratings.Value.Should().Be(4.55m);
            edition.Ratings.Votes.Should().Be(9120);
            edition.Images.Should().ContainSingle().Which.Url.Should().Be("https://assets.hardcover.app/editions/30405274/cover.jpg");
        }

        [Test]
        public void should_fill_edition_gaps_from_book()
        {
            var edition = HardcoverMapper.MapBook(LoadBook(427578)).Editions.Value.Single(x => x.ForeignEditionId == "hc-30405275");

            edition.Title.Should().Be("Project Hail Mary");
            edition.Asin.Should().Be("B08FHBV4ZX");
            edition.Isbn13.Should().BeNull();
            edition.IsEbook.Should().BeTrue();
            edition.Disambiguation.Should().Be("Kindle Edition");
            edition.Language.Should().BeNull();
            edition.PageCount.Should().Be(0);
            edition.Ratings.Value.Should().Be(4.52m);
            edition.Images.Should().ContainSingle().Which.Url.Should().Be("https://assets.hardcover.app/books/427578/cover.jpg");
        }

        [Test]
        public void should_cope_with_sparse_book()
        {
            var book = HardcoverMapper.MapBook(LoadBook(369893));

            book.Ratings.Votes.Should().Be(0);
            book.Ratings.Value.Should().Be(0);
            book.Genres.Should().BeEmpty();

            // no date on the book, so the earliest edition decides
            book.ReleaseDate.Should().Be(new DateTime(1989, 11, 1, 0, 0, 0, DateTimeKind.Utc));

            var edition = book.Editions.Value.Single();

            edition.Isbn13.Should().Be("9780061020643");
            edition.Language.Should().Be("en");
            edition.Format.Should().Be("Mass Market Paperback");
        }

        [Test]
        public void should_map_author()
        {
            var resource = LoadBook(369893);
            var author = HardcoverMapper.MapAuthor(HardcoverMapper.GetPrimaryAuthor(resource));

            author.ForeignAuthorId.Should().Be("hc-99");
            author.Name.Should().Be("Terry Pratchett");
            author.Born.Should().Be(new DateTime(1948, 4, 28, 0, 0, 0, DateTimeKind.Utc));
            author.Status.Should().Be(AuthorStatusType.Ended);
            author.Links.Should().ContainSingle().Which.Url.Should().Be("https://hardcover.app/authors/terry-pratchett");
            author.Images.Should().BeEmpty();
        }

        [Test]
        public void should_map_living_author_with_aliases()
        {
            var author = HardcoverMapper.MapAuthor(HardcoverMapper.GetPrimaryAuthor(LoadBook(427578)));

            author.Status.Should().Be(AuthorStatusType.Continuing);
            author.Aliases.Should().Equal("Andrew Taylor Weir");
            author.Images.Should().ContainSingle();
        }

        [Test]
        public void should_map_series_with_featured_series_as_primary()
        {
            var resource = LoadBook(369893);
            var book = HardcoverMapper.MapBook(resource);

            var series = HardcoverMapper.MapSeries(new[] { Tuple.Create(book, resource) });

            series.Should().HaveCount(2);
            book.SeriesLinks.Value.Should().HaveCount(2);

            var primary = book.SeriesLinks.Value.Single(x => x.IsPrimary);

            primary.Series.Value.Title.Should().Be("Discworld");
            primary.Series.Value.ForeignSeriesId.Should().Be("hc-400");
            primary.Position.Should().Be("8");
            primary.SeriesPosition.Should().Be(1);
        }

        [Test]
        public void should_read_ids_as_numbers_or_text()
        {
            using var doc = JsonDocument.Parse("[427578, \"369893\", 427578, null, \"x\"]");

            HardcoverMapper.GetIds(doc.RootElement).Should().Equal(427578, 369893);
        }
    }
}
