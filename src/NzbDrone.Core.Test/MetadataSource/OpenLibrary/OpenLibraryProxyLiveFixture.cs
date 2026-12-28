using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Common.Cache;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.MetadataSource.OpenLibrary;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common.Categories;

namespace NzbDrone.Core.Test.MetadataSource.OpenLibrary
{
    // Talks to openlibrary.org, so it only runs when integration tests are asked for.
    [TestFixture]
    [IntegrationTest]
    public class OpenLibraryProxyLiveFixture : CoreTest<OpenLibraryProxy>
    {
        [SetUp]
        public void Setup()
        {
            UseRealHttp();
            Mocker.SetConstant<ICacheManager>(new CacheManager());
            Mocker.SetConstant<IMetadataDbLinker>(Mocker.Resolve<MetadataDbLinker>());
        }

        [Test]
        public void should_find_book_by_isbn()
        {
            var books = Subject.SearchByIsbn("9780552166669");

            books.Should().Contain(x => x.ForeignBookId == "OL453735W");
        }

        [Test]
        public void should_find_book_by_title_and_author()
        {
            var books = Subject.SearchForNewBook("Guards! Guards!", "Terry Pratchett");

            books.Select(x => x.Title).Should().Contain("Guards! Guards!");
        }

        [Test]
        public void should_get_author_summary()
        {
            var author = Subject.GetAuthorSummary("OL25712A");

            author.Metadata.Value.Name.Should().Be("Terry Pratchett");
        }
    }
}
