using System;
using System.Collections.Generic;
using FluentValidation;
using NzbDrone.Core.Annotations;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Validation;

namespace Ocularr.Plugin.Suwayomi.Indexers
{
    public class SuwayomiIndexerSettingsValidator : AbstractValidator<SuwayomiIndexerSettings>
    {
    }

    public class SuwayomiIndexerSettings : IIndexerSettings
    {
        private static readonly SuwayomiIndexerSettingsValidator Validator = new();

        public SuwayomiIndexerSettings()
        {
            Languages = Array.Empty<string>();
            Sources = Array.Empty<string>();
            MultiLanguages = Array.Empty<int>();
            FailDownloads = Array.Empty<int>();
        }

        public string BaseUrl { get; set; }

        [FieldDefinition(0, Label = "Languages", Type = FieldType.Select, SelectOptionsProviderAction = "getLanguages", HelpText = "Only search Suwayomi sources in these languages, all languages when empty")]
        public IEnumerable<string> Languages { get; set; }

        [FieldDefinition(1, Label = "Sources", Type = FieldType.Select, SelectOptionsProviderAction = "getSources", HelpText = "Only search these Suwayomi sources, all sources when empty")]
        public IEnumerable<string> Sources { get; set; }

        public IEnumerable<int> MultiLanguages { get; set; }

        [FieldDefinition(3, Label = "Measure Page Size", Type = FieldType.Checkbox, Advanced = true, HelpText = "Samples a page to estimate chapter quality and size. Tries up to two alternatives if unreadable and caches measurements for six hours.")]
        public bool MeasurePageSize { get; set; }

        [FieldDefinition(2, Type = FieldType.Select, SelectOptions = typeof(FailDownloads), Label = "IndexerSettingsFailDownloads", HelpText = "IndexerSettingsFailDownloadsHelpText")]
        public IEnumerable<int> FailDownloads { get; set; }

        public NzbDroneValidationResult Validate()
        {
            return new NzbDroneValidationResult(Validator.Validate(this));
        }
    }
}
