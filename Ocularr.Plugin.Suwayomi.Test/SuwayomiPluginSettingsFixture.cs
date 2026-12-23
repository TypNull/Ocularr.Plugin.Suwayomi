using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Test.Common;

namespace Ocularr.Plugin.Suwayomi.Test
{
    [TestFixture]
    public class SuwayomiPluginSettingsFixture : TestBase
    {
        private SuwayomiPluginSettings _settings;

        [SetUp]
        public void Setup()
        {
            _settings = new SuwayomiPluginSettings
            {
                BaseUrl = "http://localhost:4567"
            };
        }

        [Test]
        public void should_default_to_local_suwayomi()
        {
            new SuwayomiPluginSettings().BaseUrl.Should().Be("http://localhost:4567");
        }

        [Test]
        public void should_be_valid_with_url_only()
        {
            _settings.Validate().IsValid.Should().BeTrue();
        }

        [Test]
        public void should_be_valid_with_username_and_password()
        {
            _settings.Username = "user";
            _settings.Password = "pass";

            _settings.Validate().IsValid.Should().BeTrue();
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("localhost:4567")]
        [TestCase("ftp://localhost:4567")]
        public void should_be_invalid_without_http_url(string url)
        {
            _settings.BaseUrl = url;

            _settings.Validate().IsValid.Should().BeFalse();
        }

        [Test]
        public void should_require_password_when_username_is_set()
        {
            _settings.Username = "user";

            _settings.Validate().IsValid.Should().BeFalse();
        }

        [TestCase(null)]
        [TestCase(" ")]
        public void should_require_username_when_password_is_set(string username)
        {
            _settings.Username = username;
            _settings.Password = "pass";

            _settings.Validate().IsValid.Should().BeFalse();
        }
    }
}
