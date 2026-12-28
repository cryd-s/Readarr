using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.ImportLists;
using NzbDrone.Core.ImportLists.Hardcover;
using NzbDrone.Core.MetadataSource.Hardcover;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.ImportListTests.Hardcover
{
    [TestFixture]
    public class HardcoverImportListFixture : CoreTest<HardcoverImportList>
    {
        [SetUp]
        public void Setup()
        {
            Subject.Definition = new ImportListDefinition
            {
                Id = 1,
                Name = "Hardcover",
                Settings = new HardcoverImportListSettings { ListIds = new[] { -1, -3, 42 } }
            };
        }

        private static HardcoverUserBookResource Item(int bookId, string title, int authorId, string author, int? editionId = null, int? canonicalId = null)
        {
            return new HardcoverUserBookResource
            {
                EditionId = editionId,
                Book = new HardcoverBookResource
                {
                    Id = bookId,
                    Title = title,
                    CanonicalId = canonicalId,
                    Contributions = new List<HardcoverContributionResource>
                    {
                        new HardcoverContributionResource { Author = new HardcoverAuthorResource { Id = authorId, Name = author } }
                    }
                }
            };
        }

        [Test]
        public void should_read_statuses_and_lists()
        {
            Mocker.GetMock<IHardcoverListProxy>()
                .Setup(x => x.GetBooksWithStatus(It.Is<IEnumerable<int>>(s => s.SequenceEqual(new[] { 1, 3 }))))
                .Returns(new List<HardcoverUserBookResource>
                {
                    Item(427578, "Project Hail Mary", 204214, "Andy Weir", 30405274),
                    Item(5, "Merged Away", 7, "Somebody", 9, 6)
                });

            Mocker.GetMock<IHardcoverListProxy>()
                .Setup(x => x.GetListBooks(42))
                .Returns(new List<HardcoverUserBookResource>
                {
                    Item(369893, "Guards! Guards!", 99, "Terry Pratchett"),
                    new HardcoverUserBookResource { Book = new HardcoverBookResource { Id = 1, Title = "No Author" } }
                });

            var items = Subject.Fetch();

            items.Select(x => x.BookGoodreadsId).Should().Equal("hc-427578", "hc-6", "hc-369893");
            items.Select(x => x.EditionGoodreadsId).Should().Equal("hc-30405274", null, null);
            items.Select(x => x.AuthorGoodreadsId).Should().Equal("hc-204214", "hc-7", "hc-99");
            items.Should().OnlyContain(x => x.ImportListId == 1);

            Mocker.GetMock<IImportListStatusService>().Verify(x => x.RecordSuccess(1), Times.Once());
        }

        [Test]
        public void should_return_nothing_rather_than_half_a_list()
        {
            Mocker.GetMock<IHardcoverListProxy>()
                .Setup(x => x.GetBooksWithStatus(It.IsAny<IEnumerable<int>>()))
                .Returns(new List<HardcoverUserBookResource> { Item(427578, "Project Hail Mary", 204214, "Andy Weir") });

            Mocker.GetMock<IHardcoverListProxy>().Setup(x => x.GetListBooks(42)).Throws(new System.InvalidOperationException("no answer"));

            Subject.Fetch().Should().BeEmpty();

            Mocker.GetMock<IImportListStatusService>().Verify(x => x.RecordFailure(1, It.IsAny<System.TimeSpan>()), Times.Once());
            ExceptionVerification.ExpectedWarns(1);
        }
    }
}
