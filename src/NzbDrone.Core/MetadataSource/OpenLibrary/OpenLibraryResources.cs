using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace NzbDrone.Core.MetadataSource.OpenLibrary
{
    public class OpenLibraryKey
    {
        [JsonPropertyName("key")]
        public string Key { get; set; }
    }

    public class OpenLibraryAuthorResource
    {
        [JsonPropertyName("key")]
        public string Key { get; set; }

        [JsonPropertyName("type")]
        public OpenLibraryKey Type { get; set; }

        // Set when the record was merged into another one
        [JsonPropertyName("location")]
        public string Location { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; }

        [JsonPropertyName("bio")]
        [JsonConverter(typeof(OpenLibraryTextConverter))]
        public string Bio { get; set; }

        [JsonPropertyName("birth_date")]
        public string BirthDate { get; set; }

        [JsonPropertyName("death_date")]
        public string DeathDate { get; set; }

        [JsonPropertyName("alternate_names")]
        public List<string> AlternateNames { get; set; }

        [JsonPropertyName("photos")]
        public List<long> Photos { get; set; }
    }

    public class OpenLibraryListResource<T>
    {
        [JsonPropertyName("size")]
        public int Size { get; set; }

        [JsonPropertyName("entries")]
        public List<T> Entries { get; set; }
    }

    public class OpenLibraryAuthorRole
    {
        [JsonPropertyName("author")]
        public OpenLibraryKey Author { get; set; }
    }

    public class OpenLibrarySeriesLink
    {
        [JsonPropertyName("series")]
        public OpenLibraryKey Series { get; set; }

        [JsonPropertyName("position")]
        public string Position { get; set; }
    }

    public class OpenLibraryWorkResource
    {
        [JsonPropertyName("key")]
        public string Key { get; set; }

        [JsonPropertyName("type")]
        public OpenLibraryKey Type { get; set; }

        [JsonPropertyName("location")]
        public string Location { get; set; }

        [JsonPropertyName("title")]
        public string Title { get; set; }

        [JsonPropertyName("description")]
        [JsonConverter(typeof(OpenLibraryTextConverter))]
        public string Description { get; set; }

        [JsonPropertyName("authors")]
        public List<OpenLibraryAuthorRole> Authors { get; set; }

        [JsonPropertyName("covers")]
        public List<long> Covers { get; set; }

        [JsonPropertyName("subjects")]
        public List<string> Subjects { get; set; }

        [JsonPropertyName("series")]
        public List<OpenLibrarySeriesLink> Series { get; set; }

        [JsonPropertyName("first_publish_date")]
        public string FirstPublishDate { get; set; }
    }

    public class OpenLibraryEditionResource
    {
        [JsonPropertyName("key")]
        public string Key { get; set; }

        [JsonPropertyName("title")]
        public string Title { get; set; }

        [JsonPropertyName("description")]
        [JsonConverter(typeof(OpenLibraryTextConverter))]
        public string Description { get; set; }

        [JsonPropertyName("isbn_13")]
        public List<string> Isbn13 { get; set; }

        [JsonPropertyName("isbn_10")]
        public List<string> Isbn10 { get; set; }

        [JsonPropertyName("identifiers")]
        public Dictionary<string, List<string>> Identifiers { get; set; }

        [JsonPropertyName("languages")]
        public List<OpenLibraryKey> Languages { get; set; }

        [JsonPropertyName("publishers")]
        public List<string> Publishers { get; set; }

        [JsonPropertyName("publish_date")]
        public string PublishDate { get; set; }

        [JsonPropertyName("number_of_pages")]
        public int? NumberOfPages { get; set; }

        [JsonPropertyName("physical_format")]
        public string PhysicalFormat { get; set; }

        [JsonPropertyName("edition_name")]
        public string EditionName { get; set; }

        [JsonPropertyName("covers")]
        public List<long> Covers { get; set; }

        [JsonPropertyName("works")]
        public List<OpenLibraryKey> Works { get; set; }
    }

    public class OpenLibrarySeriesResource
    {
        [JsonPropertyName("name")]
        public string Name { get; set; }

        [JsonPropertyName("description")]
        [JsonConverter(typeof(OpenLibraryTextConverter))]
        public string Description { get; set; }
    }

    public class OpenLibrarySearchResource<T>
    {
        [JsonPropertyName("numFound")]
        public int NumFound { get; set; }

        [JsonPropertyName("docs")]
        public List<T> Docs { get; set; }
    }

    public class OpenLibrarySearchDoc
    {
        [JsonPropertyName("key")]
        public string Key { get; set; }

        [JsonPropertyName("title")]
        public string Title { get; set; }

        [JsonPropertyName("author_key")]
        public List<string> AuthorKey { get; set; }

        [JsonPropertyName("author_name")]
        public List<string> AuthorName { get; set; }

        [JsonPropertyName("first_publish_year")]
        public int? FirstPublishYear { get; set; }

        [JsonPropertyName("ratings_average")]
        public double? RatingsAverage { get; set; }

        [JsonPropertyName("ratings_count")]
        public int? RatingsCount { get; set; }

        [JsonPropertyName("edition_count")]
        public int? EditionCount { get; set; }

        [JsonPropertyName("editions")]
        public OpenLibrarySearchResource<OpenLibrarySearchEdition> Editions { get; set; }
    }

    public class OpenLibrarySearchEdition
    {
        [JsonPropertyName("key")]
        public string Key { get; set; }

        [JsonPropertyName("title")]
        public string Title { get; set; }

        [JsonPropertyName("language")]
        public List<string> Language { get; set; }

        [JsonPropertyName("isbn")]
        public List<string> Isbn { get; set; }

        [JsonPropertyName("publisher")]
        public List<string> Publisher { get; set; }

        [JsonPropertyName("publish_date")]
        public List<string> PublishDate { get; set; }

        [JsonPropertyName("cover_i")]
        public long? CoverId { get; set; }
    }

    public class OpenLibraryAuthorSearchDoc
    {
        [JsonPropertyName("key")]
        public string Key { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; }

        [JsonPropertyName("birth_date")]
        public string BirthDate { get; set; }

        [JsonPropertyName("death_date")]
        public string DeathDate { get; set; }

        [JsonPropertyName("top_work")]
        public string TopWork { get; set; }

        [JsonPropertyName("work_count")]
        public int? WorkCount { get; set; }

        [JsonPropertyName("ratings_average")]
        public double? RatingsAverage { get; set; }

        [JsonPropertyName("ratings_count")]
        public int? RatingsCount { get; set; }
    }
}
