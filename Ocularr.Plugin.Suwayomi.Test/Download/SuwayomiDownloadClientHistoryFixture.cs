using System.Collections.Generic;
using System.IO;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Download;
using NzbDrone.Core.Download.Clients;
using NzbDrone.Core.Download.History;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Plugins;
using NzbDrone.Test.Common;
using Ocularr.Plugin.Suwayomi.Api;
using Ocularr.Plugin.Suwayomi.Download;

namespace Ocularr.Plugin.Suwayomi.Test.Download
{
    [TestFixture]
    public class SuwayomiDownloadClientHistoryFixture : TestBase<SuwayomiDownloadClient>
    {
        private const string Title = "Series Title - c001 (WebRip) [EN] [Suwayomi]";
        private const string RegrabTitle = "Series Title - c001 (WebRip) [EN] [Suwayomi] (Regrab)";

        private static readonly string Folder = @"C:\Downloads\Suwayomi".AsOsAgnostic();

        private SuwayomiPluginSettings _pluginSettings;
        private List<DownloadHistory> _history;
        private List<DownloadHistory> _inserted;

        [SetUp]
        public void Setup()
        {
            _pluginSettings = new SuwayomiPluginSettings();
            _history = new List<DownloadHistory>();
            _inserted = new List<DownloadHistory>();

            Mocker.GetMock<IPluginService>()
                  .Setup(s => s.GetSettings<SuwayomiPluginSettings>())
                  .Returns(_pluginSettings);

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetDownloadStatus(_pluginSettings))
                  .Returns(new SuwayomiDownloadStatus(SuwayomiDownloaderState.Started, new List<SuwayomiDownloadQueueItem>
                  {
                      new SuwayomiDownloadQueueItem(SuwayomiDownloadState.Queued, 0, 0, new SuwayomiChapter(101))
                  }));

            Mocker.GetMock<ISuwayomiGrabRepository>()
                  .Setup(s => s.GetHistory(7))
                  .Returns(_history);

            Mocker.GetMock<ISuwayomiGrabRepository>()
                  .Setup(s => s.Insert(It.IsAny<DownloadHistory>()))
                  .Callback<DownloadHistory>(_inserted.Add);

            Subject.Definition = new DownloadClientDefinition { Id = 7, Name = "Suwayomi", Settings = new SuwayomiDownloadClientSettings { DownloadFolder = Folder } };
        }

        [Test]
        public void should_retry_chapter_lookup_after_api_failure()
        {
            GivenEvent(DownloadHistoryEventType.DownloadGrabbed, 0);
            Mocker.GetMock<ISuwayomiProxy>().Setup(s => s.GetDownloadStatus(_pluginSettings)).Returns(new SuwayomiDownloadStatus(SuwayomiDownloaderState.Started, []));
            Mocker.GetMock<ISuwayomiProxy>().SetupSequence(s => s.GetChapter(101, _pluginSettings))
                  .Throws(new SuwayomiException("HTTP 503"))
                  .Returns(new SuwayomiChapter(101, IsDownloaded: true));

            Subject.GetItems().Single().Status.Should().Be(DownloadItemStatus.Warning);
            Subject.GetItems().Single().Status.Should().Be(DownloadItemStatus.Completed);
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_keep_remote_chapter_when_removing_without_data()
        {
            ((SuwayomiDownloadClientSettings)Subject.Definition.Settings).RemoveFromSuwayomi = true;
            Subject.RemoveItem(new DownloadClientItem { DownloadId = "Suwayomi_101", Status = DownloadItemStatus.Completed }, false);

            Mocker.GetMock<ISuwayomiProxy>().Verify(s => s.DeleteDownloadedChapter(101, _pluginSettings), Times.Never());
        }

        private void GivenEvent(DownloadHistoryEventType eventType, int minutes, string title = Title)
        {
            var history = SuwayomiDownloadClientFixture.Grab("Suwayomi_101", title, eventType, minutes);
            history.SeriesId = 3;
            history.IndexerId = 5;
            history.Protocol = SuwayomiDownloadProtocol.Suwayomi;

            _history.Add(history);
        }

        [TestCase(DownloadHistoryEventType.DownloadImported)]
        [TestCase(DownloadHistoryEventType.DownloadFailed)]
        [TestCase(DownloadHistoryEventType.DownloadIgnored)]
        public void should_skip_finished_grab(DownloadHistoryEventType finished)
        {
            GivenEvent(DownloadHistoryEventType.DownloadGrabbed, 0);
            GivenEvent(finished, 1);

            Subject.GetItems().Should().BeEmpty();
        }

        [TestCase(DownloadHistoryEventType.DownloadImported)]
        [TestCase(DownloadHistoryEventType.DownloadFailed)]
        [TestCase(DownloadHistoryEventType.DownloadIgnored)]
        public void should_track_chapter_grabbed_again_after_finished_grab(DownloadHistoryEventType finished)
        {
            GivenEvent(DownloadHistoryEventType.DownloadGrabbed, 0);
            GivenEvent(finished, 1);
            GivenEvent(DownloadHistoryEventType.DownloadGrabbed, 2, RegrabTitle);

            var item = Subject.GetItems().Single();

            item.Title.Should().Be(RegrabTitle);
            item.Status.Should().Be(DownloadItemStatus.Queued);
        }

        [TestCase(SuwayomiDownloaderState.Started)]
        [TestCase(SuwayomiDownloaderState.Stopped)]
        public void should_fetch_finished_chapter_left_in_queue(SuwayomiDownloaderState downloaderState)
        {
            GivenEvent(DownloadHistoryEventType.DownloadGrabbed, 0);

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetDownloadStatus(_pluginSettings))
                  .Returns(new SuwayomiDownloadStatus(downloaderState, new List<SuwayomiDownloadQueueItem>
                  {
                      new SuwayomiDownloadQueueItem(SuwayomiDownloadState.Finished, 1, 0, new SuwayomiChapter(101))
                  }));

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetChapter(101, _pluginSettings))
                  .Returns(new SuwayomiChapter(101, IsDownloaded: true));

