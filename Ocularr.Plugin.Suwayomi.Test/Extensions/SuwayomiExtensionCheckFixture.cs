using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Validation;
using NzbDrone.Test.Common;
using Ocularr.Plugin.Suwayomi.Api;
using Ocularr.Plugin.Suwayomi.Extensions;

namespace Ocularr.Plugin.Suwayomi.Test.Extensions
{
    [TestFixture]
    public class SuwayomiExtensionCheckFixture : TestBase<SuwayomiExtensionInstaller>
    {
        private const string MangaDex = "eu.kanade.tachiyomi.extension.all.mangadex";
        private const string AsuraScans = "eu.kanade.tachiyomi.extension.en.asurascans";

        private SuwayomiPluginSettings _settings;
        private List<SuwayomiExtensionStore> _stores;
        private List<SuwayomiExtension> _extensions;

        [SetUp]
        public void Setup()
        {
            _settings = new SuwayomiPluginSettings
            {
                BaseUrl = "http://127.0.0.1:4567",
                Extensions = new[] { MangaDex }
            };

            _stores = new List<SuwayomiExtensionStore>
            {
                new SuwayomiExtensionStore("https://github.com/keiyoushi/extensions/raw/repo/index.pb", "Keiyoushi")
            };

            _extensions = new List<SuwayomiExtension>
            {
                new SuwayomiExtension(MangaDex, "MangaDex", "all", true, SuwayomiContentWarning.Mixed),
                new SuwayomiExtension(AsuraScans, "Asura Scans", "en", false, SuwayomiContentWarning.Safe)
            };

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetExtensionStores(_settings))
                  .Returns(() => _stores);

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetExtensions(_settings))
                  .Returns(() => _extensions);
        }

        [Test]
        public void should_pass_when_selected_extensions_are_installed()
        {
            Subject.Check(_settings).Should().BeEmpty();
        }

        [Test]
        public void should_not_change_suwayomi()
        {
            _stores.Clear();
            _settings.Extensions = new[] { AsuraScans };

            Subject.Check(_settings);

            Mocker.GetMock<ISuwayomiProxy>().Verify(v => v.AddExtensionStore(It.IsAny<string>(), It.IsAny<SuwayomiPluginSettings>()), Times.Never());
            Mocker.GetMock<ISuwayomiProxy>().Verify(v => v.FetchExtensions(It.IsAny<SuwayomiPluginSettings>()), Times.Never());
            Mocker.GetMock<ISuwayomiProxy>().Verify(v => v.InstallExtension(It.IsAny<string>(), It.IsAny<SuwayomiPluginSettings>()), Times.Never());
            Mocker.GetMock<ISuwayomiProxy>().Verify(v => v.UninstallExtension(It.IsAny<string>(), It.IsAny<SuwayomiPluginSettings>()), Times.Never());
        }

        [Test]
        public void should_fail_without_extension_store()
        {
            _stores.Clear();

            Subject.Check(_settings).Should().ContainSingle(f => f.PropertyName == "Extensions" && f.ErrorMessage == "Suwayomi has no extension store, press Install from Suwayomi");
        }

        [Test]
        public void should_fail_without_selection()
        {
            _settings.Extensions = Array.Empty<string>();

            Subject.Check(_settings).Should().ContainSingle(f => f.PropertyName == "Extensions" && f.ErrorMessage == "No extensions selected, choose them in the Extensions list");
        }

        [Test]
        public void should_fail_for_extension_missing_from_stores()
        {
            _settings.Extensions = new[] { "eu.kanade.tachiyomi.extension.en.unknown" };

            Subject.Check(_settings).Should().ContainSingle(f => f.PropertyName == "Extensions" && f.ErrorMessage == "Extension eu.kanade.tachiyomi.extension.en.unknown is not available in the Suwayomi extension stores");
        }

        [Test]
        public void should_warn_for_selected_extension_not_installed()
        {
            _settings.Extensions = new[] { MangaDex, AsuraScans };

            Subject.Check(_settings).Should().ContainSingle(f => f.PropertyName == "Extensions" &&
                                                                 f.ErrorMessage == "Selected but not installed in Suwayomi: Asura Scans (Install from Suwayomi installs it)" &&
                                                                 ((NzbDroneValidationFailure)f).IsWarning);
        }

        [Test]
        public void should_warn_for_installed_extension_not_selected()
        {
            _extensions[1] = _extensions[1] with { IsInstalled = true };

            Subject.Check(_settings).Should().ContainSingle(f => f.PropertyName == "Extensions" &&
                                                                 f.ErrorMessage == "Installed in Suwayomi but not selected: Asura Scans (Install from Suwayomi uninstalls it)" &&
                                                                 ((NzbDroneValidationFailure)f).IsWarning);
        }

        [Test]
        public void should_report_missing_store_as_error()
        {
            _stores.Clear();

            Subject.Check(_settings).Cast<NzbDroneValidationFailure>().Should().ContainSingle(f => f.ErrorMessage == "Suwayomi has no extension store, press Install from Suwayomi" &&
                                                                                                !f.IsWarning);
        }
    }
}
