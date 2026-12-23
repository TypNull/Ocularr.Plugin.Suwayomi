using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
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
    public class SuwayomiProxyFixture : TestBase<SuwayomiProxy>
    {
        private SuwayomiPluginSettings _settings;
        private List<HttpRequest> _requests;

        [SetUp]
        public void Setup()
        {
            _settings = new SuwayomiPluginSettings { BaseUrl = "http://127.0.0.1:4567" };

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

                      var file = responses.Count > 1 ? responses.Dequeue() : responses.Peek();

                      return new HttpResponse(r, new HttpHeader(), ReadAllText($"Files/Suwayomi/{file}"));
                  });
        }

        private static string GetContent(HttpRequest request)
        {
            return Encoding.UTF8.GetString(request.ContentData);
        }

        private void GivenStatusCode(HttpStatusCode statusCode)
        {
            Mocker.GetMock<IHttpClient>()
                  .Setup(s => s.Execute(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r => new HttpResponse(r, new HttpHeader(), Array.Empty<byte>(), statusCode));
        }

        [Test]
        public void should_post_query_to_graphql_endpoint()
        {
            GivenResponses("about.json");

            Subject.GetAbout(_settings);

            var request = _requests.Single();
            request.Method.Should().Be(HttpMethod.Post);
            request.Url.FullUri.Should().Be("http://127.0.0.1:4567/api/graphql");
            request.Headers.ContentType.Should().StartWith("application/json");
            GetContent(request).Should().Contain("aboutServer");
        }

        [Test]
        public void should_parse_about()
        {
            GivenResponses("about.json");

            var about = Subject.GetAbout(_settings);

            about.Name.Should().Be("Suwayomi-Server");
            about.Version.Should().Be("v2.4.2373");
        }

        [Test]
        public void should_parse_sources_with_long_ids_as_strings()
        {
            GivenResponses("sources.json");

            var sources = Subject.GetSources(_settings);

            sources.Should().HaveCount(2);
            sources[1].Id.Should().Be("2499283573021220255");
            sources[1].Lang.Should().Be("en");
            sources[1].ContentWarning.Should().Be(SuwayomiContentWarning.Mixed);
        }

        [Test]
        public void should_send_search_variables()
        {
            GivenResponses("search.json");

            var mangas = Subject.SearchManga("2499283573021220255", "Series Title", 1, _settings);

            mangas.HasNextPage.Should().BeTrue();
            mangas.Mangas.Should().ContainSingle(m => m.Id == 12 && m.Title == "Series Title");

            var content = GetContent(_requests.Single());
            content.Should().Contain("fetchSourceManga").And.Contain("hasNextPage");
            content.Should().Contain("\"source\": \"2499283573021220255\"");
            content.Should().Contain("\"query\": \"Series Title\"");
        }

        [Test]
        public void should_parse_chapters()
        {
            GivenResponses("chapters.json");

            var chapters = Subject.GetChapters(12, _settings);

            chapters.Should().HaveCount(2);
            chapters[1].Id.Should().Be(102);
            chapters[1].ChapterNumber.Should().Be(1.5m);
            chapters[1].UploadDate.Should().Be(1700086400000);
            chapters[1].Scanlator.Should().BeNull();
            chapters[1].IsDownloaded.Should().BeTrue();
        }

        [Test]
        public void should_return_no_chapters_when_suwayomi_finds_none()
        {
            GivenResponses("no_chapters.json");

            Subject.GetChapters(12, _settings).Should().BeEmpty();
        }

        [Test]
        public void should_parse_single_chapter()
        {
            GivenResponses("chapter.json");

            var chapter = Subject.GetChapter(102, _settings);

            chapter.Id.Should().Be(102);
            chapter.IsDownloaded.Should().BeTrue();
        }

        [Test]
        public void should_parse_download_status()
        {
            GivenResponses("download_status.json");

            var status = Subject.GetDownloadStatus(_settings);

            status.State.Should().Be(SuwayomiDownloaderState.Started);
            status.Queue.Should().HaveCount(2);
            status.Queue[0].State.Should().Be(SuwayomiDownloadState.Downloading);
            status.Queue[0].Progress.Should().Be(0.5m);
            status.Queue[0].Chapter.Id.Should().Be(101);
            status.Queue[1].State.Should().Be(SuwayomiDownloadState.Error);
        }

        [Test]
        public void should_enqueue_chapter()
        {
            GivenResponses("enqueue.json");

            Subject.EnqueueChapterDownload(101, _settings);

            GetContent(_requests.Single()).Should().Contain("enqueueChapterDownload").And.Contain("\"id\": 101");
        }

        [Test]
        public void should_delete_downloaded_chapter()
        {
            GivenResponses("delete.json");

            Subject.DeleteDownloadedChapter(101, _settings);

            GetContent(_requests.Single()).Should().Contain("deleteDownloadedChapter").And.Contain("\"id\": 101");
        }

        [Test]
        public void should_throw_first_line_of_graphql_error()
        {
            GivenResponses("error.json");

            Assert.Throws<SuwayomiException>(() => Subject.SearchManga("1", "Series Title", 1, _settings))
                  .Message.Should().Be("Suwayomi returned an error: Exception while fetching data (/fetchSourceManga) : Source not found");
        }

        [TestCase("invalid.html")]
        [TestCase("invalid_data.json")]
        [TestCase("null_data.json")]
        [TestCase("null_field.json")]
        public void should_throw_suwayomi_exception_on_invalid_response(string file)
        {
            GivenResponses(file);

            Assert.Throws<SuwayomiException>(() => Subject.GetAbout(_settings))
                  .Message.Should().Be("Suwayomi returned an invalid response");
        }

        [Test]
        public void should_renew_token_and_retry_when_unauthorized()
        {
            GivenResponses("unauthorized.json", "about.json");

            Mocker.GetMock<ISuwayomiAuthenticator>()
                  .Setup(s => s.Renew(_settings))
                  .Returns(true);

            Subject.GetAbout(_settings).Name.Should().Be("Suwayomi-Server");

            _requests.Should().HaveCount(2);
            Mocker.GetMock<ISuwayomiAuthenticator>().Verify(v => v.Authenticate(It.IsAny<HttpRequestBuilder>(), _settings), Times.Exactly(2));
        }

        [Test]
        public void should_throw_when_unauthorized_and_renew_fails()
        {
            GivenResponses("unauthorized.json");

            Assert.Throws<SuwayomiException>(() => Subject.GetAbout(_settings))
                  .Message.Should().Contain("username and password");

            _requests.Should().HaveCount(1);
        }

        [Test]
        public void should_throw_when_basic_auth_is_rejected()
        {
            _settings.Username = "user";
            _settings.Password = "wrong";
            Mocker.GetMock<ISuwayomiAuthenticator>()
                  .Setup(s => s.Authenticate(It.IsAny<HttpRequestBuilder>(), _settings))
                  .Callback<HttpRequestBuilder, SuwayomiPluginSettings>((b, s) => b.NetworkCredential = new BasicNetworkCredential(s.Username, s.Password));
            GivenStatusCode(HttpStatusCode.Unauthorized);

            Assert.Throws<SuwayomiException>(() => Subject.GetAbout(_settings))
                  .Message.Should().Contain("username and password");

            Mocker.GetMock<IHttpClient>().Verify(v => v.Execute(It.Is<HttpRequest>(r => r.Credentials is BasicNetworkCredential)), Times.Once());
            Mocker.GetMock<ISuwayomiAuthenticator>().Verify(v => v.Renew(_settings), Times.Once());
        }

        [Test]
        public void should_throw_on_server_error()
        {
            GivenStatusCode(HttpStatusCode.InternalServerError);

            Assert.Throws<SuwayomiException>(() => Subject.GetAbout(_settings));
        }

        [Test]
        public void should_throw_when_server_is_unreachable()
        {
            Mocker.GetMock<IHttpClient>()
                  .Setup(s => s.Execute(It.IsAny<HttpRequest>()))
                  .Throws(new HttpRequestException("Connection refused"));

            Assert.Throws<SuwayomiException>(() => Subject.GetAbout(_settings))
                  .Message.Should().Contain("Connection refused");
        }

        [Test]
        public void should_stream_chapter_archive_into_target()
        {
            var data = new byte[] { 0x50, 0x4B, 0x03, 0x04 };

            Mocker.GetMock<IHttpClient>()
                  .Setup(s => s.Execute(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r =>
                  {
                      _requests.Add(r);
                      r.ResponseStream.Write(data, 0, data.Length);

                      return new HttpResponse(r, new HttpHeader(), Array.Empty<byte>());
                  });

            using var target = new MemoryStream();

            Subject.DownloadChapterArchive(101, target, _settings);

            _requests.Single().Url.FullUri.Should().Be("http://127.0.0.1:4567/api/v1/chapter/101/download");
            target.ToArray().Should().Equal(data);
        }

        [Test]
        public void should_throw_when_chapter_archive_is_missing()
        {
            GivenStatusCode(HttpStatusCode.BadRequest);

            using var target = new MemoryStream();

            Assert.Throws<SuwayomiException>(() => Subject.DownloadChapterArchive(999999, target, _settings))
                  .Message.Should().Be("Suwayomi returned HTTP 400");
        }
    }
}
