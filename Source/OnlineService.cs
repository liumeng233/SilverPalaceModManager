using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Media;

namespace SilverPalaceModManager
{
    public class NexusAuthException : Exception
    {
        public NexusAuthException(string msg) : base(msg) { }
    }

    public class NexusPremiumRequiredException : Exception
    {
        public NexusPremiumRequiredException(string msg) : base(msg) { }
    }

    public class OnlineMod : INotifyPropertyChanged
    {
        public string Source { get; set; }
        public string Id { get; set; }
        public string Name { get; set; }
        public string Author { get; set; }
        public string Category { get; set; }
        public string Version { get; set; }
        public string ProfileUrl { get; set; }
        public string ThumbUrl { get; set; }
        public ImageSource ThumbImage { get; set; }
        public string LocalPreviewPath { get; set; }
        public string PreviewUrl { get; set; }
        public string Summary { get; set; }
        public string Description { get; set; }
        public string DateText { get; set; }
        public string AuthorLine { get; set; }
        public string MetaLine { get; set; }
        public string StatsLine { get; set; }
        public long Downloads { get; set; }
        public long Likes { get; set; }
        public long Views { get; set; }
        public bool DetailLoaded { get; set; }
        public bool FilesLoaded { get; set; }
        public bool IsAdult { get; set; }
        public bool IsUpdateItem { get; set; }
        public string InstalledVersion { get; set; }
        public string ModDir { get; set; }
        public bool CanUpdate { get; set; }
        public string UpdateStatus { get; set; }
        public string UpdateNote { get; set; }
        public long UpdatedUnix { get; set; }
        public List<DownloadFile> Files { get; set; }

        public OnlineMod()
        {
            Files = new List<DownloadFile>();
            InstalledVersion = "";
            ModDir = "";
            UpdateStatus = "";
            UpdateNote = "";
        }

        public event PropertyChangedEventHandler PropertyChanged;
        public void Raise(string name)
        {
            var h = PropertyChanged;
            if (h != null) h(this, new PropertyChangedEventArgs(name));
        }
    }

    public static class OnlineService
    {
        public const string GameBananaGameId = "24145";
        public const string NexusDomain = "silverpalace";
        public const string GameBananaGameUrl = "https://gamebanana.com/games/24145";
        public const string NexusGameUrl = "https://www.nexusmods.com/games/silverpalace/mods";
        public const string NexusApiKeyUrl = "https://www.nexusmods.com/users/myaccount?tab=api%20access";

        private static readonly HttpClient ApiHttp;
        private static readonly HttpClient DownloadHttp;

        static OnlineService()
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
            try { ServicePointManager.DefaultConnectionLimit = 16; } catch { }
            ApiHttp = CreateClient(30);
            DownloadHttp = CreateClient(1800);
        }

        private static HttpClient CreateClient(int timeoutSeconds)
        {
            var handler = new HttpClientHandler();
            try
            {
                handler.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            }
            catch { }
            var c = new HttpClient(handler);
            c.Timeout = TimeSpan.FromSeconds(timeoutSeconds);
            c.DefaultRequestHeaders.UserAgent.ParseAdd("SilverPalaceModManager/1.0");
            return c;
        }

        private static readonly Regex AdultKeywordRegex = new Regex(
            @"(?i)(?:\b(?:nsfw|r18|r-18|nude|nudity|naked|topless|bottomless|lewd|hentai|erotic|porn|sexual|sex|adult|nsfl|xxx)\b|裸|色情|成人|涩|清凉|半果|全果|无衣|脱衣|去衣)",
            RegexOptions.Compiled);

        public static bool LooksAdult(string name, string summary)
        {
            string text = ((name ?? "") + " " + (summary ?? "")).Trim();
            if (text.Length == 0) return false;
            try { return AdultKeywordRegex.IsMatch(text); }
            catch { return false; }
        }

        // ============================================================== GameBanana
        public static async Task<List<OnlineMod>> FetchGameBananaListAsync(string sortKey, Action<int, int> progress)
        {
            var result = new List<OnlineMod>();
            int page = 1;
            const int perPage = 50;
            int total = 0;
            while (page <= 20)
            {
                string url = "https://gamebanana.com/apiv11/Mod/Index?_nPerpage=" + perPage
                    + "&_aFilters%5BGeneric_Game%5D=" + GameBananaGameId
                    + "&_sSort=" + Uri.EscapeDataString(sortKey)
                    + "&_nPage=" + page;
                string json = await GetStringAsync(url).ConfigureAwait(false);
                var root = AsObj(ParseJson(json));
                if (root == null) break;
                var meta = AsObj(GetVal(root, "_aMetadata"));
                total = (int)Num(meta, "_nRecordCount", 0);
                var recs = AsArr(GetVal(root, "_aRecords"));
                if (recs == null || recs.Length == 0) break;
                foreach (var o in recs)
                {
                    var r = AsObj(o);
                    if (r == null) continue;
                    var m = ParseGbRecord(r);
                    if (m != null) result.Add(m);
                }
                if (progress != null) progress(result.Count, total);
                if (recs.Length < perPage || (total > 0 && result.Count >= total)) break;
                page++;
            }
            return result;
        }

