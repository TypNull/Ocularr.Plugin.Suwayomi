using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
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
    public class SuwayomiProxyPageFixture : TestBase<SuwayomiProxy>
    {
        private static readonly byte[] PageBytes = { 0x89, 0x50, 0x4E, 0x47 };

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

                      return r.Method == HttpMethod.Post
                          ? new HttpResponse(r, new HttpHeader(), ReadAllText("Files/Suwayomi/chapter_pages.json"))
                          : new HttpResponse(r, new HttpHeader(), PageBytes);
                  });
        }

        [Test]
        public void should_fetch_chapter_pages()
        {
            var pages = Subject.GetChapterPages(101, _settings);

            pages.Should().Equal("/api/v1/manga/12/chapter/1/page/0", "/api/v1/manga/12/chapter/1/page/1", "/api/v1/manga/12/chapter/1/page/2");
            Encoding.UTF8.GetString(_requests.Single().ContentData).Should().Contain("fetchChapterPages").And.Contain("\"chapterId\": 101");
        }

        [Test]
        public void should_get_page_without_updating_reading_progress()
        {
            var bytes = Subject.GetPage("/api/v1/manga/12/chapter/1/page/1", _settings);

            bytes.Should().Equal(PageBytes);
            _requests.Single().Url.FullUri.Should().Be("http://127.0.0.1:4567/api/v1/manga/12/chapter/1/page/1?updateProgress=false");
        }
    }
}
