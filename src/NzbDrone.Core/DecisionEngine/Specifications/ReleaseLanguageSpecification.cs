using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Books.Calibre;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.DecisionEngine.Specifications
{
    // Book releases rarely say which language they are in, but when a title does name a language
    // and it is not the language of the edition that is wanted, the release is the wrong book.
    public class ReleaseLanguageSpecification : IDecisionEngineSpecification
    {
        private static readonly Dictionary<string, Regex> Markers = new Dictionary<string, Regex>
        {
            { "deu", Marker("german|deutsch") },
            { "eng", Marker("english|eng") },
            { "fra", Marker("french|francais|français") },
            { "spa", Marker("spanish|espanol|español|castellano") },
            { "ita", Marker("italian|italiano|ita") },
            { "nld", Marker("dutch|nederlands|flemish") },
            { "pol", Marker("polish|polski") },
            { "rus", Marker("russian") },
            { "por", Marker("portuguese|portugues|português") },
            { "swe", Marker("swedish|svenska") },
            { "dan", Marker("danish") },
            { "nor", Marker("norwegian|norsk") }
        };

        private readonly IConfigService _configService;
        private readonly Logger _logger;

        public ReleaseLanguageSpecification(IConfigService configService, Logger logger)
        {
            _configService = configService;
            _logger = logger;
        }

        public SpecificationPriority Priority => SpecificationPriority.Default;
        public RejectionType Type => RejectionType.Permanent;

        public virtual Decision IsSatisfiedBy(RemoteBook subject, SearchCriteriaBase searchCriteria)
        {
            if (!_configService.RejectReleasesInOtherLanguages)
            {
                return Decision.Accept();
            }

            var books = subject.Books ?? new List<Books.Book>();
            var editions = books.SelectMany(x => x.Editions?.Value ?? new List<Books.Edition>()).Where(x => x.Monitored).ToList();

            var wanted = editions.Select(x => x.Language.CanonicalizeLanguage()).Where(x => x != null).Distinct().ToList();

            if (wanted.Empty())
            {
                return Decision.Accept();
            }

            // A language named in the book's own title or in the author's name says nothing about the release
            var title = subject.Release.Title ?? string.Empty;
            var ownWords = editions.Select(x => x.Title)
                .Concat(books.Select(x => x.Title))
                .Append(subject.Author?.Name)
                .Where(x => x.IsNotNullOrWhiteSpace())
                .OrderByDescending(x => x.Length);

            foreach (var words in ownWords)
            {
                title = Regex.Replace(title, Regex.Escape(words).Replace("\\ ", "[\\W_]+"), " ", RegexOptions.IgnoreCase);
            }

            var marked = Markers.Where(x => x.Value.IsMatch(title)).Select(x => x.Key).ToList();

            if (marked.Empty() || marked.Intersect(wanted).Any())
            {
                return Decision.Accept();
            }

            var markedNames = string.Join(", ", marked.Select(Name));
            var wantedNames = string.Join(", ", wanted.Select(Name));

            _logger.Debug("[{0}] is marked as {1}, wanted {2}", subject.Release.Title, markedNames, wantedNames);

            return Decision.Reject("Release is marked as {0}, wanted {1}", markedNames, wantedNames);
        }

        private static Regex Marker(string words)
        {
            return new Regex($@"(?<![\p{{L}}\p{{N}}])(?:{words})(?![\p{{L}}\p{{N}}])", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        }

        private static string Name(string code)
        {
            return IsoLanguages.Find(code)?.EnglishName ?? code;
        }
    }
}