        private static OnlineMod ParseGbRecord(Dictionary<string, object> r)
        {
            var m = new OnlineMod();
            m.Source = "GameBanana";
            m.Id = Str(r, "_idRow");
            m.Name = Str(r, "_sName");
            m.Author = "";
            var sub = AsObj(GetVal(r, "_aSubmitter"));
            if (sub != null) m.Author = Str(sub, "_sName");
            var cat = AsObj(GetVal(r, "_aRootCategory"));
            m.Category = cat != null ? Str(cat, "_sName") : "";
            m.Version = Str(r, "_sVersion");
            m.ProfileUrl = Str(r, "_sProfileUrl");
            if (string.IsNullOrEmpty(m.ProfileUrl)) m.ProfileUrl = "https://gamebanana.com/mods/" + m.Id;
            m.Likes = Num(r, "_nLikeCount", 0);
            m.Views = Num(r, "_nViewCount", 0);
            long comments = Num(r, "_nPostCount", 0);
            long ts = Num(r, "_tsDateUpdated", 0);
            if (ts <= 0) ts = Num(r, "_tsDateAdded", 0);
            m.DateText = FormatUnix(ts);
            m.ThumbUrl = FirstImageUrl(r, false);
            if (string.IsNullOrEmpty(m.ThumbUrl))
            {
                var game = AsObj(GetVal(r, "_aGame"));
                if (game != null) m.ThumbUrl = Str(game, "_sIconUrl");
            }
            m.AuthorLine = "作者 " + (string.IsNullOrWhiteSpace(m.Author) ? "未知作者" : m.Author)
                + (string.IsNullOrEmpty(m.Category) ? "" : " · " + m.Category);
            m.MetaLine = (string.IsNullOrEmpty(m.Version) ? "" : "v" + m.Version + " · ")
                + "更新 " + m.DateText;
            m.StatsLine = "赞 " + m.Likes + " · 浏览 " + FormatCount(m.Views) + " · 评论 " + comments;
            // GameBanana 官方内容分级：show=普通，warn=敏感/暗示，hide=R18/露骨
            string vis = Str(r, "_sInitialVisibility");
            m.IsAdult = Bool(r, "_bHasContentRatings")
                || string.Equals(vis, "hide", StringComparison.OrdinalIgnoreCase)
                || string.Equals(vis, "warn", StringComparison.OrdinalIgnoreCase)
                || LooksAdult(m.Name, m.Category);
            return m;
        }

        public static async Task LoadGameBananaDetailAsync(OnlineMod mod)
        {
            if (mod == null || string.IsNullOrEmpty(mod.Id)) return;
            string url = "https://gamebanana.com/apiv11/Mod/" + Uri.EscapeDataString(mod.Id) + "/ProfilePage";
            string json = await GetStringAsync(url).ConfigureAwait(false);
            var root = AsObj(ParseJson(json));
            if (root == null) throw new Exception("GameBanana 返回了无法识别的数据");

            string name = Str(root, "_sName");
            if (!string.IsNullOrWhiteSpace(name)) mod.Name = name;
            var sub = AsObj(GetVal(root, "_aSubmitter"));
            if (sub != null)
            {
                string au = Str(sub, "_sName");
                if (!string.IsNullOrWhiteSpace(au)) mod.Author = au;
            }
            var cat = AsObj(GetVal(root, "_aCategory"));
            if (cat != null)
            {
                string cn = Str(cat, "_sName");
                if (!string.IsNullOrWhiteSpace(cn)) mod.Category = cn;
            }
            string ver = Str(root, "_sVersion");
            // 更新检查需要严格使用来源站返回的版本（即使为空，也不能沿用本地旧版本号）
            if (!string.IsNullOrWhiteSpace(ver) || mod.IsUpdateItem) mod.Version = ver;
            string prof = Str(root, "_sProfileUrl");
            if (!string.IsNullOrWhiteSpace(prof)) mod.ProfileUrl = prof;
            long updatedTs = Num(root, "_tsDateUpdated", 0);
            if (updatedTs <= 0) updatedTs = Num(root, "_tsDateModified", 0);
            if (updatedTs > 0)
            {
                mod.UpdatedUnix = updatedTs;
                mod.DateText = FormatUnix(updatedTs);
            }
            mod.Downloads = Num(root, "_nDownloadCount", mod.Downloads);
            mod.Likes = Num(root, "_nLikeCount", mod.Likes);
            mod.Views = Num(root, "_nViewCount", mod.Views);

            mod.Description = StripHtml(Str(root, "_sText"));
            if (mod.Description.Length > 3000) mod.Description = mod.Description.Substring(0, 3000).TrimEnd() + "…";
            string dvis = Str(root, "_sInitialVisibility");
            bool hasRatings = HasAnyContentRatings(GetVal(root, "_aContentRatings"));
            if (hasRatings || string.Equals(dvis, "hide", StringComparison.OrdinalIgnoreCase)
                || string.Equals(dvis, "warn", StringComparison.OrdinalIgnoreCase)
                || LooksAdult(mod.Name, mod.Description))
                mod.IsAdult = true;
            string preview = FirstImageUrl(root, true);
            if (!string.IsNullOrEmpty(preview)) mod.PreviewUrl = preview;
            if (string.IsNullOrEmpty(mod.ThumbUrl)) mod.ThumbUrl = mod.PreviewUrl;

            var files = new List<DownloadFile>();
            var rawFiles = AsArr(GetVal(root, "_aFiles"));
            if (rawFiles != null)
            {
                var tmp = new List<KeyValuePair<long, DownloadFile>>();
                foreach (var o in rawFiles)
                {
                    var f = AsObj(o);
                    if (f == null) continue;
                    if (Bool(f, "_bIsArchived")) continue;
                    string fid = Str(f, "_idRow");
                    string fn = Str(f, "_sFile");
                    if (string.IsNullOrEmpty(fn)) fn = "mod_" + fid + ".zip";
                    long size = Num(f, "_nFilesize", 0);
                    string fv = Str(f, "_sVersion");
                    string dl = Str(f, "_sDownloadUrl");
                    if (string.IsNullOrEmpty(dl)) dl = "https://gamebanana.com/dl/" + fid;
                    long fts = Num(f, "_tsDateAdded", 0);
                    var df = new DownloadFile();
                    df.Id = fid;
                    df.FileName = fn;
                    df.Version = fv;
                    df.Url = dl;
                    df.SizeBytes = size;
                    df.AddedUnix = fts;
                    df.DisplayText = fn + " · " + ModService.FormatSize(size)
                        + (string.IsNullOrEmpty(fv) ? "" : " · v" + fv)
                        + (fts > 0 ? " · " + FormatUnix(fts) : "");
                    tmp.Add(new KeyValuePair<long, DownloadFile>(fts, df));
                }
                foreach (var kv in tmp.OrderByDescending(x => x.Key))
                    files.Add(kv.Value);
            }
            mod.Files = files;
            mod.AuthorLine = "作者 " + (string.IsNullOrWhiteSpace(mod.Author) ? "未知作者" : mod.Author)
                + (string.IsNullOrEmpty(mod.Category) ? "" : " · " + mod.Category);
            mod.MetaLine = (string.IsNullOrEmpty(mod.Version) ? "" : "v" + mod.Version + " · ")
                + "更新 " + mod.DateText;
            mod.StatsLine = "下载 " + mod.Downloads + " · 赞 " + mod.Likes + " · 浏览 " + FormatCount(mod.Views);
            mod.DetailLoaded = true;
            mod.FilesLoaded = true;
            mod.Raise("AuthorLine");
            mod.Raise("MetaLine");
            mod.Raise("StatsLine");
            mod.Raise("ThumbUrl");
        }

