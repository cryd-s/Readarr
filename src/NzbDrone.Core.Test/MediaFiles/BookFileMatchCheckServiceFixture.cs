using System.Collections.Generic;
using System.IO.Abstractions;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Books;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles
{
    [TestFixture]
    public class BookFileMatchCheckServiceFixture : CoreTest<BookFileMatchCheckService>
    {
        private readonly string _root = @"C:\books".AsOsAgnostic();
        private List<BookFile> _files;
        private Edition _edition;

        [SetUp]
        public void SetUp()
        {
            _files = new List<BookFile>();

            _edition = new Edition
            {
                Id = 7,
                BookId = 3,
                ForeignEditionId = "OL1M",
                Title = "Harry Potter und der Stein der Weisen",
                Isbn13 = "9783551551672",
                Book = new Book { Id = 3, Title = "Harry Potter and the Philosopher's Stone" }
            };

            Mocker.GetMock<IMediaFileService>()
                  .Setup(x => x.GetFilesWithBasePath(_root))
                  .Returns(() => _files);

            Mocker.GetMock<IEditionService>()
                  .Setup(x => x.GetEdition(7))
                  .Returns(_edition);

            Mocker.GetMock<IEditionService>()
                  .Setup(x => x.GetEditionsByBook(3))
                  .Returns(new List<Edition> { _edition });

            Mocker.GetMock<IDiskProvider>()
                  .Setup(x => x.FileExists(It.IsAny<string>()))
                  .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(x => x.GetFileInfo(It.IsAny<string>()))
                  .Returns<string>(x =>
                  {
                      var info = new Mock<IFileInfo>();
                      info.SetupGet(i => i.FullName).Returns(x);
                      return info.Object;
                  });
        }

        private BookFile GivenFile(int id, string title, string isbn = null, int editionId = 7)
        {
            var file = new BookFile { Id = id, EditionId = editionId, Path = System.IO.Path.Combine(_root, $"{id}.epub") };
            _files.Add(file);

            Mocker.GetMock<IMetadataTagService>()
                  .Setup(x => x.ReadTags(It.Is<IFileInfo>(i => i.FullName == file.Path)))
                  .Returns(title == null ? null : new ParsedTrackInfo { BookTitle = title, Isbn = isbn, Authors = new List<string> { "J. K. Rowling" } });

            return file;
        }

        private List<BookFile> Updated()
        {
            var updated = new List<BookFile>();

            Mocker.GetMock<IMediaFileService>()
                  .Setup(x => x.Update(It.IsAny<List<BookFile>>()))
                  .Callback<List<BookFile>>(x => updated.AddRange(x));

            return updated;
        }

        [Test]
        public void should_take_a_file_off_a_book_with_another_title()
        {
            var right = GivenFile(1, "Harry Potter und der Stein der Weisen");
            var wrong = GivenFile(2, "Harry Potter und der Gefangene von Askaban");
            var updated = Updated();

            Subject.UnmatchWrongBooks(new List<string> { _root }).Should().Be(1);

            updated.Should().ContainSingle().Which.Should().BeSameAs(wrong);
            wrong.EditionId.Should().Be(0);
            right.EditionId.Should().Be(7);
        }

        [Test]
        public void should_keep_a_file_that_matches_the_title_of_the_book()
        {
            var file = GivenFile(1, "Harry Potter and the Philosopher's Stone");

            Subject.UnmatchWrongBooks(new List<string> { _root }).Should().Be(0);

            file.EditionId.Should().Be(7);
            Mocker.GetMock<IMediaFileService>().Verify(x => x.Update(It.IsAny<List<BookFile>>()), Times.Never());
        }

        [Test]
        public void should_keep_a_file_with_the_isbn_of_the_edition()
        {
            var file = GivenFile(1, "Ein ganz anderer Titel", "9783551551672");

            Subject.UnmatchWrongBooks(new List<string> { _root }).Should().Be(0);

            file.EditionId.Should().Be(7);
        }

        [Test]
        public void should_keep_files_without_a_title_tag_and_files_that_are_gone()
        {
            var untagged = GivenFile(1, null);
            var gone = GivenFile(2, "Ein ganz anderer Titel");

            Mocker.GetMock<IDiskProvider>()
                  .Setup(x => x.FileExists(gone.Path))
                  .Returns(false);

            Subject.UnmatchWrongBooks(new List<string> { _root }).Should().Be(0);

            untagged.EditionId.Should().Be(7);
            gone.EditionId.Should().Be(7);
        }

        [Test]
        public void should_leave_magazines_and_unmatched_files_alone()
        {
            _edition.ForeignEditionId = "mag-mens-health-2027-01";
            var issue = GivenFile(1, "Ein ganz anderer Titel");
            var unmatched = GivenFile(2, "Ein ganz anderer Titel", editionId: 0);

            Subject.UnmatchWrongBooks(new List<string> { _root }).Should().Be(0);

            issue.EditionId.Should().Be(7);
            unmatched.EditionId.Should().Be(0);
            Mocker.GetMock<IMetadataTagService>().Verify(x => x.ReadTags(It.IsAny<IFileInfo>()), Times.Never());
        }
    }
}
