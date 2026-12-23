using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using NLog;
using NzbDrone.Common.Http;
using NzbDrone.Common.Serializer;

namespace Ocularr.Plugin.Suwayomi.Api
{
    public interface ISuwayomiProxy
    {
        SuwayomiAbout GetAbout(SuwayomiPluginSettings settings);
        List<SuwayomiSource> GetSources(SuwayomiPluginSettings settings);
        SuwayomiSearchPage SearchManga(string sourceId, string query, int page, SuwayomiPluginSettings settings);
        List<SuwayomiChapter> GetChapters(int mangaId, SuwayomiPluginSettings settings);
        SuwayomiChapter GetChapter(int chapterId, SuwayomiPluginSettings settings);
        void EnqueueChapterDownload(int chapterId, SuwayomiPluginSettings settings);
        void DequeueChapterDownload(int chapterId, SuwayomiPluginSettings settings);
        SuwayomiDownloadStatus GetDownloadStatus(SuwayomiPluginSettings settings);
        void DeleteDownloadedChapter(int chapterId, SuwayomiPluginSettings settings);
        void DownloadChapterArchive(int chapterId, Stream target, SuwayomiPluginSettings settings);
        List<string> GetChapterPages(int chapterId, SuwayomiPluginSettings settings);
        byte[] GetPage(string path, SuwayomiPluginSettings settings);
        List<SuwayomiExtensionStore> GetExtensionStores(SuwayomiPluginSettings settings);
        SuwayomiExtensionStore AddExtensionStore(string indexUrl, SuwayomiPluginSettings settings);
        List<SuwayomiExtension> GetExtensions(SuwayomiPluginSettings settings);
        List<SuwayomiExtension> FetchExtensions(SuwayomiPluginSettings settings);
        SuwayomiExtension InstallExtension(string pkgName, SuwayomiPluginSettings settings);
        SuwayomiExtension UninstallExtension(string pkgName, SuwayomiPluginSettings settings);
    }

    public class SuwayomiProxy : ISuwayomiProxy
    {
        private const string NoChaptersFound = "No chapters found";

        private static readonly JsonSerializerOptions SerializerOptions = STJson.GetSerializerSettings();

        private readonly IHttpClient _httpClient;
        private readonly ISuwayomiAuthenticator _authenticator;
        private readonly Logger _logger;

        public SuwayomiProxy(IHttpClient httpClient, ISuwayomiAuthenticator authenticator, Logger logger)
        {
            _httpClient = httpClient;
            _authenticator = authenticator;
            _logger = logger;
        }

        public SuwayomiAbout GetAbout(SuwayomiPluginSettings settings)
        {
            return Execute<SuwayomiAbout>(SuwayomiQueries.About, null, "aboutServer", settings);
        }

        public List<SuwayomiSource> GetSources(SuwayomiPluginSettings settings)
        {
            return Execute<List<SuwayomiSource>>(SuwayomiQueries.Sources, null, "sources.nodes", settings);
        }

        public SuwayomiSearchPage SearchManga(string sourceId, string query, int page, SuwayomiPluginSettings settings)
        {
            var variables = new { source = sourceId, query, page };

            var result = Execute<SuwayomiSearchPage>(SuwayomiQueries.SearchManga, variables, "fetchSourceManga", settings);

            return result.Mangas == null ? throw new SuwayomiException("Suwayomi returned an invalid response") : result;
        }

        public List<SuwayomiChapter> GetChapters(int mangaId, SuwayomiPluginSettings settings)
        {
            try
            {
                return Execute<List<SuwayomiChapter>>(SuwayomiQueries.Chapters, new { id = mangaId }, "fetchMangaAndChapters.chapters", settings);
            }
            catch (SuwayomiException ex) when (ex.Message.EndsWith(NoChaptersFound, StringComparison.Ordinal))
            {
                return new List<SuwayomiChapter>();
            }
        }

        public SuwayomiChapter GetChapter(int chapterId, SuwayomiPluginSettings settings)
        {
            return Execute<SuwayomiChapter>(SuwayomiQueries.Chapter, new { id = chapterId }, "chapter", settings);
        }

        public void EnqueueChapterDownload(int chapterId, SuwayomiPluginSettings settings)
        {
            Execute<object>(SuwayomiQueries.EnqueueChapterDownload, new { id = chapterId }, "enqueueChapterDownload", settings);
        }

        public void DequeueChapterDownload(int chapterId, SuwayomiPluginSettings settings)
        {
            Execute<object>(SuwayomiQueries.DequeueChapterDownload, new { id = chapterId }, "dequeueChapterDownload", settings);
        }

        public SuwayomiDownloadStatus GetDownloadStatus(SuwayomiPluginSettings settings)
        {
            return Execute<SuwayomiDownloadStatus>(SuwayomiQueries.DownloadStatus, null, "downloadStatus", settings);
        }

        public void DeleteDownloadedChapter(int chapterId, SuwayomiPluginSettings settings)
        {
            Execute<object>(SuwayomiQueries.DeleteDownloadedChapter, new { id = chapterId }, "deleteDownloadedChapter", settings);
        }

        public void DownloadChapterArchive(int chapterId, Stream target, SuwayomiPluginSettings settings)
        {
            var requestBuilder = SuwayomiRequestBuilder.Rest(settings, $"api/v1/chapter/{chapterId}/download");

            Send(requestBuilder, settings, builder =>
            {
                var request = builder.Build();

                if (target.CanSeek)
                {
                    target.SetLength(0);
                }

                request.ResponseStream = target;

                return request;
            });
        }