        private static bool HasAnyContentRatings(object o)
        {
            if (o == null) return false;
            var dict = o as Dictionary<string, object>;
            if (dict != null) return dict.Count > 0;
            var arr = o as object[];
            if (arr != null) return arr.Length > 0;
            string s = o.ToString();
            return !string.IsNullOrWhiteSpace(s) && s != "[]" && s != "{}";
        }

        private static string FirstImageUrl(Dictionary<string, object> root, bool large)
        {
            var media = AsObj(GetVal(root, "_aPreviewMedia"));
            if (media == null) return "";
            var imgs = AsArr(GetVal(media, "_aImages"));
            if (imgs == null || imgs.Length == 0) return "";
            foreach (var o in imgs)
            {
                var img = AsObj(o);
                if (img == null) continue;
                string baseUrl = Str(img, "_sBaseUrl");
                string f = "";
                if (large) f = Str(img, "_sFile800");
                if (string.IsNullOrEmpty(f) && !large) f = Str(img, "_sFile530");
                if (string.IsNullOrEmpty(f)) f = Str(img, "_sFile530");
                if (string.IsNullOrEmpty(f)) f = Str(img, "_sFile220");
                if (string.IsNullOrEmpty(f)) f = Str(img, "_sFile800");
                if (string.IsNullOrEmpty(f)) f = Str(img, "_sFile");
                if (!string.IsNullOrEmpty(f) && !string.IsNullOrEmpty(baseUrl))
                    return baseUrl.TrimEnd('/') + "/" + f;
            }
            return "";
        }

        // ============================================================== Nexus Mods
        public static async Task<List<OnlineMod>> FetchNexusListAsync(string apiKey, string kind, Action<int, int> progress)
        {
            if (string.IsNullOrWhiteSpace(apiKey)) throw new NexusAuthException("尚未填写 Nexus Mods API Key");
            string url = "https://api.nexusmods.com/v1/games/" + NexusDomain + "/mods/" + kind + ".json";
            string json = await GetStringWithApiKeyAsync(url, apiKey).ConfigureAwait(false);
            var arr = AsArr(ParseJson(json));
            var result = new List<OnlineMod>();
            int i = 0;
            if (arr != null)
            {
                int total = arr.Length;
                foreach (var o in arr)
                {
                    var r = AsObj(o);
                    if (r != null)
                    {
                        var m = ParseNexusRecord(r);
                        if (m != null) result.Add(m);
                    }
                    i++;
                    if (progress != null && (i % 5 == 0 || i == total)) progress(i, total);
                }
            }
            return result;
        }

