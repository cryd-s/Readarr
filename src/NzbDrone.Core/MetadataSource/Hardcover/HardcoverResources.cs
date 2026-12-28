using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NzbDrone.Core.MetadataSource.Hardcover
{
    public class HardcoverResponse<T>
    {
        [JsonPropertyName("data")]
        public T Data { get; set; }

        [JsonPropertyName("errors")]
        public JsonElement Errors { get; set; }

        [JsonPropertyName("error")]
        public JsonElement Error { get; set; }

        [JsonPropertyName("message")]
        public JsonElement Message { get; set; }
    }

    public class HardcoverData
    {
        [JsonPropertyName("authors")]
        public List<HardcoverAuthorResource> Authors { get; set; }

        [JsonPropertyName("books")]
        public List<HardcoverBookResource> Books { get; set; }

        [JsonPropertyName("editions")]
        public List<HardcoverEditionResource> Editions { get; set; }

        [JsonPropertyName("search")]
        public HardcoverSearchResource Search { get; set; }

        [JsonPropertyName("me")]
        public List<HardcoverUserResource> Me { get; set; }

        [JsonPropertyName("user_books")]
        public List<HardcoverUserBookResource> UserBooks { get; set; }

        [JsonPropertyName("lists")]
        public List<HardcoverListResource> Lists { get; set; }

        [JsonPropertyName("list_books")]
        public List<HardcoverUserBookResource> ListBooks { get; set; }
    }

    public class HardcoverUserResource
    {
        [JsonPropertyName("id")]
        public int Id { get; set; }

        [JsonPropertyName("username")]
        public string Username { get; set; }
    }

    // A book on one of the user's shelves or lists, with the edition they picked, if any
    public class HardcoverUserBookResource
    {
        [JsonPropertyName("edition_id")]
        public int? EditionId { get; set; }

        [JsonPropertyName("book")]
        public HardcoverBookResource Book { get; set; }
    }

    public class HardcoverListResource
    {
        [JsonPropertyName("id")]
        public int Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; }

        [JsonPropertyName("books_count")]
        public int? BooksCount { get; set; }
    }

    public class HardcoverSearchResource
    {
        // Ids of the matches, best first. Documented as an array without an element type.
        [JsonPropertyName("ids")]
        public JsonElement Ids { get; set; }
    }

    public class HardcoverImageResource
    {
        [JsonPropertyName("url")]
        public string Url { get; set; }
    }

    public class HardcoverAuthorResource
    {
        [JsonPropertyName("id")]
        public int Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; }

        [JsonPropertyName("slug")]
        public string Slug { get; set; }

        [JsonPropertyName("bio")]
        public string Bio { get; set; }

        [JsonPropertyName("born_date")]
        public string BornDate { get; set; }

        [JsonPropertyName("death_date")]
        public string DeathDate { get; set; }

        [JsonPropertyName("canonical_id")]
        public int? CanonicalId { get; set; }

        [JsonPropertyName("alternate_names")]
        public JsonElement AlternateNames { get; set; }

        [JsonPropertyName("image")]
        public HardcoverImageResource Image { get; set; }

        [JsonPropertyName("contributions")]
        public List<HardcoverContributionResource> Contributions { get; set; }
    }

    public class HardcoverContributionResource
    {
        [JsonPropertyName("author")]
        public HardcoverAuthorResource Author { get; set; }

        [JsonPropertyName("book")]
        public HardcoverBookResource Book { get; set; }
    }

    public class HardcoverBookResource
    {
        [JsonPropertyName("id")]
        public int Id { get; set; }

        [JsonPropertyName("title")]
        public string Title { get; set; }

        [JsonPropertyName("slug")]
        public string Slug { get; set; }

        [JsonPropertyName("description")]
        public string Description { get; set; }

        [JsonPropertyName("release_date")]
        public string ReleaseDate { get; set; }

        // numeric, which the API may send as a number or as text
        [JsonPropertyName("rating")]
        public JsonElement Rating { get; set; }

        [JsonPropertyName("ratings_count")]
        public int? RatingsCount { get; set; }

        [JsonPropertyName("canonical_id")]
        public int? CanonicalId { get; set; }

        [JsonPropertyName("cached_tags")]
        public JsonElement CachedTags { get; set; }

        [JsonPropertyName("image")]
        public HardcoverImageResource Image { get; set; }

        [JsonPropertyName("contributions")]
        public List<HardcoverContributionResource> Contributions { get; set; }

        [JsonPropertyName("book_series")]
        public List<HardcoverBookSeriesResource> BookSeries { get; set; }

        [JsonPropertyName("editions")]
        public List<HardcoverEditionResource> Editions { get; set; }
    }

    public class HardcoverBookSeriesResource
    {
        [JsonPropertyName("position")]
        public JsonElement Position { get; set; }

        [JsonPropertyName("details")]
        public string Details { get; set; }

        [JsonPropertyName("featured")]
        public bool Featured { get; set; }

        [JsonPropertyName("series")]
        public HardcoverSeriesResource Series { get; set; }
    }

    public class HardcoverSeriesResource
    {
        [JsonPropertyName("id")]
        public int Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; }

        [JsonPropertyName("description")]
        public string Description { get; set; }
    }

    public class HardcoverNameResource
    {
        [JsonPropertyName("name")]
        public string Name { get; set; }
    }

    public class HardcoverLanguageResource
    {
        [JsonPropertyName("code2")]
        public string Code2 { get; set; }

        [JsonPropertyName("code3")]
        public string Code3 { get; set; }

        [JsonPropertyName("language")]
        public string Language { get; set; }
    }

    public class HardcoverEditionResource
    {
        [JsonPropertyName("id")]
        public int Id { get; set; }

        [JsonPropertyName("book_id")]
        public int BookId { get; set; }

        [JsonPropertyName("title")]
        public string Title { get; set; }

        [JsonPropertyName("isbn_13")]
        public string Isbn13 { get; set; }

        [JsonPropertyName("isbn_10")]
        public string Isbn10 { get; set; }

        [JsonPropertyName("asin")]
        public string Asin { get; set; }

        [JsonPropertyName("pages")]
        public int? Pages { get; set; }

        [JsonPropertyName("release_date")]
        public string ReleaseDate { get; set; }

        [JsonPropertyName("edition_format")]
        public string EditionFormat { get; set; }

        [JsonPropertyName("edition_information")]
        public string EditionInformation { get; set; }

        [JsonPropertyName("physical_format")]
        public string PhysicalFormat { get; set; }

        // 1 = physical, 2 = audio, 3 = both, 4 = ebook
        [JsonPropertyName("reading_format_id")]
        public int? ReadingFormatId { get; set; }

        [JsonPropertyName("users_count")]
        public int? UsersCount { get; set; }

        [JsonPropertyName("rating")]
        public JsonElement Rating { get; set; }

        [JsonPropertyName("language")]
        public HardcoverLanguageResource Language { get; set; }

        [JsonPropertyName("publisher")]
        public HardcoverNameResource Publisher { get; set; }

        [JsonPropertyName("image")]
        public HardcoverImageResource Image { get; set; }
    }
}
