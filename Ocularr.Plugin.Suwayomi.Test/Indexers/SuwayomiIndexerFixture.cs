using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NLog;
using NLog.Config;
using NLog.Targets;
using NUnit.Framework;
using NzbDrone.Common.Cache;
using NzbDrone.Core.Annotations;
using NzbDrone.Core.Comic;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Plugins;
using NzbDrone.Test.Common;
using Ocularr.Plugin.Suwayomi.Api;
using Ocularr.Plugin.Suwayomi.Indexers;

namespace Ocularr.Plugin.Suwayomi.Test.Indexers
{
    [TestFixture]
    public class SuwayomiIndexerFixture : TestBase<SuwayomiIndexer>
    {
        private const string MangaDexSource = "2499283573021220255";
        private const string AsuraSource = "6247824327199706550";
        private const string MangaDexGermanSource = "5098537545549490547";
        private const string ComickSource = "4846463155442138722";
        private const string AfrikaansSource = "1739912387425301235";

        private SuwayomiPluginSettings _pluginSettings;
        private SuwayomiIndexerSettings _settings;
        private MemoryTarget _logs;

        [SetUp]
        public void Setup()
        {
            _logs = new MemoryTarget { Layout = "${level}|${message}|${exception}" };
            var config = new LoggingConfiguration();
            config.AddRuleForAllLevels(_logs);
            Mocker.SetConstant(new LogFactory { Configuration = config }.GetLogger("SuwayomiIndexer"));

            Mocker.SetConstant<ICacheManager>(Mocker.Resolve<CacheManager>());
            _pluginSettings = new SuwayomiPluginSettings { BaseUrl = "http://localhost:4567" };
            _settings = new SuwayomiIndexerSettings();

            Mocker.GetMock<IPluginService>()
                  .Setup(s => s.GetSettings<SuwayomiPluginSettings>())
                  .Returns(_pluginSettings);

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetSources(_pluginSettings))
                  .Returns(new List<SuwayomiSource>
                  {
                      new SuwayomiSource("0", "Local source", "Local source", "localsourcelang", SuwayomiContentWarning.Safe),
                      new SuwayomiSource(MangaDexSource, "MangaDex", "MangaDex (EN)", "en", SuwayomiContentWarning.Mixed),
                      new SuwayomiSource(AsuraSource, "Asura Scans", "Asura Scans (EN)", "en", SuwayomiContentWarning.Safe),
                      new SuwayomiSource(MangaDexGermanSource, "MangaDex", "MangaDex (DE)", "de", SuwayomiContentWarning.Mixed),
                      new SuwayomiSource(ComickSource, "Comick", "Comick (ALL)", "all", SuwayomiContentWarning.Mixed),
                      new SuwayomiSource(AfrikaansSource, "Afrikaans Scans", "Afrikaans Scans (AF)", "af", SuwayomiContentWarning.Safe)
                  });

            GivenManga(MangaDexSource, 12, "Series Title, Alternate Title", 1, 2, -1);
            GivenManga(AsuraSource, 13, "Other Series, Series Title Side Story", 1);
            GivenManga(MangaDexGermanSource, 14, "Series Title");

            Subject.Definition = new IndexerDefinition { Id = 5, Name = "Suwayomi", Settings = _settings };
        }

