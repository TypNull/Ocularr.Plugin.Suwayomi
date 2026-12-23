using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ocularr.Plugin.Suwayomi.Api
{
    public record GraphQLRequest(
        [property: JsonPropertyName("query")] string Query,
        [property: JsonPropertyName("variables")] object Variables);

    public record GraphQLResponse(
        [property: JsonPropertyName("data")] JsonElement? Data,
        [property: JsonPropertyName("errors")] List<GraphQLError> Errors);

    public record GraphQLError(
        [property: JsonPropertyName("message")] string Message);

    public record SuwayomiAbout(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("version")] string Version);

    public record SuwayomiSource(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("displayName")] string DisplayName,
        [property: JsonPropertyName("lang")] string Lang,
        [property: JsonPropertyName("contentWarning")] SuwayomiContentWarning ContentWarning);

    public record SuwayomiSearchPage(
        [property: JsonPropertyName("mangas")] List<SuwayomiManga> Mangas,
        [property: JsonPropertyName("hasNextPage")] bool HasNextPage = false);

    public record SuwayomiManga(
        [property: JsonPropertyName("id")] int Id,
        [property: JsonPropertyName("sourceId")] string SourceId,
        [property: JsonPropertyName("title")] string Title,
        [property: JsonPropertyName("realUrl")] string RealUrl);

    public record SuwayomiChapter(
        [property: JsonPropertyName("id")] int Id,
        [property: JsonPropertyName("mangaId")] int MangaId = 0,
        [property: JsonPropertyName("name")] string Name = null,
        [property: JsonPropertyName("chapterNumber")] decimal ChapterNumber = 0,
        [property: JsonPropertyName("scanlator")] string Scanlator = null,
        [property: JsonPropertyName("uploadDate"), JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] long UploadDate = 0,
        [property: JsonPropertyName("pageCount")] int PageCount = 0,
        [property: JsonPropertyName("isDownloaded")] bool IsDownloaded = false,
        [property: JsonPropertyName("realUrl")] string RealUrl = null);

    public record SuwayomiDownloadStatus(
        [property: JsonPropertyName("state")] SuwayomiDownloaderState State,
        [property: JsonPropertyName("queue")] List<SuwayomiDownloadQueueItem> Queue);

    public record SuwayomiDownloadQueueItem(
        [property: JsonPropertyName("state")] SuwayomiDownloadState State,
        [property: JsonPropertyName("progress")] decimal Progress,
        [property: JsonPropertyName("tries")] int Tries,
        [property: JsonPropertyName("chapter")] SuwayomiChapter Chapter);

    public record SuwayomiLoginPayload(
        [property: JsonPropertyName("accessToken")] string AccessToken,
        [property: JsonPropertyName("refreshToken")] string RefreshToken);

    public record SuwayomiExtensionStore(
        [property: JsonPropertyName("indexUrl")] string IndexUrl,
        [property: JsonPropertyName("name")] string Name);

    public record SuwayomiExtension(
        [property: JsonPropertyName("pkgName")] string PkgName,
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("lang")] string Lang,
        [property: JsonPropertyName("isInstalled")] bool IsInstalled,
        [property: JsonPropertyName("contentWarning")] SuwayomiContentWarning ContentWarning);

    public enum SuwayomiContentWarning
    {
        Safe,
        Mixed,
        Nsfw
    }

    public enum SuwayomiDownloaderState
    {
        Started,
        Stopped
    }

    public enum SuwayomiDownloadState
    {
        Queued,
        Downloading,
        Finished,
        Error
    }
}
