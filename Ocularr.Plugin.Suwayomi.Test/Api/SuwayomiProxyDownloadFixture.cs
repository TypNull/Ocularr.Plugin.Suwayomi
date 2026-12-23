using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Test.Common;
using Ocularr.Plugin.Suwayomi.Api;

namespace Ocularr.Plugin.Suwayomi.Test.Api
{
    [TestFixture]
    public class SuwayomiProxyDownloadFixture : TestBase<SuwayomiProxy>
    {
        private SuwayomiPluginSettings _settings;
        private List<HttpRequest> _requests;

        [SetUp]
        public void Setup()
        {
            _settings = new SuwayomiPluginSettings
            {
                BaseUrl = "http://127.0.0.1:4567"
            };

            _requests = new List<HttpRequest>();

            Mocker.GetMock<IHttpClient>()
                  .Setup(s => s.Execute(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r =>
                  {
                      _requests.Add(r);

                      return new HttpResponse(r, new HttpHeader(), ReadAllText("Files/Suwayomi/dequeue.json"));
                  });
        }

        [Test]
        public void should_honor_retry_after_for_rate_limited_requests()
        {
            var headers = new HttpHeader { ["Retry-After"] = "120" };
            Mocker.GetMock<IHttpClient>()
                  .Setup(client => client.Execute(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(request => new HttpResponse(request, headers, "{}", HttpStatusCode.TooManyRequests));

            var error = Assert.Throws<SuwayomiException>(() => Subject.SearchManga("1", "Title", 1, _settings));
            error.RetryAfter.Should().Be(TimeSpan.FromMinutes(2));
        }

        [Test]
        public void should_dequeue_chapter()
        {
            Subject.DequeueChapterDownload(101, _settings);

            Encoding.UTF8.GetString(_requests.Single().ContentData).Should().Contain("dequeueChapterDownload").And.Contain("\"id\": 101");
        }
    }
}
