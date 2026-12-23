using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using ICSharpCode.SharpZipLib;
using ICSharpCode.SharpZipLib.Zip;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Organizer;
using Ocularr.Plugin.Suwayomi.Api;

namespace Ocularr.Plugin.Suwayomi.Download
{
    public interface ISuwayomiChapterFetcher
    {
        string Fetch(int chapterId, string title, string folder, SuwayomiPluginSettings settings);
    }

    public class SuwayomiChapterFetcher : ISuwayomiChapterFetcher
    {
        private const string PartialExtension = ".partial";
        private const int MaxNameBytes = 200;

        private static readonly Regex ChapterRegex = new(@" - c\d+(?:\.\d+)? \(WebRip", RegexOptions.Compiled);

        private readonly ISuwayomiProxy _proxy;
        private readonly IDiskProvider _diskProvider;
        private readonly Logger _logger;

        public SuwayomiChapterFetcher(ISuwayomiProxy proxy, IDiskProvider diskProvider, Logger logger)
        {
            _proxy = proxy;
            _diskProvider = diskProvider;
            _logger = logger;
        }

        public string Fetch(int chapterId, string title, string folder, SuwayomiPluginSettings settings)
        {
            var path = Path.Combine(folder, GetFileName(title) + ".cbz");

            if (_diskProvider.FileExists(path) && IsValidArchive(path))
            {
                return path;
            }

            var partialPath = path + PartialExtension;

            _diskProvider.EnsureFolder(folder);

            try
            {
                using (var stream = _diskProvider.OpenWriteStream(partialPath))
                {
                    _proxy.DownloadChapterArchive(chapterId, stream, settings);
                }

                if (!IsValidArchive(partialPath))
                {
                    throw new SuwayomiException("Suwayomi returned an invalid or empty chapter archive");
                }

                _diskProvider.MoveFile(partialPath, path, true);
            }
            catch (Exception)
            {
                _diskProvider.DeleteFile(partialPath);
                throw;
            }

            _logger.Debug("Fetched Suwayomi chapter {0} to {1}", chapterId, path);

            return path;
        }

        private bool IsValidArchive(string path)
        {
            try
            {
                using var stream = _diskProvider.OpenReadStream(path);
                using var archive = new ZipFile(stream);

                return archive.Cast<ZipEntry>().Any(entry => entry.IsFile && entry.Size > 0 && ComicArchiveEntries.IsImageEntry(entry.Name)) && archive.TestArchive(true);
            }
            catch (Exception ex) when (ex is SharpZipBaseException or InvalidDataException or EndOfStreamException)
            {
                return false;
            }
        }

        private static string GetFileName(string title)
        {
            var name = FileNameBuilder.CleanFileName(title);

            if (Encoding.UTF8.GetByteCount(name) <= MaxNameBytes)
            {
                return name;
            }

            var chapter = ChapterRegex.Match(name);
            var separator = chapter.Success ? chapter.Index : name.Length;
            var suffix = separator > 0 ? name.Substring(separator) : string.Empty;

            if (Encoding.UTF8.GetByteCount(suffix) >= MaxNameBytes)
            {
                return Truncate(name, MaxNameBytes);
            }

            return Truncate(name.Substring(0, separator), MaxNameBytes - Encoding.UTF8.GetByteCount(suffix)).TrimEnd() + suffix;
        }

        private static string Truncate(string value, int maxBytes)
        {
            var result = new StringBuilder();
            var elements = StringInfo.GetTextElementEnumerator(value);

            while (elements.MoveNext())
            {
                var element = elements.GetTextElement();

                if (Encoding.UTF8.GetByteCount(result.ToString() + element) > maxBytes)
                {
                    break;
                }

                result.Append(element);
            }

            return result.ToString();
        }
    }
}
