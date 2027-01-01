using System;

namespace NzbDrone.Core.Books.Magazines
{
    public class MagazineIssue
    {
        // Identifies the issue within its magazine: "2027-01", "uk-2027-01", "2026-n51"
        public string Key { get; set; }

        // "Men's Health UK 2027-01"
        public string Title { get; set; }

        public DateTime Date { get; set; }
    }
}
