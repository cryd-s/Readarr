using System;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Books.Magazines;

namespace NzbDrone.Core.Test.MagazineTests
{
    [TestFixture]
    public class MagazineIssueParserFixture
    {
        private static readonly DateTime Published = new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc);

        [TestCase("Mens.Health.UK.January.2027.True.PDF-GRP", "uk-2027-01", "Men's Health UK 2027-01")]
        [TestCase("Men's Health USA - January February 2027", "usa-2027-01-02", "Men's Health USA 2027-01-02")]
        [TestCase("Mens Health Germany - Nr. 01 2027", "germany-2027-N01", "Men's Health Germany 2027-N01")]
        [TestCase("Men's Health - 01.2027", "2027-01", "Men's Health 2027-01")]
        [TestCase("Mens_Health_2026-12", "2026-12", "Men's Health 2026-12")]
        [TestCase("Mens Health Januar 2027 German PDF", "2027-01", "Men's Health 2027-01")]
        [TestCase("Men’s Health – März 2027", "2027-03", "Men's Health 2027-03")]
        [TestCase("Mens.Health.Australia.Summer.2027.HQ.PDF", "australia-2027-summer", "Men's Health Australia 2027-summer")]
        [TestCase("Mens Health Issue 412", "2026-N412", "Men's Health 2026-N412")]
        public void should_read_the_issue(string release, string key, string title)
        {
            var issue = MagazineIssueParser.Parse(release, "Men's Health", Published);

            issue.Should().NotBeNull();
            issue.Key.Should().Be(key);
            issue.Title.Should().Be(title);
        }

        [TestCase("Der.Spiegel.Nr.52.vom.19.12.2026", "2026-12-19")]
        [TestCase("Der Spiegel 2026 12 19", "2026-12-19")]
        [TestCase("Der Spiegel - 19 December 2026", "2026-12-19")]
        [TestCase("Der Spiegel December 19 2026", "2026-12-19")]
        public void should_read_the_day_of_a_weekly(string release, string key)
        {
            var issue = MagazineIssueParser.Parse(release, "Der Spiegel", Published);

            issue.Key.Should().Be(key);
            issue.Date.Should().Be(new DateTime(2026, 12, 19, 0, 0, 0, DateTimeKind.Utc));
        }

        [TestCase("Womens.Health.UK.January.2027.True.PDF-GRP")]
        [TestCase("Mens Health")]
        [TestCase("Mens Health 2026 Complete Collection")]
        [TestCase("Mens Health 2026 Full Year Pack January-December")]
        [TestCase("Mens Health Training Guide")]
        [TestCase("The Mens Health Big Book of Exercises 2010")]
        public void should_not_take_anything_else_for_an_issue(string release)
        {
            MagazineIssueParser.Parse(release, "Men's Health", Published).Should().BeNull();
        }

        [Test]
        public void should_give_the_same_issue_for_different_spellings()
        {
            var first = MagazineIssueParser.Parse("Mens.Health.UK.January.2027.True.PDF-GRP", "Men's Health", Published);
            var second = MagazineIssueParser.Parse("Men's Health UK - 01/2027 (retail)", "Men's Health", Published);

            second.Key.Should().Be(first.Key);
        }

        [Test]
        public void should_date_a_numbered_issue_by_its_release()
        {
            MagazineIssueParser.Parse("Mens Health Issue 412", "Men's Health", Published).Date.Should().Be(Published);
        }

        [Test]
        public void should_give_one_id_for_all_spellings_of_the_name()
        {
            Magazine.GetAuthorId("Men's Health").Should().Be("mag-mens-health");
            Magazine.GetAuthorId("MENS  HEALTH").Should().Be("mag-mens-health");
            Magazine.IsMagazineId("mag-mens-health").Should().BeTrue();
            Magazine.IsMagazineId("OL25712A").Should().BeFalse();
        }
    }
}
