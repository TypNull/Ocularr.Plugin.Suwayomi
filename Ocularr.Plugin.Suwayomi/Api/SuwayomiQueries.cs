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

        public const string DequeueChapterDownload = "mutation ($id: Int!) { dequeueChapterDownload(input: { id: $id }) { clientMutationId } }";

        public const string FetchChapterPages = "mutation ($chapterId: Int!) { fetchChapterPages(input: { chapterId: $chapterId }) { pages } }";

        public const string DownloadStatus = "query { downloadStatus { state queue { state progress tries chapter { id } } } }";

        public const string DeleteDownloadedChapter = "mutation ($id: Int!) { deleteDownloadedChapter(input: { id: $id }) { clientMutationId } }";

        public const string Login = "mutation ($username: String!, $password: String!) { login(input: { username: $username, password: $password }) { accessToken refreshToken } }";

        public const string RefreshToken = "mutation ($refreshToken: String!) { refreshToken(input: { refreshToken: $refreshToken }) { accessToken } }";

        public const string ExtensionStores = "query { extensionStores { nodes { indexUrl name } } }";

        public const string AddExtensionStore = "mutation ($indexUrl: String!) { addExtensionStore(input: { indexUrl: $indexUrl }) { extensionStore { indexUrl name } } }";

        public const string Extensions = "query { extensions { nodes { " + ExtensionFields + " } } }";

        public const string FetchExtensions = "mutation { fetchExtensions(input: {}) { extensions { " + ExtensionFields + " } } }";

        public const string InstallExtension = "mutation ($id: String!) { updateExtension(input: { id: $id, patch: { install: true } }) { extension { " + ExtensionFields + " } } }";

        public const string UninstallExtension = "mutation ($id: String!) { updateExtension(input: { id: $id, patch: { uninstall: true } }) { extension { " + ExtensionFields + " } } }";

        private const string ChapterFields = "id mangaId name chapterNumber scanlator uploadDate pageCount isDownloaded realUrl";

        private const string ExtensionFields = "pkgName name lang isInstalled contentWarning";
    }
}
