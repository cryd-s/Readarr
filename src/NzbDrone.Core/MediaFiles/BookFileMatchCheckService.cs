using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Instrumentation.Extensions;
using NzbDrone.Core.Books;
using NzbDrone.Core.Books.Magazines;
using NzbDrone.Core.MediaFiles.BookImport.Identification;

namespace NzbDrone.Core.MediaFiles
{
    public interface ICheckBookFileMatches
    {
        // Takes files off books they do not belong to, so that the scan identifies them again. Gives the number of files.
        int UnmatchWrongBooks(List<string> folders);
    }

    // Earlier versions accepted a book when author, language and year agreed, whatever the title said.
    // The files matched that way sit on the wrong book and the scan leaves matched files alone.
    public class BookFileMatchCheckService : ICheckBookFileMatches
    {
        private readonly IMediaFileService _mediaFileService;
        private readonly IEditionService _editionService;
        private readonly IMetadataTagService _metadataTagService;
        private readonly IDiskProvider _diskProvider;
        private readonly Logger _logger;

        public BookFileMatchCheckService(IMediaFileService mediaFileService,
                                         IEditionService editionService,
                                         IMetadataTagService metadataTagService,
                                         IDiskProvider diskProvider,
                                         Logger logger)
        {
            _mediaFileService = mediaFileService;
            _editionService = editionService;
            _metadataTagService = metadataTagService;
            _diskProvider = diskProvider;
            _logger = logger;
        }

        public int UnmatchWrongBooks(List<string> folders)
        {
            var files = folders.SelectMany(x => _mediaFileService.GetFilesWithBasePath(x))
                               .Where(x => x.EditionId > 0)
                               .DistinctBy(x => x.Id)
                               .ToList();

            var wrong = new List<BookFile>();
            var checkedFiles = 0;

            foreach (var group in files.GroupBy(x => x.EditionId))
            {
                Edition edition;
                List<string> titles;

                try
                {
                    edition = _editionService.GetEdition(group.Key);

                    if (Magazine.IsMagazineId(edition.ForeignEditionId))
                    {
                        continue;
                    }

                    // Any edition of the book will do: the file may be another edition than the one it was put on
                    titles = _editionService.GetEditionsByBook(edition.BookId)
                                            .Select(x => x.Title)
                                            .Append(edition.Book.Value?.Title)
                                            .Where(x => x.IsNotNullOrWhiteSpace())
                                            .Distinct()
                                            .ToList();
                }
                catch (Exception ex)
                {
                    _logger.Debug(ex, "Could not load edition {0}, leaving its files alone", group.Key);
                    continue;
                }

                foreach (var file in group)
                {
                    checkedFiles++;

                    if (checkedFiles % 100 == 0)
                    {
                        _logger.ProgressInfo("Checking which book the files belong to: {0}/{1}", checkedFiles, files.Count);
                    }

                    try
                    {
                        if (!_diskProvider.FileExists(file.Path))
                        {
                            continue;
                        }

                        var tags = _metadataTagService.ReadTags(_diskProvider.GetFileInfo(file.Path));

                        if (tags == null || tags.BookTitle.IsNullOrWhiteSpace())
                        {
                            // Nothing to judge by
                            continue;
                        }

                        var sameNumber = (tags.Isbn.IsNotNullOrWhiteSpace() && tags.Isbn == edition.Isbn13) ||
                                         (tags.Asin.IsNotNullOrWhiteSpace() && tags.Asin == edition.Asin);

                        if (!sameNumber && MatchText.TitleDistance(tags.BookTitle, titles) > MatchText.WrongBookDistance)
                        {
                            _logger.Info("'{0}' is not '{1}', taking the file off that book: {2}", tags.BookTitle, edition.Title, file.Path);
                            wrong.Add(file);
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.Debug(ex, "Could not check {0}", file.Path);
                    }
                }
            }

            if (wrong.Any())
            {
                wrong.ForEach(x => x.EditionId = 0);
                _mediaFileService.Update(wrong);
            }

            _logger.ProgressInfo("Checked {0} matched files, {1} were on the wrong book and will be identified again", checkedFiles, wrong.Count);

            return wrong.Count;
        }
    }
}
