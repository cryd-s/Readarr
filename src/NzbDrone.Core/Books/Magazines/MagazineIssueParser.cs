using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace NzbDrone.Core.Books.Magazines
{
    // Reads the issue out of a release name such as "Mens.Health.UK.January.2027.True.PDF-GRP"
    public static class MagazineIssueParser
    {
        private static readonly Dictionary<string, int> Months = new Dictionary<string, int>
        {
            { "january", 1 }, { "jan", 1 }, { "januar", 1 },
            { "february", 2 }, { "feb", 2 }, { "februar", 2 },
            { "march", 3 }, { "mar", 3 }, { "marz", 3 }, { "maerz", 3 },
            { "april", 4 }, { "apr", 4 },
            { "may", 5 }, { "mai", 5 },
            { "june", 6 }, { "jun", 6 }, { "juni", 6 },
            { "july", 7 }, { "jul", 7 }, { "juli", 7 },
            { "august", 8 }, { "aug", 8 },
            { "september", 9 }, { "sep", 9 }, { "sept", 9 },
            { "october", 10 }, { "oct", 10 }, { "oktober", 10 }, { "okt", 10 },
            { "november", 11 }, { "nov", 11 },
            { "december", 12 }, { "dec", 12 }, { "dezember", 12 }, { "dez", 12 }
        };

        private static readonly Dictionary<string, string> Seasons = new Dictionary<string, string>
        {
            { "spring", "spring" }, { "fruhling", "spring" }, { "fruhjahr", "spring" },
            { "summer", "summer" }, { "sommer", "summer" },
            { "autumn", "autumn" }, { "fall", "autumn" }, { "herbst", "autumn" },
            { "winter", "winter" }
        };

        private static readonly Dictionary<string, int> SeasonMonths = new Dictionary<string, int>
        {
            { "spring", 3 }, { "summer", 6 }, { "autumn", 9 }, { "winter", 12 }
        };

        private static readonly HashSet<string> NumberWords = new HashSet<string> { "no", "nr", "issue", "ausgabe", "heft", "vol", "volume", "number", "nummer" };

        // Words between the name and the date that say nothing about which edition it is
        private static readonly HashSet<string> NoiseWords = new HashSet<string>
        {
            "the", "magazine", "magazin", "mag", "zeitschrift", "true", "pdf", "epub", "retail", "hq", "ebook", "edition", "vom", "from", "of", "a", "and", "und"
        };

        // Several issues in one release are left alone: they cannot be one issue
        private static readonly HashSet<string> PackWords = new HashSet<string>
        {
            "collection", "pack", "complete", "sammlung", "jahrgang", "compilation", "bundle", "issues", "ausgaben", "fullyear"
        };

        public static MagazineIssue Parse(string releaseTitle, string magazineName, DateTime? published = null)
        {
            var name = Magazine.Words(magazineName);
            var words = Magazine.Words(releaseTitle);

            if (name.Count == 0 || words.Count <= name.Count || !words.Take(name.Count).SequenceEqual(name))
            {
                return null;
            }

            var rest = words.Skip(name.Count).ToList();

            if (rest.Any(PackWords.Contains))
            {
                return null;
            }

            var yearIndex = rest.FindIndex(IsYear);
            var year = yearIndex >= 0 ? int.Parse(rest[yearIndex]) : 0;

            var months = new List<int>();
            var monthIndexes = new List<int>();

            for (var i = 0; i < rest.Count; i++)
            {
                // "Mar" and "May" are also words, but not next to a year or another month
                if (Months.TryGetValue(rest[i], out var month) && !months.Contains(month))
                {
                    months.Add(month);
                    monthIndexes.Add(i);
                }
            }

            var seasonIndex = rest.FindIndex(Seasons.ContainsKey);
            var numberIndex = rest.FindIndex(NumberWords.Contains);
            var number = numberIndex >= 0 && numberIndex + 1 < rest.Count && IsNumber(rest[numberIndex + 1], 1, 9999)
                ? int.Parse(rest[numberIndex + 1])
                : 0;

            string key;
            DateTime date;
            int firstDateIndex;

            if (months.Count > 0 && months.Count <= 2 && (year > 0 || published.HasValue))
            {
                year = year > 0 ? year : published.Value.Year;
                firstDateIndex = Math.Min(monthIndexes[0], yearIndex >= 0 ? yearIndex : int.MaxValue);

                var day = months.Count == 1 ? GetDayNextToMonth(rest, monthIndexes[0], yearIndex) : 0;

                key = $"{year}-{months[0]:00}";
                key += months.Count == 2 ? $"-{months[1]:00}" : string.Empty;
                key += day > 0 ? $"-{day:00}" : string.Empty;

                if (day > 0)
                {
                    firstDateIndex = Math.Min(firstDateIndex, monthIndexes[0] - 1);
                }

                date = SafeDate(year, months[0], day);
            }
            else if (TryNumericDate(rest, yearIndex, number > 0 ? numberIndex + 1 : -1, out var numericMonth, out var numericDay, out var numericStart))
            {
                firstDateIndex = numericStart;
                key = $"{year}-{numericMonth:00}" + (numericDay > 0 ? $"-{numericDay:00}" : string.Empty);
                date = SafeDate(year, numericMonth, numericDay);
            }
            else if (seasonIndex >= 0 && year > 0)
            {
                var season = Seasons[rest[seasonIndex]];
                firstDateIndex = Math.Min(seasonIndex, yearIndex);
                key = $"{year}-{season}";
                date = SafeDate(year, SeasonMonths[season], 0);
            }
            else if (number > 0 && (year > 0 || published.HasValue))
            {
                year = year > 0 ? year : published.Value.Year;
                firstDateIndex = Math.Min(numberIndex, yearIndex >= 0 ? yearIndex : int.MaxValue);
                key = $"{year}-N{number:00}";

                // The number says nothing about the month, so the day the release appeared has to do
                date = published.HasValue && published.Value.Year == year ? published.Value.Date : SafeDate(year, 1, 0);
            }
            else
            {
                return null;
            }

            var edition = rest.Take(Math.Max(firstDateIndex, 0))
                              .Where(x => !NoiseWords.Contains(x) && !NumberWords.Contains(x) && !IsNumber(x, 0, int.MaxValue))
                              .Take(3)
                              .ToList();

            var title = magazineName.Trim();

            if (edition.Any())
            {
                title += " " + string.Join(" ", edition.Select(FormatEditionWord));
                key = string.Join("-", edition) + "-" + key;
            }

            return new MagazineIssue
            {
                Key = key,
                Title = title + " " + key.Substring(key.IndexOf(year.ToString(), StringComparison.Ordinal)),
                Date = date
            };
        }

        private static bool IsYear(string word)
        {
            return word.Length == 4 && IsNumber(word, 1950, 2100);
        }

        private static bool IsNumber(string word, int min, int max)
        {
            return word.Length <= 9 && int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value >= min && value <= max;
        }

        // "12 January 2027" or "January 12 2027"
        private static int GetDayNextToMonth(List<string> rest, int monthIndex, int yearIndex)
        {
            foreach (var index in new[] { monthIndex - 1, monthIndex + 1 })
            {
                if (index >= 0 && index < rest.Count && index != yearIndex && rest[index].Length <= 2 && IsNumber(rest[index], 1, 31))
                {
                    return int.Parse(rest[index]);
                }
            }

            return 0;
        }

        // "2027-01", "2027 01 12", "01.2027", "12.01.2027". The number after "Nr." is the number of the issue and no month.
        private static bool TryNumericDate(List<string> rest, int yearIndex, int issueNumberIndex, out int month, out int day, out int start)
        {
            month = 0;
            day = 0;
            start = yearIndex;

            if (yearIndex < 0)
            {
                return false;
            }

            bool IsPart(int index, int max) => index >= 0 && index != issueNumberIndex && index < rest.Count && rest[index].Length <= 2 && IsNumber(rest[index], 1, max);

            if (IsPart(yearIndex + 1, 12))
            {
                month = int.Parse(rest[yearIndex + 1]);
                day = IsPart(yearIndex + 2, 31) ? int.Parse(rest[yearIndex + 2]) : 0;
                return true;
            }

            if (IsPart(yearIndex - 1, 12))
            {
                month = int.Parse(rest[yearIndex - 1]);
                day = IsPart(yearIndex - 2, 31) ? int.Parse(rest[yearIndex - 2]) : 0;
                start = yearIndex - (day > 0 ? 2 : 1);
                return true;
            }

            return false;
        }

        private static DateTime SafeDate(int year, int month, int day)
        {
            month = Math.Clamp(month, 1, 12);
            day = Math.Clamp(day, 1, DateTime.DaysInMonth(year, month));

            return new DateTime(year, month, day, 0, 0, 0, DateTimeKind.Utc);
        }

        private static string FormatEditionWord(string word)
        {
            return word.Length <= 3 ? word.ToUpperInvariant() : char.ToUpperInvariant(word[0]) + word.Substring(1);
        }
    }
}