        private static OnlineMod ParseNexusRecord(Dictionary<string, object> r)
        {
            var m = new OnlineMod();
            m.Source = "Nexus";
            m.Id = Str(r, "mod_id");
            m.Name = Str(r, "name");
            m.Author = Str(r, "author");
            if (string.IsNullOrWhiteSpace(m.Author)) m.Author = Str(r, "uploaded_by");
            m.Category = "";
            m.Version = Str(r, "version");
            m.Summary = Str(r, "summary");
            m.Description = StripHtml(m.Summary);
            m.ProfileUrl = "https://www.nexusmods.com/" + NexusDomain + "/mods/" + m.Id;
            m.ThumbUrl = Str(r, "picture_url");
            m.PreviewUrl = m.ThumbUrl;
            m.Downloads = Num(r, "mod_downloads", 0);
            m.Likes = Num(r, "endorsement_count", 0);
            long ts = Num(r, "updated_timestamp", 0);
            if (ts <= 0) ts = Num(r, "created_timestamp", 0);
            m.DateText = FormatUnix(ts);
            m.IsAdult = Bool(r, "adult_content") || LooksAdult(m.Name, m.Summary);
            m.AuthorLine = "作者 " + (string.IsNullOrWhiteSpace(m.Author) ? "未知作者" : m.Author) + " · Nexus Mods";
            m.MetaLine = (string.IsNullOrEmpty(m.Version) ? "" : "v" + m.Version + " · ") + "更新 " + m.DateText;
            m.StatsLine = "下载 " + m.Downloads + " · 点赞 " + m.Likes;
            m.DetailLoaded = true;
            return m;
        }

        public static async Task LoadNexusFilesAsync(string apiKey, OnlineMod mod)
        {
            if (mod == null || string.IsNullOrEmpty(mod.Id)) return;
            if (string.IsNullOrWhiteSpace(apiKey)) throw new NexusAuthException("尚未填写 Nexus Mods API Key");
            string url = "https://api.nexusmods.com/v1/games/" + NexusDomain + "/mods/" + mod.Id + "/files.json";
            string json = await GetStringWithApiKeyAsync(url, apiKey).ConfigureAwait(false);
            var root = AsObj(ParseJson(json));
            var files = new List<DownloadFile>();
            if (root != null)
            {
                var arr = AsArr(GetVal(root, "files"));
                if (arr != null)
                {
                    foreach (var o in arr)
                    {
                        var f = AsObj(o);
                        if (f == null) continue;
                        string fid = Str(f, "file_id");
                        string name = Str(f, "name");
                        string fn = Str(f, "file_name");
                        string ver = Str(f, "version");
                        string cat = Str(f, "category_name");
                        long size = Num(f, "file_size", 0);
                        if (string.IsNullOrWhiteSpace(name)) name = fn;
                        var df = new DownloadFile();
                        df.Id = fid;
                        df.FileName = string.IsNullOrWhiteSpace(fn) ? name : fn;
                        df.Version = ver;
                        df.SizeBytes = size;
                        df.AddedUnix = Num(f, "uploaded_timestamp", 0);
                        if (df.AddedUnix <= 0) df.AddedUnix = Num(f, "date_added", 0);
                        df.Url = "";
                        df.DisplayText = name + " · " + ModService.FormatSize(size)
                            + (string.IsNullOrEmpty(ver) ? "" : " · v" + ver)
                            + (string.IsNullOrEmpty(cat) ? "" : " · " + cat);
                        files.Add(df);
                    }
                }
            }
            mod.Files = files;
            mod.FilesLoaded = true;
        }

        public static async Task<OnlineMod> FetchNexusModAsync(string apiKey, string modId)
        {
            if (string.IsNullOrWhiteSpace(apiKey)) throw new NexusAuthException("尚未填写 Nexus Mods API Key");
            if (string.IsNullOrWhiteSpace(modId)) throw new Exception("缺少 Nexus Mods Mod 编号");
            string url = "https://api.nexusmods.com/v1/games/" + NexusDomain + "/mods/" + modId + ".json";
            string json = await GetStringWithApiKeyAsync(url, apiKey).ConfigureAwait(false);
            var r = AsObj(ParseJson(json));
            if (r == null) throw new Exception("Nexus Mods 返回了无法识别的数据");
            var m = ParseNexusRecord(r);
            long updated = Num(r, "updated_timestamp", 0);
            if (updated > 0)
            {
                m.UpdatedUnix = updated;
                m.DateText = FormatUnix(updated);
            }
            return m;
        }

        // ============================================================== 可更新 Mod
        public static async Task<List<OnlineMod>> CheckUpdatesAsync(List<ModItem> mods, string nexusApiKey,
            Action<int, int, string> progress)
        {
            var src = mods ?? new List<ModItem>();
            var results = new OnlineMod[src.Count];
            int done = 0;
            using (var sem = new SemaphoreSlim(4))
            {
                var tasks = new List<Task>();
                for (int i = 0; i < src.Count; i++)
                {
                    int idx = i;
                    ModItem local = src[i];
                    tasks.Add(Task.Run(async () =>
                    {
                        await sem.WaitAsync().ConfigureAwait(false);
                        try
                        {
                            try { results[idx] = await CheckOneUpdateAsync(local, nexusApiKey).ConfigureAwait(false); }
                            catch (Exception ex) { results[idx] = BuildFailedUpdateItem(local, ex.Message); }
                        }
                        finally
                        {
                            sem.Release();
                        }
                        int d = Interlocked.Increment(ref done);
                        if (progress != null)
                        {
                            try { progress(d, src.Count, local.Name); } catch { }
                        }
                    }));
                }
                await Task.WhenAll(tasks).ConfigureAwait(false);
            }
            var list = new List<OnlineMod>();
            foreach (var r in results) if (r != null) list.Add(r);
            return list;
        }

