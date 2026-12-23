using FluentValidation;
using NzbDrone.Core.Annotations;
using NzbDrone.Core.Download.Clients;
using NzbDrone.Core.Validation;
using NzbDrone.Core.Validation.Paths;

namespace Ocularr.Plugin.Suwayomi.Download
{
    public class SuwayomiDownloadClientSettingsValidator : AbstractValidator<SuwayomiDownloadClientSettings>
    {
        public SuwayomiDownloadClientSettingsValidator()
        {
            RuleFor(c => c.DownloadFolder).IsValidPath();
        }
    }

    public class SuwayomiDownloadClientSettings : DownloadClientSettingsBase<SuwayomiDownloadClientSettings>
    {
        private static readonly SuwayomiDownloadClientSettingsValidator Validator = new();

        [FieldDefinition(0, Label = "Download Folder", Type = FieldType.Path, HelpText = "Folder Ocularr writes the chapter archives from Suwayomi to")]
        public string DownloadFolder { get; set; }

        [FieldDefinition(1, Label = "Remove from Suwayomi", Type = FieldType.Checkbox, HelpText = "Delete the downloaded chapter in Suwayomi when Ocularr removes the download")]
        public bool RemoveFromSuwayomi { get; set; }

        public override NzbDroneValidationResult Validate()
        {
            return new NzbDroneValidationResult(Validator.Validate(this));
        }
    }
}
