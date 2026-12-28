const openLibraryId = /^OL\d+[AWML]$/i;
const hardcoverId = /^hc-\d+$/i;

// Link to an author or an edition on the site its id comes from.
// The metadata source sends its own link along with most items; that one is used when it is there.
// Hardcover addresses pages by slug, so without such a link there is none for its ids.
function getMetadataUrl(type, foreignId, links) {
  if (links && links.length && links[0].url) {
    return links[0].url;
  }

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
