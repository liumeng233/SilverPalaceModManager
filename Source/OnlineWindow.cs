using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using Microsoft.Win32;

namespace SilverPalaceModManager
{
    public class SortOption
    {
        public string Key { get; set; }
        public string Label { get; set; }
        public override string ToString() { return Label; }
    }

    public class OnlineWindow
    {
        private Window _win;
        private readonly AppState _state;
        private readonly Window _owner;
        private readonly Action<string> _onLibraryChanged;

        private string _source = "gb";
        private List<OnlineMod> _all = new List<OnlineMod>();
        private ICollectionView _view;
        private OnlineMod _selected;
        private bool _busy;
        private bool _suppressSort;
        private int _detailToken;
        private int _loadToken;
        private readonly Dictionary<string, List<OnlineMod>> _gbCache = new Dictionary<string, List<OnlineMod>>();
        private readonly Dictionary<OnlineMod, string> _translations = new Dictionary<OnlineMod, string>();
        private readonly Dictionary<OnlineMod, string> _translatedFrom = new Dictionary<OnlineMod, string>();
        private bool _translating;
        private bool _showingTranslation;
        private int _translateToken;
        private bool _showAdult;

        private Border TopBar, NexusBar;
        private RadioButton TabGameBanana, TabNexus;
        private Button BtnClose, BtnRefresh, BtnImportLocal, BtnOpenSite, BtnSaveKey, BtnGetKey, BtnOpenPage, BtnDownload, BtnTranslate;
        private TextBox SearchBox, NexusKeyBox;
        private TextBlock SearchPlaceholder, ListEmptyText, DetailTitle, DetailMeta, DetailStats, DetailDesc, DetailImagePlaceholder, DownloadHint, StatusText, CountText, TranslateNote;
        private ComboBox SortCombo, FileCombo;
        private Image DetailImage;
        private CheckBox ChkAutoEnable, ChkShowAdult;
        private ProgressBar DownloadProgress;

        public OnlineWindow(AppState state, Window owner, Action<string> onLibraryChanged)
        {
            _state = state;
            _owner = owner;
            _onLibraryChanged = onLibraryChanged;
            var asm = Assembly.GetExecutingAssembly();
            using (var s = asm.GetManifestResourceStream("OnlineUI.xaml"))
            {
                if (s == null) throw new Exception("缺少界面资源 OnlineUI.xaml");
                _win = (Window)System.Windows.Markup.XamlReader.Load(s);
            }
            SetupWindow();
            BindControls();
            AttachEvents();
            SetupSortOptions();
            UpdateSourceBar();
        }

        public bool? ShowDialog() { return _win.ShowDialog(); }

        public void Close() { _win.Close(); }

        private T F<T>(string name) where T : class
        {
            return _win.FindName(name) as T;
        }

        private void SetupWindow()
        {
            _win.WindowStyle = WindowStyle.None;
            var chrome = new WindowChrome();
            chrome.CaptionHeight = 0;
            chrome.ResizeBorderThickness = new Thickness(6);
            chrome.GlassFrameThickness = new Thickness(0);
            chrome.CornerRadius = new CornerRadius(0);
            chrome.UseAeroCaptionButtons = false;
            WindowChrome.SetWindowChrome(_win, chrome);
            var wa = SystemParameters.WorkArea;
            _win.Width = Math.Min(1180, Math.Max(960, wa.Width - 24));
            _win.Height = Math.Min(760, Math.Max(620, wa.Height - 24));
            if (_owner != null) _win.Owner = _owner;
            _win.Closing += Window_Closing;
        }