        public List<string> GetChapterPages(int chapterId, SuwayomiPluginSettings settings)
        {
            return Execute<List<string>>(SuwayomiQueries.FetchChapterPages, new { chapterId }, "fetchChapterPages.pages", settings);
        }

        public byte[] GetPage(string path, SuwayomiPluginSettings settings)
        {
            var requestBuilder = SuwayomiRequestBuilder.Rest(settings, path.TrimStart('/'))
                                                       .AddQueryParam("updateProgress", "false");

            return Send(requestBuilder, settings, builder => builder.Build()).ResponseData;
        }

        public List<SuwayomiExtensionStore> GetExtensionStores(SuwayomiPluginSettings settings)
        {
            return Execute<List<SuwayomiExtensionStore>>(SuwayomiQueries.ExtensionStores, null, "extensionStores.nodes", settings);
        }

        public SuwayomiExtensionStore AddExtensionStore(string indexUrl, SuwayomiPluginSettings settings)
        {
            return Execute<SuwayomiExtensionStore>(SuwayomiQueries.AddExtensionStore, new { indexUrl }, "addExtensionStore.extensionStore", settings);
        }

        public List<SuwayomiExtension> GetExtensions(SuwayomiPluginSettings settings)
        {
            return Execute<List<SuwayomiExtension>>(SuwayomiQueries.Extensions, null, "extensions.nodes", settings);
        }

        public List<SuwayomiExtension> FetchExtensions(SuwayomiPluginSettings settings)
        {
            return Execute<List<SuwayomiExtension>>(SuwayomiQueries.FetchExtensions, null, "fetchExtensions.extensions", settings);
        }

        public SuwayomiExtension InstallExtension(string pkgName, SuwayomiPluginSettings settings)
        {
            return Execute<SuwayomiExtension>(SuwayomiQueries.InstallExtension, new { id = pkgName }, "updateExtension.extension", settings);
        }

        public SuwayomiExtension UninstallExtension(string pkgName, SuwayomiPluginSettings settings)
        {
            return Execute<SuwayomiExtension>(SuwayomiQueries.UninstallExtension, new { id = pkgName }, "updateExtension.extension", settings);
        }

        private T Execute<T>(string query, object variables, string path, SuwayomiPluginSettings settings)
        {
            var requestBuilder = SuwayomiRequestBuilder.GraphQL(settings);
            var response = Send(requestBuilder, settings, builder => SuwayomiRequestBuilder.Build(builder, query, variables));

            var result = Parse(() => JsonSerializer.Deserialize<GraphQLResponse>(response.Content, SerializerOptions));

            if (result == null)
            {
                throw new SuwayomiException("Suwayomi returned an empty response");
            }

            if (result.Errors != null && result.Errors.Any())
            {
                throw SuwayomiException.GraphError(result.Errors.First().Message);
            }

            var element = Select(result.Data, path);

            if (element == null)
            {
                throw new SuwayomiException("Suwayomi returned an invalid response");
            }

            return Parse(() => element.Value.Deserialize<T>(SerializerOptions));
        }

        private static JsonElement? Select(JsonElement? data, string path)
        {
            if (data is not { ValueKind: JsonValueKind.Object } element)
            {
                return null;
            }

            foreach (var name in path.Split('.'))
            {
                if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out element))
                {
                    return null;
                }
            }

            return element.ValueKind == JsonValueKind.Null ? null : element;
        }

        private static T Parse<T>(Func<T> parse)
        {
            try
            {
                return parse();
            }
            catch (JsonException ex)
            {
                throw new SuwayomiException("Suwayomi returned an invalid response", ex);
            }
        }

        private HttpResponse Send(HttpRequestBuilder requestBuilder, SuwayomiPluginSettings settings, Func<HttpRequestBuilder, HttpRequest> buildRequest)
        {
            var response = Send(requestBuilder, settings, buildRequest, false);

            if (IsUnauthorized(response) && _authenticator.Renew(settings))
            {
                response = Send(requestBuilder, settings, buildRequest, true);
            }

            if (IsUnauthorized(response))
            {
                throw new SuwayomiException("Unable to authenticate with Suwayomi, check the username and password");
            }

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var delay = new TooManyRequestsException(response.Request, response).RetryAfter;
                throw new SuwayomiException("Suwayomi returned HTTP 429") { RetryAfter = delay > TimeSpan.Zero ? delay : TimeSpan.FromMinutes(1) };
            }

            if (response.HasHttpError)
            {
                throw new SuwayomiException("Suwayomi returned HTTP {0}", (int)response.StatusCode);
            }

            return response;
        }

        private HttpResponse Send(HttpRequestBuilder requestBuilder, SuwayomiPluginSettings settings, Func<HttpRequestBuilder, HttpRequest> buildRequest, bool retry)
        {
            _authenticator.Authenticate(requestBuilder, settings);

            var request = buildRequest(requestBuilder);

            _logger.Debug("Url: {0}{1}", request.Url, retry ? " (retry)" : string.Empty);

            try
            {
                return _httpClient.Execute(request);
            }
            catch (Exception ex) when (ex is HttpRequestException or WebException or TimeoutException or OperationCanceledException)
            {
                throw new SuwayomiException("Unable to connect to Suwayomi, {0}", ex, ex.Message);
            }
        }

        private static bool IsUnauthorized(HttpResponse response)
        {
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                return true;
            }

            if (response.Request.ResponseStream != null)
            {
                return false;
            }

            try
            {
                var result = JsonSerializer.Deserialize<GraphQLResponse>(response.Content, SerializerOptions);

                return result?.Errors != null && result.Errors.Any(e => e.Message != null && e.Message.Contains("Unauthorized"));
            }
            catch (JsonException)
            {
                return false;
            }
        }
    }
}
