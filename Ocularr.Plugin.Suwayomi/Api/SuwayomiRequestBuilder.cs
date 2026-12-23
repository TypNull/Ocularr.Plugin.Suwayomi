using NzbDrone.Common.Http;
using NzbDrone.Common.Serializer;

namespace Ocularr.Plugin.Suwayomi.Api
{
    public static class SuwayomiRequestBuilder
    {
        public static HttpRequestBuilder GraphQL(SuwayomiPluginSettings settings)
        {
            var requestBuilder = new HttpRequestBuilder(settings.BaseUrl.TrimEnd('/'))
                .Resource("api/graphql")
                .Post()
                .Accept(HttpAccept.Json);

            requestBuilder.SuppressHttpError = true;

            return requestBuilder;
        }

        public static HttpRequestBuilder Rest(SuwayomiPluginSettings settings, string resource)
        {
            var requestBuilder = new HttpRequestBuilder(settings.BaseUrl.TrimEnd('/'))
                .Resource(resource);

            requestBuilder.SuppressHttpError = true;

            return requestBuilder;
        }

        public static HttpRequest Build(HttpRequestBuilder requestBuilder, string query, object variables)
        {
            var request = requestBuilder.Build();

            request.Headers.ContentType = "application/json";
            request.SetContent(STJson.ToJson(new GraphQLRequest(query, variables)));

            return request;
        }
    }
}
