using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Backup;
using NzbDrone.Core.Books;
using NzbDrone.Core.Books.Commands;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.MetadataSource.Migration;
using NzbDrone.Core.Profiles.Metadata;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MetadataSource.Migration
{
    [TestFixture]
    public class MetadataMigrationServiceFixture : CoreTest<MetadataMigrationService>
    {
        private Mock<IMetadataProvider> _provider;
        private Author _author;
        private AuthorMetadata _metadata;
        private List<Book> _books;
        private List<Edition> _editions;
        private List<BookFile> _files;
        private Author _remote;

        [SetUp]
        public void Setup()
        {
            _provider = new Mock<IMetadataProvider>();
            _provider.SetupGet(x => x.Type).Returns(MetadataProviderType.OpenLibrary);
            Mocker.SetConstant<IEnumerable<IMetadataProvider>>(new[] { _provider.Object });

            Mocker.GetMock<IConfigService>().SetupGet(x => x.MetadataProvider).Returns(MetadataProviderType.OpenLibrary);

            _metadata = new AuthorMetadata { Id = 5, ForeignAuthorId = "58", Name = "Frank Herbert" };
            _author = new Author { Id = 1, AuthorMetadataId = 5, Metadata = _metadata };

            _books = new List<Book>
            {
                new Book { Id = 10, ForeignBookId = "3634639", Title = "Dune", AuthorMetadataId = 5 },
                new Book { Id = 11, ForeignBookId = "3634570", Title = "Dune Messiah (Dune Chronicles, #2)", AuthorMetadataId = 5 },
                new Book { Id = 12, ForeignBookId = "999", Title = "A Book Nobody Else Lists", AuthorMetadataId = 5 }
            };

            _editions = new List<Edition>
            {
                new Edition { Id = 100, BookId = 10, ForeignEditionId = "234225", Title = "Dune", Isbn13 = "9780441172719", Language = "eng" },
                new Edition { Id = 101, BookId = 10, ForeignEditionId = "11111", Title = "Der Wüstenplanet", Language = "ger", IsEbook = true, Monitored = true },
                new Edition { Id = 102, BookId = 10, ForeignEditionId = "22222", Title = "Dune", Language = "fre" },
                new Edition { Id = 110, BookId = 11, ForeignEditionId = "106", Title = "Dune Messiah", Language = "eng", Monitored = true },
                new Edition { Id = 120, BookId = 12, ForeignEditionId = "998", Title = "A Book Nobody Else Lists", Monitored = true }
            };

            _files = new List<BookFile>
            {
                new BookFile { Id = 1000, EditionId = 101 },
                new BookFile { Id = 1001, EditionId = 102 }
            };

            _remote = new Author
            {
                Metadata = new AuthorMetadata { ForeignAuthorId = "OL79034A", Name = "Frank Herbert" },
                Books = new List<Book>
                {
                    new Book
                    {
                        ForeignBookId = "OL893415W",
                        Title = "Dune",
                        Editions = new List<Edition>
                        {
                            new Edition { ForeignEditionId = "OL1M", Title = "Dune", Isbn13 = "9780441172719", Language = "eng", Monitored = true },
                            new Edition { ForeignEditionId = "OL2M", Title = "Dune", Language = "eng" },
                            new Edition { ForeignEditionId = "OL3M", Title = "Der Wüstenplanet", Language = "ger" }
                        }
                    },
                    new Book
                    {
                        ForeignBookId = "OL893502W",
                        Title = "Dune Messiah",
                        Editions = new List<Edition> { new Edition { ForeignEditionId = "OL9M", Title = "Dune Messiah", Language = "eng", Monitored = true } }
                    }
                }
            };

            Mocker.GetMock<IAuthorService>().Setup(x => x.GetAllAuthors()).Returns(new List<Author> { _author });
            Mocker.GetMock<IAuthorService>().Setup(x => x.GetAuthor(1)).Returns(_author);
            Mocker.GetMock<IBookService>().Setup(x => x.GetBooksByAuthorMetadataId(5)).Returns(_books);
            Mocker.GetMock<IEditionService>().Setup(x => x.GetEditionsByAuthor(1)).Returns(_editions);
            Mocker.GetMock<IMediaFileService>().Setup(x => x.GetFilesByAuthor(1)).Returns(_files);
            Mocker.GetMock<IAuthorMetadataRepository>().Setup(x => x.Get(5)).Returns(_metadata);
            Mocker.GetMock<IAuthorMetadataRepository>().Setup(x => x.FindById(It.IsAny<List<string>>())).Returns(new List<AuthorMetadata>());

            _provider.Setup(x => x.SearchForNewAuthor("Frank Herbert")).Returns(new List<Author>
            {
                new Author { Metadata = new AuthorMetadata { ForeignAuthorId = "OL1234A", Name = "Brian Herbert" } },
                new Author { Metadata = new AuthorMetadata { ForeignAuthorId = "OL79034A", Name = "Frank Herbert" } }
            });

            _provider.Setup(x => x.GetAuthorInfo("OL79034A", true)).Returns(_remote);

            Mocker.GetMock<IMetadataProfileService>()
                .Setup(x => x.FilterBooks(It.IsAny<Author>(), It.IsAny<int>()))
                .Returns<Author, int>((author, profileId) => author.Books.Value.ToList());
        }

        // The profile lets through nothing but Dune Messiah, and of Dune no edition
        private void GivenProfileOnlyAllowsDuneMessiah()
        {
            Mocker.GetMock<IMetadataProfileService>()
                .Setup(x => x.FilterBooks(It.IsAny<Author>(), It.IsAny<int>()))
                .Returns<Author, int>((author, profileId) =>
                {
                    author.Books.Value[0].Editions = new List<Edition>();

                    return author.Books.Value.Skip(1).ToList();
                });
        }

        [Test]
        public void should_keep_a_book_with_files_although_the_profile_filters_it()
        {
            GivenProfileOnlyAllowsDuneMessiah();

            var item = Preview();

            item.MatchedBookCount.Should().Be(2);
            item.Editions.Should().BeEquivalentTo(new Dictionary<int, string> { { 100, "OL1M" }, { 101, "OL3M" }, { 102, "OL2M" }, { 110, "OL9M" } });
        }

        [Test]
        public void should_not_match_a_book_without_files_that_a_refresh_would_remove()
        {
            GivenProfileOnlyAllowsDuneMessiah();
            _files.Clear();

            var item = Preview();

            item.Books.Should().BeEquivalentTo(new Dictionary<int, string> { { 11, "OL893502W" } });
            item.UnmatchedBooks.Should().BeEquivalentTo("Dune", "A Book Nobody Else Lists");
        }

        [Test]
        public void should_match_a_book_added_by_hand_although_the_profile_filters_it()
        {
            GivenProfileOnlyAllowsDuneMessiah();
            _files.Clear();
            _books[0].AddOptions = new AddBookOptions { AddType = BookAddType.Manual };

            Preview().Books.Should().ContainKey(10);
        }

        private MetadataMigrationItem Preview()
        {
            Subject.Execute(new PreviewMetadataMigrationCommand());

            var state = Subject.GetState();
            state.Running.Should().BeFalse();

            return state.Items.Single();
        }

        [Test]
        public void should_pair_author_books_and_editions()
        {
            var item = Preview();

            item.Status.Should().Be(MetadataMigrationStatus.Matched);
            item.NewForeignAuthorId.Should().Be("OL79034A");
            item.BookCount.Should().Be(3);
            item.MatchedBookCount.Should().Be(2);
            item.UnmatchedBooks.Should().Equal("A Book Nobody Else Lists");
            item.UnmatchedBooksWithFiles.Should().Be(0);

            item.Books.Should().BeEquivalentTo(new Dictionary<int, string> { { 10, "OL893415W" }, { 11, "OL893502W" } });

            // by ISBN; the monitored German edition with files takes the German one; the French one with files what is left
            item.Editions.Should().BeEquivalentTo(new Dictionary<int, string> { { 100, "OL1M" }, { 101, "OL3M" }, { 102, "OL2M" }, { 110, "OL9M" } });

            // a preview changes nothing
            Mocker.GetMock<IEditionService>().Verify(x => x.UpdateMany(It.IsAny<List<Edition>>()), Times.Never());
            Mocker.GetMock<IBookService>().Verify(x => x.UpdateMany(It.IsAny<List<Book>>()), Times.Never());
        }

        [Test]
        public void should_not_match_a_namesake_without_a_shared_book()
        {
            _remote.Books = new List<Book>
            {
                new Book { ForeignBookId = "OL1W", Title = "Gardening", Editions = new List<Edition> { new Edition { ForeignEditionId = "OL5M", Title = "Gardening" } } }
            };

            var item = Preview();

            item.Status.Should().Be(MetadataMigrationStatus.NotFound);
            item.Books.Should().BeEmpty();
        }

        [Test]
        public void should_find_the_author_by_isbn_when_the_name_differs()
        {
            _provider.Setup(x => x.SearchForNewAuthor("Frank Herbert")).Returns(new List<Author>());
            _provider.Setup(x => x.SearchByIsbn("9780441172719")).Returns(new List<Book>
            {
                new Book { ForeignBookId = "OL893415W", AuthorMetadata = new AuthorMetadata { ForeignAuthorId = "OL79034A", Name = "Herbert, Frank" } }
            });

            Preview().Status.Should().Be(MetadataMigrationStatus.Matched);
        }

        [Test]
        public void should_report_an_author_that_is_in_the_library_twice()
        {
            Mocker.GetMock<IAuthorService>().Setup(x => x.FindById("OL79034A")).Returns(new Author { Id = 2 });

            Preview().Status.Should().Be(MetadataMigrationStatus.AlreadyInLibrary);
        }

        [Test]
        public void should_report_a_failed_lookup_and_go_on()
        {
            _provider.Setup(x => x.SearchForNewAuthor("Frank Herbert")).Throws(new System.InvalidOperationException("no answer"));

            var item = Preview();

            item.Status.Should().Be(MetadataMigrationStatus.Failed);
            item.Message.Should().Be("no answer");

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_do_nothing_while_goodreads_is_the_source()
        {
            Mocker.GetMock<IConfigService>().SetupGet(x => x.MetadataProvider).Returns(MetadataProviderType.Goodreads);

            Subject.Execute(new PreviewMetadataMigrationCommand());

            var state = Subject.GetState();
            state.Items.Should().BeEmpty();
            state.Message.Should().NotBeNullOrWhiteSpace();
            state.Remaining.Should().Be(1);
        }

        [Test]
        public void should_rewrite_ids_after_a_backup_and_refresh()
        {
            Preview();

            Subject.Execute(new ApplyMetadataMigrationCommand { AuthorIds = new List<int> { 1 } });

            Mocker.GetMock<IBackupService>().Verify(x => x.Backup(BackupType.Manual), Times.Once());

            _editions.Select(x => x.ForeignEditionId).Should().Equal("OL1M", "OL3M", "OL2M", "OL9M", "998");
            _books.Select(x => x.ForeignBookId).Should().Equal("OL893415W", "OL893502W", "999");
            _metadata.ForeignAuthorId.Should().Be("OL79034A");

            Mocker.GetMock<IEditionService>().Verify(x => x.UpdateMany(It.Is<List<Edition>>(l => l.Count == 4)), Times.Once());
            Mocker.GetMock<IBookService>().Verify(x => x.UpdateMany(It.Is<List<Book>>(l => l.Count == 2)), Times.Once());
            Mocker.GetMock<IAuthorMetadataRepository>().Verify(x => x.Update(_metadata), Times.Once());

            // every file sits on an edition that was moved
            Mocker.GetMock<IMediaFileService>().Verify(x => x.Update(It.IsAny<List<BookFile>>()), Times.Never());

            Mocker.GetMock<IManageCommandQueue>()
                .Verify(x => x.Push(It.Is<BulkRefreshAuthorCommand>(c => c.AuthorIds.SequenceEqual(new[] { 1 })), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()), Times.Once());

            Subject.GetState().Items.Single().Status.Should().Be(MetadataMigrationStatus.Migrated);
        }

        [Test]
        public void should_move_files_of_an_edition_without_counterpart_to_one_that_has()
        {
            // only two editions on the other side, so the French edition with its file is left over
            _remote.Books.Value[0].Editions.Value.RemoveAt(1);

            Preview().Editions.Should().NotContainKey(102);

            Subject.Execute(new ApplyMetadataMigrationCommand { AuthorIds = new List<int> { 1 } });

            Mocker.GetMock<IMediaFileService>()
                .Verify(x => x.Update(It.Is<List<BookFile>>(l => l.Single().Id == 1001 && l.Single().EditionId == 101)), Times.Once());
        }

        [Test]
        public void should_continue_under_a_record_the_new_source_author_already_has()
        {
            var known = new AuthorMetadata { Id = 8, ForeignAuthorId = "OL79034A", Name = "Frank Herbert" };
            Mocker.GetMock<IAuthorMetadataRepository>().Setup(x => x.FindById(It.IsAny<List<string>>())).Returns(new List<AuthorMetadata> { known });

            Preview();
            Subject.Execute(new ApplyMetadataMigrationCommand { AuthorIds = new List<int> { 1 } });

            _books.Should().OnlyContain(x => x.AuthorMetadataId == 8);
            Mocker.GetMock<IAuthorService>().Verify(x => x.UpdateAuthor(It.Is<Author>(a => a.AuthorMetadataId == 8)), Times.Once());
            Mocker.GetMock<IAuthorMetadataRepository>().Verify(x => x.Update(It.IsAny<AuthorMetadata>()), Times.Never());
        }

        [Test]
        public void should_only_move_authors_that_were_chosen()
        {
            Preview();

            Subject.Execute(new ApplyMetadataMigrationCommand { AuthorIds = new List<int> { 77 } });

            Mocker.GetMock<IBackupService>().Verify(x => x.Backup(It.IsAny<BackupType>()), Times.Never());
            _metadata.ForeignAuthorId.Should().Be("58");
        }
    }
}
