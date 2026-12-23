using System.Collections.Generic;
using System.Linq;
using System.Text;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Cache;
using NzbDrone.Common.Http;
using NzbDrone.Test.Common;
using Ocularr.Plugin.Suwayomi.Api;

namespace Ocularr.Plugin.Suwayomi.Test.Api
{
    [TestFixture]
    public class SuwayomiAuthenticatorFixture : TestBase<SuwayomiAuthenticator>
    {
        private SuwayomiPluginSettings _settings;
        private List<HttpRequest> _requests;

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<ICacheManager>(Mocker.Resolve<CacheManager>());

            _settings = new SuwayomiPluginSettings
            {
                BaseUrl = "http://127.0.0.1:4567",
                Username = "user",
                Password = "pass"
            };

            _requests = new List<HttpRequest>();
        }

        private void GivenResponses(params string[] files)
        {
            var responses = new Queue<string>(files);

            Mocker.GetMock<IHttpClient>()
                  .Setup(s => s.Execute(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r =>
                  {
                      _requests.Add(r);

                      return new HttpResponse(r, new HttpHeader(), ReadAllText($"Files/Suwayomi/{responses.Dequeue()}"));
                  });
        }

        private HttpRequest BuildAuthenticated()
        {
            var requestBuilder = new HttpRequestBuilder(_settings.BaseUrl);

            Subject.Authenticate(requestBuilder, _settings);

            return requestBuilder.Build();
        }

        private static string GetContent(HttpRequest request)
        {
            return Encoding.UTF8.GetString(request.ContentData);
        }

        [Test]
        public void should_not_authenticate_without_username()
        {
            _settings.Username = null;
            _settings.Password = null;

            var request = BuildAuthenticated();

            request.Credentials.Should().BeNull();
            request.Headers.GetSingleValue("Authorization").Should().BeNull();
        }

        [Test]
        public void should_use_basic_credentials_without_token()
        {
            var request = BuildAuthenticated();

            request.Credentials.Should().BeOfType<BasicNetworkCredential>();
            request.Headers.GetSingleValue("Authorization").Should().BeNull();
        }

        [Test]
        public void should_not_renew_without_username()
        {
            _settings.Username = null;

            Subject.Renew(_settings).Should().BeFalse();

            Mocker.GetMock<IHttpClient>().Verify(v => v.Execute(It.IsAny<HttpRequest>()), Times.Never());
        }

        [Test]
        public void should_login_and_use_bearer_token()
        {
            GivenResponses("login.json");

            Subject.Renew(_settings).Should().BeTrue();

            var login = _requests.Single();
            login.Url.FullUri.Should().Be("http://127.0.0.1:4567/api/graphql");
            GetContent(login).Should().Contain("login").And.Contain("\"username\": \"user\"");

            var request = BuildAuthenticated();
            request.Credentials.Should().BeNull();
            request.Headers.GetSingleValue("Authorization").Should().Be("Bearer access-1");
        }

        [Test]
        public void should_refresh_token_after_login()
        {
            GivenResponses("login.json", "refresh.json");

            Subject.Renew(_settings);
            Subject.Renew(_settings).Should().BeTrue();

            GetContent(_requests.Last()).Should().Contain("refreshToken").And.Contain("\"refreshToken\": \"refresh-1\"");
            BuildAuthenticated().Headers.GetSingleValue("Authorization").Should().Be("Bearer access-2");
        }

        [Test]
        public void should_login_again_when_refresh_fails()
        {
            GivenResponses("login.json", "unauthorized.json", "login.json");

            Subject.Renew(_settings);
            Subject.Renew(_settings).Should().BeTrue();

            _requests.Should().HaveCount(3);
            GetContent(_requests.Last()).Should().Contain("login");
        }

        [Test]
        public void should_not_reuse_token_after_password_change()
        {
            GivenResponses("login.json");

            Subject.Renew(_settings);
            _settings.Password = "changed";

            var request = BuildAuthenticated();
            request.Credentials.Should().BeOfType<BasicNetworkCredential>();
            request.Headers.GetSingleValue("Authorization").Should().BeNull();
        }

        [Test]
        public void should_not_renew_when_login_fails()
        {
            GivenResponses("unauthorized.json");

            Subject.Renew(_settings).Should().BeFalse();

            BuildAuthenticated().Credentials.Should().BeOfType<BasicNetworkCredential>();
        }
    }
}
