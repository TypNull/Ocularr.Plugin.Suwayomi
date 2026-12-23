using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FluentValidation.Results;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Download;
using NzbDrone.Core.Download.Clients;
using NzbDrone.Core.Download.History;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Localization;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Plugins;
using NzbDrone.Core.RemotePathMappings;
using Ocularr.Plugin.Suwayomi.Api;
using Ocularr.Plugin.Suwayomi.Indexers;

namespace Ocularr.Plugin.Suwayomi.Download
{
    public class SuwayomiDownloadClient : DownloadClientBase<SuwayomiDownloadClientSettings>
    {
        private readonly ISuwayomiProxy _proxy;
        private readonly IPluginService _pluginService;
        private readonly ISuwayomiGrabRepository _grabRepository;
        private readonly ISuwayomiChapterFetcher _chapterFetcher;
        private readonly ISuwayomiProgressTracker _progressTracker;

        public SuwayomiDownloadClient(ISuwayomiProxy proxy,
                                      IPluginService pluginService,
                                      ISuwayomiGrabRepository grabRepository,
                                      ISuwayomiChapterFetcher chapterFetcher,
                                      ISuwayomiProgressTracker progressTracker,
                                      IConfigService configService,
                                      IDiskProvider diskProvider,
                                      IRemotePathMappingService remotePathMappingService,
                                      Logger logger,
                                      ILocalizationService localizationService)
            : base(configService, diskProvider, remotePathMappingService, logger, localizationService)
        {
            _proxy = proxy;
            _pluginService = pluginService;
            _grabRepository = grabRepository;
            _chapterFetcher = chapterFetcher;
            _progressTracker = progressTracker;
        }

        public override string Name => "Suwayomi";
        public override DownloadProtocol Protocol => SuwayomiDownloadProtocol.Suwayomi;

