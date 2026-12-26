const openLibraryId = /^OL\d+[AWML]$/i;
const hardcoverId = /^hc-\d+$/i;

// Link to an author or an edition on the site its id comes from.
// Hardcover addresses pages by slug, which we do not have here, so there is no link for its ids.
function getMetadataUrl(type, foreignId) {
  if (!foreignId || hardcoverId.test(foreignId)) {
    return null;
  }

  if (openLibraryId.test(foreignId)) {
    return type === 'author' ?
      `https://openlibrary.org/authors/${foreignId}` :
      `https://openlibrary.org/books/${foreignId}`;
  }

  return type === 'author' ?
    `https://goodreads.com/author/show/${foreignId}` :
    `https://goodreads.com/book/show/${foreignId}`;
}

export default getMetadataUrl;