            Mocker.GetMock<ISuwayomiChapterFetcher>()
                  .Setup(s => s.Fetch(101, Title, It.IsAny<string>(), _pluginSettings))
                  .Returns(@"C:\Downloads\Suwayomi\101\Series Title.cbz".AsOsAgnostic());

            Subject.GetItems().Single().Status.Should().Be(DownloadItemStatus.Completed);
        }

        [Test]
        public void should_fail_stale_grab_and_keep_other_items()
        {
            GivenEvent(DownloadHistoryEventType.DownloadGrabbed, 0);
            _history.Add(SuwayomiDownloadClientFixture.Grab("Suwayomi_999", "Series Title - c002 (WebRip) [EN] [Suwayomi]"));

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetChapter(999, _pluginSettings))
                  .Throws(SuwayomiException.GraphError("chapter was null"));

            var items = Subject.GetItems().ToList();

            items.Single(i => i.DownloadId == "Suwayomi_101").Status.Should().Be(DownloadItemStatus.Queued);
            items.Single(i => i.DownloadId == "Suwayomi_999").Status.Should().Be(DownloadItemStatus.Failed);
            items.Single(i => i.DownloadId == "Suwayomi_999").Message.Should().Be("Suwayomi no longer has this chapter");
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_not_enqueue_chapter_missing_from_suwayomi()
        {
            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetChapter(999, _pluginSettings))
                  .Throws(new SuwayomiException("Suwayomi returned an error: chapter was null"));

            var remoteWork = new RemoteWork { Release = new ReleaseInfo { Guid = "Suwayomi-999", Title = Title } };

            Assert.ThrowsAsync<DownloadClientUnavailableException>(() => Subject.Download(remoteWork, null));
            Mocker.GetMock<ISuwayomiProxy>().Verify(s => s.EnqueueChapterDownload(It.IsAny<int>(), It.IsAny<SuwayomiPluginSettings>()), Times.Never());
        }

        [Test]
        public void should_stage_each_grab_in_its_own_folder()
        {
            GivenEvent(DownloadHistoryEventType.DownloadGrabbed, 0);
            GivenEvent(DownloadHistoryEventType.DownloadFailed, 1);
            _history.Add(SuwayomiDownloadClientFixture.Grab("Suwayomi_101", Title, minutes: 2, id: 9));

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetDownloadStatus(_pluginSettings))
                  .Returns(new SuwayomiDownloadStatus(SuwayomiDownloaderState.Started, new List<SuwayomiDownloadQueueItem>()));

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetChapter(101, _pluginSettings))
                  .Returns(new SuwayomiChapter(101, IsDownloaded: true));

            Mocker.GetMock<ISuwayomiChapterFetcher>()
                  .Setup(s => s.Fetch(101, Title, It.IsAny<string>(), _pluginSettings))
                  .Returns<int, string, string, SuwayomiPluginSettings>((_, title, grabFolder, _) => Path.Combine(grabFolder, title + ".cbz"));

            Subject.GetItems().Single().OutputPath.FullPath.Should().Be(Path.Combine(Folder, "9"));
        }

        [Test]
        public void should_keep_tracking_when_deleting_from_suwayomi_fails()
        {
            GivenEvent(DownloadHistoryEventType.DownloadGrabbed, 0);

            Subject.Definition.Settings = new SuwayomiDownloadClientSettings { DownloadFolder = Folder, RemoveFromSuwayomi = true };

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.DeleteDownloadedChapter(101, _pluginSettings))
                  .Throws(new SuwayomiException("Unable to connect to Suwayomi"));

            Assert.Throws<DownloadClientUnavailableException>(() => Subject.RemoveItem(Item(DownloadItemStatus.Completed), true));

            _inserted.Should().BeEmpty();
        }

        [Test]
        public void should_keep_tracking_after_file_import()
        {
            GivenEvent(DownloadHistoryEventType.DownloadGrabbed, 0);
            GivenEvent(DownloadHistoryEventType.FileImported, 1);

            Subject.GetItems().Should().ContainSingle();
        }

        private static DownloadClientItem Item(DownloadItemStatus status)
        {
            return new DownloadClientItem { DownloadId = "Suwayomi_101", Title = Title, Status = status };
        }

        [Test]
        public void should_dequeue_and_ignore_removed_active_download()
        {
            GivenEvent(DownloadHistoryEventType.DownloadGrabbed, 0);

            Subject.RemoveItem(Item(DownloadItemStatus.Queued), true);

            Mocker.GetMock<ISuwayomiProxy>().Verify(s => s.DequeueChapterDownload(101, _pluginSettings), Times.Once());
            Mocker.GetMock<ISuwayomiGrabRepository>().Verify(s => s.Insert(It.IsAny<DownloadHistory>()), Times.Once());

            var ignored = _inserted.Single();

            ignored.EventType.Should().Be(DownloadHistoryEventType.DownloadIgnored);
            ignored.DownloadId.Should().Be("Suwayomi_101");
            ignored.DownloadClientId.Should().Be(7);
            ignored.SeriesId.Should().Be(3);
            ignored.IndexerId.Should().Be(5);
            ignored.SourceTitle.Should().Be(Title);
        }

        [Test]
        public void should_not_dequeue_chapter_missing_from_suwayomi_queue()
        {
            GivenEvent(DownloadHistoryEventType.DownloadGrabbed, 0);

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetDownloadStatus(_pluginSettings))
                  .Returns(new SuwayomiDownloadStatus(SuwayomiDownloaderState.Started, new List<SuwayomiDownloadQueueItem>()));

            Subject.RemoveItem(Item(DownloadItemStatus.Warning), true);

            Mocker.GetMock<ISuwayomiProxy>().Verify(s => s.DequeueChapterDownload(It.IsAny<int>(), It.IsAny<SuwayomiPluginSettings>()), Times.Never());
            Mocker.GetMock<ISuwayomiGrabRepository>().Verify(s => s.Insert(It.IsAny<DownloadHistory>()), Times.Once());
        }

        [TestCase(DownloadItemStatus.Completed, 0)]
        [TestCase(DownloadItemStatus.Failed, 1)]
        public void should_ignore_removed_finished_download(DownloadItemStatus status, int dequeues)
        {
            GivenEvent(DownloadHistoryEventType.DownloadGrabbed, 0);

            Subject.RemoveItem(Item(status), true);

            Mocker.GetMock<ISuwayomiProxy>().Verify(s => s.DequeueChapterDownload(101, _pluginSettings), Times.Exactly(dequeues));
            _inserted.Should().ContainSingle(h => h.EventType == DownloadHistoryEventType.DownloadIgnored);
        }

        [Test]
        public void should_not_ignore_download_without_active_grab()
        {
            GivenEvent(DownloadHistoryEventType.DownloadGrabbed, 0);
            GivenEvent(DownloadHistoryEventType.DownloadImported, 1);

            Subject.RemoveItem(Item(DownloadItemStatus.Queued), true);

            Mocker.GetMock<ISuwayomiGrabRepository>().Verify(s => s.Insert(It.IsAny<DownloadHistory>()), Times.Never());
        }

        [Test]
        public void should_keep_tracking_when_dequeue_fails()
        {
            GivenEvent(DownloadHistoryEventType.DownloadGrabbed, 0);

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.DequeueChapterDownload(101, _pluginSettings))
                  .Throws(new SuwayomiException("Unable to connect to Suwayomi"));

            Assert.Throws<DownloadClientUnavailableException>(() => Subject.RemoveItem(Item(DownloadItemStatus.Downloading), true));

            Mocker.GetMock<ISuwayomiGrabRepository>().Verify(s => s.Insert(It.IsAny<DownloadHistory>()), Times.Never());
        }
    }
}
