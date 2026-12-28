using System;
using System.Collections.Generic;
using System.Linq;
using FluentValidation.Results;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.MetadataSource.Hardcover;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.ImportLists.Hardcover
{
    // Books from the reading statuses ("Want to Read") and lists of a Hardcover account
    public class HardcoverImportList : ImportListBase<HardcoverImportListSettings>
    {
        private static readonly Dictionary<int, string> Statuses = new Dictionary<int, string>
        {
            { 1, "Want to Read" },
            { 2, "Currently Reading" },
            { 3, "Read" },
            { 5, "Did Not Finish" }
        };

        private readonly IHardcoverListProxy _proxy;

        public HardcoverImportList(IHardcoverListProxy proxy,
                                   IImportListStatusService importListStatusService,
                                   IConfigService configService,
                                   IParsingService parsingService,
                                   Logger logger)
            : base(importListStatusService, configService, parsingService, logger)
        {
            _proxy = proxy;
        }

        public override string Name => "Hardcover";
        public override ImportListType ListType => ImportListType.Hardcover;
        public override TimeSpan MinRefreshInterval => TimeSpan.FromHours(6);

        public override IList<ImportListItemInfo> Fetch()
        {
            var result = new List<ImportListItemInfo>();

            try
            {
                var ids = Settings.ListIds.ToList();
                var books = _proxy.GetBooksWithStatus(ids.Where(x => x < 0).Select(x => -x));

                foreach (var listId in ids.Where(x => x > 0))
                {
                    books.AddRange(_proxy.GetListBooks(listId));
                }

                result.AddRange(books.Select(Map).Where(x => x != null));

                _importListStatusService.RecordSuccess(Definition.Id);
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Could not read the Hardcover list [{0}]: {1}", Definition.Name, ex.Message);
                _importListStatusService.RecordFailure(Definition.Id);

                // Part of a list would look as if the rest had been removed from it
                result.Clear();
            }

            return CleanupListItems(result);
        }

        private static ImportListItemInfo Map(HardcoverUserBookResource item)
        {
            var book = item.Book;
            var author = HardcoverMapper.GetPrimaryAuthor(book);

            if (book.Title.IsNullOrWhiteSpace() || author == null)
            {
                return null;
            }

            return new ImportListItemInfo
            {
                Book = book.Title,
                BookGoodreadsId = ForeignIds.ToHardcover(book.CanonicalId ?? book.Id),
                EditionGoodreadsId = item.EditionId > 0 && book.CanonicalId == null ? ForeignIds.ToHardcover(item.EditionId.Value) : null,
                Author = author.Name,
                AuthorGoodreadsId = ForeignIds.ToHardcover(author.CanonicalId ?? author.Id)
            };
        }

        public override object RequestAction(string action, IDictionary<string, string> query)
        {
            if (action != "getLists")
            {
                return new { };
            }

            var options = Statuses.Select(x => new { Value = -x.Key, Name = x.Value }).ToList();

            if (_configService.HardcoverApiToken.IsNotNullOrWhiteSpace())
            {
                try
                {
                    options.AddRange(_proxy.GetLists()
                        .Where(x => x.Name.IsNotNullOrWhiteSpace())
                        .Select(x => new { Value = x.Id, Name = $"List: {x.Name}" }));
                }
                catch (Exception ex)
                {
                    // The reading statuses can still be chosen; the test button reports the problem
                    _logger.Warn(ex, "Could not read the lists of the Hardcover account: {0}", ex.Message);
                }
            }

            return new { options };
        }

        protected override void Test(List<ValidationFailure> failures)
        {
            try
            {
                _proxy.GetLists();
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Unable to connect to Hardcover");
                failures.Add(new ValidationFailure(string.Empty, ex.Message));
            }
        }
    }
}