        private static OnlineMod BuildUpdateItemBase(ModItem local)
        {
            var item = new OnlineMod();
            item.IsUpdateItem = true;
            item.Name = local.Name ?? "";
            item.ModDir = local.Dir ?? "";
            item.InstalledVersion = local.Version ?? "";
            item.Author = local.Author ?? "";
            item.Source = local.Source ?? "";
            item.Id = local.SourceId ?? "";
            item.ProfileUrl = local.Link ?? "";
            item.Description = local.Description ?? "";
            item.Summary = local.Description ?? "";
            item.Version = "";
            item.DateText = "";
            item.UpdatedUnix = 0;
            item.CanUpdate = false;
            item.UpdateStatus = "无法检查";
            item.UpdateNote = "";
            item.LocalPreviewPath = local.PreviewPath ?? "";
            // 不把本地文件 URI 绑定到列表图片：WPF 会保持文件句柄，导致更新时无法移动旧 Mod 文件夹。
            item.ThumbUrl = "";
            try { item.ThumbImage = ModService.LoadBitmap(item.LocalPreviewPath, 200); } catch { }
            item.PreviewUrl = "";
            item.DetailLoaded = true;
            item.FilesLoaded = true;
            return item;
        }

        private static OnlineMod BuildFailedUpdateItem(ModItem local, string message)
        {
            var item = BuildUpdateItemBase(local);
            item.UpdateStatus = "检查失败";
            item.UpdateNote = "检查更新失败：" + (message ?? "未知错误");
            FillUpdateLines(item, local.Version);
            return item;
        }

        private static async Task<OnlineMod> CheckOneUpdateAsync(ModItem local, string nexusApiKey)
        {
            var item = BuildUpdateItemBase(local);
            if (string.IsNullOrWhiteSpace(item.Id))
            {
                item.UpdateStatus = "缺少来源信息";
                item.UpdateNote = "这个 Mod 的 mod.json 里没有来源链接或 SourceId，无法确定它在哪个网页发布，因此不能自动检查更新。你可以手动下载新版本后覆盖导入。";
                FillUpdateLines(item, local.Version);
                return item;
            }

            if (item.Source == "GameBanana")
            {
                item.ProfileUrl = "https://gamebanana.com/mods/" + item.Id;
                await LoadGameBananaDetailAsync(item).ConfigureAwait(false);
                item.Name = local.Name; // 保留 Mod 库中的文件夹名
                if (string.IsNullOrWhiteSpace(item.ProfileUrl))
                    item.ProfileUrl = "https://gamebanana.com/mods/" + item.Id;
                string latest = item.Version ?? "";
                if (string.IsNullOrWhiteSpace(latest)) latest = MaxFileVersion(item.Files);
                item.Files = OrderFilesForUpdate(item.Files);
                if (item.UpdatedUnix <= 0) item.UpdatedUnix = MaxFileAddedUnix(item.Files);
                ApplyVersionComparison(item, local.Version, latest, item.Files.Count > 0, "GameBanana", local.LocalUpdatedUnix);
                return item;
            }

            if (item.Source == "Nexus")
            {
                item.ProfileUrl = "https://www.nexusmods.com/silverpalace/mods/" + item.Id;
                if (string.IsNullOrWhiteSpace(nexusApiKey))
                {
                    item.UpdateStatus = "需要 Nexus API Key";
                    item.UpdateNote = "该 Mod 来自 Nexus Mods。请先在「在线获取 Mod」→「Nexus Mods」页填写并保存 Personal API Key，然后再回来检查更新。";
                    FillUpdateLines(item, local.Version);
                    return item;
                }
                var remote = await FetchNexusModAsync(nexusApiKey, item.Id).ConfigureAwait(false);
                item.Name = local.Name;
                item.Author = string.IsNullOrWhiteSpace(remote.Author) ? local.Author : remote.Author;
                item.Category = remote.Category ?? "";
                item.Version = remote.Version ?? "";
                item.ProfileUrl = string.IsNullOrWhiteSpace(remote.ProfileUrl)
                    ? "https://www.nexusmods.com/silverpalace/mods/" + item.Id : remote.ProfileUrl;
                item.PreviewUrl = remote.PreviewUrl ?? "";
                if (!string.IsNullOrWhiteSpace(remote.ThumbUrl)) item.ThumbUrl = remote.ThumbUrl;
                item.Description = remote.Description ?? "";
                item.Summary = remote.Summary ?? "";
                item.Downloads = remote.Downloads;
                item.Likes = remote.Likes;
                item.DateText = remote.DateText ?? "";
                item.UpdatedUnix = remote.UpdatedUnix;
                try { await LoadNexusFilesAsync(nexusApiKey, item).ConfigureAwait(false); }
                catch { item.Files = new List<DownloadFile>(); }
                string latest = item.Version ?? "";
                if (string.IsNullOrWhiteSpace(latest)) latest = MaxFileVersion(item.Files);
                item.Files = OrderFilesForUpdate(item.Files);
                if (item.UpdatedUnix <= 0) item.UpdatedUnix = MaxFileAddedUnix(item.Files);
                ApplyVersionComparison(item, local.Version, latest, item.Files.Count > 0, "Nexus Mods", local.LocalUpdatedUnix);
                return item;
            }

            item.UpdateStatus = "未知来源";
            item.UpdateNote = "无法识别这个 Mod 的来源类型（" + (local.Source ?? "") + "），因此不能自动检查更新。";
            FillUpdateLines(item, local.Version);
            return item;
        }

