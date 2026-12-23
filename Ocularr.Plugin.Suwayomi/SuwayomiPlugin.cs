using System;
using System.Collections.Generic;
using System.Linq;
using FluentValidation;
using FluentValidation.Results;
using NLog;
using NzbDrone.Core.Annotations;
using NzbDrone.Core.Plugins;
using NzbDrone.Core.Validation;
using Ocularr.Plugin.Suwayomi.Api;
using Ocularr.Plugin.Suwayomi.Extensions;

namespace Ocularr.Plugin.Suwayomi
{
    public class SuwayomiPlugin : Plugin<SuwayomiPluginSettings>
    {
        private readonly ISuwayomiProxy _proxy;
        private readonly ISuwayomiExtensionInstaller _extensionInstaller;
        private readonly Logger _logger;

        public SuwayomiPlugin(ISuwayomiProxy proxy, ISuwayomiExtensionInstaller extensionInstaller, Logger logger)
        {
            _proxy = proxy;
            _extensionInstaller = extensionInstaller;
            _logger = logger;
        }

        protected override ValidationResult Test(SuwayomiPluginSettings settings)
        {
            try
            {
                var about = _proxy.GetAbout(settings);

                _logger.Debug("Connected to {0} {1}", about.Name, about.Version);

                return new NzbDroneValidationResult(_extensionInstaller.Check(settings));
            }
            catch (SuwayomiException ex)
            {
                _logger.Error(ex, "Unable to connect to Suwayomi");

                return new ValidationResult(new[] { new ValidationFailure(nameof(settings.BaseUrl), ex.Message) });
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Test aborted due to exception");

                return new ValidationResult(new[] { new ValidationFailure(string.Empty, $"Test was aborted due to an error: {ex.Message}") });
            }
        }

        protected override object RequestAction(string action, IDictionary<string, string> query, SuwayomiPluginSettings settings)
        {
            return action switch
            {
                "getExtensions" => GetExtensions(settings),
                "installExtensions" => InstallExtensions(settings),
                _ => new { }
            };
        }

        private object InstallExtensions(SuwayomiPluginSettings settings)
        {
            var validation = settings.Validate();

            if (!validation.IsValid)
            {
                throw new ValidationException(validation.Errors);
            }

            var sync = _extensionInstaller.Sync(settings);

            if (sync.Failures.Any())
            {
                throw new ValidationException(sync.Failures);
            }

            return new { extensions = sync.Installed, refreshOptions = true };
        }

        private object GetExtensions(SuwayomiPluginSettings settings)
        {
            if (!settings.Validate().IsValid)
            {
                return new { options = new List<FieldSelectStringOption>() };
            }

            try
            {
                var extensions = _extensionInstaller.GetExtensionOptions(settings);

                return new { options = extensions.Options, value = extensions.Installed };
            }
            catch (SuwayomiException ex)
            {
                _logger.Warn(ex, "Unable to list Suwayomi extensions");

                return new { options = new List<FieldSelectStringOption>() };
            }
        }
    }
}
