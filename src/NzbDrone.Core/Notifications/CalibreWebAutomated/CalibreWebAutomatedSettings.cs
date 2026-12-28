using FluentValidation;
using NzbDrone.Core.Annotations;
using NzbDrone.Core.ThingiProvider;
using NzbDrone.Core.Validation;
using NzbDrone.Core.Validation.Paths;

namespace NzbDrone.Core.Notifications.CalibreWebAutomated
{
    public class CalibreWebAutomatedSettingsValidator : AbstractValidator<CalibreWebAutomatedSettings>
    {
        public CalibreWebAutomatedSettingsValidator()
        {
            RuleFor(c => c.IngestFolder).IsValidPath();
            RuleFor(c => c.IngestFolder).SetValidator(new SystemFolderValidator()).WithMessage("Must not be a descendant of '{systemFolder}'");
        }
    }

    public class CalibreWebAutomatedSettings : IProviderConfig
    {
        private static readonly CalibreWebAutomatedSettingsValidator Validator = new CalibreWebAutomatedSettingsValidator();

        [FieldDefinition(0, Label = "Ingest Folder", Type = FieldType.Path, HelpText = "The folder Calibre-Web Automated watches for new books (its /cwa-book-ingest), as Readarr sees it. Imported book files are copied there; Readarr keeps its own copy.")]
        public string IngestFolder { get; set; }

        public NzbDroneValidationResult Validate()
        {
            return new NzbDroneValidationResult(Validator.Validate(this));
        }
    }
}