        private static void ApplyVersionComparison(OnlineMod item, string installed, string latest,
            bool hasFiles, string sourceLabel, long localUpdatedUnix)
        {
            installed = installed ?? "";
            latest = latest ?? "";
            item.InstalledVersion = installed;
            item.Version = latest;
            if (!hasFiles)
            {
                item.CanUpdate = false;
                item.UpdateStatus = "来源没有可下载文件";
                item.UpdateNote = "来源页面当前没有可下载的文件，暂时无法更新。";
            }
            else if (!string.IsNullOrWhiteSpace(latest) && !string.IsNullOrWhiteSpace(installed))
            {
                int cmp = CompareVersions(latest, installed);
                if (cmp > 0)
                {
                    item.CanUpdate = true;
                    item.UpdateStatus = "可更新";
                    item.UpdateNote = "来源版本 v" + latest + " 比已安装的 v" + installed + " 新，可直接下载并覆盖更新。";
                }
                else if (cmp == 0)
                {
                    item.CanUpdate = false;
                    item.UpdateStatus = "已是最新";
                    item.UpdateNote = "已安装版本与来源版本一致（v" + installed + "）。";
                }
                else
                {
                    item.CanUpdate = false;
                    item.UpdateStatus = "已是最新";
                    item.UpdateNote = "本地版本 v" + installed + " 不低于来源版本 v" + latest + "，无需更新。";
                }
            }
            else if (!string.IsNullOrWhiteSpace(latest))
            {
                item.CanUpdate = true;
                item.UpdateStatus = "可更新";
                item.UpdateNote = "本地版本未知，来源版本为 v" + latest + "，可重新下载并覆盖当前 Mod。";
            }
            else
            {
                // 来源没有填写版本号：按来源文件更新时间与本地导入时间判断，
                // 时间都拿不到时才退回到“版本未知，允许手动重新下载覆盖”。
                bool remoteKnown = item.UpdatedUnix > 0;
                bool localKnown = localUpdatedUnix > 0;
                if (remoteKnown && localKnown && item.UpdatedUnix > localUpdatedUnix + 120)
                {
                    item.CanUpdate = true;
                    item.UpdateStatus = "可更新";
                    item.UpdateNote = "来源没有标版本号，但来源文件更新于 " + FormatUnix(item.UpdatedUnix)
                        + "，晚于本地导入时间 " + FormatUnix(localUpdatedUnix)
                        + "，可能已有新版本，可直接下载并覆盖更新。";
                }
                else if (remoteKnown && localKnown)
                {
                    item.CanUpdate = false;
                    item.UpdateStatus = "已是最新";
                    item.UpdateNote = "来源没有标版本号；按更新时间判断，来源最后更新于 " + FormatUnix(item.UpdatedUnix)
                        + "，不晚于本地导入时间 " + FormatUnix(localUpdatedUnix) + "，本地已是当前版本。";
                }
                else
                {
                    item.CanUpdate = true;
                    item.UpdateStatus = "版本未知";
                    item.UpdateNote = "来源没有提供版本号，无法自动比较；如来源已有更新，可点「更新此 Mod」重新下载并覆盖。";
                }
            }

            item.AuthorLine = "已安装 " + VersionText(installed) + " · 来源 " + sourceLabel;
            item.MetaLine = "已安装 " + VersionText(installed) + " → 来源最新 " + VersionText(latest)
                + (string.IsNullOrWhiteSpace(item.DateText) ? "" : " · 更新 " + item.DateText);
            item.StatsLine = item.UpdateStatus
                + (item.CanUpdate ? " · 可更新到 " + (string.IsNullOrWhiteSpace(latest) ? "新版本" : VersionText(latest)) : "");
            item.DetailLoaded = true;
            item.FilesLoaded = true;
            item.Raise("AuthorLine");
            item.Raise("MetaLine");
            item.Raise("StatsLine");
            item.Raise("ThumbUrl");
        }

        private static void FillUpdateLines(OnlineMod item, string installed)
        {
            item.InstalledVersion = installed ?? "";
            item.AuthorLine = "已安装 " + VersionText(item.InstalledVersion)
                + " · 来源 " + (string.IsNullOrWhiteSpace(item.Source) ? "未知" : item.Source);
            item.MetaLine = "已安装 " + VersionText(item.InstalledVersion) + " → 来源最新 未知";
            item.StatsLine = item.UpdateStatus;
        }

        public static string VersionText(string version)
        {
            if (string.IsNullOrWhiteSpace(version)) return "未知";
            string v = version.Trim();
            if (v.StartsWith("v", StringComparison.OrdinalIgnoreCase)) return v;
            return "v" + v;
        }

        public static int CompareVersions(string a, string b)
        {
            if (string.IsNullOrWhiteSpace(a) && string.IsNullOrWhiteSpace(b)) return 0;
            if (string.IsNullOrWhiteSpace(a)) return -1;
            if (string.IsNullOrWhiteSpace(b)) return 1;
            string[] pa = SplitVersion(a);
            string[] pb = SplitVersion(b);
            int n = Math.Max(pa.Length, pb.Length);
            for (int i = 0; i < n; i++)
            {
                string x = i < pa.Length ? pa[i] : "0";
                string y = i < pb.Length ? pb[i] : "0";
                long nx, ny;
                bool xn = long.TryParse(x, out nx);
                bool yn = long.TryParse(y, out ny);
                if (xn && yn)
                {
                    if (nx != ny) return nx < ny ? -1 : 1;
                }
                else
                {
                    int c = string.Compare(x, y, StringComparison.OrdinalIgnoreCase);
                    if (c != 0) return c < 0 ? -1 : 1;
                }
            }
            return 0;
        }

