using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Books;
using NzbDrone.Core.Books.Unlisted;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MediaFiles.BookImport.Identification;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MediaFiles.BookImport.Identification
{
    [TestFixture]
    public class UnlistedBookServiceFixture : CoreTest<UnlistedBookService>
    {
        private List<Author> _authors;

        [SetUp]
        public void SetUp()
        {
            _authors = new List<Author>();

            Mocker.GetMock<IConfigService>().SetupGet(x => x.AddUnlistedBooks).Returns(true);
            Mocker.GetMock<IAuthorService>().Setup(x => x.GetAllAuthors()).Returns(() => _authors);
            Mocker.SetConstant<NzbDrone.Common.Cache.ICacheManager>(new NzbDrone.Common.Cache.CacheManager());
        }

        private Author GivenAuthor(int id, string name, string foreignId)
        {
            var author = new Author
            {
                Id = id,
                AuthorMetadataId = id + 100,
                Metadata = new AuthorMetadata { Id = id + 100, Name = name, ForeignAuthorId = foreignId }
            };

            _authors.Add(author);

            return author;
        }

        private static LocalEdition Files(string author, string title, bool newDownload = false, uint year = 0)
        {
            var file = new LocalBook
            {
                Path = "/books/a.epub",
                FileTrackInfo = new ParsedTrackInfo
                {
                    Authors = author == null ? new List<string>() : new List<string> { author },
                    BookTitle = title,
                    Year = year,
                    Language = "deu"
                }
            };

            return new LocalEdition(new List<LocalBook> { file }) { NewDownload = newDownload };
        }

        [Test]
        public void should_do_nothing_when_switched_off()
        {
            Mocker.GetMock<IConfigService>().SetupGet(x => x.AddUnlistedBooks).Returns(false);

            Subject.FromTags(Files("Clark Darlton", "Der Sprung ins Jenseits"), true).Should().BeNull();
        }

        [Test]
        public void should_not_make_books_from_downloads()
        {
            Subject.FromTags(Files("Clark Darlton", "Der Sprung ins Jenseits", true), true).Should().BeNull();
        }

        [TestCase(null, "Der Sprung ins Jenseits")]
        [TestCase("Unknown", "Der Sprung ins Jenseits")]
        [TestCase("Unbekannt", "Der Sprung ins Jenseits")]
        [TestCase("Clark Darlton", null)]
        [TestCase("Clark Darlton", "  ")]
        [TestCase("Clark Darlton", "...")]
        public void should_need_an_author_and_a_title(string author, string title)
        {
            Subject.FromTags(Files(author, title), true).Should().BeNull();
        }

        [Test]
        public void should_make_a_new_author_and_book_from_the_tags()
        {
            var edition = Subject.FromTags(Files("Clark Darlton", "Der Sprung ins Jenseits", year: 1961), true);

            edition.ForeignEditionId.Should().Be("local-clark-darlton--der-sprung-ins-jenseits");
            edition.Title.Should().Be("Der Sprung ins Jenseits");
            edition.Language.Should().Be("deu");
            edition.ReleaseDate.Value.Year.Should().Be(1961);

            var book = edition.Book.Value;
            book.Id.Should().Be(0);
            book.ForeignBookId.Should().Be(edition.ForeignEditionId);
            book.Editions.Value.Should().ContainSingle();
            book.Author.Value.Id.Should().Be(0);
            book.Author.Value.IsUnlisted().Should().BeTrue();
            book.AuthorMetadata.Value.ForeignAuthorId.Should().Be("local-clark-darlton");
            book.AuthorMetadata.Value.Name.Should().Be("Clark Darlton");
        }

        [Test]
        public void should_make_a_book_the_import_can_take()
        {
            var files = Files("Clark Darlton", "Der Sprung ins Jenseits");
            files.Edition = Subject.FromTags(files, true);
            files.ExistingTracks = new List<LocalBook>();

            files.PopulateMatch(false);

            files.LocalBooks.Single().Book.ForeignBookId.Should().Be("local-clark-darlton--der-sprung-ins-jenseits");
            files.LocalBooks.Single().Author.Metadata.Value.ForeignAuthorId.Should().Be("local-clark-darlton");
            files.LocalBooks.Single().Edition.Title.Should().Be("Der Sprung ins Jenseits");
        }

        [Test]
        public void should_not_make_a_new_author_when_none_may_be_added()
        {
            Subject.FromTags(Files("Clark Darlton", "Der Sprung ins Jenseits"), false).Should().BeNull();
        }

        [TestCase("J. K. Rowling")]
        [TestCase("Joanne K. Rowling")]
        [TestCase("Rowling, Joanne K.")]
        [TestCase("j.k. rowling")]
        public void should_put_the_book_under_the_author_of_the_library(string tag)
        {
            var rowling = GivenAuthor(1, "J. K. Rowling", "OL23919A");
            GivenAuthor(2, "Frank Schätzing", "OL1A");

            var edition = Subject.FromTags(Files(tag, "Ein Buch das keiner kennt"), false);

            edition.Book.Value.Author.Value.Should().BeSameAs(rowling);
            edition.Book.Value.AuthorId.Should().Be(1);
            edition.Book.Value.AuthorMetadataId.Should().Be(101);
            edition.ForeignEditionId.Should().Be("local-j-k-rowling--ein-buch-das-keiner-kennt");
        }

        [Test]
        public void should_not_guess_between_two_authors_the_name_can_stand_for()
        {
            GivenAuthor(1, "John Smith", "OL1A");
            GivenAuthor(2, "Jane Smith", "OL2A");

            var edition = Subject.FromTags(Files("J. Smith", "Ein Buch"), true);

            edition.Book.Value.Author.Value.Id.Should().Be(0);
            edition.Book.Value.AuthorMetadata.Value.ForeignAuthorId.Should().Be("local-j-smith");
        }

        [Test]
        public void should_not_take_a_magazine_for_the_author()
        {
            GivenAuthor(1, "Clark Darlton", "mag-clark-darlton");

            Subject.FromTags(Files("Clark Darlton", "Ein Buch"), true).Book.Value.Author.Value.Id.Should().Be(0);
        }

        [Test]
        public void should_give_the_book_another_file_already_made()
        {
            var existingEdition = new Edition { Id = 9, BookId = 5, ForeignEditionId = "local-clark-darlton--ein-buch", Title = "Ein Buch" };
            var existing = new Book { Id = 5, ForeignBookId = existingEdition.ForeignEditionId, Editions = new List<Edition> { existingEdition } };

            Mocker.GetMock<IBookService>().Setup(x => x.FindById("local-clark-darlton--ein-buch")).Returns(existing);

            var edition = Subject.FromTags(Files("Clark Darlton", "Ein Buch"), true);

            edition.Should().BeSameAs(existingEdition);
            edition.Book.Value.Should().BeSameAs(existing);
        }
    }
}
