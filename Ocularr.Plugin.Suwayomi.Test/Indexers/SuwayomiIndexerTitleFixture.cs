using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Cache;
using NzbDrone.Core.Comic;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Plugins;
using NzbDrone.Test.Common;
using Ocularr.Plugin.Suwayomi.Api;
using Ocularr.Plugin.Suwayomi.Indexers;

namespace Ocularr.Plugin.Suwayomi.Test.Indexers
{
    [TestFixture]
    public class SuwayomiIndexerTitleFixture : TestBase<SuwayomiIndexer>
    {
        private const string SourceId = "2681651342533848540";

        private SuwayomiPluginSettings _pluginSettings;

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<ICacheManager>(Mocker.Resolve<CacheManager>());
            _pluginSettings = new SuwayomiPluginSettings { BaseUrl = "http://localhost:4567" };

            Mocker.GetMock<IPluginService>()
                  .Setup(s => s.GetSettings<SuwayomiPluginSettings>())
                  .Returns(_pluginSettings);

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetSources(_pluginSettings))
                  .Returns(new List<SuwayomiSource> { new SuwayomiSource(SourceId, "MangaRead.org", "MangaRead.org (EN)", "en", SuwayomiContentWarning.Safe) });

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetChapters(It.IsAny<int>(), _pluginSettings))
                  .Returns<int, SuwayomiPluginSettings>((id, _) => new List<SuwayomiChapter> { new SuwayomiChapter(id, id, "Chapter 7", 7, null, 1700000000000, 20, false, null) });

            Subject.Definition = new IndexerDefinition { Id = 5, Name = "Suwayomi", Settings = new SuwayomiIndexerSettings() };
        }

        private IList<ReleaseInfo> Search(string seriesTitle, params string[] sourceTitles)
        {
            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.SearchManga(SourceId, seriesTitle, 1, _pluginSettings))
                  .Returns(new SuwayomiSearchPage(sourceTitles.Select((t, i) => new SuwayomiManga(i + 1, SourceId, t, null)).ToList()));

            var criteria = new VolumeSearchCriteria
            {
                Series = new Series { Title = seriesTitle },
                SceneTitles = new List<string> { seriesTitle }
            };

            return Subject.Fetch(criteria).GetAwaiter().GetResult();
        }

        [Test]
        public void should_match_alternate_name_after_comma()
        {
            var releases = Search("Alternate Title", "Series Title, Alternate Title", "Series Title");

            releases.Select(r => r.Title).Should().Equal("Alternate Title - c007 (WebRip) [EN] [MangaRead.org]");
        }

        [Test]
        public void should_match_whole_title_containing_commas()
        {
            var releases = Search("Series, With A Comma!", "Series, With A Comma!", "Series");

            releases.Select(r => r.Title).Should().Equal("Series, With A Comma! - c007 (WebRip) [EN] [MangaRead.org]");
        }
    }
}
