using System.Collections.Generic;
using FluentValidation.Results;

namespace Ocularr.Plugin.Suwayomi.Extensions
{
    public record SuwayomiExtensionSync(List<ValidationFailure> Failures, List<string> Installed);
}
