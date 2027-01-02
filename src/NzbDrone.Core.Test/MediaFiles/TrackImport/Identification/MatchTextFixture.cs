using System.Collections.Generic;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Books;
using NzbDrone.Core.MediaFiles.BookImport.Identification;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles.BookImport.Identification
{
    [TestFixture]
    public class MatchTextFixture : TestBase
    {
        [TestCase("Joanne K. Rowling", "J. K. Rowling")]
        [TestCase("J.K. Rowling", "Joanne K. Rowling")]
        [TestCase("Stephen King", "Stephen Edwin King")]
        [TestCase("J. R. R. Tolkien", "John Ronald Reuel Tolkien")]
        [TestCase("Frank Schatzing", "Frank Schätzing")]
        [TestCase("JUSSI ADLER-OLSEN", "Jussi Adler Olsen")]
        [TestCase("Cixin Liu", "Cixin Liu")]
        public void should_take_names_of_one_person_as_the_same(string first, string second)
        {
            MatchText.IsSameAuthor(first, second).Should().BeTrue();
            MatchText.IsSameAuthor(second, first).Should().BeTrue();
        }

        [TestCase("John Smith", "Jane Smith")]
        [TestCase("Stephen King", "Stephen Hawking")]
        [TestCase("Rowling", "J. K. Rowling")]
        [TestCase("Perry Rhodan", "Clark Darlton")]
        [TestCase("K. H. Scheer", "H. K. Scheer")]
        [TestCase("", "J. K. Rowling")]
        public void should_keep_different_people_apart(string first, string second)
        {
            MatchText.IsSameAuthor(first, second).Should().BeFalse();
        }

        [TestCase("Harry Potter und der Gefangene von Askaban", "Harry Potter 3 und der Gefangene von Askaban")]
        [TestCase("Harry Potter und die Heiligtumer des Todes", "Harry Potter und die Heiligtümer des Todes")]
        [TestCase("Krieg der Klone 02 - Geisterbrigaden", "Geisterbrigaden")]
        [TestCase("Der Ruul-Konflikt 06 - Im Angesicht der Niederlage", "Im Angesicht der Niederlage")]
        [TestCase("Lightlark 03 - Skyshade", "Skyshade")]
        [TestCase("Selection 5. Die Krone", "Die Krone")]
        [TestCase("2237 - Das Vampir-Amulett", "Das Vampir-Amulett")]
        [TestCase("Der Wal und das Ende der Welt. Roman", "Der Wal und das Ende der Welt")]
        [TestCase("Das Paket: Psychothriller", "Das Paket")]
        [TestCase("Das Chalet (German Edition)", "Das Chalet")]
        [TestCase("Die Farben der Schönheit - Sophias Triumph", "Sophias Triumph")]
        [TestCase("Harry Potter und der Feuerkelch", "Harry Potter und der Feuerkelch. Bd. 4. Ausgabe für Erwachsene")]
        [TestCase("Es", "Es")]
        public void should_take_spellings_of_one_title_as_the_same(string fileTitle, string editionTitle)
        {
            MatchText.TitleDistance(fileTitle, new[] { editionTitle }).Should().BeLessThan(0.1);
        }

        [TestCase("Harry Potter und der Gefangene von Askaban", "Harry Potter und der Stein der Weisen")]
        [TestCase("Harry Potter 5 und der Orden des Phönix", "Harry Potter ve Felsefe Tasi. Harry Potter und der Stein der Weisen. Türkische Ausgabe.")]
        [TestCase("Harry Potter und das verwunschene Kind - Teil eins und zwei", "Magischer Würfel, Harry Potter, die letzte Herausforderung, aufklappbarer Kunststoff-Würfel")]
        [TestCase("Perry Rhodan 100 - Der Zielstern", "Perry Rhodan 101 - Der Weltraum-Tramp")]
        [TestCase("Der Ruul-Konflikt 06 - Im Angesicht der Niederlage", "Der Ruul-Konflikt 07 - Bruder im Geiste")]
        [TestCase("Star Wars - Die Kundschafter", "Star Wars - Die dunkle Seite der Macht")]
        [TestCase("Das Lied von Eis und Feuer 1", "Das Lied von Eis und Feuer 2")]
        [TestCase("Es", "Sie")]
        [TestCase("", "Es")]
        public void should_keep_different_books_apart(string fileTitle, string editionTitle)
        {
            MatchText.TitleDistance(fileTitle, new[] { editionTitle }).Should().BeGreaterThan(MatchText.WrongBookDistance);
        }

        private static Distance BookDistance(string fileAuthor, string fileTitle, string author, string editionTitle, string fileIsbn = null, string editionIsbn = null)
        {
            var metadata = new AuthorMetadata { Name = author };
            var book = new Book { Title = editionTitle, AuthorMetadata = metadata, SeriesLinks = new List<SeriesBookLink>() };
            var edition = new Edition { Title = editionTitle, Book = book, Language = "ger", Isbn13 = editionIsbn, ReleaseDate = new System.DateTime(2005, 1, 1) };

            var local = new LocalBook
            {
                Path = "/data/a/b/c.epub",
                FileTrackInfo = new ParsedTrackInfo
                {
                    Authors = new List<string> { fileAuthor },
                    BookTitle = fileTitle,
                    Language = "de",
                    Isbn = fileIsbn,
                    Year = 2005
                }
            };

            return DistanceCalculator.BookDistance(new List<LocalBook> { local }, edition);
        }

        [Test]
        public void should_not_accept_another_book_of_the_author_in_the_same_language()
        {
            BookDistance("Joanne K. Rowling", "Harry Potter und der Gefangene von Askaban", "J. K. Rowling", "Harry Potter und der Stein der Weisen")
                .NormalizedDistance().Should().BeGreaterThan(0.2);
        }

        [Test]
        public void should_accept_the_book_under_another_spelling_of_author_and_title()
        {
            BookDistance("Joanne K. Rowling", "Harry Potter und der Gefangene von Askaban", "J. K. Rowling", "Harry Potter 3 und der Gefangene von Askaban")
                .NormalizedDistance().Should().BeLessThan(0.05);
        }

        [Test]
        public void should_accept_a_title_with_its_series_in_front()
        {
            BookDistance("John Scalzi", "Krieg der Klone 02 - Geisterbrigaden", "John Scalzi", "Geisterbrigaden")
                .NormalizedDistance().Should().BeLessThan(0.05);
        }

        [Test]
        public void should_accept_an_edition_by_its_isbn_whatever_the_title_says()
        {
            BookDistance("J. K. Rowling", "HP5", "J. K. Rowling", "Harry Potter und der Orden des Phönix", "9783551557452", "9783551557452")
                .NormalizedDistance().Should().BeLessThan(0.2);
        }
    }
}
