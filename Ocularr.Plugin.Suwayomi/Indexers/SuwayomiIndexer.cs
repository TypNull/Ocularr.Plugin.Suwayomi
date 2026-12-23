using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using FluentValidation.Results;
using NLog;
using NzbDrone.Common.Cache;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;
using NzbDrone.Core.Annotations;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Localization;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Plugins;
using Ocularr.Plugin.Suwayomi.Api;

namespace Ocularr.Plugin.Suwayomi.Indexers
{
    public class SuwayomiIndexer : IndexerBase<SuwayomiIndexerSettings>
    {
        private const string LocalSourceId = "0";
        private const string ChapterFormat = "0.##########";

        private readonly ICached<SuwayomiSourceHealth> _health;
        private readonly ISuwayomiProxy _proxy;
        private readonly IPluginService _pluginService;
        private readonly ISuwayomiPageMeasurer _pageMeasurer;

        public SuwayomiIndexer(ISuwayomiProxy proxy,
                               ICacheManager cacheManager,
                               IPluginService pluginService,
                               ISuwayomiPageMeasurer pageMeasurer,
                               IIndexerStatusService indexerStatusService,
                               IConfigService configService,
                               IParsingService parsingService,
                               Logger logger,
                               ILocalizationService localizationService)
            : base(indexerStatusService, configService, parsingService, logger, localizationService)
        {
            _health = cacheManager.GetCache<SuwayomiSourceHealth>(GetType(), "sourceHealth");
            _proxy = proxy;
            _pluginService = pluginService;
            _pageMeasurer = pageMeasurer;
        }

        public override string Name => "Suwayomi";
        public override DownloadProtocol Protocol => SuwayomiDownloadProtocol.Suwayomi;
        public override bool SupportsRss => false;
        public override bool SupportsSearch => true;

        public override Task<IList<ReleaseInfo>> FetchRecent()
        {
            return Task.FromResult<IList<ReleaseInfo>>(new List<ReleaseInfo>());
        }

        public override Task<IList<ReleaseInfo>> Fetch(VolumeSearchCriteria searchCriteria)
        {
            return Search(searchCriteria, chapters => chapters);
        }

        public override Task<IList<ReleaseInfo>> Fetch(SingleChapterSearchCriteria searchCriteria)
        {
            return Search(searchCriteria, chapters => chapters.Where(c => IsChapterOrPart(c.ChapterNumber, searchCriteria.ChapterNumber)));
        }

        public override Task<IList<ReleaseInfo>> Fetch(ChronologicalChapterSearchCriteria searchCriteria)
        {
            return Task.FromResult<IList<ReleaseInfo>>(new List<ReleaseInfo>());
        }

        public override Task<IList<ReleaseInfo>> Fetch(ChronologicalVolumeSearchCriteria searchCriteria)
        {
            return Task.FromResult<IList<ReleaseInfo>>(new List<ReleaseInfo>());
        }

        public override Task<IList<ReleaseInfo>> Fetch(SequentialChapterSearchCriteria searchCriteria)
        {
            return Search(searchCriteria, chapters => searchCriteria.IsVolumeSearch ? chapters : chapters.Where(c => IsChapterOrPart(c.ChapterNumber, searchCriteria.ChapterNumber)));
        }

        public override Task<IList<ReleaseInfo>> Fetch(SequentialVolumeSearchCriteria searchCriteria)
        {
            return Search(searchCriteria, chapters => chapters);
        }

        public override Task<IList<ReleaseInfo>> Fetch(SpecialChapterSearchCriteria searchCriteria)
        {
            return Search(searchCriteria, chapters => chapters);
        }

        public override HttpRequest GetDownloadRequest(string link)
        {
            return new HttpRequest(link);
        }

        public override object RequestAction(string action, IDictionary<string, string> query)
        {
            if (action != "getSources" && action != "getLanguages" && action != "getSourceHealth")
            {
                return new { };
            }

            try
            {
                var settings = _pluginService.GetSettings<SuwayomiPluginSettings>();
                var installed = GetInstalledSources(settings);

                if (action == "getSourceHealth")
                {
                    return GetSearchSources(installed).Select(source => new { source.Id, source.DisplayName, Status = GetHealth(source, settings).Read(DateTime.UtcNow) }).ToList();
                }

                return new { options = action == "getSources" ? GetSourceOptions(installed) : GetLanguageOptions(installed) };
            }
            catch (SuwayomiException ex)
            {
                _logger.Warn("Unable to list Suwayomi sources. {0}", ex.Message);

                return new { options = new List<FieldSelectStringOption>() };
            }
        }