        private void Window_Closing(object sender, CancelEventArgs e)
        {
            if (_busy)
            {
                e.Cancel = true;
                MessageBox.Show(_win, "正在下载或导入 Mod，请等待完成后再关闭窗口。", "请稍候", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void BindControls()
        {
            TopBar = F<Border>("TopBar");
            NexusBar = F<Border>("NexusBar");
            TabGameBanana = F<RadioButton>("TabGameBanana");
            TabNexus = F<RadioButton>("TabNexus");
            BtnClose = F<Button>("BtnClose");
            BtnRefresh = F<Button>("BtnRefresh");
            BtnImportLocal = F<Button>("BtnImportLocal");
            BtnOpenSite = F<Button>("BtnOpenSite");
            BtnSaveKey = F<Button>("BtnSaveKey");
            BtnGetKey = F<Button>("BtnGetKey");
            BtnOpenPage = F<Button>("BtnOpenPage");
            BtnDownload = F<Button>("BtnDownload");
            BtnTranslate = F<Button>("BtnTranslate");
            TranslateNote = F<TextBlock>("TranslateNote");
            SearchBox = F<TextBox>("SearchBox");
            NexusKeyBox = F<TextBox>("NexusKeyBox");
            SearchPlaceholder = F<TextBlock>("SearchPlaceholder");
            ListEmptyText = F<TextBlock>("ListEmptyText");
            DetailTitle = F<TextBlock>("DetailTitle");
            DetailMeta = F<TextBlock>("DetailMeta");
            DetailStats = F<TextBlock>("DetailStats");
            DetailDesc = F<TextBlock>("DetailDesc");
            DetailImagePlaceholder = F<TextBlock>("DetailImagePlaceholder");
            DownloadHint = F<TextBlock>("DownloadHint");
            StatusText = F<TextBlock>("StatusText");
            CountText = F<TextBlock>("CountText");
            SortCombo = F<ComboBox>("SortCombo");
            FileCombo = F<ComboBox>("FileCombo");
            DetailImage = F<Image>("DetailImage");
            ChkAutoEnable = F<CheckBox>("ChkAutoEnable");
            ChkShowAdult = F<CheckBox>("ChkShowAdult");
            DownloadProgress = F<ProgressBar>("DownloadProgress");
            ResultList = F<ListBox>("ResultList");
            NexusKeyBox.Text = _state.NexusApiKey ?? "";
        }

        private ListBox ResultList;

        private void AttachEvents()
        {
            TopBar.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ChangedButton == MouseButton.Left && e.ButtonState == MouseButtonState.Pressed)
                {
                    try { _win.DragMove(); } catch { }
                }
            };
            BtnClose.Click += (s, e) => _win.Close();

            TabGameBanana.Checked += async (s, e) =>
            {
                if (_source == "gb" || _busy) return;
                await SwitchSourceAsync("gb");
            };
            TabNexus.Checked += async (s, e) =>
            {
                if (_source == "nexus" || _busy) return;
                await SwitchSourceAsync("nexus");
            };

            SearchBox.TextChanged += (s, e) =>
            {
                SearchPlaceholder.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
                ApplyFilter();
            };
            SortCombo.SelectionChanged += async (s, e) =>
            {
                if (_suppressSort || _busy) return;
                if (_source == "gb") await LoadGameBananaListAsync(false);
                else if (_source == "nexus") await LoadNexusAsync(false);
            };
            BtnRefresh.Click += async (s, e) => await RefreshListAsync();
            BtnImportLocal.Click += async (s, e) => await ImportLocalArchivesAsync();
            BtnOpenSite.Click += (s, e) => OpenCurrentSite();
            BtnSaveKey.Click += async (s, e) => await SaveNexusKeyAsync();
            NexusKeyBox.KeyDown += async (s, e) =>
            {
                if (e.Key == Key.Enter) { e.Handled = true; await SaveNexusKeyAsync(); }
            };
            BtnGetKey.Click += (s, e) => OpenUrl(OnlineService.NexusApiKeyUrl);
            ResultList.SelectionChanged += async (s, e) => await HandleSelectionAsync();
            BtnOpenPage.Click += (s, e) => { if (_selected != null) OpenUrl(_selected.ProfileUrl); };
            FileCombo.SelectionChanged += (s, e) => UpdateDownloadState();
            BtnDownload.Click += async (s, e) => await DownloadSelectedAsync();
            BtnTranslate.Click += async (s, e) => await ToggleTranslationAsync();
            ChkAutoEnable.Click += (s, e) => { };
            ChkShowAdult.Click += (s, e) => HandleAdultToggle();
            ChkShowAdult.IsChecked = false;

            _win.Loaded += async (s, e) =>
            {
                await LoadCurrentSourceAsync(false);
            };
        }

        // ============================================================== 源切换与列表
        private void SetupSortOptions()
        {
            _suppressSort = true;
            var items = new List<SortOption>();
            if (_source == "gb")
            {
                items.Add(new SortOption { Key = "Generic_MostDownloaded", Label = "最多下载" });
                items.Add(new SortOption { Key = "Generic_Newest", Label = "最新发布" });
                items.Add(new SortOption { Key = "Generic_LatestUpdated", Label = "最近更新" });
                items.Add(new SortOption { Key = "Generic_MostLiked", Label = "最多点赞" });
                items.Add(new SortOption { Key = "Generic_MostViewed", Label = "最多浏览" });
                items.Add(new SortOption { Key = "Generic_Alphabetically", Label = "名称 A-Z" });
            }
            else
            {
                items.Add(new SortOption { Key = "trending", Label = "热门 Trending" });
                items.Add(new SortOption { Key = "latest_added", Label = "最新发布" });
                items.Add(new SortOption { Key = "latest_updated", Label = "最近更新" });
            }
            SortCombo.ItemsSource = items;
            SortCombo.SelectedIndex = 0;
            _suppressSort = false;
        }

        private string SelectedSortKey
        {
            get
            {
                var o = SortCombo.SelectedItem as SortOption;
                return o != null ? o.Key : (_source == "gb" ? "Generic_MostDownloaded" : "latest_added");
            }
        }

        private string SelectedSortLabel
        {
            get
            {
                var o = SortCombo.SelectedItem as SortOption;
                return o != null ? o.Label : "";
            }
        }

        private void UpdateSourceBar()
        {
            NexusBar.Visibility = _source == "nexus" ? Visibility.Visible : Visibility.Collapsed;
            BtnOpenSite.Content = _source == "gb" ? "打开 GameBanana" : "打开 Nexus 页面";
            UpdateDownloadState();
        }

        private async Task SwitchSourceAsync(string src)
        {
            _source = src;
            _loadToken++;
            SetupSortOptions();
            UpdateSourceBar();
            ClearResults("正在加载…");
            await LoadCurrentSourceAsync(true);
        }

        private async Task LoadCurrentSourceAsync(bool force)
        {
            if (_source == "gb") await LoadGameBananaListAsync(force);
            else await LoadNexusAsync(force);
        }

        private async Task RefreshListAsync()
        {
            if (_busy) return;
            if (_source == "gb")
            {
                _gbCache.Remove(SelectedSortKey);
                await LoadGameBananaListAsync(true);
            }
            else await LoadNexusAsync(true);
        }

        private async Task LoadGameBananaListAsync(bool force)
        {
            if (_busy) return;
            string sortKey = SelectedSortKey;
            List<OnlineMod> cached;
            if (!force && _gbCache.TryGetValue(sortKey, out cached))
            {
                BindAll(cached);
                SetStatus("已加载 GameBanana 列表（缓存）：" + cached.Count + " 个 Mod");
                return;
            }
            int token = ++_loadToken;
            SetBusy(true, "正在加载 GameBanana 列表…");
            ClearResults("正在加载 GameBanana 列表…");
            try
            {
                Action<int, int> prog = (done, total) =>
                {
                    _win.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (token != _loadToken) return;
                        SetStatus("正在加载 GameBanana 列表：" + done + (total > 0 ? " / " + total : "") + " …");
                    }));
                };
                var list = await OnlineService.FetchGameBananaListAsync(sortKey, prog);
                if (token != _loadToken) return;
                _gbCache[sortKey] = list;
                BindAll(list);
                SetStatus("已加载 GameBanana 列表：" + list.Count + " 个 Mod（" + SelectedSortLabel + "）");
            }
            catch (Exception ex)
            {
                if (token == _loadToken)
                {
                    ListEmptyText.Text = "加载失败：\n" + ex.Message + "\n\n请检查网络连接后点击「刷新列表」重试。";
                    ListEmptyText.Visibility = Visibility.Visible;
                    SetStatus("GameBanana 加载失败：" + ex.Message);
                }
            }
            finally
            {
                if (token == _loadToken) SetBusy(false, null);
            }
        }

        private async Task LoadNexusAsync(bool force)
        {
            if (_busy) return;
            string key = (_state.NexusApiKey ?? "").Trim();
            if (key.Length == 0)
            {
                ClearResults("Nexus Mods 需要 Personal API Key\n在上方输入 API Key 后点击「保存并加载」");
                SetStatus("尚未配置 Nexus Mods API Key");
                return;
            }
            int token = ++_loadToken;
            SetBusy(true, "正在连接 Nexus Mods API…");
            ClearResults("正在加载 Nexus Mods 列表…");
            try
            {
                var list = await OnlineService.FetchNexusListAsync(key, SelectedSortKey, null);
                if (token != _loadToken) return;
                BindAll(list);
                SetStatus("已加载 Nexus Mods 列表：" + list.Count + " 个 Mod（" + SelectedSortLabel + "）");
            }
            catch (NexusAuthException ex)
            {
                if (token == _loadToken)
                {
                    ClearResults("Nexus Mods API Key 无效或已过期\n请点击上方「获取 API Key」重新获取后填写");
                    SetStatus(ex.Message);
                }
            }
            catch (Exception ex)
            {
                if (token == _loadToken)
                {
                    ListEmptyText.Text = "Nexus Mods 加载失败：\n" + ex.Message + "\n\n也可直接点击「打开 Nexus 页面」在浏览器中浏览。";
                    ListEmptyText.Visibility = Visibility.Visible;
                    SetStatus("Nexus 加载失败：" + ex.Message);
                }
            }
            finally
            {
                if (token == _loadToken) SetBusy(false, null);
            }
        }

        private async Task SaveNexusKeyAsync()
        {
            if (_busy) return;
            _state.NexusApiKey = (NexusKeyBox.Text ?? "").Trim();
            ModService.SaveState(_state);
            if (_source != "nexus")
            {
                if (TabNexus.IsChecked != true) TabNexus.IsChecked = true;
                return;
            }
            await LoadNexusAsync(true);
        }

        private void ClearResults(string emptyMessage)
        {
            _detailToken++;
            _selected = null;
            _all = new List<OnlineMod>();
            _view = null;
            ResultList.ItemsSource = null;
            ShowDetailEmpty();
            ListEmptyText.Text = emptyMessage;
            ListEmptyText.Visibility = Visibility.Visible;
            CountText.Text = "";
        }

        private void BindAll(List<OnlineMod> list)
        {
            _detailToken++;
            _selected = null;
            ResultList.ItemsSource = null;
            // 确保 CollectionView 绑定的是最新列表（每次列表加载都会创建新的 List 实例）
            _all = list ?? new List<OnlineMod>();
            _view = CollectionViewSource.GetDefaultView(_all);
            _view.Filter = FilterPredicate;
            ResultList.ItemsSource = _view;
            ApplyFilter();
            if (_view.Cast<object>().Any())
            {
                ResultList.SelectedIndex = 0;
            }
            else
            {
                _selected = null;
                ShowDetailEmpty();
            }
        }

        private void HandleAdultToggle()
        {
            if (ChkShowAdult == null) return;
            if (ChkShowAdult.IsChecked == true)
            {
                var r = MessageBox.Show(_win,
                    "开启后将显示第三方网站标记为成人 / 敏感（R18）的 Mod，其中可能包含裸露、性暗示或其他不适合未成年人的内容。\n\n请确认：\n· 您已年满 18 周岁（或您所在地的法定成年年龄）；\n· 您是自愿查看，并自行承担查看、下载或使用相关 Mod 的全部后果；\n· 您不会将相关内容向未成年人或他人传播。\n\n是否确认已满 18 周岁并开启显示？",
                    "年龄确认 / 成人内容提示", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
                if (r != MessageBoxResult.Yes)
                {
                    _showAdult = false;
                    ChkShowAdult.IsChecked = false;
                    ApplyFilter();
                    SetStatus("已保持隐藏成人 / 敏感内容");
                    return;
                }
                _showAdult = true;
                ApplyFilter();
                SetStatus("已开启显示成人 / 敏感内容（请确认您已年满 18 周岁）");
                if (_selected == null && _view != null && _view.Cast<object>().Any())
                    ResultList.SelectedIndex = 0;
            }
            else
            {
                _showAdult = false;
                ApplyFilter();
                SetStatus("已隐藏成人 / 敏感内容");
            }
        }

        private void ApplyFilter()
        {
            if (_view == null) return;
            _view.Refresh();
            int visible = 0;
            foreach (var o in _view) visible++;
            int hiddenAdult = 0;
            if (!_showAdult && _all != null)
            {
                foreach (var m in _all) if (m != null && m.IsAdult) hiddenAdult++;
            }
            CountText.Text = "显示 " + visible + " / " + _all.Count + " 个 Mod"
                + (hiddenAdult > 0 ? "（已隐藏 " + hiddenAdult + " 个成人/敏感 Mod）" : "");
            if (visible == 0)
            {
                string q = SearchBox.Text != null ? SearchBox.Text.Trim() : "";
                if (hiddenAdult > 0 && string.IsNullOrEmpty(q))
                    ListEmptyText.Text = "已按安全设置隐藏全部 " + hiddenAdult + " 个成人 / 敏感 Mod。\n\n如需查看，请勾选上方「显示 R18 / 成人内容」并确认您已年满 18 周岁。";
                else if (hiddenAdult > 0)
                    ListEmptyText.Text = "没有匹配「" + q + "」的 Mod\n（另有 " + hiddenAdult + " 个成人 / 敏感 Mod 已隐藏）";
                else
                    ListEmptyText.Text = string.IsNullOrEmpty(q) ? "暂无 Mod" : "没有匹配「" + q + "」的 Mod";
                ListEmptyText.Visibility = Visibility.Visible;
                if (_selected != null && !FilterPredicate(_selected))
                {
                    _selected = null;
                    ShowDetailEmpty();
                }
            }
            else
            {
                ListEmptyText.Visibility = Visibility.Collapsed;
                if (_selected != null && !FilterPredicate(_selected))
                {
                    _selected = null;
                    ShowDetailEmpty();
                }
            }
        }

        private bool FilterPredicate(object obj)
        {
            var m = obj as OnlineMod;
            if (m == null) return false;
            if (m.IsAdult && !_showAdult) return false;
            string q = SearchBox != null && SearchBox.Text != null ? SearchBox.Text.Trim() : "";
            if (q.Length == 0) return true;
            string hay = ((m.Name ?? "") + " " + (m.Author ?? "") + " " + (m.Category ?? "") + " "
                + (m.Version ?? "") + " " + (m.Summary ?? "") + " " + (m.Source ?? "")).ToLowerInvariant();
            foreach (var token in q.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!hay.Contains(token.ToLowerInvariant())) return false;
            }
            return true;
        }

        // ============================================================== 选中与详情
        private async Task HandleSelectionAsync()
        {
            var mod = ResultList.SelectedItem as OnlineMod;
            if (mod == null)
            {
                _selected = null;
                ShowDetailEmpty();
                return;
            }
            if (ReferenceEquals(mod, _selected)) return;
            _selected = mod;
            _showingTranslation = false;
            _translateToken++;
            int token = ++_detailToken;
            ShowDetail(mod);
            await EnsureDetailAsync(mod, token);
        }

        private async Task EnsureDetailAsync(OnlineMod mod, int token)
        {
            try
            {
                if (_source == "gb")
                {
                    if (!mod.DetailLoaded)
                    {
                        await OnlineService.LoadGameBananaDetailAsync(mod);
                        if (!_showAdult && mod.IsAdult)
                        {
                            // 列表接口没标出的敏感内容，详情加载后若识别出来也立即隐藏
                            _selected = null;
                            ApplyFilter();
                            ShowDetailEmpty();
                            SetStatus("该 Mod 含有成人 / 敏感内容，已按安全设置隐藏");
                            return;
                        }
                        if (token != _detailToken || !ReferenceEquals(_selected, mod)) return;
                    }
                    if (token == _detailToken && ReferenceEquals(_selected, mod)) ShowDetailLoaded(mod);
                }
                else
                {
                    if (!mod.FilesLoaded)
                    {
                        string key = (_state.NexusApiKey ?? "").Trim();
                        try
                        {
                            await OnlineService.LoadNexusFilesAsync(key, mod);
                        }
                        catch (Exception ex)
                        {
                            if (token == _detailToken && ReferenceEquals(_selected, mod))
                            {
                                FileCombo.ItemsSource = null;
                                FileCombo.IsEnabled = false;
                                DownloadHint.Text = "无法读取文件列表：" + ex.Message + "（可打开网页手动下载）";
                                UpdateDownloadState();
                            }
                            return;
                        }
                        if (token != _detailToken || !ReferenceEquals(_selected, mod)) return;
                    }
                    if (token == _detailToken && ReferenceEquals(_selected, mod)) ShowDetailLoaded(mod);
                }
            }
            catch (Exception ex)
            {
                if (token == _detailToken && ReferenceEquals(_selected, mod))
                {
                    _showingTranslation = false;
                    DetailDesc.Text = "详情加载失败：" + ex.Message + "\n\n可点击「打开网页」在浏览器中查看该 Mod。";
                    TranslateNote.Visibility = Visibility.Collapsed;
                    BtnTranslate.Visibility = Visibility.Collapsed;
                    SetStatus("详情加载失败：" + ex.Message);
                }
            }
        }

        private void ShowDetail(OnlineMod mod)
        {
            DetailTitle.Text = string.IsNullOrEmpty(mod.Name) ? "未命名 Mod" : mod.Name;
            DetailMeta.Text = JoinMeta(mod);
            DetailStats.Text = mod.StatsLine ?? "";
            ApplyDescription(mod, true);
            FileCombo.ItemsSource = mod.Files;
            FileCombo.SelectedIndex = mod.Files != null && mod.Files.Count > 0 ? 0 : -1;
            FileCombo.IsEnabled = mod.Files != null && mod.Files.Count > 0;
            DownloadHint.Text = _source == "gb"
                ? (mod.Files.Count > 0 ? "支持 zip / 7z / rar，下载后自动解压并导入 Mod 库" : "正在读取文件列表…")
                : "免费账号无法 API 直链下载：请点「打开网页」手动下载，再用「导入本地压缩包」";
            BtnOpenPage.IsEnabled = true;
            BtnDownload.Content = _source == "gb" ? "下载并导入 Mod" : "下载并导入（API）";
            UpdateDownloadState();

            int token = _detailToken;
            LoadDetailImageAsync(mod, token);
        }

        private void ShowDetailLoaded(OnlineMod mod)
        {
            DetailTitle.Text = string.IsNullOrEmpty(mod.Name) ? "未命名 Mod" : mod.Name;
            DetailMeta.Text = JoinMeta(mod);
            DetailStats.Text = mod.StatsLine ?? "";
            ApplyDescription(mod, false);
            FileCombo.ItemsSource = mod.Files;
            FileCombo.SelectedIndex = mod.Files != null && mod.Files.Count > 0 ? 0 : -1;
            FileCombo.IsEnabled = !_busy && mod.Files != null && mod.Files.Count > 0;
            if (_source == "gb")
            {
                if (mod.Files != null && mod.Files.Count > 0)
                    DownloadHint.Text = "支持 zip / 7z / rar，下载后自动解压并导入 Mod 库";
                else
                    DownloadHint.Text = "该 Mod 页面没有可下载的文件";
            }
            UpdateDownloadState();
        }

        private string GetOriginalDescription(OnlineMod mod)
        {
            if (mod == null) return "";
            if (!string.IsNullOrEmpty(mod.Description)) return mod.Description;
            if (!string.IsNullOrEmpty(mod.Summary)) return mod.Summary;
            return "";
        }

        private void ApplyDescription(OnlineMod mod, bool loadingPlaceholder)
        {
            if (mod == null) return;
            TranslateNote.Text = "已翻译为中文（机器翻译，仅供参考）";
            string orig = GetOriginalDescription(mod);
            string cached;
            if (_translations.TryGetValue(mod, out cached))
            {
                string src;
                if (_translatedFrom.TryGetValue(mod, out src) && !string.Equals(src, orig, StringComparison.Ordinal))
                {
                    // 原文已经更新（例如详情刚加载完），丢弃旧译文
                    _translations.Remove(mod);
                    _translatedFrom.Remove(mod);
                    cached = null;
                    _showingTranslation = false;
                }
            }
            bool hasText = !string.IsNullOrWhiteSpace(orig);
            if (_showingTranslation && _translations.ContainsKey(mod))
            {
                DetailDesc.Text = _translations[mod];
                TranslateNote.Visibility = Visibility.Visible;
                BtnTranslate.Content = "显示原文";
            }
            else
            {
                DetailDesc.Text = hasText ? orig : (loadingPlaceholder ? "正在加载 Mod 介绍…" : "该 Mod 暂无文字介绍。");
                TranslateNote.Visibility = Visibility.Collapsed;
                BtnTranslate.Content = _translations.ContainsKey(mod) ? "查看翻译" : "翻译简介";
            }
            BtnTranslate.Visibility = hasText ? Visibility.Visible : Visibility.Collapsed;
            BtnTranslate.IsEnabled = hasText && !_translating && !_busy;
            BtnTranslate.ToolTip = _showingTranslation ? "切换回原文" : "用机器翻译把 Mod 英文简介翻译成中文";
        }

        private async Task ToggleTranslationAsync()
        {
            if (_translating || _busy || _selected == null) return;
            var mod = _selected;
            string orig = GetOriginalDescription(mod);
            if (string.IsNullOrWhiteSpace(orig)) return;

            if (_showingTranslation)
            {
                _showingTranslation = false;
                ApplyDescription(mod, false);
                SetStatus("已切换回原文");
                return;
            }
            string cached;
            if (_translations.TryGetValue(mod, out cached))
            {
                _showingTranslation = true;
                ApplyDescription(mod, false);
                SetStatus("正在显示中文翻译（机器翻译，仅供参考）");
                return;
            }
            if (TranslationService.IsMostlyChinese(orig))
            {
                TranslateNote.Text = "该简介已是中文，无需翻译";
                TranslateNote.Visibility = Visibility.Visible;
                SetStatus("该简介已是中文，无需翻译");
                return;
            }

            _translating = true;
            int myToken = ++_translateToken;
            BtnTranslate.IsEnabled = false;
            BtnTranslate.Content = "翻译中…";
            SetStatus("正在翻译 Mod 简介…");
            try
            {
                Action<int, int> prog = (i, n) =>
                {
                    _win.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (myToken != _translateToken) return;
                        SetStatus(n > 1 ? "正在翻译 Mod 简介（第 " + i + " / " + n + " 段）…" : "正在翻译 Mod 简介…");
                    }));
                };
                string result = await TranslationService.TranslateToChineseAsync(orig, prog);
                if (string.IsNullOrWhiteSpace(result)) throw new Exception("翻译服务返回了空结果");
                _translations[mod] = result;
                _translatedFrom[mod] = orig;
                if (ReferenceEquals(_selected, mod))
                {
                    _showingTranslation = true;
                    SetStatus("简介已翻译为中文（机器翻译，仅供参考）");
                }
            }
            catch (Exception ex)
            {
                if (ReferenceEquals(_selected, mod))
                {
                    SetStatus("翻译失败：" + ex.Message);
                    TranslateNote.Text = "已翻译为中文（机器翻译，仅供参考）";
                    MessageBox.Show(_win, "翻译失败：\n\n" + ex.Message + "\n\n请检查网络连接后重试，或直接查看英文原文。", "翻译简介", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            finally
            {
                _translating = false;
                if (ReferenceEquals(_selected, mod)) ApplyDescription(mod, false);
                else if (_selected != null) ApplyDescription(_selected, false);
            }
        }

        private string JoinMeta(OnlineMod mod)
        {
            var parts = new List<string>();
            parts.Add(mod.Source == "Nexus" ? "来源 Nexus Mods" : "来源 GameBanana");
            if (!string.IsNullOrWhiteSpace(mod.AuthorLine)) parts.Add(mod.AuthorLine);
            if (!string.IsNullOrWhiteSpace(mod.MetaLine)) parts.Add(mod.MetaLine);
            return string.Join(" · ", parts.ToArray());
        }

        private void ShowDetailEmpty()
        {
            _detailToken++;
            DetailTitle.Text = "未选择 Mod";
            DetailMeta.Text = "";
            DetailStats.Text = "";
            DetailDesc.Text = "从左侧选择一个 Mod，即可查看它的介绍、文件列表并下载导入。在 Nexus Mods 页还可以把手动下载的压缩包用上方「导入本地压缩包」导入。";
            _showingTranslation = false;
            TranslateNote.Visibility = Visibility.Collapsed;
            BtnTranslate.Visibility = Visibility.Collapsed;
            BtnTranslate.Content = "翻译简介";
            DetailImage.Source = null;
            DetailImage.Visibility = Visibility.Collapsed;
            DetailImagePlaceholder.Text = "选择左侧 Mod 查看预览图";
            DetailImagePlaceholder.Visibility = Visibility.Visible;
            FileCombo.ItemsSource = null;
            FileCombo.IsEnabled = false;
            BtnOpenPage.IsEnabled = false;
            DownloadHint.Text = "";
            UpdateDownloadState();
        }

        private async void LoadDetailImageAsync(OnlineMod mod, int token)
        {
            DetailImage.Source = null;
            DetailImage.Visibility = Visibility.Collapsed;
            DetailImagePlaceholder.Text = "正在加载预览图…";
            DetailImagePlaceholder.Visibility = Visibility.Visible;
            string url = !string.IsNullOrEmpty(mod.PreviewUrl) ? mod.PreviewUrl : mod.ThumbUrl;
            if (string.IsNullOrEmpty(url))
            {
                DetailImagePlaceholder.Text = "该 Mod 暂无预览图";
                return;
            }
            try
            {
                byte[] bytes = await OnlineService.DownloadBytesAsync(url, 8 * 1024 * 1024);
                if (token != _detailToken || !ReferenceEquals(_selected, mod)) return;
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                using (var ms = new MemoryStream(bytes))
                {
                    bmp.StreamSource = ms;
                    bmp.EndInit();
                }
                bmp.Freeze();
                DetailImage.Source = bmp;
                DetailImage.Visibility = Visibility.Visible;
                DetailImagePlaceholder.Visibility = Visibility.Collapsed;
            }
            catch
            {
                if (token == _detailToken && ReferenceEquals(_selected, mod))
                {
                    DetailImagePlaceholder.Text = "预览图加载失败";
                    DetailImagePlaceholder.Visibility = Visibility.Visible;
                }
            }
        }

        // ============================================================== 下载导入
        private void UpdateDownloadState()
        {
            var file = FileCombo.SelectedItem as DownloadFile;
            bool hasFile = _selected != null && file != null;
            BtnDownload.IsEnabled = !_busy && hasFile;
            BtnOpenPage.IsEnabled = !_busy && _selected != null && !string.IsNullOrEmpty(_selected.ProfileUrl);
            if (_selected != null)
                BtnDownload.Content = _source == "gb" ? "下载并导入 Mod" : "下载并导入（API）";
        }

        private async Task DownloadSelectedAsync()
        {
            if (_busy || _selected == null) return;
            var mod = _selected;
            if (mod.IsAdult && !_showAdult)
            {
                MessageBox.Show(_win, "该 Mod 被标记为成人 / 敏感内容，当前已隐藏。\n如需下载，请先勾选「显示 R18 / 成人内容」并确认已年满 18 周岁。", "成人内容提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var file = FileCombo.SelectedItem as DownloadFile;
            if (file == null)
            {
                MessageBox.Show(_win, "请先选择一个要下载的文件。", "在线获取 Mod", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            string apiKey = (_state.NexusApiKey ?? "").Trim();
            if (_source == "nexus" && apiKey.Length == 0)
            {
                MessageBox.Show(_win, "请先填写 Nexus Mods API Key 并点击「保存并加载」。", "需要 API Key", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string tempDir = Path.Combine(Path.GetTempPath(), "SPMM_download_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            string ext = Path.GetExtension(file.FileName);
            if (string.IsNullOrEmpty(ext) || ext.Length > 10) ext = ".zip";
            string tempFile = Path.Combine(tempDir, "download" + ext.ToLowerInvariant());
            SetBusy(true, "准备下载…");
            DownloadProgress.Visibility = Visibility.Visible;
            DownloadProgress.IsIndeterminate = false;
            DownloadProgress.Value = 0;
            try
            {
                string dlUrl = file.Url;
                if (_source == "nexus")
                {
                    SetStatus("正在向 Nexus Mods 请求下载地址…");
                    try
                    {
                        dlUrl = await OnlineService.GetNexusDownloadUrlAsync(apiKey, mod.Id, file.Id);
                    }
                    catch (NexusPremiumRequiredException ex)
                    {
                        SetStatus("Nexus 免费账号不支持 API 直链下载");
                        var r = MessageBox.Show(_win,
                            "Nexus Mods 免费账号无法通过 API 直接下载。\n\n是否现在打开该 Mod 的下载页面？\n下载完成后，回到本窗口点击上方「导入本地压缩包」即可导入。\n\n" + ex.Message,
                            "需要手动下载", MessageBoxButton.YesNo, MessageBoxImage.Information);
                        if (r == MessageBoxResult.Yes) OpenUrl(mod.ProfileUrl + "?tab=files");
                        return;
                    }
                }
                if (string.IsNullOrWhiteSpace(dlUrl)) throw new Exception("没有可用的下载地址");

                SetStatus("正在下载：" + mod.Name);
                Action<long, long> prog = (done, total) =>
                {
                    _win.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (total > 0)
                        {
                            double pct = Math.Min(100.0, done * 100.0 / total);
                            DownloadProgress.IsIndeterminate = false;
                            DownloadProgress.Value = pct;
                            SetStatus("正在下载：" + mod.Name + "  " + ModService.FormatSize(done) + " / " + ModService.FormatSize(total) + "（" + pct.ToString("0") + "%）");
                        }
                        else
                        {
                            DownloadProgress.IsIndeterminate = true;
                            SetStatus("正在下载：" + mod.Name + "  " + ModService.FormatSize(done));
                        }
                    }));
                };
                await OnlineService.DownloadFileAsync(dlUrl, tempFile, prog);
                DownloadProgress.IsIndeterminate = false;
                DownloadProgress.Value = 100;

                SetStatus("下载完成，正在读取预览图…");
                byte[] previewBytes = null;
                string previewUrl = !string.IsNullOrEmpty(mod.PreviewUrl) ? mod.PreviewUrl : mod.ThumbUrl;
                if (!string.IsNullOrEmpty(previewUrl))
                {
                    try { previewBytes = await OnlineService.DownloadBytesAsync(previewUrl, 6 * 1024 * 1024); }
                    catch { }
                }

                string cleanName = ModService.SanitizeFolderName(mod.Name);
                if (string.IsNullOrEmpty(cleanName)) cleanName = "OnlineMod_" + mod.Id;
                bool overwrite = false;
                string dest = Path.Combine(_state.LibraryDir, cleanName);
                if (Directory.Exists(dest))
                {
                    var r = MessageBox.Show(_win,
                        "Mod 库中已存在同名文件夹：\n「" + cleanName + "」\n\n是否删除旧文件夹并用下载的内容覆盖？",
                        "覆盖已有 Mod", MessageBoxButton.YesNo, MessageBoxImage.Question);
                    if (r != MessageBoxResult.Yes)
                    {
                        SetStatus("已取消导入");
                        return;
                    }
                    overwrite = true;
                }

                SetStatus("正在解压并导入 Mod 库…");
                DownloadProgress.IsIndeterminate = true;
                string author = mod.Author ?? "";
                string version = mod.Version ?? "";
                string link = mod.ProfileUrl ?? "";
                string desc = mod.Description ?? mod.Summary ?? "";
                string src = _source == "gb" ? "GameBanana" : "Nexus Mods";
                string srcId = mod.Id ?? "";
                string finalName = await Task.Run(() => ModService.ImportArchiveAsMod(
                    _state, tempFile, cleanName, author, version, link, desc, src, srcId, previewBytes, overwrite, null));

                bool autoEnable = ChkAutoEnable.IsChecked == true;
                if (autoEnable)
                {
                    bool exists = _state.Enabled.Any(x => string.Equals(x, finalName, StringComparison.OrdinalIgnoreCase));
                    if (!exists)
                    {
                        _state.Enabled.Add(finalName);
                        ModService.SaveState(_state);
                    }
                }
                if (_onLibraryChanged != null) _onLibraryChanged(finalName);
                string msg = "下载并导入成功！\n\n已导入到 Mod 库：" + finalName
                    + (autoEnable ? "\n已自动启用，请回到主界面点击「应用更改」使其生效。" : "\n请回到主界面启用它，再点击「应用更改」使其生效。");
                SetStatus("已导入 Mod 库：" + finalName + (autoEnable ? "（已启用，等待应用更改）" : "（尚未启用）"));
                MessageBox.Show(_win, msg, "在线获取 Mod", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (NexusAuthException ex)
            {
                SetStatus(ex.Message);
                MessageBox.Show(_win, ex.Message, "Nexus Mods", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                SetStatus("下载/导入失败：" + ex.Message);
                MessageBox.Show(_win, "下载或导入失败：\n\n" + ex.Message, "在线获取 Mod", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                try { DeleteDir(tempDir); } catch { }
                DownloadProgress.Visibility = Visibility.Collapsed;
                DownloadProgress.IsIndeterminate = false;
                SetBusy(false, null);
                if (_selected != null) ShowDetailLoaded(_selected);
            }
        }

        private async Task ImportLocalArchivesAsync()
        {
            if (_busy) return;
            var dlg = new OpenFileDialog();
            dlg.Title = "选择已下载的 Mod 压缩包（zip / 7z / rar 等）";
            dlg.Multiselect = true;
            dlg.Filter = "Mod 压缩包 / 文件 (*.zip;*.7z;*.rar;*.pak)|*.zip;*.7z;*.rar;*.pak|所有文件 (*.*)|*.*";
            if (dlg.ShowDialog(_win) != true) return;
            SetBusy(true, "正在导入本地压缩包…");
            DownloadProgress.Visibility = Visibility.Visible;
            DownloadProgress.IsIndeterminate = true;
            var errors = new List<string>();
            int ok = 0;
            try
            {
                foreach (var path in dlg.FileNames)
                {
                    try
                    {
                        string clean = ModService.SanitizeFolderName(Path.GetFileNameWithoutExtension(path));
                        if (string.IsNullOrEmpty(clean)) clean = "ImportedMod_" + DateTime.Now.ToString("HHmmss");
                        bool overwrite = false;
                        string dest = Path.Combine(_state.LibraryDir, clean);
                        if (Directory.Exists(dest))
                        {
                            var r = MessageBox.Show(_win,
                                "Mod 库中已存在同名文件夹：\n「" + clean + "」\n\n是否删除旧文件夹并覆盖？",
                                "覆盖已有 Mod", MessageBoxButton.YesNo, MessageBoxImage.Question);
                            if (r != MessageBoxResult.Yes) continue;
                            overwrite = true;
                        }
                        SetStatus("正在解压并导入：" + Path.GetFileName(path));
                        string srcPath = path;
                        string finalName = await Task.Run(() => ModService.ImportArchiveAsMod(
                            _state, srcPath, clean, "", "", "", "", "", "", null, overwrite, null));
                        ok++;
                        if (_onLibraryChanged != null) _onLibraryChanged(finalName);
                    }
                    catch (Exception ex)
                    {
                        errors.Add(Path.GetFileName(path) + "：" + ex.Message);
                    }
                }
                if (errors.Count > 0)
                {
                    MessageBox.Show(_win, "以下文件导入失败：\n\n" + string.Join("\n", errors.ToArray()), "导入本地压缩包", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                if (ok > 0)
                {
                    SetStatus("已导入 " + ok + " 个 Mod 到 Mod 库（回到主界面启用并点击「应用更改」生效）");
                    MessageBox.Show(_win, "已成功导入 " + ok + " 个 Mod 到 Mod 库。\n\n请回到主界面启用它们，再点击「应用更改」。", "导入完成", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            finally
            {
                DownloadProgress.Visibility = Visibility.Collapsed;
                DownloadProgress.IsIndeterminate = false;
                SetBusy(false, null);
                if (_selected != null) ShowDetailLoaded(_selected);
            }
        }

        // ============================================================== 状态与工具
        private void SetBusy(bool busy, string status)
        {
            _busy = busy;
            BtnRefresh.IsEnabled = !busy;
            BtnImportLocal.IsEnabled = !busy;
            BtnSaveKey.IsEnabled = !busy;
            BtnGetKey.IsEnabled = !busy;
            BtnOpenSite.IsEnabled = !busy;
            TabGameBanana.IsEnabled = !busy;
            TabNexus.IsEnabled = !busy;
            SortCombo.IsEnabled = !busy;
            ResultList.IsEnabled = !busy;
            FileCombo.IsEnabled = !busy && _selected != null && _selected.Files != null && _selected.Files.Count > 0;
            if (BtnTranslate != null)
            {
                if (busy) BtnTranslate.IsEnabled = false;
                else if (_selected != null)
                    BtnTranslate.IsEnabled = !_translating && !string.IsNullOrWhiteSpace(GetOriginalDescription(_selected));
            }
            if (status != null) SetStatus(status);
            UpdateDownloadState();
        }

        private void SetStatus(string text)
        {
            StatusText.Text = text ?? "";
        }

        private void OpenCurrentSite()
        {
            OpenUrl(_source == "gb" ? OnlineService.GameBananaGameUrl : OnlineService.NexusGameUrl);
        }

        private static void OpenUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch
            {
                try { Process.Start(url); } catch { }
            }
        }

        private static void DeleteDir(string dir)
        {
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
            catch { }
        }
    }
}