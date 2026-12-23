using FluentValidation;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Annotations;
using NzbDrone.Core.ThingiProvider;
using NzbDrone.Core.Validation;

namespace Ocularr.Plugin.Suwayomi
{
    public class SuwayomiPluginSettingsValidator : AbstractValidator<SuwayomiPluginSettings>
    {
        public SuwayomiPluginSettingsValidator()
        {
            RuleFor(c => c.BaseUrl).ValidRootUrl();

            RuleFor(c => c.Username).NotEmpty()
                                    .WithMessage("Username is required when a password is set")
                                    .When(c => c.Password.IsNotNullOrWhiteSpace());

            RuleFor(c => c.Password).NotEmpty()
                                    .WithMessage("Password is required when a username is set")
                                    .When(c => c.Username.IsNotNullOrWhiteSpace());
        }
    }

    public class SuwayomiPluginSettings : IProviderConfig
    {
        private static readonly SuwayomiPluginSettingsValidator Validator = new();

        [FieldDefinition(0, Label = "URL", HelpText = "Suwayomi server URL, e.g. http://localhost:4567")]
        public string BaseUrl { get; set; }

        [FieldDefinition(1, Label = "Username", Type = FieldType.Textbox, Privacy = PrivacyLevel.UserName, HelpText = "Required when Suwayomi uses Basic Auth or UI Login")]
        public string Username { get; set; }

        [FieldDefinition(2, Label = "Password", Type = FieldType.Password, Privacy = PrivacyLevel.Password)]
        public string Password { get; set; }

        public NzbDroneValidationResult Validate()
        {
            return new NzbDroneValidationResult(Validator.Validate(this));
        }
    }
}
