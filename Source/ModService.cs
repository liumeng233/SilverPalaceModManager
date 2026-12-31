using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SilverPalaceModManager
{
    public static class ModService
    {
        public static string ExeDir
        {
            get { return AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'); }
        }

        public static string ConfigPath
        {
            get { return Path.Combine(ExeDir, "config.json"); }
        }

        // ------------------------------------------------------------------ 状态读写
        public static AppState LoadState()
        {
            AppState st = null;
            try
            {
                if (File.Exists(ConfigPath))
                {
                    string json = File.ReadAllText(ConfigPath, Encoding.UTF8);
                    var ser = new JavaScriptSerializer();
                    st = ser.Deserialize<AppState>(json);
                }
            }
            catch { st = null; }

            if (st == null) st = new AppState();
            if (string.IsNullOrWhiteSpace(st.LibraryDir))
                st.LibraryDir = Path.Combine(ExeDir, "Mods");
            if (st.Enabled == null) st.Enabled = new List<string>();
            if (st.Theme == null) st.Theme = "dark";
            if (st.NexusApiKey == null) st.NexusApiKey = "";
            if (st.WindowWidth < 1000) st.WindowWidth = 1380;
            if (st.WindowHeight < 640) st.WindowHeight = 846;

            bool needSave = false;
            if (string.IsNullOrWhiteSpace(st.GameRoot) || !Directory.Exists(Path.Combine(st.GameRoot, "Content", "Paks")))
            {
                string detected = AutoDetectGameRoot();
                if (detected != null) { st.GameRoot = detected; needSave = true; }
            }
            try { Directory.CreateDirectory(st.LibraryDir); } catch { }
            if (!File.Exists(ConfigPath) || needSave) SaveState(st);
            return st;
        }

        public static void SaveState(AppState st)
        {
            try
            {
                var ser = new JavaScriptSerializer();
                string json = ser.Serialize(st);
                File.WriteAllText(ConfigPath, json, new UTF8Encoding(false));
            }
            catch { }
        }

        public static string AutoDetectGameRoot()
        {
            string[] relCands = new string[] {
                "SilverPalaceLauncherCN\\Silver Palace\\SilverPalace\\Binaries\\Win64",
                "SilverPalaceLauncherGlobal\\Silver Palace\\SilverPalace\\Binaries\\Win64",
                "SilverPalaceLauncher\\Silver Palace\\SilverPalace\\Binaries\\Win64",
                "Silver Palace\\SilverPalace\\Binaries\\Win64",
                "SilverPalace\\Binaries\\Win64",
                "Games\\SilverPalaceLauncherGlobal\\Silver Palace\\SilverPalace\\Binaries\\Win64",
                "Games\\Silver Palace\\SilverPalace\\Binaries\\Win64"
            };
            foreach (var d in DriveInfo.GetDrives())
            {
                if (!d.IsReady) continue;
                foreach (var rel in relCands)
                {
                    try
                    {
                        string win64 = Path.Combine(d.RootDirectory.FullName, rel);
                        if (File.Exists(Path.Combine(win64, "SilverPalaceClient-Win64-Shipping.exe")))
                        {
                            string root = Path.GetFullPath(Path.Combine(win64, "..", ".."));
                            if (Directory.Exists(Path.Combine(root, "Content", "Paks"))) return root;
                        }
                    }
                    catch { }
                }
            }
            return null;
        }

        public static string AuroraModsPath(string gameRoot)
        {
            if (string.IsNullOrWhiteSpace(gameRoot)) return null;
            return Path.Combine(gameRoot, "Content", "Paks", "AuroraMods");
        }

        public static bool IsGameRunning()
        {
            try
            {
                Process[] ps = Process.GetProcessesByName("SilverPalaceClient-Win64-Shipping");
                bool running = ps.Length > 0;
                foreach (var p in ps) p.Dispose();
                return running;
            }
            catch { return false; }
        }

        // ------------------------------------------------------------------ 扫描 Mod 库
        public static List<ModItem> ScanLibrary(AppState st)
        {
            var list = new List<ModItem>();
            if (string.IsNullOrWhiteSpace(st.LibraryDir)) return list;
            Directory.CreateDirectory(st.LibraryDir);
            var ser = new JavaScriptSerializer();

            var enabledSet = new HashSet<string>(st.Enabled, StringComparer.OrdinalIgnoreCase);
            var dirs = Directory.GetDirectories(st.LibraryDir);
            Array.Sort(dirs, (a, b) => string.Compare(Path.GetFileName(a), Path.GetFileName(b), StringComparison.CurrentCulture));

            foreach (var dir in dirs)
            {
                try
                {
                    // 跳过更新过程使用的临时文件夹
                    if (Path.GetFileName(dir).StartsWith(".", StringComparison.Ordinal)) continue;
                    var item = BuildModItem(dir, st, ser);
                    item.IsEnabledMod = enabledSet.Contains(item.Name);
                    string aurora = AuroraModsPath(st.GameRoot);
                    item.Deployed = aurora != null && Directory.Exists(Path.Combine(aurora, item.Name));
                    list.Add(item);
                }
                catch { }
            }
            return list;
        }

        private static ModItem BuildModItem(string dir, AppState st, JavaScriptSerializer ser)
        {
            string name = Path.GetFileName(dir);
            var item = new ModItem();
            item.Name = name;
            item.Dir = dir;
            item.LocalUpdatedUnix = 0;
            try { item.LocalUpdatedUnix = new DateTimeOffset(Directory.GetCreationTimeUtc(dir)).ToUnixTimeSeconds(); } catch { }
            item.Author = "";
            item.Version = "";
            item.Link = "";
            item.Source = "";
            item.SourceId = "";

            int dash = name.IndexOf('-');
            if (dash > 0)
            {
                item.Group = name.Substring(0, dash);
                item.Variant = name.Substring(dash + 1);
            }
            else
            {
                item.Group = name;
                item.Variant = "";
            }

            // mod.json 元数据
            string jsonDesc = "";
            string jsonPath = Path.Combine(dir, "mod.json");
            if (File.Exists(jsonPath))
            {
                try
                {
                    string txt = ReadTextSmart(jsonPath);
                    var obj = ser.DeserializeObject(txt) as Dictionary<string, object>;
                    if (obj != null)
                    {
                        item.Author = GetStr(obj, "Author");
                        item.Version = GetStr(obj, "Version");
                        item.Source = NormalizeSource(GetStr(obj, "Source"));
                        item.SourceId = GetStr(obj, "SourceId").Trim();
                        jsonDesc = GetStr(obj, "Description");
                        object optObj;
                        if (obj.TryGetValue("Optionals", out optObj) && optObj is Dictionary<string, object>)
                        {
                            var opt = (Dictionary<string, object>)optObj;
                            item.Link = GetStr(opt, "Support Link");
                            if (string.IsNullOrEmpty(item.Link)) item.Link = GetStr(opt, "Support Link ");
                        }
                    }
                }
                catch { }
            }

            // 优先从 mod.json 的 Source / SourceId 识别；旧 Mod 没有这两个字段时，
            // 再从 Optionals 的 Support Link（如 gamebanana.com/mods/757199）推断来源。
            if (string.IsNullOrEmpty(item.SourceId) || string.IsNullOrEmpty(item.Source))
            {
                string inferredSource;
                string inferredId;
                if (InferSourceFromLink(item.Link, out inferredSource, out inferredId))
                {
                    if (string.IsNullOrEmpty(item.Source)) item.Source = inferredSource;
                    if (string.IsNullOrEmpty(item.SourceId)) item.SourceId = inferredId;
                }
            }
            if (string.IsNullOrEmpty(item.Link) && !string.IsNullOrEmpty(item.SourceId))
            {
                if (item.Source == "GameBanana")
                    item.Link = "https://gamebanana.com/mods/" + item.SourceId;
                else if (item.Source == "Nexus")
                    item.Link = "https://www.nexusmods.com/silverpalace/mods/" + item.SourceId;
            }

            // 统计文件
            string[] files;
            try { files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories); }
            catch { files = new string[0]; }
            long total = 0;
            var paksByStem = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            var dllNames = new List<string>();
            foreach (var f in files)
            {
                try
                {
                    total += new FileInfo(f).Length;
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext == ".pak" || ext == ".utoc" || ext == ".ucas")
                    {
                        string stem = Path.GetFileNameWithoutExtension(f);
                        if (!paksByStem.ContainsKey(stem)) paksByStem[stem] = new HashSet<string>();
                        paksByStem[stem].Add(ext);
                    }
                    else if (ext == ".dll")
                    {
                        string fn = Path.GetFileName(f);
                        if (!dllNames.Contains(fn)) dllNames.Add(fn);
                    }
                }
                catch { }
            }
            item.SizeBytes = total;
            item.SizeText = FormatSize(total);

            bool isPak = paksByStem.Count > 0;
            if (isPak)
            {
                item.TypeKind = "pak";
                item.TypeLabel = "Pak 外观 Mod";
                var sb = new StringBuilder();
                foreach (var kv in paksByStem)
                {
                    if (sb.Length > 0) sb.Append("\n");
                    var exts = kv.Value.OrderBy(e => e == ".pak" ? 0 : (e == ".utoc" ? 1 : 2)).ToList();
                    sb.Append(kv.Key).Append("（").Append(string.Join(" ", exts)).Append("）");
                }
                item.FilesSummary = sb.ToString();
            }
            else if (dllNames.Count > 0)
            {
                item.TypeKind = "func";
                item.TypeLabel = "功能 Mod · DLL/UE4SS";
                var sb = new StringBuilder();
                sb.Append("DLL 组件：").Append(string.Join("、", dllNames.Take(6).ToArray()));
                var ueMods = new List<string>();
                try
                {
                    foreach (var u in Directory.GetDirectories(dir, "ue4ss", SearchOption.AllDirectories))
                    {
                        string modsDir = Path.Combine(u, "Mods");
                        if (!Directory.Exists(modsDir)) continue;
                        foreach (var md in Directory.GetDirectories(modsDir))
                        {
                            string mn = Path.GetFileName(md);
                            if (!ueMods.Contains(mn)) ueMods.Add(mn);
                        }
                    }
                }
                catch { }
                if (ueMods.Count > 0) sb.Append("\nUE4SS 脚本 Mod：").Append(string.Join("、", ueMods.ToArray()));
                sb.Append("\n共 ").Append(files.Length).Append(" 个文件");
                item.FilesSummary = sb.ToString();
            }
            else
            {
                item.TypeKind = "other";
                item.TypeLabel = "其他 Mod";
                item.FilesSummary = "共 " + files.Length + " 个文件";
            }

            // 说明文字
            item.Description = BuildDescription(dir, item, jsonDesc);

            // 预览图
            string preview = FindPreviewFile(dir);
            item.PreviewPath = preview;
            if (preview != null)
            {
                ImageSource thumb = LoadBitmap(preview, 560);
                if (thumb != null)
                {
                    var brush = new ImageBrush(thumb);
                    brush.Stretch = Stretch.UniformToFill;
                    brush.Freeze();
                    item.ThumbBrush = brush;
                }
            }

            // 文案
            string author = string.IsNullOrWhiteSpace(item.Author) ? "未知作者" : item.Author.Trim();
            item.AuthorLine = string.IsNullOrWhiteSpace(item.Version)
                ? "作者 " + author
                : "作者 " + author + " · v" + item.Version.Trim();
            return item;
        }

        private static string GetStr(Dictionary<string, object> d, string key)
        {
            object v;
            if (d.TryGetValue(key, out v) && v != null) return v.ToString();
            return "";
        }

        private static string NormalizeSource(string source)
        {
            if (string.IsNullOrWhiteSpace(source)) return "";
            string s = source.Trim().ToLowerInvariant();
            if (s.Contains("nexus")) return "Nexus";
            if (s.Contains("gamebanana") || s == "gb") return "GameBanana";
            return "";
        }

        private static bool InferSourceFromLink(string link, out string source, out string id)
        {
            source = "";
            id = "";
            if (string.IsNullOrWhiteSpace(link)) return false;
            try
            {
                Match m = Regex.Match(link, @"(?i)gamebanana\.com/(?:mods|dl)/(\d+)");
                if (m.Success)
                {
                    source = "GameBanana";
                    id = m.Groups[1].Value;
                    return true;
                }
                m = Regex.Match(link, @"(?i)nexusmods\.com/(?:silverpalace|silver-palace)/mods/(\d+)");
                if (m.Success)
                {
                    source = "Nexus";
                    id = m.Groups[1].Value;
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static string BuildDescription(string dir, ModItem item, string jsonDesc)
        {
            string txt = null;
            string infoPath = FindInfoFile(dir);
            if (infoPath != null)
            {
                try { txt = CleanDescription(ReadTextSmart(infoPath)); } catch { }
            }
            if (!string.IsNullOrEmpty(txt)) return txt;
            if (!string.IsNullOrWhiteSpace(jsonDesc)) return CleanDescription(jsonDesc);

            if (item.TypeKind == "pak")
                return "该 Mod 未附带说明文档。这是一个 Pak 资源 Mod（可能包含角色模型、贴图或材质替换），"
                     + "启用后整个文件夹会被复制到游戏的 AuroraMods 目录中加载。";
            if (item.TypeKind == "func")
                return "该 Mod 为功能类 Mod（DLL / 脚本组件），并非普通 Pak 资源包。管理器默认按原样把它复制到 AuroraMods，"
                     + "如需真正生效，请查看其文件夹内自带的安装说明。";
            return "该 Mod 未附带说明文档。";
        }

        private static string FindInfoFile(string dir)
        {
            string[] topCandidates = new string[] {
                "安装方法.txt", "使用说明.txt", "说明.txt", "PACKAGE_INFO.txt",
                "README.txt", "readme.txt", "Readme.txt", "Read me.txt", "read me.txt",
                "README.md", "readme.md", "Readme.md"
            };
            foreach (var c in topCandidates)
            {
                string p = Path.Combine(dir, c);
                if (File.Exists(p)) return p;
            }
            string best = null;
            int bestScore = 99;
            try
            {
                string rootFull = Path.GetFullPath(dir).TrimEnd('\\');
                foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    string rel = f.Substring(rootFull.Length).TrimStart('\\');
                    int depth = rel.Count(ch => ch == '\\');
                    if (depth > 2) continue;
                    string fn = Path.GetFileName(f).ToLowerInvariant();
                    int score = 99;
                    if (fn == "package_info.txt") score = 0;
                    else if (fn == "安装方法.txt") score = 1;
                    else if (fn.StartsWith("readme") || fn.StartsWith("read me")) score = 2;
                    else if (fn == "说明.txt") score = 3;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        best = f;
                    }
                }
            }
            catch { }
            return best;
        }

        private static string ReadTextSmart(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
                return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            try
            {
                return new UTF8Encoding(false, true).GetString(bytes);
            }
            catch
            {
                try { return Encoding.GetEncoding(936).GetString(bytes); }
                catch { return Encoding.UTF8.GetString(bytes); }
            }
        }

        private static string CleanDescription(string raw)
        {
            if (raw == null) return "";
            raw = raw.TrimStart('\uFEFF');
            var lines = raw.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var parts = new List<string>();
            foreach (var ln in lines)
            {
                string s = Regex.Replace(ln, @"\s+", " ").Trim();
                if (s.Length == 0) continue;
                if (Regex.IsMatch(s, @"^[=\-—_━\s]+$")) continue;
                if (s.StartsWith("http://") || s.StartsWith("https://")) continue;
                parts.Add(s);
                if (parts.Count >= 8) break;
            }
            string text = string.Join(" ", parts.ToArray());
            if (text.Length > 240) text = text.Substring(0, 240).TrimEnd() + "…";
            return text;
        }

        private static string FindPreviewFile(string dir)
        {
            string[] names = new string[] {
                "preview.jpg", "preview.jpeg", "preview.png", "preview.webp", "preview.bmp",
                "icon.png", "icon.jpg", "icon.jpeg", "cover.jpg", "cover.png"
            };
            foreach (var n in names)
            {
                string p = Path.Combine(dir, n);
                if (File.Exists(p)) return p;
            }
            try
            {
                foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext == ".jpg" || ext == ".jpeg" || ext == ".png" || ext == ".bmp")
                    {
                        string fn = Path.GetFileName(f).ToLowerInvariant();
                        if (fn.Contains("preview") || fn.Contains("icon") || fn.Contains("cover")) return f;
                    }
                }
            }
            catch { }
            return null;
        }

        public static ImageSource LoadBitmap(string path, int decodePixelWidth)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            try
            {
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bi.UriSource = new Uri(path);
                if (decodePixelWidth > 0) bi.DecodePixelWidth = decodePixelWidth;
                bi.EndInit();
                bi.Freeze();
                return bi;
            }
            catch { return null; }
        }

        public static string FormatSize(long bytes)
        {
            if (bytes >= 1024L * 1024 * 1024) return (bytes / 1024.0 / 1024.0 / 1024.0).ToString("0.00") + " GB";
            if (bytes >= 1024L * 1024) return (bytes / 1024.0 / 1024.0).ToString("0.0") + " MB";
            if (bytes >= 1024) return (bytes / 1024.0).ToString("0") + " KB";
            return bytes + " B";
        }

        // ------------------------------------------------------------------ 应用更改（清理 + 复制）
        public static ApplyResult Apply(AppState st, List<ModItem> mods, Action<int, int, string> progress)
        {
            var res = new ApplyResult();
            var sw = Stopwatch.StartNew();
            try
            {
                if (IsGameRunning())
                    throw new Exception("检测到《白银之城》正在运行，请先退出游戏客户端再应用更改。");
                if (string.IsNullOrWhiteSpace(st.GameRoot))
                    throw new Exception("未找到游戏目录，请在 config.json 中配置 GameRoot 后重试。");
                string paks = Path.Combine(st.GameRoot, "Content", "Paks");
                if (!Directory.Exists(paks))
                    throw new Exception("游戏目录无效：找不到 Content\\Paks。");
                string aurora = Path.Combine(paks, "AuroraMods");
                if (!string.Equals(Path.GetFileName(aurora.TrimEnd('\\')), "AuroraMods", StringComparison.OrdinalIgnoreCase))
                    throw new Exception("安全校验失败：目标目录不是 AuroraMods。");
                Directory.CreateDirectory(aurora);

                // 1. 清空 AuroraMods
                int removed = 0;
                foreach (var entry in Directory.GetFileSystemEntries(aurora))
                {
                    DeleteEntry(entry);
                    removed++;
                }
                res.RemovedEntries = removed;

                // 2. 复制已启用的 Mod
                var enabled = mods.Where(m => m.IsEnabledMod).ToList();
                long bytes = 0;
                int idx = 0;
                foreach (var m in enabled)
                {
                    idx++;
                    if (progress != null) progress(idx, enabled.Count, m.Name);
                    string dest = Path.Combine(aurora, m.Name);
                    CopyDirectoryCore(m.Dir, dest, ref bytes);
                    res.DeployedNames.Add(m.Name);
                }
                res.Deployed = enabled.Count;
                res.CopiedBytes = bytes;
            }
            catch (Exception ex)
            {
                res.Error = ex.Message;
            }
            sw.Stop();
            res.Seconds = sw.Elapsed.TotalSeconds;
            return res;
        }

        private static void DeleteEntry(string path)
        {
            FileAttributes attr = File.GetAttributes(path);
            if ((attr & FileAttributes.Directory) != 0)
            {
                foreach (var f in Directory.GetFiles(path, "*", SearchOption.AllDirectories))
                {
                    try { File.SetAttributes(f, FileAttributes.Normal); } catch { }
                }
                foreach (var d in Directory.GetDirectories(path, "*", SearchOption.AllDirectories))
                {
                    try { File.SetAttributes(d, FileAttributes.Normal); } catch { }
                }
                Directory.Delete(path, true);
            }
            else
            {
                File.SetAttributes(path, FileAttributes.Normal);
                File.Delete(path);
            }
        }

        public static void CopyDirectory(string src, string dst)
        {
            long bytes = 0;
            CopyDirectoryCore(src, dst, ref bytes);
        }

        private static void CopyDirectoryCore(string src, string dst, ref long bytes)
        {
            Directory.CreateDirectory(dst);
            foreach (var file in Directory.GetFiles(src))
            {
                string target = Path.Combine(dst, Path.GetFileName(file));
                File.Copy(file, target, false);
                try { bytes += new FileInfo(file).Length; } catch { }
            }
            foreach (var dir in Directory.GetDirectories(src))
            {
                CopyDirectoryCore(dir, Path.Combine(dst, Path.GetFileName(dir)), ref bytes);
            }
        }

        // ------------------------------------------------------------------ 导入
        public static void ImportPath(AppState st, string path, List<string> added)
        {
            Directory.CreateDirectory(st.LibraryDir);
            string libFull = Path.GetFullPath(st.LibraryDir).TrimEnd('\\');

            if (Directory.Exists(path))
            {
                string full = Path.GetFullPath(path).TrimEnd('\\');
                if (string.Equals(full, libFull, StringComparison.OrdinalIgnoreCase) ||
                    full.StartsWith(libFull + "\\", StringComparison.OrdinalIgnoreCase))
                    throw new Exception("不能导入 Mod 库自身或其中的子文件夹。");
                string name = Path.GetFileName(full);
                string dest = Path.Combine(st.LibraryDir, name);
                if (Directory.Exists(dest)) throw new Exception("Mod 库中已存在同名文件夹：" + name);
                CopyDirectory(full, dest);
                added.Add(name);
                return;
            }

            if (!File.Exists(path)) throw new Exception("找不到要导入的路径：" + path);

            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".zip" || ext == ".7z" || ext == ".rar")
            {
                ImportArchiveAsMod(st, path, null, "", "", "", "", "", "", null, false, added);
                return;
            }
            // 单个文件由调用方成组传入 ImportFiles
            throw new Exception("不支持单独导入该文件：" + Path.GetFileName(path));
        }

        /// <summary>解压压缩包并作为一个 Mod 导入 Mod 库，返回实际文件夹名。支持 zip / 7z / rar。</summary>
        public static string ImportArchiveAsMod(AppState st, string archivePath, string desiredName,
            string author, string version, string link, string description, string source, string sourceId,
            byte[] previewBytes, bool allowOverwrite, List<string> added,
            long sourceUpdatedUnix = 0, string sourceFileId = null, string sourceFileName = null)
        {
            if (string.IsNullOrEmpty(archivePath) || !File.Exists(archivePath))
                throw new Exception("找不到压缩包：" + archivePath);
            Directory.CreateDirectory(st.LibraryDir);
            string tmp = Path.Combine(Path.GetTempPath(), "SPMM_import_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            string finalName = null;
            try
            {
                string archiveExt = Path.GetExtension(archivePath).ToLowerInvariant();
                if (IsArchiveExt(archiveExt)) ExtractArchiveTo(archivePath, tmp);
                else File.Copy(archivePath, Path.Combine(tmp, Path.GetFileName(archivePath)), true);

                string[] files = Directory.GetFiles(tmp);
                string[] dirs = Directory.GetDirectories(tmp);
                string contentRoot;
                string fallbackName;
                if (files.Length == 0 && dirs.Length == 1)
                {
                    contentRoot = dirs[0];
                    fallbackName = Path.GetFileName(dirs[0]);
                }
                else
                {
                    contentRoot = tmp;
                    fallbackName = Path.GetFileNameWithoutExtension(archivePath);
                }

                string rawName = !string.IsNullOrWhiteSpace(desiredName) ? desiredName : fallbackName;
                string name = SanitizeFolderName(rawName);
                if (string.IsNullOrEmpty(name)) name = "OnlineMod_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
                string dest = Path.Combine(st.LibraryDir, name);
                if (Directory.Exists(dest))
                {
                    if (!allowOverwrite)
                        throw new Exception("Mod 库中已存在同名文件夹：" + name);
                    DeleteEntry(dest);
                }
                CopyDirectory(contentRoot, dest);
                finalName = name;

                WriteModMetadata(st, dest, author, version, link, description, source, sourceId, false,
                    sourceUpdatedUnix, sourceFileId, sourceFileName);
                if (previewBytes != null && previewBytes.Length > 0 && FindPreviewFile(dest) == null)
                {
                    try { File.WriteAllBytes(Path.Combine(dest, "preview.jpg"), previewBytes); } catch { }
                }
                if (added != null) added.Add(name);
                return name;
            }
            finally
            {
                try { DeleteEntry(tmp); } catch { }
            }
        }

        /// <summary>
        /// 用新压缩包覆盖更新 Mod 库中已经存在的 Mod，保留文件夹名（从而保留启用状态）。
        /// 先解压到临时目录并写好元数据，再整体替换旧文件夹；替换失败会自动还原旧版本。
        /// </summary>
        public static string UpdateModFromArchive(AppState st, string archivePath, string folderName,
            string author, string version, string link, string description, string source, string sourceId,
            byte[] previewBytes, long sourceUpdatedUnix, string sourceFileId, string sourceFileName)
        {
            if (string.IsNullOrEmpty(archivePath) || !File.Exists(archivePath))
                throw new Exception("找不到压缩包：" + archivePath);
            if (string.IsNullOrWhiteSpace(folderName))
                throw new Exception("缺少要更新的 Mod 文件夹名。");
            Directory.CreateDirectory(st.LibraryDir);
            string dest = Path.Combine(st.LibraryDir, folderName);
            if (!Directory.Exists(dest))
                throw new Exception("Mod 库中找不到要更新的文件夹：" + folderName);

            string id = Guid.NewGuid().ToString("N");
            string tmp = Path.Combine(Path.GetTempPath(), "SPMM_update_" + id);
            string tmpRoot = Path.Combine(st.LibraryDir, ".spmm_update_tmp");
            string stage = Path.Combine(tmpRoot, "stage_" + id);
            string backup = Path.Combine(tmpRoot, "backup_" + id);
            try
            {
                Directory.CreateDirectory(tmp);
                Directory.CreateDirectory(tmpRoot);
                string archiveExt = Path.GetExtension(archivePath).ToLowerInvariant();
                if (IsArchiveExt(archiveExt)) ExtractArchiveTo(archivePath, tmp);
                else File.Copy(archivePath, Path.Combine(tmp, Path.GetFileName(archivePath)), true);

                string[] files = Directory.GetFiles(tmp);
                string[] dirs = Directory.GetDirectories(tmp);
                string contentRoot = (files.Length == 0 && dirs.Length == 1) ? dirs[0] : tmp;

                string oldPreview = FindPreviewFile(dest);
                CopyDirectory(contentRoot, stage);
                WriteModMetadata(st, stage, author, version, link, description, source, sourceId, true,
                    sourceUpdatedUnix, sourceFileId, sourceFileName);

                if (FindPreviewFile(stage) == null)
                {
                    if (previewBytes != null && previewBytes.Length > 0)
                    {
                        try { File.WriteAllBytes(Path.Combine(stage, "preview.jpg"), previewBytes); } catch { }
                    }
                    else if (oldPreview != null && File.Exists(oldPreview))
                    {
                        try { File.Copy(oldPreview, Path.Combine(stage, Path.GetFileName(oldPreview)), true); } catch { }
                    }
                }

                Directory.Move(dest, backup);
                try
                {
                    Directory.Move(stage, dest);
                }
                catch
                {
                    try { if (Directory.Exists(dest)) DeleteEntry(dest); } catch { }
                    try { if (Directory.Exists(backup)) Directory.Move(backup, dest); } catch { }
                    throw;
                }
                try { DeleteEntry(backup); } catch { }
                return folderName;
            }
            finally
            {
                try { if (Directory.Exists(tmp)) DeleteEntry(tmp); } catch { }
                try { if (Directory.Exists(stage)) DeleteEntry(stage); } catch { }
                try
                {
                    if (Directory.Exists(tmpRoot) && Directory.GetFileSystemEntries(tmpRoot).Length == 0)
                        Directory.Delete(tmpRoot);
                }
                catch { }
            }
        }

        public static string SanitizeFolderName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            char[] invalid = Path.GetInvalidFileNameChars();
            var sb = new StringBuilder();
            foreach (char ch in raw.Trim())
            {
                if (ch == '\r' || ch == '\n' || ch == '\t') sb.Append(' ');
                else if (Array.IndexOf(invalid, ch) >= 0) sb.Append(' ');
                else sb.Append(ch);
            }
            string s = Regex.Replace(sb.ToString(), @"\s+", " ").Trim().TrimEnd('.');
            if (s.Length > 64) s = s.Substring(0, 64).Trim();
            return s;
        }

        private static void WriteModMetadata(AppState st, string dest, string author, string version,
            string link, string description, string source, string sourceId, bool replaceFields,
            long sourceUpdatedUnix, string sourceFileId, string sourceFileName)
        {
            if (string.IsNullOrEmpty(source) && string.IsNullOrEmpty(author) && string.IsNullOrEmpty(version)
                && string.IsNullOrEmpty(link) && string.IsNullOrEmpty(description)
                && sourceUpdatedUnix <= 0 && string.IsNullOrEmpty(sourceFileId))
                return;
            string jsonPath = Path.Combine(dest, "mod.json");
            var ser = new JavaScriptSerializer();
            Dictionary<string, object> obj = null;
            if (File.Exists(jsonPath))
            {
                try { obj = ser.DeserializeObject(ReadTextSmart(jsonPath)) as Dictionary<string, object>; }
                catch { obj = null; }
            }
            if (obj == null) obj = new Dictionary<string, object>();
            SetMeta(obj, "Author", author, replaceFields);
            SetMeta(obj, "Version", version, replaceFields);
            object optObj;
            Dictionary<string, object> opt = null;
            if (obj.TryGetValue("Optionals", out optObj)) opt = optObj as Dictionary<string, object>;
            if (opt == null) { opt = new Dictionary<string, object>(); obj["Optionals"] = opt; }
            SetMeta(opt, "Support Link", link, replaceFields);
            SetMeta(obj, "Description", description, replaceFields);
            if (!string.IsNullOrEmpty(source)) obj["Source"] = source;
            if (!string.IsNullOrEmpty(sourceId)) obj["SourceId"] = sourceId;
            if (sourceUpdatedUnix > 0) obj["SourceUpdated"] = sourceUpdatedUnix;
            if (!string.IsNullOrEmpty(sourceFileId)) obj["SourceFileId"] = sourceFileId;
            if (!string.IsNullOrEmpty(sourceFileName)) obj["SourceFileName"] = sourceFileName;
            try { File.WriteAllText(jsonPath, ser.Serialize(obj), new UTF8Encoding(false)); } catch { }
        }

        private static void SetMeta(Dictionary<string, object> d, string key, string val, bool replace)
        {
            if (string.IsNullOrWhiteSpace(val)) return;
            object cur;
            bool exists = d.TryGetValue(key, out cur) && cur != null && !string.IsNullOrWhiteSpace(cur.ToString());
            if (!exists || replace) d[key] = val;
        }

        private static void SetIfEmpty(Dictionary<string, object> d, string key, string val)
        {
            if (string.IsNullOrWhiteSpace(val)) return;
            object cur;
            if (!d.TryGetValue(key, out cur) || cur == null || string.IsNullOrWhiteSpace(cur.ToString()))
                d[key] = val;
        }

        private static bool IsArchiveExt(string ext)
        {
            return ext == ".zip" || ext == ".7z" || ext == ".rar" || ext == ".tar" || ext == ".tgz" || ext == ".gz";
        }

        private static void ExtractArchiveTo(string archivePath, string destDir)
        {
            string ext = Path.GetExtension(archivePath).ToLowerInvariant();
            if (ext == ".zip")
            {
                try { ZipFile.ExtractToDirectory(archivePath, destDir); return; }
                catch
                {
                    CleanDirectory(destDir);
                    try { ZipFile.ExtractToDirectory(archivePath, destDir, Encoding.GetEncoding(936)); return; }
                    catch (Exception ex) { throw new Exception("ZIP 解压失败：" + ex.Message); }
                }
            }
            if (ext == ".7z" || ext == ".rar" || ext == ".tar" || ext == ".tgz" || ext == ".gz")
            {
                string tar = Path.Combine(Environment.SystemDirectory, "tar.exe");
                string err = null;
                if (File.Exists(tar))
                {
                    CleanDirectory(destDir);
                    err = RunExtractTool(tar, "-xf \"" + archivePath + "\" -C \"" + destDir + "\"");
                    if (err == null) return;
                    CleanDirectory(destDir);
                }
                string seven = Find7Zip();
                if (seven != null)
                {
                    string err2 = RunExtractTool(seven, "x -y -o\"" + destDir + "\" \"" + archivePath + "\"");
                    if (err2 == null) return;
                    CleanDirectory(destDir);
                    if (err == null) err = err2;
                }
                throw new Exception("无法解压 " + Path.GetFileName(archivePath) + "（" + ext + "）。"
                    + (err != null ? "\n原因：" + err : "")
                    + "\n可安装 7-Zip 后重试，或手动解压后通过「导入 Mod」选择文件夹。");
            }
            throw new Exception("不支持的压缩格式：" + ext);
        }

        private static void CleanDirectory(string dir)
        {
            try
            {
                foreach (var e in Directory.GetFileSystemEntries(dir)) DeleteEntry(e);
            }
            catch { }
        }

        private static string Find7Zip()
        {
            string[] cands = new string[] {
                "C:\\Program Files\\7-Zip\\7z.exe",
                "C:\\Program Files (x86)\\7-Zip\\7z.exe"
            };
            foreach (var p in cands) if (File.Exists(p)) return p;
            try
            {
                string path = Environment.GetEnvironmentVariable("PATH");
                if (!string.IsNullOrEmpty(path))
                {
                    foreach (var d in path.Split(';'))
                    {
                        if (string.IsNullOrWhiteSpace(d)) continue;
                        string p = Path.Combine(d.Trim('"'), "7z.exe");
                        if (File.Exists(p)) return p;
                    }
                }
            }
            catch { }
            return null;
        }

        private static string RunExtractTool(string exe, string args)
        {
            try
            {
                var psi = new ProcessStartInfo();
                psi.FileName = exe;
                psi.Arguments = args;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                var sbOut = new StringBuilder();
                var sbErr = new StringBuilder();
                using (var p = new Process())
                {
                    p.StartInfo = psi;
                    p.OutputDataReceived += (s, e) => { if (e.Data != null) sbOut.AppendLine(e.Data); };
                    p.ErrorDataReceived += (s, e) => { if (e.Data != null) sbErr.AppendLine(e.Data); };
                    p.Start();
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    if (!p.WaitForExit(600000))
                    {
                        try { p.Kill(); } catch { }
                        return "解压超时（超过 10 分钟）";
                    }
                    p.WaitForExit();
                    if (p.ExitCode == 0) return null;
                    string txt = (sbErr.Length > 0 ? sbErr.ToString() : sbOut.ToString()).Trim();
                    if (txt.Length > 300) txt = txt.Substring(0, 300);
                    return string.IsNullOrEmpty(txt) ? ("退出码 " + p.ExitCode) : txt;
                }
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        public static void ImportFiles(AppState st, List<string> files, List<string> added)
        {
            if (files == null || files.Count == 0) return;
            Directory.CreateDirectory(st.LibraryDir);
            string first = files[0];
            string name = Path.GetFileNameWithoutExtension(first);
            if (string.IsNullOrWhiteSpace(name)) name = "导入Mod_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string dest = Path.Combine(st.LibraryDir, name);
            if (Directory.Exists(dest)) throw new Exception("Mod 库中已存在同名文件夹：" + name);
            Directory.CreateDirectory(dest);
            foreach (var f in files)
            {
                File.Copy(f, Path.Combine(dest, Path.GetFileName(f)), true);
            }
            added.Add(name);
        }

        public static void DeleteModToRecycleBin(string dir)
        {
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(
                dir,
                Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        }

        public static void OpenInExplorer(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                if (Directory.Exists(path) || File.Exists(path))
                {
                    var psi = new ProcessStartInfo("explorer.exe", "\"" + path + "\"");
                    Process.Start(psi);
                }
                else if (Directory.Exists(Path.GetDirectoryName(path)))
                {
                    Process.Start("explorer.exe", "\"" + Path.GetDirectoryName(path) + "\"");
                }
            }
            catch { }
        }
    }
}