        private static string[] SplitVersion(string s)
        {
            s = (s ?? "").Trim().TrimStart('v', 'V');
            var parts = new List<string>();
            var sb = new StringBuilder();
            foreach (char ch in s)
            {
                if (char.IsLetterOrDigit(ch)) sb.Append(ch);
                else if (sb.Length > 0) { parts.Add(sb.ToString()); sb.Length = 0; }
            }
            if (sb.Length > 0) parts.Add(sb.ToString());
            return parts.ToArray();
        }

        private static string MaxFileVersion(List<DownloadFile> files)
        {
            string best = "";
            if (files == null) return best;
            foreach (var f in files)
            {
                if (f == null || string.IsNullOrWhiteSpace(f.Version)) continue;
                if (string.IsNullOrEmpty(best) || CompareVersions(f.Version, best) > 0) best = f.Version;
            }
            return best;
        }

        private static long MaxFileAddedUnix(List<DownloadFile> files)
        {
            long best = 0;
            if (files == null) return best;
            foreach (var f in files)
                if (f != null && f.AddedUnix > best) best = f.AddedUnix;
            return best;
        }

        private static List<DownloadFile> OrderFilesForUpdate(List<DownloadFile> files)
        {
            if (files == null) return new List<DownloadFile>();
            var indexed = new List<KeyValuePair<int, DownloadFile>>();
            for (int i = 0; i < files.Count; i++) indexed.Add(new KeyValuePair<int, DownloadFile>(i, files[i]));
            indexed.Sort((a, b) =>
            {
                int sa = UpdateFileScore(a.Value);
                int sb = UpdateFileScore(b.Value);
                if (sa != sb) return sb.CompareTo(sa);
                return a.Key.CompareTo(b.Key);
            });
            var list = new List<DownloadFile>();
            foreach (var kv in indexed) list.Add(kv.Value);
            return list;
        }

        private static int UpdateFileScore(DownloadFile f)
        {
            string n = (((f != null ? f.FileName : "") ?? "") + " " + ((f != null ? f.DisplayText : "") ?? "")).ToLowerInvariant();
            int score = 0;
            if (n.Contains("android") || n.Contains("apk") || n.Contains("ios") || n.Contains("iphone")
                || n.Contains("macos") || n.Contains("mac_") || n.Contains("mac "))
                score -= 10;
            if (n.Contains("windows") || n.Contains("win64") || n.Contains("win_") || n.Contains("_win")
                || n.Contains("win32") || n.Contains("pc"))
                score += 5;
            return score;
        }

        private static string ToFileUri(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return "";
            try
            {
                if (path.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) return path;
                return new Uri(Path.GetFullPath(path)).AbsoluteUri;
            }
            catch { return ""; }
        }

        public static async Task<string> GetNexusDownloadUrlAsync(string apiKey, string modId, string fileId)
        {
            string url = "https://api.nexusmods.com/v1/games/" + NexusDomain + "/mods/" + modId + "/files/" + fileId + "/download_link.json";
            var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("apikey", apiKey.Trim());
            using (var resp = await ApiHttp.SendAsync(req).ConfigureAwait(false))
            {
                string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (resp.StatusCode == HttpStatusCode.Unauthorized)
                    throw new NexusAuthException("Nexus Mods API Key 无效或已过期，请重新获取。");
                if (resp.StatusCode == HttpStatusCode.Forbidden)
                    throw new NexusPremiumRequiredException("Nexus Mods 拒绝了直链下载请求（免费账号不支持 API 直链下载，或该文件需要对应用户权限）。");
                if (!resp.IsSuccessStatusCode)
                    throw new Exception("Nexus Mods 返回错误 " + (int)resp.StatusCode + "：" + ShortBody(body));
                var arr = AsArr(ParseJson(body));
                if (arr != null)
                {
                    foreach (var o in arr)
                    {
                        var d = AsObj(o);
                        if (d == null) continue;
                        string uri = Str(d, "URI");
                        if (!string.IsNullOrWhiteSpace(uri)) return uri;
                    }
                }
                throw new Exception("Nexus Mods 未返回可用的下载地址。");
            }
        }

        private static async Task<string> GetStringWithApiKeyAsync(string url, string apiKey)
        {
            var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("apikey", apiKey.Trim());
            using (var resp = await ApiHttp.SendAsync(req).ConfigureAwait(false))
            {
                string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (resp.StatusCode == HttpStatusCode.Unauthorized)
                    throw new NexusAuthException("Nexus Mods API Key 无效或已过期，请重新获取。");
                if (!resp.IsSuccessStatusCode)
                    throw new Exception("Nexus Mods 返回错误 " + (int)resp.StatusCode + "：" + ShortBody(body));
                return body;
            }
        }

