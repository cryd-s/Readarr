using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Books;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.MetadataSource.Hardcover;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MetadataSource.Hardcover
{
    [TestFixture]
    public class HardcoverProxyFixture : CoreTest<HardcoverProxy>
    {
        private List<HttpRequest> _requests;
        private Queue<HttpResponse> _responses;

        [SetUp]
        public void Setup()
        {
            _requests = new List<HttpRequest>();
            _responses = new Queue<HttpResponse>();

            HardcoverProxy.ResetDailyCount();

            Mocker.GetMock<IConfigService>().SetupGet(x => x.HardcoverApiToken).Returns("secret");

            Mocker.GetMock<IHttpClient>()
                .Setup(x => x.Execute(It.IsAny<HttpRequest>()))
                .Returns<HttpRequest>(request =>
                {
                    _requests.Add(request);
                    var response = _responses.Dequeue();

                    return new HttpResponse(request, response.Headers, response.Content, response.StatusCode);
                });
        }

        private void GivenResponse(string content, HttpStatusCode status = HttpStatusCode.OK)
        {
            _responses.Enqueue(new HttpResponse(null, new HttpHeader(), content, status));
        }

        private static string Books()
        {
            return File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "Files", "Hardcover", "books.json"));
        }

        [Test]
        public void should_refuse_to_call_without_token()
        {
            Mocker.GetMock<IConfigService>().SetupGet(x => x.HardcoverApiToken).Returns(" ");

            Assert.Throws<HardcoverException>(() => Subject.SearchForNewBook("project hail mary", null));

            _requests.Should().BeEmpty();
        }

        [TestCase("secret")]
        [TestCase("Bearer secret")]
        [TestCase("  bearer secret ")]
        public void should_send_token_as_bearer_exactly_once(string token)
        {
            Mocker.GetMock<IConfigService>().SetupGet(x => x.HardcoverApiToken).Returns(token);
            GivenResponse("{\"data\":{\"search\":{\"ids\":[]}}}");

            Subject.SearchForNewBook("project hail mary", null).Should().BeEmpty();

            var request = _requests.Single();

            request.Url.FullUri.Should().Be(HardcoverProxy.ApiUrl);
            request.Headers["Authorization"].ToLowerInvariant().Should().Be("bearer secret");
        }

        [Test]
        public void should_search_then_load_books_in_search_order()
        {
            GivenResponse("{\"data\":{\"search\":{\"ids\":[\"369893\",427578]}}}");
            GivenResponse(Books());

            var books = Subject.SearchForNewBook("pratchett weir", null);

            _requests.Should().HaveCount(2);
            books.Select(x => x.ForeignBookId).Should().Equal("hc-369893", "hc-427578");

            Mocker.GetMock<IMetadataDbLinker>()
                .Verify(x => x.Link(It.IsAny<Book>(), It.Is<AuthorMetadata>(a => a.ForeignAuthorId == "hc-99")), Times.Once());
        }

        [Test]
        public void should_find_book_by_isbn_through_its_edition()
        {
            GivenResponse("{\"data\":{\"editions\":[{\"id\":30405274,\"book_id\":427578}]}}");
            GivenResponse(Books());

            var books = Subject.SearchByIsbn("978-0593135204");

            books.Should().ContainSingle().Which.ForeignBookId.Should().Be("hc-427578");
        }

        [Test]
        public void should_get_book_info_with_authors()
        {
            GivenResponse(Books());

            var result = Subject.GetBookInfo("hc-427578");

            result.Item1.Should().Be("hc-204214");
            result.Item2.ForeignBookId.Should().Be("hc-427578");
            result.Item3.Should().ContainSingle().Which.Name.Should().Be("Andy Weir");
        }

        [Test]
        public void should_throw_not_found_for_unknown_book()
        {
            GivenResponse("{\"data\":{\"books\":[]}}");

            Assert.Throws<BookNotFoundException>(() => Subject.GetBookInfo("hc-1"));
        }

        [Test]
        public void should_throw_not_found_for_unknown_author()
        {
            GivenResponse("{\"data\":{\"authors\":[]}}");

            Assert.Throws<AuthorNotFoundException>(() => Subject.GetAuthorSummary("hc-1"));
        }

        [Test]
        public void should_not_call_api_for_id_of_another_provider()
        {
            Assert.Throws<AuthorNotFoundException>(() => Subject.GetAuthorSummary("OL25712A"));

            _requests.Should().BeEmpty();
        }

        [Test]
        public void should_explain_rejected_token()
        {
            GivenResponse("{\"error\":\"invalid_token\"}", HttpStatusCode.Unauthorized);

            Assert.Throws<HardcoverException>(() => Subject.GetAuthorSummary("hc-1"))
                .Message.Should().Contain("rejected the API token");
        }

        [Test]
        public void should_report_graphql_error()
        {
            GivenResponse("{\"errors\":[{\"message\":\"field 'nope' not found in type: 'books'\"}]}");

            Assert.Throws<HardcoverException>(() => Subject.GetBookInfo("hc-1"))
                .Message.Should().Contain("field 'nope' not found");
        }

        [Test]
        public void should_use_own_rate_limit_lane_for_interactive_searches()
        {
            GivenResponse("{\"data\":{\"search\":{\"ids\":[]}}}");
            GivenResponse("{\"data\":{\"search\":{\"ids\":[]}}}");

            Subject.SearchForNewBook("project hail mary", null);

            using (MetadataRequestContext.Interactive())
            {
                Subject.SearchForNewBook("project hail mary", null);
            }

            _requests.Select(x => x.RateLimitKey).Should().Equal("hardcover", "hardcover-interactive");
            _requests[1].RateLimit.Should().BeLessThan(_requests[0].RateLimit);
            MetadataRequestContext.IsInteractive.Should().BeFalse();
        }

        [Test]
        public void should_keep_the_last_daily_requests_for_interactive_searches()
        {
            HardcoverProxy.ResetDailyCount(HardcoverProxy.DailyLimit - HardcoverProxy.ReservedForInteractive);

            Assert.Throws<HardcoverException>(() => Subject.SearchForNewBook("project hail mary", null));
            _requests.Should().BeEmpty();

            GivenResponse("{\"data\":{\"search\":{\"ids\":[]}}}");

            using (MetadataRequestContext.Interactive())
            {
                Subject.SearchForNewBook("project hail mary", null).Should().BeEmpty();
            }

            _requests.Should().HaveCount(1);
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_read_books_with_a_status_page_by_page()
        {
            var book = "{\"edition_id\":null,\"book\":{\"id\":1,\"title\":\"A\",\"contributions\":[{\"author\":{\"id\":2,\"name\":\"B\"}}]}}";

            GivenResponse("{\"data\":{\"me\":[{\"id\":77,\"username\":\"reader\"}]}}");
            GivenResponse("{\"data\":{\"user_books\":[" + string.Join(",", Enumerable.Repeat(book, 100)) + "]}}");
            GivenResponse("{\"data\":{\"user_books\":[" + book + "]}}");

            Subject.GetBooksWithStatus(new[] { 1 }).Should().HaveCount(101);

            _requests.Should().HaveCount(3);
            _requests[1].ContentSummary.Should().StartWith("query StatusBooks");
        }

        [Test]
        public void should_continue_the_daily_count_after_a_restart()
        {
            HardcoverProxy.ForgetDailyCount();

            Mocker.GetMock<IConfigService>().SetupGet(x => x.HardcoverRequestCount)
                .Returns(System.DateTime.UtcNow.ToString("yyyy-MM-dd") + ":1200");

            GivenResponse("{\"data\":{\"search\":{\"ids\":[]}}}");
            Subject.SearchForNewBook("project hail mary", null);

            HardcoverProxy.UsedToday.Should().Be(1200 + HardcoverProxy.SaveCountEvery + 1);
        }

        [Test]
        public void should_not_continue_the_count_of_another_day()
        {
            HardcoverProxy.ForgetDailyCount();

            Mocker.GetMock<IConfigService>().SetupGet(x => x.HardcoverRequestCount).Returns("2020-01-01:4000");

            GivenResponse("{\"data\":{\"search\":{\"ids\":[]}}}");
            Subject.SearchForNewBook("project hail mary", null);

            HardcoverProxy.UsedToday.Should().Be(1);
        }

        [Test]
        public void should_count_repeated_requests_and_save_the_count()
        {
            HardcoverProxy.ResetDailyCount(HardcoverProxy.SaveCountEvery - 2);

            var slowDown = new HttpHeader();
            slowDown["Retry-After"] = "1";
            _responses.Enqueue(new HttpResponse(null, slowDown, string.Empty, HttpStatusCode.TooManyRequests));
            GivenResponse("{\"data\":{\"search\":{\"ids\":[]}}}");

            Subject.SearchForNewBook("project hail mary", null);

            HardcoverProxy.UsedToday.Should().Be(HardcoverProxy.SaveCountEvery);
            Mocker.GetMock<IConfigService>().VerifySet(x => x.HardcoverRequestCount = System.DateTime.UtcNow.ToString("yyyy-MM-dd") + ":" + HardcoverProxy.SaveCountEvery, Times.Once());
        }
    }
}
