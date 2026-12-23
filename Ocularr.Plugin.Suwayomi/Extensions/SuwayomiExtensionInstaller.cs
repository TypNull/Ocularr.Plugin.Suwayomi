using System;
using System.Collections.Generic;
using System.Linq;
using FluentValidation.Results;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Annotations;
using NzbDrone.Core.Validation;
using Ocularr.Plugin.Suwayomi.Api;

namespace Ocularr.Plugin.Suwayomi.Extensions
{
    public interface ISuwayomiExtensionInstaller
    {
        SuwayomiExtensionSync Sync(SuwayomiPluginSettings settings);
        List<ValidationFailure> Check(SuwayomiPluginSettings settings);
        SuwayomiExtensionOptions GetExtensionOptions(SuwayomiPluginSettings settings);
    }

    public class SuwayomiExtensionInstaller : ISuwayomiExtensionInstaller
    {
        public const string DefaultStoreUrl = "https://raw.githubusercontent.com/keiyoushi/extensions/repo/index.min.json";

        private readonly ISuwayomiProxy _proxy;
        private readonly Logger _logger;

        public SuwayomiExtensionInstaller(ISuwayomiProxy proxy, Logger logger)
        {
            _proxy = proxy;
            _logger = logger;
        }

        public SuwayomiExtensionSync Sync(SuwayomiPluginSettings settings)
        {
            Dictionary<string, SuwayomiExtension> available;

            try
            {
                if (_proxy.GetExtensionStores(settings).Empty())
                {
                    _logger.Info("Suwayomi has no extension store, adding {0}", DefaultStoreUrl);
                    _proxy.AddExtensionStore(DefaultStoreUrl, settings);
                }

                available = ByPackage(_proxy.FetchExtensions(settings));
            }
            catch (SuwayomiException ex)
            {
                _logger.Warn(ex, "Unable to load Suwayomi extensions");

                return new SuwayomiExtensionSync(Failures($"Unable to load Suwayomi extensions: {ex.Message}"), new List<string>());
            }

            var installed = available.Values.Where(e => e.IsInstalled).Select(e => e.PkgName).ToHashSet(StringComparer.Ordinal);
            var selected = GetSelected(settings);
            var failures = new List<ValidationFailure>();

            _logger.Debug("Syncing Suwayomi extensions, selected: {0}", string.Join(", ", selected));

            if (selected.Empty())
            {
                return new SuwayomiExtensionSync(failures, Sorted(installed));
            }

            foreach (var pkgName in selected.Where(p => !installed.Contains(p)))
            {
                if (!available.TryGetValue(pkgName, out var extension))
                {
                    failures.Add(Error($"Extension {pkgName} is not available in the Suwayomi extension stores"));

                    continue;
                }

                if (Change(() => _proxy.InstallExtension(pkgName, settings), "install", extension.Name, failures))
                {
                    installed.Add(pkgName);
                }
            }

            foreach (var pkgName in installed.Where(p => !selected.Contains(p)).ToList())
            {
                if (Change(() => _proxy.UninstallExtension(pkgName, settings), "uninstall", available[pkgName].Name, failures))
                {
                    installed.Remove(pkgName);
                }
            }

            return new SuwayomiExtensionSync(failures, Sorted(installed));
        }

        public List<ValidationFailure> Check(SuwayomiPluginSettings settings)
        {
            Dictionary<string, SuwayomiExtension> available;

            try
            {
                if (_proxy.GetExtensionStores(settings).Empty())
                {
                    return Failures("Suwayomi has no extension store, press Install from Suwayomi");
                }

                available = ByPackage(_proxy.GetExtensions(settings));
            }
            catch (SuwayomiException ex)
            {
                _logger.Warn(ex, "Unable to load Suwayomi extensions");

                return Failures($"Unable to load Suwayomi extensions: {ex.Message}");
            }

            var selected = GetSelected(settings);

            if (selected.Empty())
            {
                return Failures("No extensions selected, choose them in the Extensions list");
            }

            var failures = new List<ValidationFailure>();

            foreach (var pkgName in selected)
            {
                if (!available.TryGetValue(pkgName, out var extension))
                {
                    failures.Add(Error($"Extension {pkgName} is not available in the Suwayomi extension stores"));
                }
                else if (!extension.IsInstalled)
                {
                    failures.Add(Warning($"Selected but not installed in Suwayomi: {extension.Name} (Install from Suwayomi installs it)"));
                }
            }

            foreach (var extension in available.Values.Where(e => e.IsInstalled && !selected.Contains(e.PkgName)))
            {
                failures.Add(Warning($"Installed in Suwayomi but not selected: {extension.Name} (Install from Suwayomi uninstalls it)"));
            }

            return failures;
        }

        public SuwayomiExtensionOptions GetExtensionOptions(SuwayomiPluginSettings settings)
        {
            var extensions = ByPackage(_proxy.GetExtensions(settings)).Values;

            var options = extensions
                .OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(e => e.Lang, StringComparer.OrdinalIgnoreCase)
                .Select((e, i) => new FieldSelectStringOption
                {
                    Value = e.PkgName,
                    Name = e.Name,
                    Order = i,
                    Hint = e.IsInstalled ? $"({e.Lang}, installed)" : $"({e.Lang})"
                })
                .ToList();

            return new SuwayomiExtensionOptions(options, Sorted(extensions.Where(e => e.IsInstalled).Select(e => e.PkgName)));
        }

        private bool Change(Action change, string verb, string name, List<ValidationFailure> failures)
        {
            try
            {
                change();
                _logger.Info("Suwayomi extension {0}: {1}", verb, name);

                return true;
            }
            catch (SuwayomiException ex)
            {
                _logger.Warn(ex, "Unable to {0} Suwayomi extension {1}", verb, name);
                failures.Add(Error($"Unable to {verb} {name}: {ex.Message}"));

                return false;
            }
        }

        private static Dictionary<string, SuwayomiExtension> ByPackage(IEnumerable<SuwayomiExtension> extensions)
        {
            return extensions
                .GroupBy(e => e.PkgName, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(e => e.IsInstalled).First(), StringComparer.Ordinal);
        }

        private static HashSet<string> GetSelected(SuwayomiPluginSettings settings)
        {
            return settings.Extensions?.Where(e => e.IsNotNullOrWhiteSpace()).ToHashSet(StringComparer.Ordinal) ?? new HashSet<string>(StringComparer.Ordinal);
        }

        private static List<string> Sorted(IEnumerable<string> pkgNames)
        {
            return pkgNames.OrderBy(p => p, StringComparer.Ordinal).ToList();
        }

        private static NzbDroneValidationFailure Error(string message)
        {
            return new NzbDroneValidationFailure(nameof(SuwayomiPluginSettings.Extensions), message);
        }

        private static NzbDroneValidationFailure Warning(string message)
        {
            return new NzbDroneValidationFailure(nameof(SuwayomiPluginSettings.Extensions), message) { IsWarning = true };
        }

        private static List<ValidationFailure> Failures(string message)
        {
            return new List<ValidationFailure> { Error(message) };
        }
    }
}