        protected override Task Test(List<ValidationFailure> failures)
        {
            try
            {
                var installed = GetInstalledSources(_pluginService.GetSettings<SuwayomiPluginSettings>());
                var missing = (Settings.Sources ?? Array.Empty<string>()).Where(name => installed.All(s => !s.Name.Equals(name, StringComparison.OrdinalIgnoreCase))).ToList();

                if (installed.Empty())
                {
                    failures.Add(new ValidationFailure(string.Empty, "Suwayomi has no sources installed, install extensions in the Suwayomi plugin settings"));
                }
                else if (missing.Any())
                {
                    failures.Add(new ValidationFailure(nameof(Settings.Sources), $"Selected sources are not installed in Suwayomi: {string.Join(", ", missing)}"));
                }
                else if (GetSearchSources(installed).Empty())
                {
                    failures.Add(new ValidationFailure(nameof(Settings.Languages), "No installed Suwayomi source matches the selected languages and sources"));
                }
            }
            catch (SuwayomiException ex)
            {
                _logger.Warn("Unable to connect to Suwayomi. {0}", ex.Message);
                failures.Add(new ValidationFailure(string.Empty, ex.Message));
            }

            return Task.CompletedTask;
        }

        private static List<FieldSelectStringOption> GetSourceOptions(List<SuwayomiSource> sources)
        {
            return sources.Select(s => s.Name)
                          .Distinct(StringComparer.OrdinalIgnoreCase)
                          .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                          .Select((name, i) => new FieldSelectStringOption { Value = name, Name = name, Order = i })
                          .ToList();
        }

        private static List<FieldSelectStringOption> GetLanguageOptions(List<SuwayomiSource> sources)
        {
            return sources.Select(s => s.Lang)
                          .Distinct(StringComparer.OrdinalIgnoreCase)
                          .Select(lang => (Code: lang, Name: IsoLanguages.Find(lang).Language.Name))
                          .OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase)
                          .Select((l, i) => new FieldSelectStringOption { Value = l.Code, Name = l.Name, Hint = $"({l.Code})", Order = i })
                          .ToList();
        }

        private Task<IList<ReleaseInfo>> Search(SearchCriteriaBase criteria, Func<List<SuwayomiChapter>, IEnumerable<SuwayomiChapter>> filter)
        {
            var settings = _pluginService.GetSettings<SuwayomiPluginSettings>();
            var titles = criteria.SceneTitles.Any() ? criteria.SceneTitles : new List<string> { criteria.Series.Title };
            var search = new SuwayomiSourceSearch(_proxy, Settings.MeasurePageSize ? _pageMeasurer : null, settings, titles, filter);
            var releases = new List<ReleaseInfo>();

            try
            {
                var sources = GetSearchSources(GetInstalledSources(settings));
                var healthy = 0;

                foreach (var source in sources)
                {
                    var health = GetHealth(source, settings);

                    if (health.Read(DateTime.UtcNow).CooldownUntil.HasValue)
                    {
                        continue;
                    }

                    var timer = Stopwatch.StartNew();
                    var error = search.Search(source, releases);
                    health.Record(DateTime.UtcNow, timer.Elapsed, error);

                    if (error == null)
                    {
                        healthy++;
                    }
                    else
                    {
                        _logger.Warn("Unable to search Suwayomi source {0} for {1}. {2}", source.DisplayName, criteria, error.Message);
                    }
                }

                if (healthy * 2 >= sources.Count)
                {
                    _indexerStatusService.RecordSuccess(Definition.Id);
                }
                else if (healthy == 0 && releases.Count == 0)
                {
                    _indexerStatusService.RecordFailure(Definition.Id);
                }
                else
                {
                    _logger.Warn("Only {0} of {1} Suwayomi sources are healthy", healthy, sources.Count);
                }
            }
            catch (SuwayomiException ex)
            {
                _indexerStatusService.RecordFailure(Definition.Id);
                _logger.Warn("Unable to search {0} for {1}. {2}", Name, criteria, ex.Message);
            }

            return Task.FromResult(CleanupReleases(releases));
        }

        private SuwayomiSourceHealth GetHealth(SuwayomiSource source, SuwayomiPluginSettings settings)
        {
            return _health.Get($"{settings.BaseUrl}:{settings.Username}:{source.Id}", () => new SuwayomiSourceHealth());
        }

        private static bool IsChapterOrPart(decimal chapter, decimal requested)
        {
            if (requested == decimal.Truncate(requested))
            {
                return decimal.Truncate(chapter) == requested;
            }

            return chapter.ToString(ChapterFormat, CultureInfo.InvariantCulture).StartsWith(requested.ToString(ChapterFormat, CultureInfo.InvariantCulture), StringComparison.Ordinal);
        }

        private List<SuwayomiSource> GetInstalledSources(SuwayomiPluginSettings settings)
        {
            return _proxy.GetSources(settings).Where(s => s.Id != LocalSourceId && IsoLanguages.Find(s.Lang) != null).ToList();
        }

        private List<SuwayomiSource> GetSearchSources(List<SuwayomiSource> installed)
        {
            var languages = (Settings.Languages ?? Array.Empty<string>()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var sources = (Settings.Sources ?? Array.Empty<string>()).ToHashSet(StringComparer.OrdinalIgnoreCase);

            return installed.Where(s => (languages.Empty() || languages.Contains(s.Lang)) && (sources.Empty() || sources.Contains(s.Name)))
                            .ToList();
        }
    }
}
