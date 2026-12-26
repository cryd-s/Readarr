using System.Linq;
using NzbDrone.Common.Extensions;

namespace NzbDrone.Core.MetadataSource
{
    // Splits lookups such as "author:OL25712A" or "isbn:9780552166669" into their parts
    public class MetadataSearchQuery
    {
        private static readonly string[] Prefixes = { "author", "work", "edition", "isbn", "asin" };

        public string Prefix { get; private set; }
        public string Term { get; private set; }

        public bool IsIdLookup => Prefix != null;

        public static MetadataSearchQuery Parse(string query)
        {
            var result = new MetadataSearchQuery { Term = (query ?? string.Empty).Trim() };
            var split = result.Term.Split(':');

            if (split.Length == 2 && Prefixes.Contains(split[0].Trim().ToLowerInvariant()))
            {
                result.Prefix = split[0].Trim().ToLowerInvariant();
                result.Term = split[1].Trim();
            }

            return result;
        }

        // An id lookup without a usable id can never match anything
        public bool IsValid => !IsIdLookup || (Term.IsNotNullOrWhiteSpace() && !Term.Any(char.IsWhiteSpace));
    }
}
