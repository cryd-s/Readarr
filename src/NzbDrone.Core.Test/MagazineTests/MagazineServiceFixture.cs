using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Books;
using NzbDrone.Core.Books.Magazines;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MagazineTests
{
    [TestFixture]
    public class MagazineServiceFixture : CoreTest<MagazineService>
    {
        private Author _magazine;
        private List<Book> _added;

        [SetUp]
        public void Setup()
        {
            _magazine = Magazine.NewAuthor("Men's Health");
            _magazine.Id = 1;
            _magazine.AuthorMetadataId = 1;
            _magazine.Monitored = true;
            _magazine.Added = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);

            var author = new Author { Id = 2, Metadata = new AuthorMetadata { ForeignAuthorId = "OL25712A", Name = "Mens Health Author" } };

            _added = new List<Book>();

            Mocker.GetMock<IAuthorService>()
                  .Setup(x => x.GetAllAuthors())
                  .Returns(new List<Author> { author, _magazine });

            Mocker.GetMock<IBookService>()
                  .Setup(x => x.AddBook(It.IsAny<Book>(), false))
                  .Callback<Book, bool>((book, refresh) => _added.Add(book))
                  .Returns<Book, bool>((book, refresh) => book);

            Mocker.GetMock<IBookService>()
                  .Setup(x => x.FindById(It.IsAny<string>()))
                  .Returns<string>(id => _added.SingleOrDefault(x => x.ForeignBookId == id));
        }

        private static ReleaseInfo Release(string title)
        {
            return new ReleaseInfo { Title = title, PublishDate = new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc) };
        }

        [Test]
        public void should_add_a_new_issue_and_want_it()
        {
            var result = Subject.Map(Release("Mens.Health.UK.January.2027.True.PDF-GRP"));

            result.Author.Should().Be(_magazine);
            result.Books.Should().ContainSingle();
            result.Books[0].Title.Should().Be("Men's Health UK 2027-01");
            result.Books[0].ForeignBookId.Should().Be("mag-mens-health-uk-2027-01");
            result.Books[0].Monitored.Should().BeTrue();
            result.Books[0].Editions.Value.Should().ContainSingle(x => x.Monitored);
            result.ParsedBookInfo.Quality.Quality.Should().Be(Quality.PDF);
        }

        [Test]
        public void should_give_the_same_issue_for_a_second_release()
        {
            Subject.Map(Release("Mens.Health.UK.January.2027.True.PDF-GRP"));
            Subject.Map(Release("Men's Health UK - 01/2027 (retail)"));

            _added.Should().ContainSingle();
        }

        [Test]
        public void should_list_an_older_issue_without_wanting_it()
        {
            var result = Subject.Map(Release("Mens.Health.UK.June.2026.PDF-GRP"));

            result.Books[0].Monitored.Should().BeFalse();
        }

        [Test]
        public void should_leave_out_an_issue_from_years_ago()
        {
            Subject.Map(Release("Mens.Health.UK.June.2024.PDF-GRP")).Should().BeNull();

            _added.Should().BeEmpty();
        }

        [TestCase("Womens.Health.UK.January.2027.True.PDF-GRP")]
        [TestCase("Mens.Health.2026.Complete.Collection.PDF")]
        [TestCase("Some Author - Some Book (2020) EPUB")]
        public void should_leave_everything_else_to_the_book_parser(string title)
        {
            Subject.Map(Release(title)).Should().BeNull();

            _added.Should().BeEmpty();
        }

        [Test]
        public void should_keep_the_format_the_release_names()
        {
            Subject.Map(Release("Mens.Health.UK.January.2027.EPUB-GRP")).ParsedBookInfo.Quality.Quality.Should().Be(Quality.EPUB);
        }

        [Test]
        public void should_not_want_an_issue_of_an_unmonitored_magazine()
        {
            _magazine.Monitored = false;

            Subject.Map(Release("Mens.Health.UK.January.2027.True.PDF-GRP")).Books[0].Monitored.Should().BeFalse();
        }
    }
}
