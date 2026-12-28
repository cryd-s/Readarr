using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace NzbDrone.Core.MetadataSource.Migration
{
    public enum MetadataMigrationStatus
    {
        // An author of the new source was found and can be moved to
        Matched,

        // Nothing in the new source looks like this author
        NotFound,

        // The author found is already in the library as an author of their own
        AlreadyInLibrary,

        // The lookup or the move failed, Message says why
        Failed,

        // Moved to the new source
        Migrated
    }

    public class MetadataMigrationItem
    {
        public MetadataMigrationItem()
        {
            UnmatchedBooks = new List<string>();
            Books = new Dictionary<int, string>();
            Editions = new Dictionary<int, string>();
        }

        public int AuthorId { get; set; }
        public string AuthorName { get; set; }
        public string ForeignAuthorId { get; set; }
        public MetadataMigrationStatus Status { get; set; }
        public string Message { get; set; }

        public string NewForeignAuthorId { get; set; }
        public string NewAuthorName { get; set; }

        public int BookCount { get; set; }
        public int MatchedBookCount { get; set; }

        // Titles of books the new source does not list for the author. Those without files leave the library
        // at the next refresh unless they were added by hand; those with files stay as they are.
        public List<string> UnmatchedBooks { get; set; }
        public int UnmatchedBooksWithFiles { get; set; }

        // Database id of a book or edition and the id it gets in the new source
        [JsonIgnore]
        public Dictionary<int, string> Books { get; set; }

        [JsonIgnore]
        public Dictionary<int, string> Editions { get; set; }
    }

    public class MetadataMigrationState
    {
        public MetadataMigrationState()
        {
            Items = new List<MetadataMigrationItem>();
        }

        public bool Running { get; set; }
        public bool Applying { get; set; }
        public MetadataProviderType Target { get; set; }
        public int Total { get; set; }
        public int Done { get; set; }

        // Authors still on Goodreads ids, whether or not a preview has run
        public int Remaining { get; set; }
        public DateTime? Finished { get; set; }
        public string Message { get; set; }
        public List<MetadataMigrationItem> Items { get; set; }
    }
}
