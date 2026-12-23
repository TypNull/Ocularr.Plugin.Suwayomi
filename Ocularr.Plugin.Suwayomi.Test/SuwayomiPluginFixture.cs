using System.Threading.Tasks;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Test.Common;
using Ocularr.Plugin.Suwayomi.Api;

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
        }

        [Test]
        public void should_pass_test_when_server_answers()
        {
            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetAbout(_settings))
                  .Returns(new SuwayomiAbout("Suwayomi-Server", "v2.4.2373"));

            Subject.Test(_settings).IsValid.Should().BeTrue();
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
    }
}
