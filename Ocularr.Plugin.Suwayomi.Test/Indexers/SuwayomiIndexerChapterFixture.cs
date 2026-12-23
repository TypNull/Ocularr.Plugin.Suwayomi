using System;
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
    public class SuwayomiIndexerChapterFixture : TestBase<SuwayomiIndexer>
    {
        private const string SourceId = "2499283573021220255";

        private static readonly decimal[] Chapters = { 4, 5, 5.1m, 5.5m, 5.55m, 6, 50, 51 };

        private SuwayomiPluginSettings _pluginSettings;
        private SuwayomiIndexerSettings _settings;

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
                  .Returns(new List<SuwayomiSource> { new SuwayomiSource(SourceId, "MangaDex", "MangaDex (EN)", "en", SuwayomiContentWarning.Safe) });

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.SearchManga(SourceId, "Series Title", 1, _pluginSettings))
                  .Returns(new SuwayomiSearchPage(new List<SuwayomiManga> { new SuwayomiManga(12, SourceId, "Series Title", null) }));

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetChapters(12, _pluginSettings))
                  .Returns(Chapters.Select((c, i) => new SuwayomiChapter(100 + i, 12, $"Chapter {c}", c)).ToList());

            _settings = new SuwayomiIndexerSettings();
            Subject.Definition = new IndexerDefinition { Id = 5, Name = "Suwayomi", Settings = _settings };
        }

        private static T Criteria<T>()
            where T : SearchCriteriaBase, new()
        {
            return new T
            {
                Series = new Series { Title = "Series Title" },
                SceneTitles = new List<string> { "Series Title" }
            };
        }

        private static IEnumerable<string> Numbers(IList<ReleaseInfo> releases)
        {
            return releases.Select(r => r.Title.Split(" - c")[1].Split(' ')[0]);
        }

        [TestCase(5, new[] { "005", "005.1", "005.5", "005.55" })]
        [TestCase(5.5, new[] { "005.5", "005.55" })]
        [TestCase(50, new[] { "050" })]
        public void should_return_requested_sequential_chapter_with_sub_chapters(decimal chapter, string[] expected)
        {
            var criteria = Criteria<SequentialChapterSearchCriteria>();
            criteria.ChapterNumber = chapter;

            Numbers(Subject.Fetch(criteria).GetAwaiter().GetResult()).Should().Equal(expected);
        }

        [Test]
        public void should_find_later_matches_and_stop_on_repeated_page()
        {
            var proxy = Mocker.GetMock<ISuwayomiProxy>();
            var other = new SuwayomiManga(11, SourceId, "Other", null);
            var match = new SuwayomiManga(12, SourceId, "Series Title", null);
            proxy.Setup(service => service.SearchManga(SourceId, "Series Title", 1, _pluginSettings)).Returns(new SuwayomiSearchPage([other], true));
            proxy.Setup(service => service.SearchManga(SourceId, "Series Title", 2, _pluginSettings)).Returns(new SuwayomiSearchPage([other, match], true));
            proxy.Setup(service => service.SearchManga(SourceId, "Series Title", 3, _pluginSettings)).Returns(new SuwayomiSearchPage([match], true));

            Subject.Fetch(Criteria<VolumeSearchCriteria>()).GetAwaiter().GetResult().Should().HaveCount(Chapters.Length);
            proxy.Verify(service => service.GetChapters(12, _pluginSettings), Times.Once());
            proxy.Verify(service => service.SearchManga(SourceId, "Series Title", 4, _pluginSettings), Times.Never());
        }

        [Test]
        public void should_retain_earlier_pages_and_skip_rate_limited_source()
        {
            var proxy = Mocker.GetMock<ISuwayomiProxy>();
            var match = new SuwayomiManga(12, SourceId, "Series Title", null);
            proxy.Setup(service => service.SearchManga(SourceId, "Series Title", 1, _pluginSettings)).Returns(new SuwayomiSearchPage([match], true));
            proxy.Setup(service => service.SearchManga(SourceId, "Series Title", 2, _pluginSettings)).Throws(SuwayomiException.GraphError("HTTP 429"));

            Subject.Fetch(Criteria<VolumeSearchCriteria>()).GetAwaiter().GetResult().Should().HaveCount(Chapters.Length);
            Subject.Fetch(Criteria<VolumeSearchCriteria>()).GetAwaiter().GetResult().Should().BeEmpty();
            proxy.Verify(service => service.SearchManga(SourceId, "Series Title", 1, _pluginSettings), Times.Once());
            ExceptionVerification.ExpectedWarns(2);
        }

        [Test]
        public void should_track_backoff_latency_and_recovery()
        {
            var health = new SuwayomiSourceHealth();
            var now = DateTime.UtcNow;
            health.Record(now, TimeSpan.FromMilliseconds(100), new SuwayomiException("offline"));
            health.Read(now).CooldownUntil.Should().Be(now.AddSeconds(30));
            health.Record(now.AddMinutes(1), TimeSpan.FromMilliseconds(200), new SuwayomiException("offline"));
            health.Read(now.AddMinutes(1)).ConsecutiveFailures.Should().Be(2);
            health.Read(now.AddMinutes(1)).CooldownUntil.Should().Be(now.AddMinutes(2));
            health.Record(now.AddMinutes(2), TimeSpan.FromMilliseconds(300), null);

            var status = health.Read(now.AddMinutes(2));
            status.LastSuccess.Should().Be(now.AddMinutes(2));
            status.ConsecutiveFailures.Should().Be(0);
            status.CooldownUntil.Should().BeNull();
            status.LastError.Should().Be("offline");
            status.AverageResponseMs.Should().Be(200);
        }

        [Test]
        public void should_return_requested_single_chapter_with_sub_chapters()
        {
            var criteria = Criteria<SingleChapterSearchCriteria>();
            criteria.ChapterNumber = 5;

            Numbers(Subject.Fetch(criteria).GetAwaiter().GetResult()).Should().Equal("005", "005.1", "005.5", "005.55");
        }

        [Test]
        public void should_return_all_chapters_for_sequential_volume_search()
        {
            var criteria = Criteria<SequentialChapterSearchCriteria>();
            criteria.ChapterNumber = 5;
            criteria.IsVolumeSearch = true;

            Subject.Fetch(criteria).GetAwaiter().GetResult().Should().HaveCount(Chapters.Length);
        }

        [Test]
        public void should_return_no_releases_for_chronological_searches()
        {
            Subject.Fetch(Criteria<ChronologicalChapterSearchCriteria>()).GetAwaiter().GetResult().Should().BeEmpty();
            Subject.Fetch(Criteria<ChronologicalVolumeSearchCriteria>()).GetAwaiter().GetResult().Should().BeEmpty();

            Mocker.GetMock<ISuwayomiProxy>().Verify(v => v.GetSources(It.IsAny<SuwayomiPluginSettings>()), Times.Never());
        }

        [Test]
        public void should_add_measured_page_size_when_enabled()
        {
            _settings.MeasurePageSize = true;

            Mocker.GetMock<ISuwayomiPageMeasurer>()
                  .Setup(s => s.Measure(It.IsAny<int>(), _pluginSettings))
                  .Returns(new SuwayomiPageMeasurement(1600, 2400, 12_000_000));

            var criteria = Criteria<SequentialChapterSearchCriteria>();
            criteria.ChapterNumber = 50;

            var release = Subject.Fetch(criteria).GetAwaiter().GetResult().Single();

            release.Title.Should().Be("Series Title - c050 (WebRip 1600x2400) [EN] [MangaDex]");
            release.Size.Should().Be(12_000_000);
            Mocker.GetMock<ISuwayomiPageMeasurer>().Verify(s => s.Measure(106, _pluginSettings), Times.Once());
        }

        [Test]
        public void should_not_measure_pages_when_disabled()
        {
            Subject.Fetch(Criteria<SequentialChapterSearchCriteria>()).GetAwaiter().GetResult();

            Mocker.GetMock<ISuwayomiPageMeasurer>().Verify(s => s.Measure(It.IsAny<int>(), It.IsAny<SuwayomiPluginSettings>()), Times.Never());
        }
    }
}
