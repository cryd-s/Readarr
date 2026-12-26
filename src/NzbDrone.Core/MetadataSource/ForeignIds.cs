using System.Text.RegularExpressions;
using NzbDrone.Common.Extensions;

namespace NzbDrone.Core.MetadataSource
{
    // Every metadata provider has its own id format, so the id of an author, book or edition
    // tells us which provider it came from and has to be asked again when it is refreshed:
    //   Goodreads:    123456
    //   Open Library: OL25712A (author), OL453735W (work), OL52819806M (edition), OL339711L (series)
    //   Hardcover:    hc-123456
    public static class ForeignIds
    {
        public const string HardcoverPrefix = "hc-";

        private static readonly Regex OpenLibraryRegex = new Regex(@"^OL\d+[AWML]$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex HardcoverRegex = new Regex(@"^hc-\d+$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static MetadataProviderType GetProvider(string foreignId)
        {
            if (foreignId.IsNotNullOrWhiteSpace())
            {
                if (OpenLibraryRegex.IsMatch(foreignId))
                {
                    return MetadataProviderType.OpenLibrary;
                }

                if (HardcoverRegex.IsMatch(foreignId))
                {
                    return MetadataProviderType.Hardcover;
                }
            }

            return MetadataProviderType.Goodreads;
        }

        // Name of the identifier written to ebook files and Calibre for an edition id
        public static string GetIdentifierName(string foreignId)
        {
            switch (GetProvider(foreignId))
            {
                case MetadataProviderType.OpenLibrary:
                    return "openlibrary";
                case MetadataProviderType.Hardcover:
                    return "hardcover";
                default:
                    return "goodreads";
            }
        }

        public static string ToHardcover(long id)
        {
            return HardcoverPrefix + id;
        }

        public static bool TryParseHardcover(string foreignId, out int id)
        {
            id = 0;

            if (foreignId.IsNullOrWhiteSpace())
            {
                return false;
            }

            var raw = foreignId.Trim();

            if (raw.StartsWith(HardcoverPrefix, System.StringComparison.OrdinalIgnoreCase))
            {
                raw = raw.Substring(HardcoverPrefix.Length);
            }

            return int.TryParse(raw, out id) && id > 0;
        }
    }
}