        // ============================================================== 通用下载
        public static async Task DownloadFileAsync(string url, string destPath, Action<long, long> progress)
        {
            var req = new HttpRequestMessage(HttpMethod.Get, url);
            if (url.IndexOf("gamebanana.com", StringComparison.OrdinalIgnoreCase) >= 0)
                req.Headers.Referrer = new Uri("https://gamebanana.com/");
            using (var resp = await DownloadHttp.SendAsync(req, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false))
            {
                if (!resp.IsSuccessStatusCode)
                    throw new Exception("下载失败：HTTP " + (int)resp.StatusCode);
                long total = -1;
                if (resp.Content.Headers.ContentLength.HasValue) total = resp.Content.Headers.ContentLength.Value;
                using (var input = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using (var fs = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    byte[] buf = new byte[81920];
                    long done = 0;
                    int n;
                    while ((n = await input.ReadAsync(buf, 0, buf.Length).ConfigureAwait(false)) > 0)
                    {
                        await fs.WriteAsync(buf, 0, n).ConfigureAwait(false);
                        done += n;
                        if (progress != null) progress(done, total);
                    }
                }
            }
        }

        public static async Task<byte[]> DownloadBytesAsync(string url, int maxBytes)
        {
            using (var resp = await DownloadHttp.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false))
            {
                if (!resp.IsSuccessStatusCode) throw new Exception("HTTP " + (int)resp.StatusCode);
                using (var s = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using (var ms = new MemoryStream())
                {
                    byte[] buf = new byte[8192];
                    int n;
                    while ((n = await s.ReadAsync(buf, 0, buf.Length).ConfigureAwait(false)) > 0)
                    {
                        ms.Write(buf, 0, n);
                        if (ms.Length > maxBytes) break;
                    }
                    return ms.ToArray();
                }
            }
        }

        private static async Task<string> GetStringAsync(string url)
        {
            using (var resp = await ApiHttp.GetAsync(url).ConfigureAwait(false))
            {
                string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode)
                    throw new Exception("网络请求失败（HTTP " + (int)resp.StatusCode + "）：" + ShortBody(body));
                return body;
            }
        }

        // ============================================================== 辅助
        private static string ShortBody(string body)
        {
            if (string.IsNullOrEmpty(body)) return "无返回内容";
            string s = Regex.Replace(body, @"\s+", " ").Trim();
            if (s.Length > 160) s = s.Substring(0, 160) + "…";
            return s;
        }

        public static string StripHtml(string html)
        {
            if (string.IsNullOrEmpty(html)) return "";
            string s = html;
            s = Regex.Replace(s, @"<(script|style)[^>]*>.*?</\1>", "", RegexOptions.Singleline | RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"</(p|div|li|h[1-6]|tr|section|article)>", "\n", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<li[^>]*>", "• ", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<[^>]+>", " ", RegexOptions.IgnoreCase);
            try { s = WebUtility.HtmlDecode(s); } catch { }
            s = s.Replace('\u00A0', ' ').Replace("\r\n", "\n").Replace('\r', '\n');
            var lines = s.Split('\n');
            var sb = new StringBuilder();
            foreach (var ln in lines)
            {
                string t = Regex.Replace(ln, @"[ \t]+", " ").Trim();
                if (t.Length == 0)
                {
                    if (sb.Length > 0 && sb[sb.Length - 1] != '\n') sb.Append('\n');
                    continue;
                }
                if (sb.Length > 0 && sb[sb.Length - 1] != '\n') sb.Append(' ');
                sb.Append(t);
            }
            string outp = sb.ToString().Trim();
            outp = Regex.Replace(outp, @"\n{3,}", "\n\n");
            return outp;
        }

        public static string FormatUnix(long sec)
        {
            if (sec <= 0) return "";
            try { return DateTimeOffset.FromUnixTimeSeconds(sec).ToLocalTime().ToString("yyyy-MM-dd"); }
            catch { return ""; }
        }

        public static string FormatCount(long n)
        {
            if (n >= 1000000) return (n / 1000000.0).ToString("0.#", CultureInfo.InvariantCulture) + "M";
            if (n >= 1000) return (n / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + "k";
            return n.ToString();
        }

        private static object ParseJson(string json)
        {
            try { return new JavaScriptSerializer().DeserializeObject(json); }
            catch (Exception ex) { throw new Exception("数据解析失败：" + ex.Message); }
        }

        private static Dictionary<string, object> AsObj(object o)
        {
            return o as Dictionary<string, object>;
        }

        private static object[] AsArr(object o)
        {
            return o as object[];
        }

        private static object GetVal(Dictionary<string, object> d, string k)
        {
            if (d == null) return null;
            object v;
            return d.TryGetValue(k, out v) ? v : null;
        }

        private static string Str(Dictionary<string, object> d, string k)
        {
            object v = GetVal(d, k);
            return v == null ? "" : v.ToString();
        }

        private static long Num(Dictionary<string, object> d, string k, long def)
        {
            object v = GetVal(d, k);
            if (v == null) return def;
            try { return Convert.ToInt64(v, CultureInfo.InvariantCulture); }
            catch
            {
                double dv;
                if (double.TryParse(v.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out dv))
                    return (long)dv;
                return def;
            }
        }

        private static bool Bool(Dictionary<string, object> d, string k)
        {
            object v = GetVal(d, k);
            if (v == null) return false;
            if (v is bool) return (bool)v;
            bool b;
            return bool.TryParse(v.ToString(), out b) && b;
        }
    }
}