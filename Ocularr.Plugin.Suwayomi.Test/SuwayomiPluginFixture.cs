using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FluentAssertions;
using FluentValidation;
using FluentValidation.Results;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Annotations;
using NzbDrone.Core.Validation;
using NzbDrone.Test.Common;
using Ocularr.Plugin.Suwayomi.Api;
using Ocularr.Plugin.Suwayomi.Extensions;

namespace Ocularr.Plugin.Suwayomi.Test
{
    [TestFixture]
    public class SuwayomiPluginFixture : TestBase<SuwayomiPlugin>
    {
        private SuwayomiPluginSettings _settings;

        [SetUp]
        public void Setup()
        {
            _settings = new SuwayomiPluginSettings
            {
                BaseUrl = "http://127.0.0.1:4567"
            };

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetAbout(_settings))
                  .Returns(new SuwayomiAbout("Suwayomi-Server", "v2.4.2373"));

            Mocker.GetMock<ISuwayomiExtensionInstaller>()
                  .Setup(s => s.Sync(_settings))
                  .Returns(new SuwayomiExtensionSync(new List<ValidationFailure>(), new List<string> { "eu.kanade.tachiyomi.extension.all.mangadex" }));

            Mocker.GetMock<ISuwayomiExtensionInstaller>()
                  .Setup(s => s.Check(_settings))
                  .Returns(new List<ValidationFailure>());
        }

        [Test]
        public void should_pass_test_when_server_answers_and_extensions_are_installed()
        {
            Subject.Test(_settings).IsValid.Should().BeTrue();

            Mocker.GetMock<ISuwayomiExtensionInstaller>().Verify(v => v.Check(_settings), Times.Once());
            Mocker.GetMock<ISuwayomiExtensionInstaller>().Verify(v => v.Sync(It.IsAny<SuwayomiPluginSettings>()), Times.Never());
        }

        [Test]
        public void should_pass_test_with_extension_warnings()
        {
            Mocker.GetMock<ISuwayomiExtensionInstaller>()
                  .Setup(s => s.Check(_settings))
                  .Returns(new List<ValidationFailure> { new NzbDroneValidationFailure("Extensions", "Installed in Suwayomi but not selected: Comick (Install from Suwayomi uninstalls it)") { IsWarning = true } });

            var result = (NzbDroneValidationResult)Subject.Test(_settings);

            result.IsValid.Should().BeTrue();
            result.Warnings.Should().ContainSingle(w => w.PropertyName == "Extensions");
        }

        [Test]
        public void should_fail_test_with_proxy_message()
        {
            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetAbout(_settings))
                  .Throws(new SuwayomiException("Unable to connect to Suwayomi, Connection refused"));

            var result = Subject.Test(_settings);

