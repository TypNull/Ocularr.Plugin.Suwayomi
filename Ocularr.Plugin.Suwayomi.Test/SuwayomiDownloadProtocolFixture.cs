using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Indexers;
using NzbDrone.Test.Common;

namespace Ocularr.Plugin.Suwayomi.Test
{
    [TestFixture]
    public class SuwayomiDownloadProtocolFixture : TestBase<SuwayomiDownloadProtocol>
    {
        [Test]
        public void should_be_suwayomi_protocol()
        {
            Subject.Protocol.Should().Be(new DownloadProtocol("Suwayomi"));
        }

        [Test]
        public void should_be_bridge_kind()
        {
            Subject.Kind.Should().Be(DownloadProtocolKind.Bridge);
        }
    }
}
