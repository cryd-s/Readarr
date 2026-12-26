using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MetadataSource;

namespace NzbDrone.Core.Test.MetadataSource
{
    [TestFixture]
    public class ForeignIdsFixture
    {
        [TestCase("1654", MetadataProviderType.Goodreads)]
        [TestCase("OL25712A", MetadataProviderType.OpenLibrary)]
        [TestCase("OL453735W", MetadataProviderType.OpenLibrary)]
        [TestCase("OL52819806M", MetadataProviderType.OpenLibrary)]
        [TestCase("ol339711l", MetadataProviderType.OpenLibrary)]
        [TestCase("hc-427578", MetadataProviderType.Hardcover)]
        [TestCase("OL25712", MetadataProviderType.Goodreads)]
        [TestCase("hc-", MetadataProviderType.Goodreads)]
        [TestCase("", MetadataProviderType.Goodreads)]
        [TestCase(null, MetadataProviderType.Goodreads)]
        public void should_detect_provider_from_id(string id, MetadataProviderType expected)
        {
            ForeignIds.GetProvider(id).Should().Be(expected);
        }

        [TestCase("1654", "goodreads")]
        [TestCase("OL52819806M", "openlibrary")]
        [TestCase("hc-30405274", "hardcover")]
        public void should_name_file_identifier_after_provider(string id, string expected)
        {
            ForeignIds.GetIdentifierName(id).Should().Be(expected);
        }

        [TestCase("hc-427578", true, 427578)]
        [TestCase("427578", true, 427578)]
        [TestCase("HC-12", true, 12)]
        [TestCase("hc-abc", false, 0)]
        [TestCase("OL25712A", false, 0)]
        [TestCase("-5", false, 0)]
        [TestCase(null, false, 0)]
        public void should_parse_hardcover_id(string id, bool valid, int expected)
        {
            ForeignIds.TryParseHardcover(id, out var result).Should().Be(valid);

            if (valid)
            {
                result.Should().Be(expected);
            }
        }

        [Test]
        public void should_round_trip_hardcover_id()
        {
            ForeignIds.TryParseHardcover(ForeignIds.ToHardcover(427578), out var id).Should().BeTrue();
            id.Should().Be(427578);
        }
    }
}
