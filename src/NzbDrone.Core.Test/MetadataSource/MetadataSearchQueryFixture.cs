using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MetadataSource;

namespace NzbDrone.Core.Test.MetadataSource
{
    [TestFixture]
    public class MetadataSearchQueryFixture
    {
        [TestCase("guards guards", null, "guards guards", true)]
        [TestCase("  Dune  ", null, "Dune", true)]
        [TestCase("work:OL453735W", "work", "OL453735W", true)]
        [TestCase("ISBN: 9780552166669", "isbn", "9780552166669", true)]
        [TestCase("author:hc-123", "author", "hc-123", true)]
        [TestCase("edition:", "edition", "", false)]
        [TestCase("asin:B00 354", "asin", "B00 354", false)]
        [TestCase("Dune: Messiah", null, "Dune: Messiah", true)]
        [TestCase("a:b:c", null, "a:b:c", true)]
        public void should_parse_query(string query, string prefix, string term, bool valid)
        {
            var result = MetadataSearchQuery.Parse(query);

            result.Prefix.Should().Be(prefix);
            result.Term.Should().Be(term);
            result.IsValid.Should().Be(valid);
        }
    }
}