        private void GivenManga(string sourceId, int mangaId, string title, params decimal[] chapters)
        {
            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.SearchManga(sourceId, "Series Title", 1, _pluginSettings))
                  .Returns(new SuwayomiSearchPage(new List<SuwayomiManga> { new SuwayomiManga(mangaId, sourceId, title, $"https://example.org/{mangaId}") }));

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetChapters(mangaId, _pluginSettings))
                  .Returns(chapters.Select((c, i) => new SuwayomiChapter((mangaId * 100) + i, mangaId, $"Chapter {c}", c, null, 1700000000000, 20, false, null)).ToList());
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

        [Test]
        public void should_search_installed_sources_except_local_and_unknown_languages()
        {
            Subject.Fetch(Criteria<VolumeSearchCriteria>()).GetAwaiter().GetResult();

            Mocker.GetMock<ISuwayomiProxy>().Verify(v => v.SearchManga(ComickSource, It.IsAny<string>(), It.IsAny<int>(), _pluginSettings), Times.Never());
            Mocker.GetMock<ISuwayomiProxy>().Verify(v => v.SearchManga(AfrikaansSource, It.IsAny<string>(), It.IsAny<int>(), _pluginSettings), Times.Never());

            Mocker.GetMock<ISuwayomiProxy>().Verify(v => v.SearchManga(MangaDexSource, "Series Title", 1, _pluginSettings), Times.Once());
            Mocker.GetMock<ISuwayomiProxy>().Verify(v => v.SearchManga(AsuraSource, "Series Title", 1, _pluginSettings), Times.Once());
            Mocker.GetMock<ISuwayomiProxy>().Verify(v => v.SearchManga(MangaDexGermanSource, "Series Title", 1, _pluginSettings), Times.Once());
            Mocker.GetMock<ISuwayomiProxy>().Verify(v => v.SearchManga("0", It.IsAny<string>(), It.IsAny<int>(), _pluginSettings), Times.Never());
        }

        [Test]
        public void should_search_only_sources_of_selected_languages()
        {
            _settings.Languages = new[] { "de" };

            Subject.Fetch(Criteria<VolumeSearchCriteria>()).GetAwaiter().GetResult();

            Mocker.GetMock<ISuwayomiProxy>().Verify(v => v.SearchManga(MangaDexGermanSource, "Series Title", 1, _pluginSettings), Times.Once());
            Mocker.GetMock<ISuwayomiProxy>().Verify(v => v.SearchManga(MangaDexSource, It.IsAny<string>(), It.IsAny<int>(), _pluginSettings), Times.Never());
            Mocker.GetMock<ISuwayomiProxy>().Verify(v => v.SearchManga(AsuraSource, It.IsAny<string>(), It.IsAny<int>(), _pluginSettings), Times.Never());
        }

        [Test]
        public void should_combine_language_and_source_filters()
        {
            _settings.Languages = new[] { "de" };
            _settings.Sources = new[] { "MangaDex" };

            Subject.Fetch(Criteria<VolumeSearchCriteria>()).GetAwaiter().GetResult();

            Mocker.GetMock<ISuwayomiProxy>().Verify(v => v.SearchManga(MangaDexGermanSource, "Series Title", 1, _pluginSettings), Times.Once());
            Mocker.GetMock<ISuwayomiProxy>().Verify(v => v.SearchManga(MangaDexSource, It.IsAny<string>(), It.IsAny<int>(), _pluginSettings), Times.Never());
            Mocker.GetMock<ISuwayomiProxy>().Verify(v => v.SearchManga(AsuraSource, It.IsAny<string>(), It.IsAny<int>(), _pluginSettings), Times.Never());
        }

        [Test]
        public void should_not_fail_when_a_matching_manga_has_no_chapters()
        {
            _settings.Languages = new[] { "de" };

            Subject.Fetch(Criteria<VolumeSearchCriteria>()).GetAwaiter().GetResult().Should().BeEmpty();

            Mocker.GetMock<IIndexerStatusService>().Verify(v => v.RecordSuccess(5), Times.Once());
            Mocker.GetMock<IIndexerStatusService>().Verify(v => v.RecordFailure(It.IsAny<int>(), It.IsAny<TimeSpan>()), Times.Never());
        }

        [Test]
        public void should_offer_languages_of_installed_sources()
        {
            var result = Subject.RequestAction("getLanguages", new Dictionary<string, string>());

            result.Should().BeEquivalentTo(new
            {
                options = new List<FieldSelectStringOption>
                {
                    new FieldSelectStringOption { Value = "en", Name = "English", Hint = "(en)", Order = 0 },
                    new FieldSelectStringOption { Value = "de", Name = "German", Hint = "(de)", Order = 1 }
                }
            });
        }

        [Test]
        public void should_search_only_selected_sources()
        {
            _settings.Sources = new[] { "Asura Scans" };

            Subject.Fetch(Criteria<VolumeSearchCriteria>()).GetAwaiter().GetResult();

            Mocker.GetMock<ISuwayomiProxy>().Verify(v => v.SearchManga(MangaDexSource, It.IsAny<string>(), It.IsAny<int>(), _pluginSettings), Times.Never());
            Mocker.GetMock<ISuwayomiProxy>().Verify(v => v.SearchManga(AsuraSource, "Series Title", 1, _pluginSettings), Times.Once());
        }

        [Test]
        public void should_return_chapters_of_matching_titles_only()
        {
            var releases = Subject.Fetch(Criteria<VolumeSearchCriteria>()).GetAwaiter().GetResult();

            releases.Select(r => r.Guid).Should().Equal("Suwayomi-1200", "Suwayomi-1201");
            releases.Should().OnlyContain(r => r.Indexer == "Suwayomi" && r.IndexerId == 5 && r.Title.StartsWith("Series Title - c"));
            Mocker.GetMock<ISuwayomiProxy>().Verify(v => v.GetChapters(13, _pluginSettings), Times.Never());
        }

        [Test]
        public void should_filter_single_chapter_by_number()
        {
            var criteria = Criteria<SingleChapterSearchCriteria>();
            criteria.ChapterNumber = 2;

            var releases = Subject.Fetch(criteria).GetAwaiter().GetResult();

            releases.Should().ContainSingle(r => r.Guid == "Suwayomi-1201");
        }

        [Test]
        public void should_keep_partial_results_and_warn_when_one_manga_fails()
        {
            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.SearchManga(MangaDexSource, "Series Title", 1, _pluginSettings))
                  .Returns(new SuwayomiSearchPage(new List<SuwayomiManga> { new SuwayomiManga(12, MangaDexSource, "Series Title", null), new SuwayomiManga(15, MangaDexSource, "Series Title", null) }));
            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetChapters(15, _pluginSettings))
                  .Throws(new SuwayomiException("Suwayomi returned an error: source down"));

            var releases = Subject.Fetch(Criteria<VolumeSearchCriteria>()).GetAwaiter().GetResult();

            releases.Select(release => release.Guid).Should().Equal("Suwayomi-1200", "Suwayomi-1201");
            Mocker.GetMock<IIndexerStatusService>().Verify(v => v.RecordSuccess(5), Times.Once());
            _logs.Logs.Should().Equal("Warn|Unable to search Suwayomi source MangaDex (EN) for [Series Title : V00]. Suwayomi returned an error: source down|");
        }

        [Test]
        public void should_record_failure_and_warn_when_suwayomi_is_unreachable()
        {
            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetSources(_pluginSettings))
                  .Throws(new SuwayomiException("Unable to connect to Suwayomi, Connection refused"));

            Subject.Fetch(Criteria<VolumeSearchCriteria>()).GetAwaiter().GetResult().Should().BeEmpty();
            Subject.RequestAction("getSources", new Dictionary<string, string>());
            Subject.Test();

            Mocker.GetMock<IIndexerStatusService>().Verify(v => v.RecordFailure(5, It.IsAny<TimeSpan>()), Times.Once());
            _logs.Logs.Should().HaveCount(3).And.OnlyContain(l => l.StartsWith("Warn|") && l.EndsWith(". Unable to connect to Suwayomi, Connection refused|"));
        }

        [Test]
        public void should_offer_each_installed_source_once()
        {
            var result = Subject.RequestAction("getSources", new Dictionary<string, string>());

            result.Should().BeEquivalentTo(new
            {
                options = new List<FieldSelectStringOption>
                {
                    new FieldSelectStringOption { Value = "Asura Scans", Name = "Asura Scans", Order = 0 },
                    new FieldSelectStringOption { Value = "MangaDex", Name = "MangaDex", Order = 1 }
                }
            });
        }

        [Test]
        public void should_offer_all_installed_sources_when_some_are_selected()
        {
            _settings.Sources = new[] { "Asura Scans" };

            var result = Subject.RequestAction("getSources", new Dictionary<string, string>());

            result.Should().BeEquivalentTo(new
            {
                options = new List<FieldSelectStringOption>
                {
                    new FieldSelectStringOption { Value = "Asura Scans", Name = "Asura Scans", Order = 0 },
                    new FieldSelectStringOption { Value = "MangaDex", Name = "MangaDex", Order = 1 }
                }
            });
        }

        [Test]
        public void should_fail_test_when_no_source_matches_the_filters()
        {
            _settings.Languages = new[] { "ja" };

            var result = Subject.Test();

            result.IsValid.Should().BeFalse();
            result.Errors.Should().ContainSingle(e => e.PropertyName == "Languages" && e.ErrorMessage == "No installed Suwayomi source matches the selected languages and sources");
        }

        [Test]
        public void should_fail_test_when_selected_sources_are_not_installed()
        {
            _settings.Sources = new[] { "Asura Scans", "Unknown Source" };

            var result = Subject.Test();

            result.IsValid.Should().BeFalse();
            result.Errors.Should().ContainSingle(e => e.PropertyName == "Sources" && e.ErrorMessage == "Selected sources are not installed in Suwayomi: Unknown Source");
        }

        [Test]
        public void should_fail_test_without_installed_sources()
        {
            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetSources(_pluginSettings))
                  .Returns(new List<SuwayomiSource> { new SuwayomiSource("0", "Local source", "Local source", "localsourcelang", SuwayomiContentWarning.Safe) });

            var result = Subject.Test();

            result.IsValid.Should().BeFalse();
            result.Errors.Should().ContainSingle(e => e.ErrorMessage == "Suwayomi has no sources installed, install extensions in the Suwayomi plugin settings");
        }

        [Test]
        public void should_pass_test_with_installed_sources()
        {
            Subject.Test().IsValid.Should().BeTrue();
        }
    }
}
