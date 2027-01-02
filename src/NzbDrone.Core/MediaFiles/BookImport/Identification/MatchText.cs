using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NzbDrone.Common.Extensions;

namespace NzbDrone.Core.MediaFiles.BookImport.Identification
{
    // Compares what a file says about itself with what the metadata source says.
    // Files name the same author and book in many ways: "Joanne K. Rowling" for "J. K. Rowling",
    // "Krieg der Klone 02 - Geisterbrigaden" for "Geisterbrigaden", "Das Paket. Thriller" for "Das Paket".
    public static class MatchText
    {
        // A title further away than this is another book, whatever else agrees
        public const double WrongBookDistance = 0.25;

        private static readonly Regex NotWordRegex = new Regex(@"[^\p{L}\p{N}]+", RegexOptions.Compiled);
        private static readonly Regex NumberRegex = new Regex(@"\d+", RegexOptions.Compiled);
        private static readonly Regex TrailingBracketRegex = new Regex(@"\s*[\(\[][^\)\]]*[\)\]]\s*$", RegexOptions.Compiled);
        private static readonly Regex PartSeparatorRegex = new Regex(@"\s+[-–—|]\s+|\s*[:;_]\s+|\.\s+(?=\p{Lu})", RegexOptions.Compiled);
        private static readonly Regex LeadingNumberRegex = new Regex(@"^(?:.{0,40}?\s)?(?:\#|nr\.?\s*|band\s*|bd\.?\s*|teil\s*|vol\.?\s*)?\d{1,4}[\.:]?\s+(?=\p{L})", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex GenreRegex = new Regex(
            @"[\s\.,:;\-–—]+(?:ein\s+|eine\s+|a\s+)?(?:roman|thriller|psychothriller|kriminalroman|krimi|novelle|erzählung|erzaehlung|erzahlung|erzählungen|erzahlungen|novel|fantasy-roman|science-fiction-roman|sf-roman|historischer\s+roman)\s*$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly HashSet<string> EmptyParts = new HashSet<string>
        {
            "roman", "thriller", "krimi", "kriminalroman", "novelle", "novel", "band", "teil", "buch", "book", "volume", "german", "deutsch", "ebook", "epub"
        };

        public static string Fold(string text)
        {
            if (text.IsNullOrWhiteSpace())
            {
                return string.Empty;
            }

            return NotWordRegex.Replace(text.Replace("ß", "ss").ToLowerInvariant().RemoveAccent(), " ").Trim();
        }

        // True when both names can be the same person: the same last name, and first names that agree
        // where both give them, as a name or as its initial. A name without first names is nobody in particular.
        public static bool IsSameAuthor(string first, string second)
        {
            var a = Fold(first).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var b = Fold(second).Split(' ', StringSplitOptions.RemoveEmptyEntries);

            if (a.Length == 0 || b.Length == 0)
            {
                return false;
            }

            if (a.SequenceEqual(b))
            {
                return true;
            }

            if (a.Length < 2 || b.Length < 2 || a[a.Length - 1] != b[b.Length - 1])
            {
                return false;
            }

            var shared = Math.Min(a.Length, b.Length) - 1;

            for (var i = 0; i < shared; i++)
            {
                if (!IsSameFirstName(a[i], b[i]))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsSameFirstName(string first, string second)
        {
            return first == second ||
                   (first.Length == 1 && second.StartsWith(first, StringComparison.Ordinal)) ||
                   (second.Length == 1 && first.StartsWith(second, StringComparison.Ordinal));
        }

        // The title as it stands, and without what is often added to it: a note in brackets at the end, the kind of book
        public static List<string> WholeTitles(string title)
        {
            var result = new List<string>();

            if (title.IsNullOrWhiteSpace())
            {
                return result;
            }

            Add(result, title);

            var withoutBracket = TrailingBracketRegex.Replace(title, string.Empty);
            Add(result, withoutBracket);
            Add(result, GenreRegex.Replace(withoutBracket, string.Empty));

            return result;
        }

        // The whole titles, and the parts a longer title is made of: "Krieg der Klone 02 - Geisterbrigaden"
        // also gives "Geisterbrigaden". The part that names a series with a number is left out, it fits every book of the series.
        public static List<string> TitleVariants(string title)
        {
            var result = WholeTitles(title);

            foreach (var whole in result.ToList())
            {
                var parts = PartSeparatorRegex.Split(whole).Select(x => x.Trim()).Where(x => x.Length > 0).ToList();

                if (parts.Count > 1)
                {
                    for (var i = 0; i < parts.Count; i++)
                    {
                        AddPart(result, parts[i]);

                        if (i > 0 && i < parts.Count - 1)
                        {
                            AddPart(result, string.Join(" ", parts.Skip(i)));
                        }
                    }
                }

                var withoutNumber = LeadingNumberRegex.Replace(whole, string.Empty);

                if (withoutNumber.Length < whole.Length)
                {
                    AddPart(result, withoutNumber);
                    AddPart(result, GenreRegex.Replace(withoutNumber, string.Empty));
                }
            }

            return result;
        }

        // How far the titles of a file are from the titles of an edition, 0 for the same and 1 for nothing in common
        public static double TitleDistance(string fileTitle, IEnumerable<string> editionTitles)
        {
            var editionWhole = editionTitles.SelectMany(WholeTitles).Distinct().ToList();
            var fileWhole = WholeTitles(fileTitle);

            if (!fileWhole.Any() || !editionWhole.Any())
            {
                return 1.0;
            }

            // Parts are only taken from one side at a time. Two titles that share a part, such as the
            // name of their series, are not the same book.
            var best = Best(TitleVariants(fileTitle), editionWhole);

            if (best > 0.0)
            {
                best = Math.Min(best, Best(fileWhole, editionTitles.SelectMany(TitleVariants).Distinct().ToList()));
            }

            return best;
        }

        private static double Best(List<string> first, List<string> second)
        {
            var best = 1.0;

            foreach (var a in first)
            {
                foreach (var b in second)
                {
                    best = Math.Min(best, Score(a, b));
                }
            }

            return best;
        }

        private static double Score(string first, string second)
        {
            var a = Fold(first).Replace(" ", string.Empty);
            var b = Fold(second).Replace(" ", string.Empty);

            if (a.Length == 0 || b.Length == 0)
            {
                return 1.0;
            }

            var score = 1.0 - a.LevenshteinCoefficient(b);

            // "Band 2" is not "Band 3", however alike they read
            var numbersA = Numbers(a);
            var numbersB = Numbers(b);

            if (numbersA.Any() && numbersB.Any() && !numbersA.SetEquals(numbersB))
            {
                score = Math.Max(score, 0.6);
            }

            return score;
        }

        private static HashSet<string> Numbers(string text)
        {
            return NumberRegex.Matches(text).Select(x => x.Value.TrimStart('0')).ToHashSet();
        }

        private static void Add(List<string> result, string title)
        {
            title = title?.Trim();

            if (title.IsNotNullOrWhiteSpace() && !result.Contains(title))
            {
                result.Add(title);
            }
        }

        private static void AddPart(List<string> result, string part)
        {
            var folded = Fold(part);
            var letters = folded.Count(char.IsLetter);

            // Too short to tell books apart, or the numbered name of a series
            if (letters < 5 || EmptyParts.Contains(folded) || (NumberRegex.IsMatch(folded) && folded.Split(' ').Length <= 4 && char.IsDigit(folded[folded.Length - 1])))
            {
                return;
            }

            Add(result, part);
        }
    }
}
