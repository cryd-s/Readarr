using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Books;
using NzbDrone.Core.Download.Aggregation.Aggregators;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Profiles.Qualities;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Download.Aggregation
{
    [TestFixture]
    public class AggregateQualityFixture : CoreTest<AggregateQuality>
    {
        private RemoteBook GivenRelease(string title, params Quality[] allowed)
        {
            var author = Builder<Author>.CreateNew()
                .With(c => c.QualityProfile = new QualityProfile
                {
                    Items = Qualities.QualityFixture.GetDefaultQualities(allowed)
                })
                .Build();

            return new RemoteBook
            {
                Author = author,
                Release = new ReleaseInfo { Title = title },
                ParsedBookInfo = new ParsedBookInfo { Quality = QualityParser.ParseQuality(title) }
            };
        }

        [Test]
        public void should_use_wanted_format_of_multi_format_release()
        {
            var remoteBook = GivenRelease("Pride and Prejudice by Jane Austen [ENG / azw3 epub mobi]", Quality.EPUB);

            remoteBook.ParsedBookInfo.Quality.Quality.Should().Be(Quality.AZW3);

            Subject.Aggregate(remoteBook);

            remoteBook.ParsedBookInfo.Quality.Quality.Should().Be(Quality.EPUB);
        }

        [Test]
        public void should_use_highest_ranked_wanted_format()
        {
            var remoteBook = GivenRelease("Pride and Prejudice by Jane Austen [ENG / azw3 epub mobi pdf]", Quality.PDF, Quality.MOBI, Quality.AZW3);

            Subject.Aggregate(remoteBook);

            remoteBook.ParsedBookInfo.Quality.Quality.Should().Be(Quality.AZW3);
        }

        [Test]
        public void should_keep_revision()
        {
            var remoteBook = GivenRelease("Pride and Prejudice by Jane Austen [azw3 epub] PROPER", Quality.EPUB);

            Subject.Aggregate(remoteBook);

            remoteBook.ParsedBookInfo.Quality.Quality.Should().Be(Quality.EPUB);
            remoteBook.ParsedBookInfo.Quality.Revision.Version.Should().Be(2);
        }

        [Test]
        public void should_not_change_quality_if_no_listed_format_is_wanted()
        {
            var remoteBook = GivenRelease("Pride and Prejudice by Jane Austen [ENG / azw3 mobi]", Quality.EPUB);

            Subject.Aggregate(remoteBook);

            remoteBook.ParsedBookInfo.Quality.Quality.Should().Be(Quality.AZW3);
        }

        [TestCase("Pride and Prejudice by Jane Austen [ENG / epub]", "EPUB")]
        [TestCase("Pride and Prejudice by Jane Austen [ENG / azw3]", "AZW3")]
        [TestCase("Pride and Prejudice by Jane Austen [ENG / MP3]", "MP3")]
        public void should_not_change_single_format_release(string title, string expected)
        {
            var remoteBook = GivenRelease(title, Quality.EPUB, Quality.MOBI);

            Subject.Aggregate(remoteBook);

            remoteBook.ParsedBookInfo.Quality.Quality.Name.Should().Be(expected);
        }

        [Test]
        public void should_not_throw_without_author()
        {
            var remoteBook = GivenRelease("Pride and Prejudice by Jane Austen [ENG / azw3 epub mobi]", Quality.EPUB);
            remoteBook.Author = null;

            Subject.Aggregate(remoteBook);

            remoteBook.ParsedBookInfo.Quality.Quality.Should().Be(Quality.AZW3);
        }
    }
}
