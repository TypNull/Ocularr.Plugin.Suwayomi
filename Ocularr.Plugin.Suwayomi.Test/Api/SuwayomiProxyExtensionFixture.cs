using System.Collections.Generic;
using System.Linq;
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
    public class SuwayomiProxyExtensionFixture : TestBase<SuwayomiProxy>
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
        }

        private void GivenResponse(string file)
        {
            Mocker.GetMock<IHttpClient>()
                  .Setup(s => s.Execute(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r =>
                  {
                      _requests.Add(r);

                      return new HttpResponse(r, new HttpHeader(), ReadAllText($"Files/Suwayomi/{file}"));
                  });
        }

        private string GetContent()
        {
            return Encoding.UTF8.GetString(_requests.Single().ContentData);
        }

        [Test]
        public void should_parse_extension_stores()
        {
            GivenResponse("extension_stores.json");

            var stores = Subject.GetExtensionStores(_settings);

            stores.Should().ContainSingle(s => s.Name == "Keiyoushi" && s.IndexUrl == "https://github.com/keiyoushi/extensions/raw/repo/index.pb");
        }

        [Test]
        public void should_add_extension_store()
        {
            GivenResponse("add_extension_store.json");

            var store = Subject.AddExtensionStore("https://raw.githubusercontent.com/keiyoushi/extensions/repo/index.min.json", _settings);

            store.Name.Should().Be("Keiyoushi");
            GetContent().Should().Contain("addExtensionStore").And.Contain("\"indexUrl\": \"https://raw.githubusercontent.com/keiyoushi/extensions/repo/index.min.json\"");
        }

        [Test]
        public void should_parse_extensions()
        {
            GivenResponse("extensions.json");

            var extensions = Subject.GetExtensions(_settings);

            extensions.Should().HaveCount(2);
            extensions[0].PkgName.Should().Be("eu.kanade.tachiyomi.extension.all.mangadex");
            extensions[0].IsInstalled.Should().BeFalse();
            extensions[1].Lang.Should().Be("en");
            extensions[1].IsInstalled.Should().BeTrue();
        }

        [Test]
        public void should_fetch_extensions_from_stores()
        {
            GivenResponse("fetch_extensions.json");

            var extensions = Subject.FetchExtensions(_settings);

            extensions.Should().ContainSingle(e => e.Name == "MangaDex");
            GetContent().Should().Contain("fetchExtensions");
        }

        [Test]
        public void should_install_extension()
        {
            GivenResponse("install_extension.json");

            var extension = Subject.InstallExtension("eu.kanade.tachiyomi.extension.all.mangadex", _settings);

            extension.IsInstalled.Should().BeTrue();

            var content = GetContent();
            content.Should().Contain("updateExtension").And.Contain("install: true");
            content.Should().Contain("\"id\": \"eu.kanade.tachiyomi.extension.all.mangadex\"");
        }

        [Test]
        public void should_uninstall_extension()
        {
            GivenResponse("uninstall_extension.json");

            var extension = Subject.UninstallExtension("eu.kanade.tachiyomi.extension.all.mangadex", _settings);

            extension.IsInstalled.Should().BeFalse();

            var content = GetContent();
            content.Should().Contain("updateExtension").And.Contain("uninstall: true");
            content.Should().Contain("\"id\": \"eu.kanade.tachiyomi.extension.all.mangadex\"");
        }
    }
}
