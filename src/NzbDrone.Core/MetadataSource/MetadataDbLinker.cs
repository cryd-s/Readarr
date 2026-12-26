using System.Linq;
using NzbDrone.Core.Books;

namespace NzbDrone.Core.MetadataSource
{
    public interface IMetadataDbLinker
    {
        void Link(Book book, AuthorMetadata authorMetadata);
    }

    // Connects a book that came from a metadata provider with what is already in the library,
    // so lookups can show which results have been added and with which settings.
    public class MetadataDbLinker : IMetadataDbLinker
    {
        private readonly IAuthorService _authorService;
        private readonly IBookService _bookService;
        private readonly IEditionService _editionService;

        public MetadataDbLinker(IAuthorService authorService, IBookService bookService, IEditionService editionService)
        {
            _authorService = authorService;
            _bookService = bookService;
            _editionService = editionService;
        }

        public void Link(Book book, AuthorMetadata authorMetadata)
        {
            var dbBook = _bookService.FindById(book.ForeignBookId);

            if (dbBook != null)
            {
                book.UseDbFieldsFrom(dbBook);

                var dbEditions = _editionService.GetEditionsByBook(dbBook.Id).ToDictionary(x => x.ForeignEditionId);

                // The database decides which edition is monitored
                foreach (var edition in book.Editions.Value)
                {
                    edition.Monitored = false;

                    if (dbEditions.TryGetValue(edition.ForeignEditionId, out var dbEdition))
                    {
                        edition.UseDbFieldsFrom(dbEdition);
                    }
                }

                if (book.Editions.Value.Any() && !book.Editions.Value.Any(x => x.Monitored))
                {
                    book.Editions.Value.First().Monitored = true;
                }
            }

            var author = _authorService.FindById(authorMetadata.ForeignAuthorId) ?? new Author
            {
                CleanName = Parser.Parser.CleanAuthorName(authorMetadata.Name),
                Metadata = authorMetadata
            };

            book.Author = author;
            book.AuthorMetadata = author.Metadata.Value;
            book.AuthorMetadataId = author.AuthorMetadataId;
        }
    }
}
