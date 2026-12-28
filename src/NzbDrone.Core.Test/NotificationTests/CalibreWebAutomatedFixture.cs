using System.Collections.Generic;
using System.IO;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Notifications;
using NzbDrone.Core.Notifications.CalibreWebAutomated;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.NotificationTests
{
    [TestFixture]
    public class CalibreWebAutomatedFixture : CoreTest<CalibreWebAutomated>
    {
        private string _library;
        private string _ingest;

        [SetUp]
        public void Setup()
        {
            _library = Path.Combine(TempFolder, "library");
            _ingest = Path.Combine(TempFolder, "ingest");
            Directory.CreateDirectory(_library);
            Directory.CreateDirectory(_ingest);

            Mocker.GetMock<IDiskProvider>().Setup(x => x.FileExists(It.IsAny<string>())).Returns<string>(File.Exists);
            Mocker.GetMock<IDiskProvider>().Setup(x => x.FolderExists(It.IsAny<string>())).Returns<string>(Directory.Exists);
            Mocker.GetMock<IDiskProvider>()
                .Setup(x => x.CopyFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()))
                .Callback<string, string, bool>((source, destination, overwrite) => File.Copy(source, destination, overwrite));

            Subject.Definition = new NotificationDefinition
            {
                Settings = new CalibreWebAutomatedSettings { IngestFolder = _ingest }
            };
        }

        private BookFile GivenBookFile(string name, string content = "book")
        {
            var path = Path.Combine(_library, name);
            File.WriteAllText(path, content);

            return new BookFile { Path = path };
        }

        [Test]
        public void should_copy_imported_files_and_keep_the_original()
        {
            var file = GivenBookFile("Die Therapie.epub");

            Subject.OnReleaseImport(new BookDownloadMessage { BookFiles = new List<BookFile> { file } });

            File.Exists(Path.Combine(_ingest, "Die Therapie.epub")).Should().BeTrue();
            File.Exists(file.Path).Should().BeTrue();
        }

        [Test]
        public void should_not_overwrite_a_book_that_is_still_waiting()
        {
            File.WriteAllText(Path.Combine(_ingest, "Die Therapie.epub"), "waiting");
            var file = GivenBookFile("Die Therapie.epub", "new");

            Subject.OnReleaseImport(new BookDownloadMessage { BookFiles = new List<BookFile> { file } });

            File.ReadAllText(Path.Combine(_ingest, "Die Therapie.epub")).Should().Be("waiting");
            File.ReadAllText(Path.Combine(_ingest, "Die Therapie (2).epub")).Should().Be("new");
        }

        [Test]
        public void test_should_fail_for_missing_folder()
        {
            ((CalibreWebAutomatedSettings)Subject.Definition.Settings).IngestFolder = Path.Combine(TempFolder, "missing");

            Subject.Test().IsValid.Should().BeFalse();
        }

        [Test]
        public void test_should_not_leave_anything_in_the_ingest_folder()
        {
            Subject.Test().IsValid.Should().BeTrue();

            Directory.GetFiles(_ingest).Should().BeEmpty();
        }
    }
}
