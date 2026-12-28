using System;
using System.Collections.Generic;
using FluentValidation;
using NzbDrone.Core.Annotations;
using NzbDrone.Core.Validation;

namespace NzbDrone.Core.ImportLists.Hardcover
{
    public class HardcoverImportListSettingsValidator : AbstractValidator<HardcoverImportListSettings>
    {
        public HardcoverImportListSettingsValidator()
        {
            RuleFor(c => c.ListIds).NotEmpty().WithMessage("Choose at least one shelf or list");
        }
    }

    public class HardcoverImportListSettings : IImportListSettings
    {
        private static readonly HardcoverImportListSettingsValidator Validator = new HardcoverImportListSettingsValidator();

        public HardcoverImportListSettings()
        {
            BaseUrl = "https://hardcover.app";
            ListIds = Array.Empty<int>();
        }

        public string BaseUrl { get; set; }

        // Reading statuses are stored as negative numbers (-1 = Want to Read), the account's own lists by their id
        [FieldDefinition(0, Type = FieldType.Select, SelectOptionsProviderAction = "getLists", Label = "Shelves and Lists", HelpText = "Reading statuses and lists of the Hardcover account whose API token is set under Settings > Metadata")]
        public IEnumerable<int> ListIds { get; set; }

        public NzbDroneValidationResult Validate()
        {
            return new NzbDroneValidationResult(Validator.Validate(this));
        }
    }
}
