using System;
using System.Collections.Generic;
using System.Net;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Books;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.MetadataSource.Goodreads;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MetadataSource
{
    [TestFixture]
    public class MetadataProviderRouterFixture : CoreTest<MetadataProviderRouter>
    {
        private Mock<IMetadataProvider> _goodreads;
        private Mock<IMetadataProvider> _openLibrary;
        private Mock<IMetadataProvider> _hardcover;

        [SetUp]
        public void Setup()
        {
            _goodreads = GivenProvider(MetadataProviderType.Goodreads);
            _openLibrary = GivenProvider(MetadataProviderType.OpenLibrary);
            _hardcover = GivenProvider(MetadataProviderType.Hardcover);

            Mocker.SetConstant<IEnumerable<IMetadataProvider>>(new[] { _goodreads.Object, _openLibrary.Object, _hardcover.Object });

            GivenConfiguredProvider(MetadataProviderType.OpenLibrary);
        }

        private static Mock<IMetadataProvider> GivenProvider(MetadataProviderType type)
        {
            var provider = new Mock<IMetadataProvider>();

            provider.SetupGet(x => x.Type).Returns(type);
            provider.Setup(x => x.SearchForNewBook(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>())).Returns(new List<Book>());
            provider.Setup(x => x.SearchByIsbn(It.IsAny<string>())).Returns(new List<Book>());
            provider.Setup(x => x.SearchForNewAuthor(It.IsAny<string>())).Returns(new List<Author>());

            return provider;
        }

        private void GivenConfiguredProvider(MetadataProviderType type)
        {
            Mocker.GetMock<IConfigService>().SetupGet(x => x.MetadataProvider).Returns(type);
        }

        [TestCase("1654", MetadataProviderType.Goodreads)]
        [TestCase("OL25712A", MetadataProviderType.OpenLibrary)]
        [TestCase("hc-427578", MetadataProviderType.Hardcover)]
        public void should_get_author_from_provider_that_owns_the_id(string id, MetadataProviderType expected)
        {
            // whatever is configured for new items
            GivenConfiguredProvider(MetadataProviderType.Hardcover);

            Subject.GetAuthorInfo(id);
            Subject.GetAuthorSummary(id);

            foreach (var provider in new[] { _goodreads, _openLibrary, _hardcover })
            {
                var times = provider.Object.Type == expected ? Times.Once() : Times.Never();

                provider.Verify(x => x.GetAuthorInfo(id, true), times);
                provider.Verify(x => x.GetAuthorSummary(id), times);
            }
        }

        [TestCase("4912783", MetadataProviderType.Goodreads)]
        [TestCase("OL453735W", MetadataProviderType.OpenLibrary)]
        [TestCase("hc-427578", MetadataProviderType.Hardcover)]
        public void should_get_book_from_provider_that_owns_the_id(string id, MetadataProviderType expected)
        {
            Subject.GetBookInfo(id);

            foreach (var provider in new[] { _goodreads, _openLibrary, _hardcover })
            {
                provider.Verify(x => x.GetBookInfo(id), provider.Object.Type == expected ? Times.Once() : Times.Never());
            }
        }

        [TestCase(MetadataProviderType.Goodreads)]
        [TestCase(MetadataProviderType.OpenLibrary)]
        [TestCase(MetadataProviderType.Hardcover)]
        public void should_search_with_configured_provider(MetadataProviderType configured)
        {
            GivenConfiguredProvider(configured);

            Subject.SearchForNewBook("guards guards", null);
            Subject.SearchByIsbn("9780552166669");
            Subject.SearchForNewAuthor("terry pratchett");

            foreach (var provider in new[] { _goodreads, _openLibrary, _hardcover })
            {
                var times = provider.Object.Type == configured ? Times.Once() : Times.Never();

                provider.Verify(x => x.SearchForNewBook("guards guards", null, true), times);
                provider.Verify(x => x.SearchByIsbn("9780552166669"), times);
                provider.Verify(x => x.SearchForNewAuthor("terry pratchett"), times);
            }
        }

        [Test]
        public void should_send_id_lookup_to_provider_that_owns_the_id()
        {
            GivenConfiguredProvider(MetadataProviderType.Hardcover);

            Subject.SearchForNewBook("work:OL453735W", null);

            _openLibrary.Verify(x => x.SearchForNewBook("work:OL453735W", null, true), Times.Once());
            _hardcover.Verify(x => x.SearchForNewBook(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_send_numeric_id_lookup_to_configured_provider()
        {
            GivenConfiguredProvider(MetadataProviderType.Hardcover);

            Subject.SearchForNewBook("work:427578", null);

            _hardcover.Verify(x => x.SearchForNewBook("work:427578", null, true), Times.Once());
            _goodreads.Verify(x => x.SearchForNewBook(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_search_goodreads_book_id_on_goodreads()
        {
            Subject.SearchByGoodreadsBookId(656, true);

            _goodreads.Verify(x => x.SearchForNewBook("edition:656", null, true), Times.Once());
            _openLibrary.Verify(x => x.SearchForNewBook(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_not_report_changed_authors()
        {
            Subject.GetChangedAuthors(DateTime.UtcNow.AddDays(-1)).Should().BeNull();
        }

        [Test]
        public void should_report_unreachable_provider_as_search_failure()
        {
            var request = new HttpRequest("https://openlibrary.org/search.json");
            var response = new HttpResponse(request, new HttpHeader(), string.Empty, HttpStatusCode.BadGateway);

            _openLibrary.Setup(x => x.SearchForNewBook(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()))
                .Throws(new HttpException(request, response));

            Assert.Throws<GoodreadsException>(() => Subject.SearchForNewBook("guards guards", null));

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_list_author_before_their_books_in_combined_search()
        {
            var author = new Author { Metadata = new AuthorMetadata { ForeignAuthorId = "OL25712A", Name = "Terry Pratchett" } };
            var books = new List<Book>
            {
                new Book { ForeignBookId = "OL453735W", Title = "Guards! Guards!", Author = author },
                new Book { ForeignBookId = "OL453936W", Title = "Good Omens", Author = author }
            };

            _openLibrary.Setup(x => x.SearchForNewBook("pratchett", null, false)).Returns(books);

            var result = Subject.SearchForNewEntity("pratchett");

            result.Should().HaveCount(3);
            result[0].Should().BeSameAs(author);
            result[1].Should().BeSameAs(books[0]);
            result[2].Should().BeSameAs(books[1]);
        }
    }
}
