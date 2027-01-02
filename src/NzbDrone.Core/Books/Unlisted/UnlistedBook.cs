using System;
using System.Collections.Generic;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Books.Magazines;

namespace NzbDrone.Core.Books.Unlisted
{
    // A book the metadata source does not list, made from what the file itself says: its author and its title.
    // Its id starts with "local-". An author nobody lists is kept the same way.
    // There is nothing to fetch for either, so a refresh leaves them as they are.
    public static class UnlistedBook
    {
        public const string IdPrefix = "local-";

        public static bool IsUnlistedId(string foreignId)
        {
            return foreignId != null && foreignId.StartsWith(IdPrefix, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsUnlisted(this Author author)
        {
            return author != null && IsUnlistedId(author.Metadata?.Value?.ForeignAuthorId);
        }

        public static string GetAuthorId(string name)
        {
            return IdPrefix + string.Join("-", Magazine.Words(name));
        }

        public static string GetBookId(string authorName, string title)
        {
            return GetAuthorId(authorName) + "--" + string.Join("-", Magazine.Words(title));
        }

        public static Author NewAuthor(string name)
        {
            name = name.Trim();
            var id = GetAuthorId(name);

            var metadata = new AuthorMetadata
            {
                ForeignAuthorId = id,
                TitleSlug = id,
                Name = name,
                SortName = name.ToLowerInvariant(),
                NameLastFirst = name.ToLastFirst(),
                SortNameLastFirst = name.ToLastFirst().ToLowerInvariant(),
                Overview = "Not listed by the metadata source. Made from the files in the library.",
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

        public static Edition NewEdition(Author author, string title)
        {
            title = title.Trim();
            var id = GetBookId(author.Metadata.Value.Name, title);

            var edition = new Edition
            {
                ForeignEditionId = id,
                TitleSlug = id,
                Title = title,
                IsEbook = true,
                Monitored = true,
                Ratings = new Ratings(),
                Images = new List<MediaCover.MediaCover>(),
                Links = new List<Links>()
            };

            var book = new Book
            {
                AuthorId = author.Id,
                Author = author,
                AuthorMetadata = author.Metadata.Value,
                AuthorMetadataId = author.AuthorMetadataId,
                ForeignBookId = id,
                ForeignEditionId = id,
                TitleSlug = id,
                Title = title,
                CleanTitle = Parser.Parser.CleanAuthorName(title),
                AnyEditionOk = true,
                Added = DateTime.UtcNow,
                LastInfoSync = DateTime.UtcNow,
                Ratings = new Ratings(),
                Links = new List<Links>(),
                Genres = new List<string>(),
                RelatedBooks = new List<int>(),
                SeriesLinks = new List<SeriesBookLink>(),
                BookFiles = new List<MediaFiles.BookFile>(),
                Editions = new List<Edition> { edition }
            };

            edition.Book = book;

            return edition;
        }
    }
}
