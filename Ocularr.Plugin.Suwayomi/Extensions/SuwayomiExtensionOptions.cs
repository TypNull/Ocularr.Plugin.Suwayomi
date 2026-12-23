using System.Collections.Generic;
using NzbDrone.Core.Annotations;

namespace Ocularr.Plugin.Suwayomi.Extensions
{
    public record SuwayomiExtensionOptions(List<FieldSelectStringOption> Options, List<string> Installed);
}
