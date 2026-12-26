using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Books;
using NzbDrone.Core.MetadataSource.OpenLibrary;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MetadataSource.OpenLibrary
{
    // The files are trimmed copies of real Open Library responses
    [TestFixture]
    public class OpenLibraryMapperFixture : CoreTest
    {
        private static T Load<T>(string file)
        {
            var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "Files", "OpenLibrary", file);

            return JsonSerializer.Deserialize<T>(File.ReadAllText(path));
        }

        private static Book MapGuardsGuards()
        {
            var work = Load<OpenLibraryWorkResource>("work.json");
            var editions = Load<OpenLibraryListResource<OpenLibraryEditionResource>>("editions.json");
            var stats = Load<OpenLibrarySearchResource<OpenLibrarySearchDoc>>("search.json").Docs.Single();

            return OpenLibraryMapper.MapWork(work, stats, editions.Entries);
        }

        [Test]
        public void should_map_author()
        {
            var author = OpenLibraryMapper.MapAuthor(Load<OpenLibraryAuthorResource>("author.json"));

            author.ForeignAuthorId.Should().Be("OL25712A");
            author.TitleSlug.Should().Be("OL25712A");
            author.Name.Should().Be("Terry Pratchett");
            author.NameLastFirst.Should().Be("Pratchett, Terry");
            author.Overview.Should().StartWith("Sir Terence David John Pratchett");
            author.Born.Should().Be(new DateTime(1948, 4, 28, 0, 0, 0, DateTimeKind.Utc));
            author.Died.Should().Be(new DateTime(2015, 3, 12, 0, 0, 0, DateTimeKind.Utc));
            author.Status.Should().Be(AuthorStatusType.Ended);
            author.Images.Should().ContainSingle().Which.Url.Should().Be("https://covers.openlibrary.org/a/id/14852573-L.jpg");
            author.Links.Should().ContainSingle().Which.Url.Should().Be("https://openlibrary.org/authors/OL25712A");
        }

        [Test]
        public void should_map_work()
        {
            var book = MapGuardsGuards();

            book.ForeignBookId.Should().Be("OL453735W");
            book.Title.Should().Be("Guards! Guards!");
            book.Ratings.Votes.Should().Be(129);
            book.Ratings.Value.Should().Be(4.36m);
            book.ReleaseDate.Value.Year.Should().Be(1989);
            book.Genres.Should().NotBeEmpty();
            book.Links.Should().ContainSingle().Which.Url.Should().Be("https://openlibrary.org/works/OL453735W");
            book.Editions.Value.Should().HaveCount(5);
        }

        [Test]
        public void should_monitor_exactly_one_edition_and_list_it_first()
        {
            var editions = MapGuardsGuards().Editions.Value;

            editions.Count(x => x.Monitored).Should().Be(1);
            editions.First().Monitored.Should().BeTrue();

            // an edition with the title of the work is preferred over a translation
            editions.First().Title.Should().BeEquivalentTo("Guards! Guards!");
            editions.Last().ForeignEditionId.Should().Be("OL63915491M");
        }

        [Test]
        public void should_map_edition()
        {
            var edition = MapGuardsGuards().Editions.Value.Single(x => x.ForeignEditionId == "OL63915491M");

            edition.Title.Should().Be("¡Guardias! ¡Guardias!");
            edition.Isbn13.Should().Be("9788497931861");
            edition.Language.Should().Be("spa");
            edition.Publisher.Should().Be("Debolsillo");
            edition.PageCount.Should().Be(400);
            edition.Format.Should().Be("Paperback");
            edition.IsEbook.Should().BeFalse();
            edition.ReleaseDate.Should().Be(new DateTime(2016, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            edition.Overview.Should().StartWith("La Guardia Nocturna");
            edition.Images.Should().ContainSingle().Which.Url.Should().Be("https://covers.openlibrary.org/b/id/15768864-L.jpg");
            edition.Links.Should().ContainSingle().Which.Url.Should().Be("https://openlibrary.org/books/OL63915491M");
        }

        [Test]
        public void should_fall_back_to_work_description_and_cover()
        {
            var edition = MapGuardsGuards().Editions.Value.Single(x => x.ForeignEditionId == "OL28477026M");

            edition.Overview.Should().StartWith("Here there be dragons");
            edition.Images.Should().ContainSingle().Which.Url.Should().Be("https://covers.openlibrary.org/b/id/13095550-L.jpg");
        }

        [Test]
        public void should_convert_isbn10_when_isbn13_is_missing()
        {
            var edition = MapGuardsGuards().Editions.Value.Single(x => x.ForeignEditionId == "OL23037704M");

            edition.Isbn13.Should().Be("9780061020643");
        }

        [Test]
        public void should_map_search_result_with_its_matched_edition()
        {
            var doc = Load<OpenLibrarySearchResource<OpenLibrarySearchDoc>>("search.json").Docs.Single();

            var book = OpenLibraryMapper.MapSearchDoc(doc);

            book.ForeignBookId.Should().Be("OL453735W");
            book.Title.Should().Be("Guards! Guards!");
            book.Ratings.Votes.Should().Be(129);

            var edition = book.Editions.Value.Should().ContainSingle().Subject;

            edition.ForeignEditionId.Should().Be("OL28477026M");
            edition.Isbn13.Should().Be("9780552166669");
            edition.Language.Should().Be("eng");
            edition.Monitored.Should().BeTrue();
        }

        [Test]
        public void should_skip_search_result_without_author_or_edition()
        {
            var doc = Load<OpenLibrarySearchResource<OpenLibrarySearchDoc>>("search.json").Docs.Single();
            doc.AuthorKey = null;

            OpenLibraryMapper.MapSearchDoc(doc).Should().BeNull();
        }

        [Test]
        public void should_skip_editions_without_title()
        {
            var work = Load<OpenLibraryWorkResource>("work.json");
            var editions = Load<OpenLibraryListResource<OpenLibraryEditionResource>>("editions.json").Entries;
            editions[0].Title = null;

            OpenLibraryMapper.MapWork(work, null, editions).Editions.Value.Should().HaveCount(4);
        }

        [Test]
        public void should_read_text_stored_as_object()
        {
            var work = JsonSerializer.Deserialize<OpenLibraryWorkResource>("{\"key\":\"/works/OL1W\",\"title\":\"T\",\"description\":{\"type\":\"/type/text\",\"value\":\"wrapped\"}}");

            work.Description.Should().Be("wrapped");
        }

        [TestCase("1989", 1989, 1, 1)]
        [TestCase("June 1, 2010", 2010, 6, 1)]
        [TestCase("Jun 01, 2010", 2010, 6, 1)]
        [TestCase("12 March 2015", 2015, 3, 12)]
        [TestCase("November 1989", 1989, 11, 1)]
        [TestCase("2023-05-25", 2023, 5, 25)]
        [TestCase("2001-07", 2001, 7, 1)]
        [TestCase("c. 1923", 1923, 1, 1)]
        public void should_parse_date(string value, int year, int month, int day)
        {
            OpenLibraryMapper.ParseDate(value).Should().Be(new DateTime(year, month, day, 0, 0, 0, DateTimeKind.Utc));
        }

        [TestCase("")]
        [TestCase(null)]
        [TestCase("unknown")]
        public void should_not_parse_date(string value)
        {
            OpenLibraryMapper.ParseDate(value).Should().BeNull();
        }

        [TestCase("/authors/OL25712A", "OL25712A")]
        [TestCase("/works/OL453735W/", "OL453735W")]
        [TestCase("OL1M", "OL1M")]
        [TestCase(null, null)]
        public void should_get_id_from_key(string key, string expected)
        {
            OpenLibraryMapper.ToId(key).Should().Be(expected);
        }
    }
}