            result.IsValid.Should().BeFalse();
            result.Errors.Should().ContainSingle(e => e.PropertyName == "BaseUrl" && e.ErrorMessage == "Unable to connect to Suwayomi, Connection refused");
            Mocker.GetMock<ISuwayomiExtensionInstaller>().Verify(v => v.Check(_settings), Times.Never());
            ExceptionVerification.ExpectedErrors(1);
        }

        [Test]
        public void should_fail_test_when_request_times_out()
        {
            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetAbout(_settings))
                  .Throws(new TaskCanceledException("timeout"));

            var result = Subject.Test(_settings);

            result.IsValid.Should().BeFalse();
            result.Errors.Should().ContainSingle(e => e.PropertyName == string.Empty && e.ErrorMessage == "Test was aborted due to an error: timeout");
            ExceptionVerification.ExpectedErrors(1);
        }

        [Test]
        public void should_fail_test_with_extension_check_failures()
        {
            Mocker.GetMock<ISuwayomiExtensionInstaller>()
                  .Setup(s => s.Check(_settings))
                  .Returns(new List<ValidationFailure> { new ValidationFailure("Extensions", "MangaDex is not installed in Suwayomi, press Install from Suwayomi") });

            var result = Subject.Test(_settings);

            result.IsValid.Should().BeFalse();
            result.Errors.Should().ContainSingle(e => e.PropertyName == "Extensions");
        }

        [Test]
        public void should_fail_test_when_aborted_by_unexpected_exception()
        {
            Mocker.GetMock<ISuwayomiExtensionInstaller>()
                  .Setup(s => s.Check(_settings))
                  .Throws(new InvalidOperationException("unexpected"));

            var result = Subject.Test(_settings);

            result.IsValid.Should().BeFalse();
            result.Errors.Should().ContainSingle(e => e.PropertyName == string.Empty && e.ErrorMessage == "Test was aborted due to an error: unexpected");
            ExceptionVerification.ExpectedErrors(1);
        }

        [Test]
        public void should_install_extensions_from_action()
        {
            var result = Subject.RequestAction("installExtensions", new Dictionary<string, string>(), _settings);

            result.Should().BeEquivalentTo(new { extensions = new List<string> { "eu.kanade.tachiyomi.extension.all.mangadex" }, refreshOptions = true });
            Mocker.GetMock<ISuwayomiExtensionInstaller>().Verify(v => v.Sync(_settings), Times.Once());
        }

        [Test]
        public void should_report_install_failures_from_action_as_validation_errors()
        {
            Mocker.GetMock<ISuwayomiExtensionInstaller>()
                  .Setup(s => s.Sync(_settings))
                  .Returns(new SuwayomiExtensionSync(new List<ValidationFailure> { new ValidationFailure("Extensions", "Unable to install MangaDex: install failed") }, new List<string>()));

            Assert.Throws<ValidationException>(() => Subject.RequestAction("installExtensions", new Dictionary<string, string>(), _settings))
                  .Errors.Should().ContainSingle(e => e.PropertyName == "Extensions" && e.ErrorMessage == "Unable to install MangaDex: install failed");
        }

        [Test]
        public void should_not_install_extensions_from_action_with_invalid_settings()
        {
            _settings.BaseUrl = null;

            Assert.Throws<ValidationException>(() => Subject.RequestAction("installExtensions", new Dictionary<string, string>(), _settings))
                  .Errors.Should().Contain(e => e.PropertyName == "BaseUrl");
            Mocker.GetMock<ISuwayomiExtensionInstaller>().Verify(v => v.Sync(It.IsAny<SuwayomiPluginSettings>()), Times.Never());
        }

        [Test]
        public void should_return_extension_options_with_installed_extensions_as_value()
        {
            var options = new List<FieldSelectStringOption> { new FieldSelectStringOption { Value = "eu.kanade.tachiyomi.extension.all.mangadex", Name = "MangaDex" } };
            var installed = new List<string> { "eu.kanade.tachiyomi.extension.all.mangadex" };

            Mocker.GetMock<ISuwayomiExtensionInstaller>()
                  .Setup(s => s.GetExtensionOptions(_settings))
                  .Returns(new SuwayomiExtensionOptions(options, installed));

            var result = Subject.RequestAction("getExtensions", new Dictionary<string, string>(), _settings);

            result.Should().BeEquivalentTo(new { options, value = installed });
        }

        [Test]
        public void should_return_no_extension_options_when_suwayomi_is_unreachable()
        {
            Mocker.GetMock<ISuwayomiExtensionInstaller>()
                  .Setup(s => s.GetExtensionOptions(_settings))
                  .Throws(new SuwayomiException("Unable to connect to Suwayomi, Connection refused"));

            var result = Subject.RequestAction("getExtensions", new Dictionary<string, string>(), _settings);

            result.Should().BeEquivalentTo(new { options = new List<FieldSelectStringOption>() });
            result.GetType().GetProperty("value").Should().BeNull();
            ExceptionVerification.ExpectedWarns(1);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("localhost:4567")]
        public void should_return_no_extension_options_without_valid_url(string url)
        {
            _settings.BaseUrl = url;

            var result = Subject.RequestAction("getExtensions", new Dictionary<string, string>(), _settings);

            result.Should().BeEquivalentTo(new { options = new List<FieldSelectStringOption>() });
            result.GetType().GetProperty("value").Should().BeNull();
            Mocker.GetMock<ISuwayomiExtensionInstaller>().Verify(v => v.GetExtensionOptions(It.IsAny<SuwayomiPluginSettings>()), Times.Never());
        }
    }
}
