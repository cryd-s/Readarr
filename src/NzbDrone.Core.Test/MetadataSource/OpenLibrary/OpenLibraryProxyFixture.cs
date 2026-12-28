using System.Collections.Generic;
using System.Net;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Cache;
using NzbDrone.Common.Http;
using NzbDrone.Core.Http;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.MetadataSource.OpenLibrary;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MetadataSource.OpenLibrary
{
    [TestFixture]
    public class OpenLibraryProxyFixture : CoreTest<OpenLibraryProxy>
    {
        private List<HttpRequest> _plain;
        private List<HttpRequest> _cached;
        private HttpStatusCode _status;
        private string _content;

        [SetUp]
        public void Setup()
        {
            _plain = new List<HttpRequest>();
            _cached = new List<HttpRequest>();
            _status = HttpStatusCode.OK;
            _content = "{\"numFound\":0,\"docs\":[]}";

            Mocker.SetConstant<ICacheManager>(new CacheManager());

            Mocker.GetMock<IHttpClient>()
                .Setup(x => x.Get(It.IsAny<HttpRequest>()))
                .Returns<HttpRequest>(request =>
                {
                    _plain.Add(request);
                    return new HttpResponse(request, new HttpHeader(), _content, _status);
                });

            Mocker.GetMock<ICachedHttpResponseService>()
                .Setup(x => x.Get(It.IsAny<HttpRequest>(), It.IsAny<bool>(), It.IsAny<System.TimeSpan>()))
                .Returns<HttpRequest, bool, System.TimeSpan>((request, useCache, ttl) =>
                {
                    _cached.Add(request);
                    return new HttpResponse(request, new HttpHeader(), _content, _status);
                });
        }

        [Test]
        public void should_return_nothing_for_a_search_open_library_cannot_parse()
        {
            _status = HttpStatusCode.UnprocessableEntity;
            _content = "{\"detail\":\"bad query\"}";

            Subject.SearchForNewBook("-", null).Should().BeEmpty();
        }

        [Test]
        public void background_search_should_not_be_cached_and_use_the_shared_lane()
        {
            Subject.SearchForNewBook("guards guards", null);

            _cached.Should().BeEmpty();
            _plain.Should().ContainSingle().Which.RateLimitKey.Should().Be("openlibrary");
        }

        [Test]
        public void interactive_search_should_be_cached_and_use_its_own_lane()
        {
            using (MetadataRequestContext.Interactive())
            {
                Subject.SearchForNewBook("guards guards", null);
            }

            _plain.Should().BeEmpty();
            _cached.Should().ContainSingle().Which.RateLimitKey.Should().Be("openlibrary-interactive");
        }

        [Test]
        public void background_search_should_ask_only_once_for_the_same_words()
        {
            Subject.SearchForNewBook("terry pratchett", null);
            Subject.SearchForNewBook("terry pratchett", null);
            Subject.SearchForNewBook("neil gaiman", null);

            _plain.Should().HaveCount(2);
        }

        [Test]
        public void should_ask_for_editions_in_the_library_language()
        {
            Mocker.GetMock<IPreferredMetadataLanguage>().SetupGet(x => x.TwoLetterCode).Returns("de");
            Mocker.GetMock<IPreferredMetadataLanguage>().SetupGet(x => x.ThreeLetterCode).Returns("deu");

            _content = "{\"numFound\":1,\"docs\":[{\"key\":\"/works/OL82563W\",\"title\":\"Harry Potter and the Philosopher's Stone\",\"author_key\":[\"OL23919A\"],\"author_name\":[\"J. K. Rowling\"],\"editions\":{\"docs\":[{\"key\":\"/books/OL1M\",\"title\":\"Harry Potter und der Stein der Weisen\",\"language\":[\"ger\"]}]}}]}";

            var books = Subject.SearchForNewBook("harry potter", null);

            _plain.Should().ContainSingle().Which.Url.FullUri.Should().Contain("lang=de");
            books.Should().ContainSingle().Which.Title.Should().Be("Harry Potter und der Stein der Weisen");
        }

        [Test]
        public void should_not_steer_an_isbn_lookup_to_another_edition()
        {
            Mocker.GetMock<IPreferredMetadataLanguage>().SetupGet(x => x.TwoLetterCode).Returns("de");

            Subject.SearchByIsbn("9780552166669");

            _plain.Should().ContainSingle().Which.Url.FullUri.Should().NotContain("lang=");
        }
    }
}
