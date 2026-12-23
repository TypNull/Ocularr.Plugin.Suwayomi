using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Cache;
using NzbDrone.Test.Common;
using Ocularr.Plugin.Suwayomi.Api;
using Ocularr.Plugin.Suwayomi.Indexers;

namespace Ocularr.Plugin.Suwayomi.Test.Indexers
{
    [TestFixture]
    public class SuwayomiPageMeasurerFixture : TestBase<SuwayomiPageMeasurer>
    {
        private SuwayomiPluginSettings _settings;

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<ICacheManager>(Mocker.Resolve<CacheManager>());
            _settings = new SuwayomiPluginSettings();
        }

        private static byte[] Png(int width, int height)
        {
            var bytes = new byte[24];

            new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52 }.CopyTo(bytes, 0);
            BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16), width);
            BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20), height);

            return bytes;
        }

        private void GivenPages(params string[] pages)
        {
            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetChapterPages(101, _settings))
                  .Returns(new List<string>(pages));
        }

        [Test]
        public void should_measure_second_page()
        {
            GivenPages("/page/0", "/page/1", "/page/2");

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetPage("/page/1", _settings))
                  .Returns(Png(1600, 2400));

            Subject.Measure(101, _settings).Should().Be(new SuwayomiPageMeasurement(1600, 2400, 24 * 3));
        }

        [Test]
        public void should_fall_back_to_middle_page_and_cache_success()
        {
            GivenPages("/0", "/1", "/2", "/3");
            var proxy = Mocker.GetMock<ISuwayomiProxy>();
            proxy.Setup(service => service.GetPage("/1", _settings)).Returns(new byte[] { 1 });
            proxy.Setup(service => service.GetPage("/2", _settings)).Returns(Png(800, 1200));

            Subject.Measure(101, _settings).Should().Be(new SuwayomiPageMeasurement(800, 1200, 96));
            Subject.Measure(101, _settings).Should().Be(new SuwayomiPageMeasurement(800, 1200, 96));
            proxy.Verify(service => service.GetChapterPages(101, _settings), Times.Once());
            proxy.Verify(service => service.GetPage("/0", _settings), Times.Never());
        }

        [Test]
        public void should_measure_only_page()
        {
            GivenPages("/page/0");

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetPage("/page/0", _settings))
                  .Returns(Png(800, 1200));

            Subject.Measure(101, _settings).Should().Be(new SuwayomiPageMeasurement(800, 1200, 24));
        }

        [Test]
        public void should_return_nothing_for_chapter_without_pages()
        {
            GivenPages();

            Subject.Measure(101, _settings).Should().BeNull();
            Mocker.GetMock<ISuwayomiProxy>().Verify(s => s.GetPage(It.IsAny<string>(), It.IsAny<SuwayomiPluginSettings>()), Times.Never());
        }

        [Test]
        public void should_return_nothing_for_unknown_image()
        {
            GivenPages("/page/0");

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetPage("/page/0", _settings))
                  .Returns(new byte[] { 1, 2, 3 });

            Subject.Measure(101, _settings).Should().BeNull();
        }

        [Test]
        public void should_return_nothing_and_warn_when_suwayomi_fails()
        {
            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetChapterPages(101, _settings))
                  .Throws(new SuwayomiException("Suwayomi returned HTTP 500"));

            Subject.Measure(101, _settings).Should().BeNull();
            ExceptionVerification.ExpectedWarns(1);
        }
    }
}
