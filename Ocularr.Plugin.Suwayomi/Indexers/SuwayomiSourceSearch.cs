using System;
using System.Collections.Generic;
using System.Linq;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using Ocularr.Plugin.Suwayomi.Api;

namespace Ocularr.Plugin.Suwayomi.Indexers
{
    public class SuwayomiSourceSearch
    {
        private const int MaxPages = 20;
        private readonly ISuwayomiProxy _proxy;
        private readonly ISuwayomiPageMeasurer _measurer;
        private readonly SuwayomiPluginSettings _settings;
        private readonly List<string> _titles;
        private readonly HashSet<string> _cleanTitles;
        private readonly Func<List<SuwayomiChapter>, IEnumerable<SuwayomiChapter>> _filter;

        public SuwayomiSourceSearch(ISuwayomiProxy proxy, ISuwayomiPageMeasurer measurer, SuwayomiPluginSettings settings, List<string> titles, Func<List<SuwayomiChapter>, IEnumerable<SuwayomiChapter>> filter)
        {
            _proxy = proxy;
            _measurer = measurer;
            _settings = settings;
            _titles = titles.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            _cleanTitles = _titles.Select(title => title.CleanSeriesTitle()).ToHashSet();
            _filter = filter;
        }

        public SuwayomiException Search(SuwayomiSource source, List<ReleaseInfo> releases)
        {
            var matched = new HashSet<int>();
            SuwayomiException lastError = null;

            foreach (var title in _titles)
            {
                var seen = new HashSet<int>();

                for (var page = 1; page <= MaxPages; page++)
                {
                    SuwayomiSearchPage result;

                    try
                    {
                        result = _proxy.SearchManga(source.Id, title, page, _settings);
                    }
                    catch (SuwayomiException ex)
                    {
                        if (ex.RetryAfter.HasValue)
                        {
                            return ex;
                        }

                        lastError = ex;
                        break;
                    }

                    var previousCount = seen.Count;

                    foreach (var manga in result.Mangas)
                    {
                        if (!seen.Add(manga.Id) || matched.Contains(manga.Id))
                        {
                            continue;
                        }

                        var match = GetMatchingTitle(manga.Title);

                        if (match == null)
                        {
                            continue;
                        }

                        try
                        {
                            AddChapters(manga with { Title = match }, source, releases);
                            matched.Add(manga.Id);
                        }
                        catch (SuwayomiException ex)
                        {
                            if (ex.RetryAfter.HasValue)
                            {
                                return ex;
                            }

                            lastError = ex;
                        }
                    }

                    if (!result.HasNextPage || previousCount == seen.Count)
                    {
                        break;
                    }
                }
            }

            return lastError;
        }

        private void AddChapters(SuwayomiManga manga, SuwayomiSource source, List<ReleaseInfo> releases)
        {
            var chapters = _proxy.GetChapters(manga.Id, _settings).Where(chapter => chapter.ChapterNumber >= 0).ToList();

            SuwayomiException limited = null;

            foreach (var chapter in _filter(chapters))
            {
                SuwayomiPageMeasurement measurement = null;

                if (limited == null)
                {
                    try
                    {
                        measurement = _measurer?.Measure(chapter.Id, _settings);
                    }
                    catch (SuwayomiException ex) when (ex.RetryAfter.HasValue)
                    {
                        limited = ex;
                    }
                }

                releases.Add(SuwayomiReleaseBuilder.Build(manga, chapter, source, _settings.BaseUrl, measurement));
            }

            if (limited != null)
            {
                throw limited;
            }
        }

        private string GetMatchingTitle(string title)
        {
            return title.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                        .Prepend(title)
                        .FirstOrDefault(candidate => _cleanTitles.Contains(candidate.CleanSeriesTitle()));
        }
    }
}
