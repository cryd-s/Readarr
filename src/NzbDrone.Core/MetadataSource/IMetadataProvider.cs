using System;
using System.Collections.Generic;
using NzbDrone.Core.Books;

namespace NzbDrone.Core.MetadataSource
{
    // A source of author and book metadata. The rest of the application talks to
    // MetadataProviderRouter, which picks the provider for each call.
    public interface IMetadataProvider
    {
        MetadataProviderType Type { get; }

        Author GetAuthorInfo(string foreignAuthorId, bool useCache = true);

        // The author without their books, for callers that only need the author details
        Author GetAuthorSummary(string foreignAuthorId);
        HashSet<string> GetChangedAuthors(DateTime startTime);
        Tuple<string, Book, List<AuthorMetadata>> GetBookInfo(string foreignBookId);

        List<Book> SearchForNewBook(string title, string author, bool getAllEditions = true);
        List<Book> SearchByIsbn(string isbn);
        List<Book> SearchByAsin(string asin);
        List<Author> SearchForNewAuthor(string title);
    }
}
