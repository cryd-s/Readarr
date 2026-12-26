using System;
using System.Collections.Generic;
using NzbDrone.Core.Books;

namespace NzbDrone.Core.MetadataSource
{
    public interface IProvideAuthorInfo
    {
        Author GetAuthorInfo(string readarrId, bool useCache = true);

        // The author without their books
        Author GetAuthorSummary(string readarrId);
        HashSet<string> GetChangedAuthors(DateTime startTime);
    }
}
