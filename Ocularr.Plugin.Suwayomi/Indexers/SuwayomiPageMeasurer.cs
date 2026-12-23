using System;
using System.Linq;
using NLog;
using NzbDrone.Common.Cache;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.MediaFiles;
using Ocularr.Plugin.Suwayomi.Api;

namespace Ocularr.Plugin.Suwayomi.Indexers
{
    public interface ISuwayomiPageMeasurer
    {
        SuwayomiPageMeasurement Measure(int chapterId, SuwayomiPluginSettings settings);
    }

    public class SuwayomiPageMeasurer : ISuwayomiPageMeasurer
    {
        private readonly ISuwayomiProxy _proxy;
        private readonly ICached<SuwayomiPageMeasurement> _measurements;
        private readonly Logger _logger;

        public SuwayomiPageMeasurer(ISuwayomiProxy proxy, ICacheManager cacheManager, Logger logger)
        {
            _proxy = proxy;
            _measurements = cacheManager.GetCache<SuwayomiPageMeasurement>(GetType(), "measurements");
            _logger = logger;
        }

        public SuwayomiPageMeasurement Measure(int chapterId, SuwayomiPluginSettings settings)
        {
            var key = $"{settings.BaseUrl}:{settings.Username}:{chapterId}";
            var measurement = _measurements.Find(key);

            if (measurement != null)
            {
                return measurement;
            }

            try
            {
                var pages = _proxy.GetChapterPages(chapterId, settings);

                if (pages.Empty())
                {
                    return null;
                }

                var candidates = new[] { pages[Math.Min(1, pages.Count - 1)], pages[pages.Count / 2], pages[0] };

                foreach (var candidate in candidates.Distinct())
                {
                    var page = _proxy.GetPage(candidate, settings);

                    if (ComicImageHeader.TryReadSize(page, out var width, out var height, out _))
                    {
                        measurement = new SuwayomiPageMeasurement(width, height, page.LongLength * pages.Count);
                        _measurements.Set(key, measurement, TimeSpan.FromHours(6));
                        return measurement;
                    }
                }

                return null;
            }
            catch (SuwayomiException ex) when (!ex.RetryAfter.HasValue)
            {
                _logger.Warn("Unable to measure a page of Suwayomi chapter {0}. {1}", chapterId, ex.Message);

                return null;
            }
        }
    }
}
