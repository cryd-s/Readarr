using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using NzbDrone.Common.Extensions;

namespace NzbDrone.Core.Books.Magazines
{
    // A magazine is kept as an author whose id starts with "mag-", and every issue as one of its books.
    // No metadata source knows magazines: the issues are made from the release names the indexers offer.
    public static class Magazine
    {
        public const string IdPrefix = "mag-";
        public const string Disambiguation = "Magazine";

        private static readonly Regex WordRegex = new Regex(@"[\p{L}\p{N}]+", RegexOptions.Compiled);
        private static readonly Regex ApostropheRegex = new Regex(@"['’`´]", RegexOptions.Compiled);

        public static bool IsMagazineId(string foreignId)
        {
            return foreignId != null && foreignId.StartsWith(IdPrefix, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsMagazine(this Author author)
        {
            return author != null && IsMagazineId(author.Metadata?.Value?.ForeignAuthorId);
        }

        public static string GetAuthorId(string name)
        {
            return IdPrefix + string.Join("-", Words(name));
        }

        public static string GetIssueId(string authorId, string issueKey)
        {
            return authorId + "-" + issueKey.ToLowerInvariant();
        }

        // Lower case words without apostrophes and accents: "Men's Health" and "Mens.Health" give the same words
        public static List<string> Words(string text)
        {
            if (text.IsNullOrWhiteSpace())
            {
                return new List<string>();
            }

            var folded = new StringBuilder();

            foreach (var c in ApostropheRegex.Replace(text, string.Empty).Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                {
                    folded.Append(c);
                }
            }

            return WordRegex.Matches(folded.ToString().ToLowerInvariant()).Select(x => x.Value).ToList();
        }

        public static Author NewAuthor(string name)
        {
            name = name.Trim();

            var metadata = new AuthorMetadata
            {
                ForeignAuthorId = GetAuthorId(name),
                TitleSlug = GetAuthorId(name),
                Name = name,
                SortName = name.ToLowerInvariant(),
                NameLastFirst = name,
                SortNameLastFirst = name.ToLowerInvariant(),
                Disambiguation = Disambiguation,
                Overview = "Magazine. New issues are looked for on the indexers and downloaded as they appear.",
                Status = AuthorStatusType.Continuing
            };

            return new Author
            {
                Metadata = metadata,
                CleanName = Parser.Parser.CleanAuthorName(name),
                Books = new List<Book>(),
                Series = new List<Series>()
            };
        }
    }
}
