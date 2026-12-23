using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Download;
using NzbDrone.Core.Download.History;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Plugins;
using NzbDrone.Test.Common;
using Ocularr.Plugin.Suwayomi.Api;
using Ocularr.Plugin.Suwayomi.Download;

namespace Ocularr.Plugin.Suwayomi.Test.Download
{
    [TestFixture]
    public class SuwayomiDownloadClientProgressFixture : TestBase<SuwayomiDownloadClient>
    {
        private const string Title = "Series Title - c001 (WebRip) [EN] [MangaDex]";

        private static readonly string Folder = @"C:\Downloads\Suwayomi".AsOsAgnostic();

        private SuwayomiPluginSettings _pluginSettings;
        private DownloadHistory _grab;
        private List<SuwayomiDownloadQueueItem> _queue;
        private SuwayomiDownloaderState _downloaderState;

        [SetUp]
        public void Setup()
        {
            _pluginSettings = new SuwayomiPluginSettings();
            _grab = SuwayomiDownloadClientFixture.Grab("Suwayomi_101", Title);
            _grab.Release = new ReleaseInfo { Size = 10_000_000 };
            _queue = new List<SuwayomiDownloadQueueItem>();
            _downloaderState = SuwayomiDownloaderState.Started;

            Mocker.GetMock<IPluginService>()
                  .Setup(s => s.GetSettings<SuwayomiPluginSettings>())
                  .Returns(_pluginSettings);

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetDownloadStatus(_pluginSettings))
                  .Returns(() => new SuwayomiDownloadStatus(_downloaderState, _queue));

            Mocker.GetMock<ISuwayomiGrabRepository>()
                  .Setup(s => s.GetHistory(7))
                  .Returns(() => new List<DownloadHistory> { _grab });

            Subject.Definition = new DownloadClientDefinition { Id = 7, Name = "Suwayomi", Settings = new SuwayomiDownloadClientSettings { DownloadFolder = Folder } };
        }

        [Test]
        public void should_report_progress_of_downloading_chapter()
        {
            _queue.Add(new SuwayomiDownloadQueueItem(SuwayomiDownloadState.Downloading, 0.25m, 0, new SuwayomiChapter(101)));

            Mocker.GetMock<ISuwayomiProgressTracker>()
                  .Setup(s => s.GetRemainingTime(7, "Suwayomi_101", 7_500_000, It.IsAny<DateTime>()))
                  .Returns(TimeSpan.FromSeconds(30));

            var item = Subject.GetItems().Single();

            item.TotalSize.Should().Be(10_000_000);
            item.RemainingSize.Should().Be(7_500_000);
            item.RemainingTime.Should().Be(TimeSpan.FromSeconds(30));
        }

        [Test]
        public void should_report_full_size_remaining_for_queued_chapter()
        {
            _queue.Add(new SuwayomiDownloadQueueItem(SuwayomiDownloadState.Queued, 0, 0, new SuwayomiChapter(101)));

            var item = Subject.GetItems().Single();

            item.TotalSize.Should().Be(10_000_000);
            item.RemainingSize.Should().Be(10_000_000);
        }

        [Test]
        public void should_report_real_archive_size_when_completed()
        {
            var path = Path.Combine(Folder, "1", Title + ".cbz");

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetChapter(101, _pluginSettings))
                  .Returns(new SuwayomiChapter(101, IsDownloaded: true));

            Mocker.GetMock<ISuwayomiChapterFetcher>()
                  .Setup(s => s.Fetch(101, Title, It.IsAny<string>(), _pluginSettings))
                  .Returns(path);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFileSize(path))
                  .Returns(46_000_000);

            var item = Subject.GetItems().Single();

            item.Status.Should().Be(DownloadItemStatus.Completed);
            item.TotalSize.Should().Be(46_000_000);
            item.RemainingSize.Should().Be(0);
        }

        [Test]
        public void should_leave_sizes_unknown_without_release_size()
        {
            _grab.Release = null;
            _queue.Add(new SuwayomiDownloadQueueItem(SuwayomiDownloadState.Downloading, 0.5m, 0, new SuwayomiChapter(101)));

            var item = Subject.GetItems().Single();

            item.TotalSize.Should().Be(0);
            item.RemainingSize.Should().Be(0);
            item.RemainingTime.Should().BeNull();
        }

        [TestCase(SuwayomiDownloadState.Downloading, SuwayomiDownloaderState.Started, new[] { "Suwayomi_101" })]
        [TestCase(SuwayomiDownloadState.Queued, SuwayomiDownloaderState.Started, new string[0])]
        [TestCase(SuwayomiDownloadState.Downloading, SuwayomiDownloaderState.Stopped, new string[0])]
        public void should_keep_samples_only_for_downloading_chapters(SuwayomiDownloadState state, SuwayomiDownloaderState downloaderState, string[] retained)
        {
            _downloaderState = downloaderState;
            _queue.Add(new SuwayomiDownloadQueueItem(state, 0.5m, 0, new SuwayomiChapter(101)));

            Subject.GetItems().ToList();

            Mocker.GetMock<ISuwayomiProgressTracker>()
                  .Verify(s => s.Retain(7, It.Is<IEnumerable<string>>(ids => ids.SequenceEqual(retained))), Times.Once());
        }

        [Test]
        public void should_forget_samples_when_no_grab_is_active()
        {
            Mocker.GetMock<ISuwayomiGrabRepository>()
                  .Setup(s => s.GetHistory(7))
                  .Returns(new List<DownloadHistory>());

            Subject.GetItems().Should().BeEmpty();

            Mocker.GetMock<ISuwayomiProgressTracker>()
                  .Verify(s => s.Retain(7, It.Is<IEnumerable<string>>(ids => ids.Empty())), Times.Once());
        }
    }
}