        public override Task<string> Download(RemoteWork remoteWork, IIndexer indexer)
        {
            var guid = remoteWork.Release.Guid ?? string.Empty;

            if (!guid.StartsWith(SuwayomiReleaseBuilder.GuidPrefix, StringComparison.Ordinal) ||
                !int.TryParse(guid.AsSpan(SuwayomiReleaseBuilder.GuidPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var chapterId))
            {
                throw new DownloadClientException("Release {0} is not a Suwayomi chapter", remoteWork.Release.Title);
            }

            try
            {
                var settings = GetPluginSettings();

                _proxy.GetChapter(chapterId, settings);
                _proxy.EnqueueChapterDownload(chapterId, settings);
            }
            catch (SuwayomiException ex)
            {
                throw new DownloadClientUnavailableException("Unable to add {0} to Suwayomi", ex, remoteWork.Release.Title);
            }

            return Task.FromResult($"{Definition.Name}_{chapterId}");
        }

        public override IEnumerable<DownloadClientItem> GetItems()
        {
            var grabs = SuwayomiGrabHistory.GetActiveGrabs(_grabRepository.GetHistory(Definition.Id))
                                           .Select(h => (History: h, ChapterId: SuwayomiGrabHistory.GetChapterId(h.DownloadId)))
                                           .Where(g => g.ChapterId.HasValue)
                                           .ToList();

            if (grabs.Empty())
            {
                _progressTracker.Retain(Definition.Id, []);

                return [];
            }

            var settings = GetPluginSettings();

            try
            {
                var status = _proxy.GetDownloadStatus(settings);
                var queue = status.Queue.Where(q => q.Chapter != null).DistinctBy(q => q.Chapter.Id).ToDictionary(q => q.Chapter.Id);

                var items = grabs.ConvertAll(g => GetItem(g.History, g.ChapterId.Value, status.State, queue, settings));

                _progressTracker.Retain(Definition.Id, items.Where(i => i.Status == DownloadItemStatus.Downloading).Select(i => i.DownloadId));

                return items;
            }
            catch (SuwayomiException ex)
            {
                throw new DownloadClientUnavailableException("Unable to read the Suwayomi download queue", ex);
            }
        }

        public override void RemoveItem(DownloadClientItem item, bool deleteData)
        {
            var chapterId = SuwayomiGrabHistory.GetChapterId(item.DownloadId);

            if (chapterId.HasValue && item.Status != DownloadItemStatus.Completed)
            {
                Dequeue(item, chapterId.Value);
            }

            if (deleteData && chapterId.HasValue && Settings.RemoveFromSuwayomi)
            {
                DeleteFromSuwayomi(item, chapterId.Value);
            }

            if (deleteData)
            {
                DeleteItemData(item);
            }

            if (chapterId.HasValue)
            {
                IgnoreGrab(item);
            }
        }

        public override DownloadClientInfo GetStatus()
        {
            return new DownloadClientInfo
            {
                IsLocalhost = true,
                OutputRootFolders = new List<OsPath> { new OsPath(Settings.DownloadFolder) }
            };
        }

        protected override void Test(List<ValidationFailure> failures)
        {
            failures.AddIfNotNull(TestFolder(Settings.DownloadFolder, nameof(Settings.DownloadFolder)));

            try
            {
                _proxy.GetAbout(GetPluginSettings());
            }
            catch (SuwayomiException ex)
            {
                _logger.Warn("Unable to connect to Suwayomi. {0}", ex.Message);
                failures.Add(new ValidationFailure(string.Empty, ex.Message));
            }
        }

        private DownloadClientItem GetItem(DownloadHistory history, int chapterId, SuwayomiDownloaderState downloaderState, Dictionary<int, SuwayomiDownloadQueueItem> queue, SuwayomiPluginSettings settings)
        {
            var item = new DownloadClientItem
            {
                DownloadClientInfo = DownloadClientItemClientInfo.FromDownloadClient(this, false),
                DownloadId = history.DownloadId,
                Title = history.SourceTitle,
                CanMoveFiles = true,
                CanBeRemoved = true
            };

            if (queue.TryGetValue(chapterId, out var queueItem) && queueItem.State != SuwayomiDownloadState.Finished)
            {
                item.Status = SuwayomiItemStatusMapper.Map(downloaderState, queueItem.State);
                SuwayomiItemStatusMapper.ApplyProgress(item, history.Release?.Size ?? 0, queueItem.Progress);

                if (item.Status == DownloadItemStatus.Downloading && item.RemainingSize > 0)
                {
                    item.RemainingTime = _progressTracker.GetRemainingTime(Definition.Id, item.DownloadId, item.RemainingSize, DateTime.UtcNow);
                }

                if (item.Status == DownloadItemStatus.Failed)
                {
                    item.Message = $"Suwayomi failed to download the chapter after {queueItem.Tries} tries";
                }

                return item;
            }

            SuwayomiChapter chapter;

            try
            {
                chapter = _proxy.GetChapter(chapterId, settings);
            }
            catch (SuwayomiException ex)
            {
                _logger.Warn("Unable to check {0} in Suwayomi. {1}", history.SourceTitle, ex.Message);
                item.Status = ex.MissingChapter ? DownloadItemStatus.Failed : DownloadItemStatus.Warning;
                item.Message = ex.MissingChapter ? "Suwayomi no longer has this chapter" : ex.Message;

                return item;
            }

            if (!chapter.IsDownloaded)
            {
                item.Status = DownloadItemStatus.Failed;
                item.Message = "Chapter left the Suwayomi download queue without being downloaded";

                return item;
            }

            try
            {
                var grabFolder = Path.Combine(Settings.DownloadFolder, history.Id.ToString(CultureInfo.InvariantCulture));

                var path = _chapterFetcher.Fetch(chapterId, history.SourceTitle, grabFolder, settings);

                item.OutputPath = new OsPath(grabFolder);
                item.TotalSize = _diskProvider.GetFileSize(path);
                item.Status = DownloadItemStatus.Completed;
            }
            catch (Exception ex) when (ex is SuwayomiException or IOException or UnauthorizedAccessException)
            {
                _logger.Warn("Unable to fetch {0} from Suwayomi. {1}", history.SourceTitle, ex.Message);
                item.Status = DownloadItemStatus.Warning;
                item.Message = ex.Message;
            }

            return item;
        }

        private void Dequeue(DownloadClientItem item, int chapterId)
        {
            try
            {
                var settings = GetPluginSettings();

                if (_proxy.GetDownloadStatus(settings).Queue.Any(q => q.Chapter?.Id == chapterId))
                {
                    _proxy.DequeueChapterDownload(chapterId, settings);
                }
            }
            catch (SuwayomiException ex)
            {
                throw new DownloadClientUnavailableException("Unable to remove {0} from the Suwayomi download queue", ex, item.Title);
            }
        }

        private void DeleteFromSuwayomi(DownloadClientItem item, int chapterId)
        {
            try
            {
                _proxy.DeleteDownloadedChapter(chapterId, GetPluginSettings());
            }
            catch (SuwayomiException ex)
            {
                throw new DownloadClientUnavailableException("Unable to delete {0} from Suwayomi", ex, item.Title);
            }
        }

        private void IgnoreGrab(DownloadClientItem item)
        {
            var grab = SuwayomiGrabHistory.GetActiveGrabs(_grabRepository.GetHistory(Definition.Id)).SingleOrDefault(h => h.DownloadId == item.DownloadId);

            if (grab == null)
            {
                return;
            }

            _grabRepository.Insert(new DownloadHistory
            {
                EventType = DownloadHistoryEventType.DownloadIgnored,
                SeriesId = grab.SeriesId,
                DownloadId = grab.DownloadId,
                SourceTitle = grab.SourceTitle,
                Date = DateTime.UtcNow,
                Protocol = grab.Protocol,
                IndexerId = grab.IndexerId,
                DownloadClientId = grab.DownloadClientId,
                Release = grab.Release
            });
        }

        private SuwayomiPluginSettings GetPluginSettings()
        {
            return _pluginService.GetSettings<SuwayomiPluginSettings>();
        }
    }
}
