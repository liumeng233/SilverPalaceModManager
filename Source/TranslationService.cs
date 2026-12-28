using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace SilverPalaceModManager
{
    /// <summary>把在线 Mod 的英文简介翻译成中文（免费公共翻译服务，无需 API Key）。</summary>
    public static class TranslationService
    {
        private const string Endpoint = "https://simplytranslate.org/api/translate/";
        private const int MaxChunkChars = 900;
        private static readonly HttpClient Http;

        static TranslationService()
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
            Http = new HttpClient();
            Http.Timeout = TimeSpan.FromSeconds(35);
            Http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36 Edg/131.0.0.0");
            Http.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json, text/plain, */*");
            Http.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "zh-CN,zh;q=0.9,en;q=0.8");
        }

        /// <summary>简介是否已经以中文为主（无需翻译）。</summary>
        public static bool IsMostlyChinese(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            int cjk = 0, latin = 0;
            foreach (char ch in text)
            {
                if (ch >= 0x4E00 && ch <= 0x9FFF) cjk++;
                else if ((ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z')) latin++;
            }
            return cjk >= 6 && cjk >= latin * 0.8;
        }

        public static async Task<string> TranslateToChineseAsync(string text, Action<int, int> progress)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            string normalized = text.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
            var chunks = SplitChunks(normalized, MaxChunkChars);
            if (chunks.Count == 0) return "";
            var sb = new StringBuilder();
            for (int i = 0; i < chunks.Count; i++)
            {
                if (progress != null) progress(i + 1, chunks.Count);
                string translated = await TranslateChunkAsync(chunks[i]).ConfigureAwait(false);
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(translated.Trim());
            }
            return sb.ToString();
        }

        private static async Task<string> TranslateChunkAsync(string chunk)
        {
            string lastError = null;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    var fields = new Dictionary<string, string>();
                    fields["engine"] = "iciba";
                    fields["from"] = "auto";
                    fields["to"] = "zh-CN";
                    fields["text"] = chunk;
                    using (var form = new FormUrlEncodedContent(fields))
                    using (var resp = await Http.PostAsync(Endpoint, form).ConfigureAwait(false))
                    {
                        string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                        if (!resp.IsSuccessStatusCode)
                        {
                            lastError = "HTTP " + ((int)resp.StatusCode);
                        }
                        else
                        {
                            var ser = new JavaScriptSerializer();
                            var dict = ser.DeserializeObject(body) as Dictionary<string, object>;
                            if (dict != null && dict.ContainsKey("translated_text"))
                            {
                                object v = dict["translated_text"];
                                string t = v == null ? "" : Convert.ToString(v);
                                if (!string.IsNullOrWhiteSpace(t)) return t;
                            }
                            lastError = "翻译服务返回了空结果";
                        }
                    }
                }
                catch (Exception ex)
                {
                    lastError = ex.Message;
                }
                if (attempt == 0) await Task.Delay(700).ConfigureAwait(false);
            }
            throw new Exception("翻译服务暂时不可用（" + lastError + "）");
        }

        /// <summary>按段落/句子把长文本切成不超过 maxChars 的片段。</summary>
        private static List<string> SplitChunks(string text, int maxChars)
        {
            var result = new List<string>();
            string[] paragraphs = text.Split('\n');
            var current = new StringBuilder();
            foreach (string raw in paragraphs)
            {
                string p = raw.Trim();
                if (p.Length == 0)
                {
                    if (current.Length > 0)
                    {
                        result.Add(current.ToString());
                        current.Length = 0;
                    }
                    continue;
                }
                if (p.Length > maxChars)
                {
                    if (current.Length > 0)
                    {
                        result.Add(current.ToString());
                        current.Length = 0;
                    }
                    foreach (string sub in SplitLongParagraph(p, maxChars))
                        result.Add(sub);
                    continue;
                }
                if (current.Length > 0 && current.Length + 1 + p.Length > maxChars)
                {
                    result.Add(current.ToString());
                    current.Length = 0;
                }
                if (current.Length > 0) current.Append('\n');
                current.Append(p);
            }
            if (current.Length > 0) result.Add(current.ToString());
            return result;
        }

        private static List<string> SplitLongParagraph(string p, int maxChars)
        {
            var res = new List<string>();
            var sb = new StringBuilder();
            string[] sentences = SplitSentences(p);
            foreach (string s in sentences)
            {
                if (s.Length > maxChars)
                {
                    if (sb.Length > 0) { res.Add(sb.ToString()); sb.Length = 0; }
                    for (int i = 0; i < s.Length; i += maxChars)
                    {
                        int len = Math.Min(maxChars, s.Length - i);
                        res.Add(s.Substring(i, len));
                    }
                    continue;
                }
                if (sb.Length > 0 && sb.Length + s.Length > maxChars)
                {
                    res.Add(sb.ToString());
                    sb.Length = 0;
                }
                sb.Append(s);
            }
            if (sb.Length > 0) res.Add(sb.ToString());
            return res;
        }

        private static string[] SplitSentences(string s)
        {
            // 把句子连同后面的标点/空格切成独立片段
            var list = new List<string>();
            int start = 0;
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (ch == '.' || ch == '!' || ch == '?' || ch == ';' || ch == '。' || ch == '！' || ch == '？' || ch == '；')
                {
                    // 避免把 1.0、v2.0、README.md 之类的小数/版本号切断
                    bool digitAround = ch == '.' && i > 0 && i + 1 < s.Length && char.IsDigit(s[i - 1]) && char.IsDigit(s[i + 1]);
                    if (digitAround) continue;
                    int end = i + 1;
                    while (end < s.Length && (s[end] == ' ' || s[end] == '\t')) end++;
                    list.Add(s.Substring(start, end - start));
                    start = end;
                    i = end - 1;
                }
            }
            if (start < s.Length) list.Add(s.Substring(start));
            return list.ToArray();
        }
    }
}