using System.Collections.Generic;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Books;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.DecisionEngine.Specifications;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.DecisionEngineTests
{
    [TestFixture]
    public class ReleaseLanguageSpecificationFixture : CoreTest<ReleaseLanguageSpecification>
    {
        [SetUp]
        public void Setup()
        {
            Mocker.GetMock<IConfigService>().Setup(x => x.RejectReleasesInOtherLanguages).Returns(true);
        }

        [Test]
        public void should_accept_other_language_when_switched_off()
        {
            Mocker.GetMock<IConfigService>().Setup(x => x.RejectReleasesInOtherLanguages).Returns(false);

            Subject.IsSatisfiedBy(GivenRelease("Michael.Ondaatje.Le.patient.anglais.FRENCH.EPUB", "ger"), null).Accepted.Should().BeTrue();
        }

        private RemoteBook GivenRelease(string releaseTitle, string editionLanguage, string editionTitle = "Der englische Patient", string bookTitle = "The English Patient")
        {
            var book = new Book
            {
                Title = bookTitle,
                Editions = new List<Edition>
                {
                    new Edition { Title = editionTitle, Language = editionLanguage, Monitored = true },
                    new Edition { Title = "Unmonitored", Language = "fre", Monitored = false }
                }
            };

            return new RemoteBook
            {
                Author = new Author { Name = "Michael Ondaatje" },
                Books = new List<Book> { book },
                Release = new ReleaseInfo { Title = releaseTitle }
            };
        }

        [TestCase("Michael Ondaatje - Der englische Patient (epub)")]
        [TestCase("Michael Ondaatje - Der englische Patient German eBook-GROUP")]
        [TestCase("Michael.Ondaatje.Der.englische.Patient.GERMAN.ENGLISH.RETAIL.EPUB")]
        [TestCase("Ondaatje, Michael - Der englische Patient [Deutsch]")]
        [TestCase("Michael Ondaatje - The English Patient")]
        public void should_accept_for_german_edition(string title)
        {
            Subject.IsSatisfiedBy(GivenRelease(title, "ger"), null).Accepted.Should().BeTrue();
        }

        [TestCase("Michael Ondaatje - Der englische Patient ENGLISH RETAIL EPUB")]
        [TestCase("Michael.Ondaatje.Le.patient.anglais.FRENCH.EPUB")]
        [TestCase("Michael Ondaatje - Il paziente inglese [ITA]")]
        public void should_reject_other_language_for_german_edition(string title)
        {
            Subject.IsSatisfiedBy(GivenRelease(title, "ger"), null).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_not_mistake_a_language_in_the_book_title_for_a_marker()
        {
            var release = GivenRelease("Some Author - French Kiss (epub)", "deu", "French Kiss", "French Kiss");

            Subject.IsSatisfiedBy(release, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_when_edition_language_is_unknown()
        {
            Subject.IsSatisfiedBy(GivenRelease("Michael Ondaatje - The English Patient ENGLISH", null), null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_english_release_for_english_edition()
        {
            Subject.IsSatisfiedBy(GivenRelease("Michael Ondaatje - The English Patient ENGLISH EPUB", "eng", "The English Patient"), null).Accepted.Should().BeTrue();
        }
    }
}
