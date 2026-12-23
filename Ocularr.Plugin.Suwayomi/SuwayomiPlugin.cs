using System;
using FluentValidation.Results;
using NLog;
using NzbDrone.Core.Plugins;
using Ocularr.Plugin.Suwayomi.Api;

namespace Ocularr.Plugin.Suwayomi
{
    public class SuwayomiPlugin : Plugin<SuwayomiPluginSettings>
    {
        private readonly ISuwayomiProxy _proxy;
        private readonly Logger _logger;

        public SuwayomiPlugin(ISuwayomiProxy proxy, Logger logger)
        {
            _proxy = proxy;
            _logger = logger;
        }

        protected override ValidationResult Test(SuwayomiPluginSettings settings)
        {
            try
            {
                var about = _proxy.GetAbout(settings);

                _logger.Debug("Connected to {0} {1}", about.Name, about.Version);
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

            return new ValidationResult();
        }
    }
}
