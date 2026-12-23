using System;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using NLog;
using NzbDrone.Common.Cache;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;
using NzbDrone.Common.Serializer;

namespace Ocularr.Plugin.Suwayomi.Api
{
    public interface ISuwayomiAuthenticator
    {
        void Authenticate(HttpRequestBuilder requestBuilder, SuwayomiPluginSettings settings);
        bool Renew(SuwayomiPluginSettings settings);
    }

    public class SuwayomiAuthenticator : ISuwayomiAuthenticator
    {
        private static readonly JsonSerializerOptions SerializerOptions = STJson.GetSerializerSettings();

        private readonly IHttpClient _httpClient;
        private readonly ICached<SuwayomiLoginPayload> _tokenCache;
        private readonly Logger _logger;

        public SuwayomiAuthenticator(IHttpClient httpClient, ICacheManager cacheManager, Logger logger)
        {
            _httpClient = httpClient;
            _tokenCache = cacheManager.GetCache<SuwayomiLoginPayload>(GetType(), "tokens");
            _logger = logger;
        }

        public void Authenticate(HttpRequestBuilder requestBuilder, SuwayomiPluginSettings settings)
        {
            if (settings.Username.IsNullOrWhiteSpace())
            {
                return;
            }

            var tokens = _tokenCache.Find(GetCacheKey(settings));

            if (tokens == null)
            {
                requestBuilder.NetworkCredential = new BasicNetworkCredential(settings.Username, settings.Password);

                return;
            }

            requestBuilder.NetworkCredential = null;
            requestBuilder.SetHeader("Authorization", $"Bearer {tokens.AccessToken}");
        }

        public bool Renew(SuwayomiPluginSettings settings)
        {
            if (settings.Username.IsNullOrWhiteSpace())
            {
                return false;
            }

            var cacheKey = GetCacheKey(settings);
            var tokens = _tokenCache.Find(cacheKey);

            if (tokens != null)
            {
                var refreshed = Execute(settings, SuwayomiQueries.RefreshToken, new { refreshToken = tokens.RefreshToken }, "refreshToken");

                if (refreshed?.AccessToken != null)
                {
                    _tokenCache.Set(cacheKey, tokens with { AccessToken = refreshed.AccessToken });

                    return true;
                }

                _tokenCache.Remove(cacheKey);
            }

            var login = Execute(settings, SuwayomiQueries.Login, new { username = settings.Username, password = settings.Password }, "login");

            if (login?.AccessToken == null)
            {
                return false;
            }

            _tokenCache.Set(cacheKey, login);

            return true;
        }

        private SuwayomiLoginPayload Execute(SuwayomiPluginSettings settings, string query, object variables, string path)
        {
            var request = SuwayomiRequestBuilder.Build(SuwayomiRequestBuilder.GraphQL(settings), query, variables);

            try
            {
                var response = _httpClient.Execute(request);

                var result = response.HasHttpError ? null : JsonSerializer.Deserialize<GraphQLResponse>(response.Content, SerializerOptions);

                if (result?.Data == null)
                {
                    _logger.Debug("Suwayomi {0} failed with HTTP {1}", path, (int)response.StatusCode);

                    return null;
                }

                return result.Data.Value.TryGetProperty(path, out var payload) && payload.ValueKind == JsonValueKind.Object
                    ? payload.Deserialize<SuwayomiLoginPayload>(SerializerOptions)
                    : null;
            }
            catch (Exception ex) when (ex is HttpRequestException or WebException)
            {
                throw new SuwayomiException("Unable to connect to Suwayomi, {0}", ex, ex.Message);
            }
            catch (JsonException ex)
            {
                _logger.Debug(ex, "Suwayomi {0} returned an invalid response", path);

                return null;
            }
        }

        private static string GetCacheKey(SuwayomiPluginSettings settings)
        {
            return $"{settings.BaseUrl}:{settings.Username}:{settings.Password}";
        }
    }
}
