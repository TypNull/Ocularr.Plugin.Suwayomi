namespace Ocularr.Plugin.Suwayomi.Api
{
    public static class SuwayomiQueries
    {
        public const string About = "query { aboutServer { name version } }";

        public const string Sources = "query { sources { nodes { id name displayName lang contentWarning } } }";

        public const string SearchManga = "mutation ($source: LongString!, $query: String, $page: Int!) { fetchSourceManga(input: { source: $source, type: SEARCH, page: $page, query: $query }) { hasNextPage mangas { id sourceId title realUrl } } }";

        public const string Chapters = "mutation ($id: Int!) { fetchMangaAndChapters(input: { id: $id, fetchManga: false, fetchChapters: true }) { chapters { " + ChapterFields + " } } }";

        public const string Chapter = "query ($id: Int!) { chapter(id: $id) { " + ChapterFields + " } }";

        public const string EnqueueChapterDownload = "mutation ($id: Int!) { enqueueChapterDownload(input: { id: $id }) { clientMutationId } }";

        public const string DownloadStatus = "query { downloadStatus { state queue { state progress tries chapter { id } } } }";

        public const string DeleteDownloadedChapter = "mutation ($id: Int!) { deleteDownloadedChapter(input: { id: $id }) { clientMutationId } }";

        public const string Login = "mutation ($username: String!, $password: String!) { login(input: { username: $username, password: $password }) { accessToken refreshToken } }";

        public const string RefreshToken = "mutation ($refreshToken: String!) { refreshToken(input: { refreshToken: $refreshToken }) { accessToken } }";

        private const string ChapterFields = "id mangaId name chapterNumber scanlator uploadDate pageCount isDownloaded realUrl";
    }
}
