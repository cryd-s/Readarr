using System;
using System.Linq;
using NzbDrone.Common.Cache;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Books.Calibre;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Profiles.Metadata;
using NzbDrone.Core.RootFolders;

namespace NzbDrone.Core.MetadataSource
{
    public interface IPreferredMetadataLanguage
    {
        // ISO 639-1 code ("de") of the language searches should favour, or null for no preference
        string TwoLetterCode { get; }

        // The same language as the three letter code metadata profiles use ("deu")
        string ThreeLetterCode { get; }
    }

    // A library whose metadata profiles allow one language first wants search results in that
    // language: the German edition of a book rather than the English original.
    public class PreferredMetadataLanguage : IPreferredMetadataLanguage
    {
        private readonly IRootFolderRepository _rootFolderRepository;
        private readonly IMetadataProfileRepository _profileRepository;
        private readonly ICached<string> _cache;

        public PreferredMetadataLanguage(IRootFolderRepository rootFolderRepository,
                                         IMetadataProfileRepository profileRepository,
                                         ICacheManager cacheManager)
        {
            _rootFolderRepository = rootFolderRepository;
            _profileRepository = profileRepository;
            _cache = cacheManager.GetCache<string>(GetType());
        }

        public string ThreeLetterCode
        {
            get
            {
                var value = _cache.Get("language", Find, TimeSpan.FromMinutes(1));

                return value.IsNullOrWhiteSpace() ? null : value;
            }
        }

        public string TwoLetterCode
        {
            get
            {
                var three = ThreeLetterCode;

                return three == null ? null : IsoLanguages.Find(three)?.TwoLetterCode;
            }
        }

        private string Find()
        {
            var profileIds = _rootFolderRepository.All().Select(x => x.DefaultMetadataProfileId).Distinct().ToList();

            if (!profileIds.Any())
            {
                return string.Empty;
            }

            var languages = _profileRepository.All()
                .Where(x => profileIds.Contains(x.Id))
                .Select(x => (x.AllowedLanguages ?? string.Empty).Split(',').Select(l => l.CanonicalizeLanguage()).FirstOrDefault(l => l != null))
                .Distinct()
                .ToList();

            // Only when every library agrees is there a preference to speak of
            return languages.Count == 1 && languages[0] != null ? languages[0] : string.Empty;
        }
    }
}
