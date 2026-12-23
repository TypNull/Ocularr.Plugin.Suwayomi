using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Test.Common;
using Ocularr.Plugin.Suwayomi.Api;
using Ocularr.Plugin.Suwayomi.Extensions;

namespace Ocularr.Plugin.Suwayomi.Test.Extensions
{
    [TestFixture]
    public class SuwayomiExtensionInstallerFixture : TestBase<SuwayomiExtensionInstaller>
    {
        private const string MangaDex = "eu.kanade.tachiyomi.extension.all.mangadex";
        private const string AsuraScans = "eu.kanade.tachiyomi.extension.en.asurascans";
        private const string Comick = "eu.kanade.tachiyomi.extension.all.comickfun";

        private SuwayomiPluginSettings _settings;
        private List<SuwayomiExtensionStore> _stores;
        private List<SuwayomiExtension> _extensions;

        [SetUp]
        public void Setup()
        {
            _settings = new SuwayomiPluginSettings
            {
                BaseUrl = "http://127.0.0.1:4567"
            };

            _stores = new List<SuwayomiExtensionStore>
            {
                new SuwayomiExtensionStore("https://github.com/keiyoushi/extensions/raw/repo/index.pb", "Keiyoushi")
            };

            _extensions = new List<SuwayomiExtension>
            {
                new SuwayomiExtension(MangaDex, "MangaDex", "all", false, SuwayomiContentWarning.Mixed),
                new SuwayomiExtension(AsuraScans, "Asura Scans", "en", false, SuwayomiContentWarning.Safe),
                new SuwayomiExtension(Comick, "Comick", "all", true, SuwayomiContentWarning.Mixed)
            };

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetExtensionStores(_settings))
                  .Returns(() => _stores);

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.FetchExtensions(_settings))
                  .Returns(() => _extensions);

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetExtensions(_settings))
                  .Returns(() => _extensions);
        }

        private void VerifyInstalled(string pkgName, Times times)
        {
            Mocker.GetMock<ISuwayomiProxy>().Verify(v => v.InstallExtension(pkgName, _settings), times);
        }

        private void VerifyUninstalled(string pkgName, Times times)
        {
            Mocker.GetMock<ISuwayomiProxy>().Verify(v => v.UninstallExtension(pkgName, _settings), times);
        }

        [Test]
        public void should_add_keiyoushi_store_when_suwayomi_has_none()
        {
            _stores.Clear();

            Subject.Sync(_settings);

            Mocker.GetMock<ISuwayomiProxy>()
                  .Verify(v => v.AddExtensionStore("https://raw.githubusercontent.com/keiyoushi/extensions/repo/index.min.json", _settings), Times.Once());
        }

        [Test]
        public void should_keep_existing_store()
        {
            Subject.Sync(_settings);

            Mocker.GetMock<ISuwayomiProxy>().Verify(v => v.AddExtensionStore(It.IsAny<string>(), _settings), Times.Never());
        }

        [Test]
        public void should_report_failed_store_setup_on_extensions()
        {
            _stores.Clear();

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.AddExtensionStore(It.IsAny<string>(), _settings))
                  .Throws(new SuwayomiException("Suwayomi returned an error: store unreachable"));

            var sync = Subject.Sync(_settings);

            sync.Failures.Should().ContainSingle(f => f.PropertyName == "Extensions" && f.ErrorMessage.Contains("store unreachable"));
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_report_failed_extension_fetch_on_extensions()
        {
            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.FetchExtensions(_settings))
                  .Throws(new SuwayomiException("Suwayomi returned an error: index unreachable"));

            Subject.Sync(_settings).Failures.Should().ContainSingle(f => f.PropertyName == "Extensions" && f.ErrorMessage.Contains("index unreachable"));
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_adopt_installed_extensions_when_nothing_is_selected()
        {
            var sync = Subject.Sync(_settings);

            sync.Failures.Should().BeEmpty();
            sync.Installed.Should().Equal(Comick);
            Mocker.GetMock<ISuwayomiProxy>().Verify(v => v.InstallExtension(It.IsAny<string>(), _settings), Times.Never());
            Mocker.GetMock<ISuwayomiProxy>().Verify(v => v.UninstallExtension(It.IsAny<string>(), _settings), Times.Never());
        }

        [Test]
        public void should_install_selected_and_uninstall_unselected_extensions()
        {
            _settings.Extensions = new[] { MangaDex, AsuraScans };

            var sync = Subject.Sync(_settings);

            sync.Failures.Should().BeEmpty();
            sync.Installed.Should().BeEquivalentTo(MangaDex, AsuraScans);
            VerifyInstalled(MangaDex, Times.Once());
            VerifyInstalled(AsuraScans, Times.Once());
            VerifyUninstalled(Comick, Times.Once());
        }

        [Test]
        public void should_keep_selected_extensions_that_are_installed()
        {
            _settings.Extensions = new[] { Comick };

            var sync = Subject.Sync(_settings);

            sync.Installed.Should().Equal(Comick);
            VerifyInstalled(Comick, Times.Never());
            VerifyUninstalled(Comick, Times.Never());
        }

        [Test]
        public void should_handle_extension_listed_by_two_stores()
        {
            _settings.Extensions = new[] { MangaDex };
            _extensions.Add(new SuwayomiExtension(MangaDex, "MangaDex", "all", true, SuwayomiContentWarning.Mixed));

            Subject.Sync(_settings).Failures.Should().BeEmpty();

            VerifyInstalled(MangaDex, Times.Never());
        }

        [Test]
        public void should_report_extension_missing_from_stores()
        {
            _settings.Extensions = new[] { "eu.kanade.tachiyomi.extension.en.unknown", Comick };

            var sync = Subject.Sync(_settings);

            sync.Failures.Should().ContainSingle(f => f.PropertyName == "Extensions" && f.ErrorMessage.Contains("eu.kanade.tachiyomi.extension.en.unknown"));
            sync.Installed.Should().Equal(Comick);
        }

        [Test]
        public void should_report_failed_install_and_uninstall_and_continue()
        {
            _settings.Extensions = new[] { MangaDex, AsuraScans };

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.InstallExtension(MangaDex, _settings))
                  .Throws(new SuwayomiException("Suwayomi returned an error: install failed"));

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.UninstallExtension(Comick, _settings))
                  .Throws(new SuwayomiException("Suwayomi returned an error: uninstall failed"));

            var sync = Subject.Sync(_settings);

            sync.Failures.Select(f => f.ErrorMessage).Should().BeEquivalentTo(
                "Unable to install MangaDex: Suwayomi returned an error: install failed",
                "Unable to uninstall Comick: Suwayomi returned an error: uninstall failed");
            sync.Installed.Should().BeEquivalentTo(AsuraScans, Comick);
            ExceptionVerification.ExpectedWarns(2);
        }

        [Test]
        public void should_offer_extensions_ordered_by_name_with_installed_state()
        {
            var options = Subject.GetExtensionOptions(_settings).Options;

            options.Select(o => o.Value).Should().Equal(AsuraScans, Comick, MangaDex);
            options.Select(o => o.Hint).Should().Equal("(en)", "(all, installed)", "(all)");
        }

        [Test]
        public void should_return_installed_extensions_with_options()
        {
            _extensions[0] = _extensions[0] with { IsInstalled = true };

            Subject.GetExtensionOptions(_settings).Installed.Should().Equal(Comick, MangaDex);
        }

        [Test]
        public void should_return_no_installed_extensions_when_none_are_installed()
        {
            _extensions[2] = _extensions[2] with { IsInstalled = false };

            Subject.GetExtensionOptions(_settings).Installed.Should().BeEmpty();
        }

        [Test]
        public void should_offer_each_extension_once()
        {
            _extensions.Add(new SuwayomiExtension(MangaDex, "MangaDex", "all", true, SuwayomiContentWarning.Mixed));

            var options = Subject.GetExtensionOptions(_settings).Options;

            options.Select(o => o.Value).Should().Equal(AsuraScans, Comick, MangaDex);
            options.Last().Hint.Should().Be("(all, installed)");
        }
    }
}
