using System;
using System.Collections.Generic;
using System.IO;
using FluentValidation.Results;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Validation;

namespace NzbDrone.Core.Notifications.CalibreWebAutomated
{
    // Calibre-Web Automated adds every book that appears in its ingest folder to the Calibre
    // library and then removes it from that folder. Handing it a copy of each imported file gets
    // new books into Calibre without a Calibre content server.
    public class CalibreWebAutomated : NotificationBase<CalibreWebAutomatedSettings>
    {
        private readonly IDiskProvider _diskProvider;
        private readonly Logger _logger;

        public CalibreWebAutomated(IDiskProvider diskProvider, Logger logger)
        {
            _diskProvider = diskProvider;
            _logger = logger;
        }

        public override string Name => "Calibre-Web Automated";

        public override string Link => "https://github.com/crocodilestick/Calibre-Web-Automated";

        public override void OnReleaseImport(BookDownloadMessage message)
        {
            foreach (var file in message.BookFiles ?? new List<BookFile>())
            {
                CopyToIngestFolder(file.Path);
            }
        }

        public string CopyToIngestFolder(string source)
        {
            if (source.IsNullOrWhiteSpace() || !_diskProvider.FileExists(source))
            {
                _logger.Warn("Not handing {0} to Calibre-Web Automated: the file does not exist", source);
                return null;
            }

            var folder = Settings.IngestFolder;

            if (!_diskProvider.FolderExists(folder))
            {
                throw new DirectoryNotFoundException($"Calibre-Web Automated ingest folder '{folder}' does not exist");
            }

            if (folder.IsParentPath(source))
            {
                _logger.Debug("{0} is already in the ingest folder", source);
                return source;
            }

            var destination = GetFreeName(folder, Path.GetFileName(source));

            _logger.Info("Copying {0} to the Calibre-Web Automated ingest folder", source);
            _diskProvider.CopyFile(source, destination);

            return destination;
        }

        // A book that is still waiting in the folder must not be overwritten by another one of the same name
        private string GetFreeName(string folder, string fileName)
        {
            var destination = Path.Combine(folder, fileName);
            var name = Path.GetFileNameWithoutExtension(fileName);
            var extension = Path.GetExtension(fileName);

            for (var i = 2; _diskProvider.FileExists(destination); i++)
            {
                destination = Path.Combine(folder, $"{name} ({i}){extension}");
            }

            return destination;
        }

        public override ValidationResult Test()
        {
            var failures = new List<ValidationFailure>();

            try
            {
                // No write test: a test file dropped here would be picked up as a book
                if (!_diskProvider.FolderExists(Settings.IngestFolder))
                {
                    failures.Add(new NzbDroneValidationFailure("IngestFolder", "Folder does not exist"));
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Unable to check the Calibre-Web Automated ingest folder");
                failures.Add(new NzbDroneValidationFailure("IngestFolder", ex.Message));
            }

            return new ValidationResult(failures);
        }
    }
}
