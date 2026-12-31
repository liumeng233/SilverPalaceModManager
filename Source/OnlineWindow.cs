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
        private bool _onlyUpdates;
        private bool _uiWasUpdates;
        private bool _suppressAdultToggle;
        private HashSet<string> _ownedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private Border TopBar, NexusBar;
        private RadioButton TabGameBanana, TabNexus, TabUpdates;
        private TextBlock HeaderTitle, HeaderSubtitle;
        private Button BtnClose, BtnRefresh, BtnImportLocal, BtnOpenSite, BtnSaveKey, BtnGetKey, BtnOpenPage, BtnDownload, BtnTranslate;
        private TextBox SearchBox, NexusKeyBox;
        private TextBlock SearchPlaceholder, ListEmptyText, DetailTitle, DetailMeta, DetailStats, DetailDesc, DetailImagePlaceholder, DownloadHint, StatusText, CountText, TranslateNote;
        private ComboBox SortCombo, FileCombo;
        private Image DetailImage;
        private CheckBox ChkAutoEnable, ChkShowAdult;
        private ProgressBar DownloadProgress;

        public OnlineWindow(AppState state, Window owner, Action<string> onLibraryChanged)
            : this(state, owner, onLibraryChanged, "gb")
        {
        }

        public OnlineWindow(AppState state, Window owner, Action<string> onLibraryChanged, string initialSource)
        {
            _state = state;
            _owner = owner;
            _onLibraryChanged = onLibraryChanged;
            if (initialSource == "nexus" || initialSource == "updates") _source = initialSource;
            else _source = "gb";
            var asm = Assembly.GetExecutingAssembly();
            using (var s = asm.GetManifestResourceStream("OnlineUI.xaml"))
            {
                if (s == null) throw new Exception("缺少界面资源 OnlineUI.xaml");
                _win = (Window)System.Windows.Markup.XamlReader.Load(s);
            }
            SetupWindow();
            BindControls();
            AttachEvents();
            _suppressSort = true;
            try
            {
                if (_source == "nexus") TabNexus.IsChecked = true;
                else if (_source == "updates") TabUpdates.IsChecked = true;
                else TabGameBanana.IsChecked = true;
            }
            finally { _suppressSort = false; }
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
            TabUpdates = F<RadioButton>("TabUpdates");
            HeaderTitle = F<TextBlock>("HeaderTitle");
            HeaderSubtitle = F<TextBlock>("HeaderSubtitle");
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
            TabUpdates.Checked += async (s, e) =>
            {
                if (_source == "updates" || _busy) return;
                await SwitchSourceAsync("updates");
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
                else if (_source == "updates") SortAndRefreshUpdates();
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
            BtnDownload.Click += async (s, e) =>
            {
                if (_source == "updates") await UpdateSelectedAsync();
                else await DownloadSelectedAsync();
            };
            BtnTranslate.Click += async (s, e) => await ToggleTranslationAsync();
            ChkAutoEnable.Click += (s, e) => { };
            ChkShowAdult.Click += (s, e) => HandleShowAdultToggle();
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
            else if (_source == "updates")
            {
                items.Add(new SortOption { Key = "update", Label = "可更新优先" });
                items.Add(new SortOption { Key = "name", Label = "名称 A-Z" });
                items.Add(new SortOption { Key = "source", Label = "按来源排序" });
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
                if (o != null) return o.Key;
                if (_source == "gb") return "Generic_MostDownloaded";
                if (_source == "updates") return "update";
                return "latest_added";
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
            bool updates = _source == "updates";
            NexusBar.Visibility = _source == "nexus" ? Visibility.Visible : Visibility.Collapsed;
            BtnOpenSite.Visibility = updates ? Visibility.Collapsed : Visibility.Visible;
            if (updates)
            {
                if (!_uiWasUpdates)
                {
                    _suppressAdultToggle = true;
                    try { ChkShowAdult.IsChecked = false; }
                    finally { _suppressAdultToggle = false; }
                    _onlyUpdates = false;
                }
                ChkShowAdult.Content = "仅显示可更新";
                ChkShowAdult.ToolTip = "默认显示全部已安装 Mod；勾选后只显示有新版本或可重新下载的 Mod";
                HeaderTitle.Text = "可更新 Mod";
                HeaderSubtitle.Text = "检查已拥有的 Mod 是否有新版本，并直接从来源网站下载、覆盖更新（保留启用状态）";
                _win.Title = "可更新 Mod - 白银之城 Mod 管理器";
                if (SearchPlaceholder != null) SearchPlaceholder.Text = "搜索已安装 Mod / 作者 / 来源…";
                BtnRefresh.Content = "重新检查更新";
            }
            else
            {
                if (_uiWasUpdates)
                {
                    _suppressAdultToggle = true;
                    try { ChkShowAdult.IsChecked = false; }
                    finally { _suppressAdultToggle = false; }
                    _showAdult = false;
                    _onlyUpdates = false;
                }
                ChkShowAdult.Content = "显示 R18 / 成人内容";
                ChkShowAdult.ToolTip = "默认隐藏第三方网站标记为成人 / 敏感（warn / hide）的 Mod；勾选后需确认已年满 18 周岁";
                HeaderTitle.Text = "在线获取 Mod";
                HeaderSubtitle.Text = "从 GameBanana / Nexus Mods 搜索《白银之城》Mod，一键下载并导入 Mod 库";
                _win.Title = "在线获取 Mod - 白银之城 Mod 管理器";
                SearchPlaceholder.Text = "搜索 Mod 名称 / 作者 / 分类…";
                BtnRefresh.Content = "刷新列表";
            }
            BtnOpenSite.Content = _source == "gb" ? "打开 GameBanana" : "打开 Nexus 页面";
            _uiWasUpdates = updates;
            UpdateDownloadState();
        }

        private async Task SwitchSourceAsync(string src)
        {
            _source = src;
            _loadToken++;
            SetupSortOptions();
            UpdateSourceBar();
            ClearResults(src == "updates" ? "正在检查已安装 Mod 的更新…" : "正在加载…");
            await LoadCurrentSourceAsync(true);
        }

        private async Task LoadCurrentSourceAsync(bool force)
        {
            if (_source == "gb") await LoadGameBananaListAsync(force);
            else if (_source == "updates") await LoadUpdatesAsync(force);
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
            else if (_source == "updates") await LoadUpdatesAsync(true);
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

        private async Task LoadUpdatesAsync(bool force)
        {
            if (_busy) return;
            int token = ++_loadToken;
            SetBusy(true, "正在检查已安装 Mod 的更新…");
            ClearResults("正在检查更新，请稍候…");
            try
            {
                var mods = await Task.Run(() => ModService.ScanLibrary(_state));
                Action<int, int, string> prog = (done, total, name) =>
                {
                    _win.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (token != _loadToken) return;
                        SetStatus("正在检查更新：" + done + " / " + total + "（" + name + "）");
                    }));
                };
                var list = await OnlineService.CheckUpdatesAsync(mods, (_state.NexusApiKey ?? "").Trim(), prog);
                if (token != _loadToken) return;
                SortUpdates(list);
                BindAll(list);
                int can = 0;
                foreach (var m in list) if (m.CanUpdate) can++;
                SetStatus("检查完成：共 " + list.Count + " 个已安装 Mod，其中 " + can + " 个可更新");
            }
            catch (Exception ex)
            {
                if (token == _loadToken)
                {
                    ListEmptyText.Text = "检查更新失败：\n" + ex.Message + "\n\n请检查网络连接后点击「重新检查更新」重试。";
                    ListEmptyText.Visibility = Visibility.Visible;
                    SetStatus("检查更新失败：" + ex.Message);
                }
            }
            finally
            {
                if (token == _loadToken) SetBusy(false, null);
            }
        }

        private void SortUpdates(List<OnlineMod> list)
        {
            if (list == null) return;
            string key = SelectedSortKey;
            list.Sort((a, b) =>
            {
                if (a == null && b == null) return 0;
                if (a == null) return 1;
                if (b == null) return -1;
                if (key == "update")
                {
                    int ra = UpdateRank(a);
                    int rb = UpdateRank(b);
                    if (ra != rb) return ra.CompareTo(rb);
                }
                else if (key == "source")
                {
                    int c = string.Compare(a.Source ?? "", b.Source ?? "", StringComparison.OrdinalIgnoreCase);
                    if (c != 0) return c;
                }
                return string.Compare(a.Name ?? "", b.Name ?? "", StringComparison.CurrentCultureIgnoreCase);
            });
        }

        private static int UpdateRank(OnlineMod m)
        {
            if (m.CanUpdate) return 0;
            if (m.UpdateStatus == "检查失败") return 1;
            if (m.UpdateStatus == "已是最新") return 2;
            return 3;
        }

        private void SortAndRefreshUpdates()
        {
            if (_source != "updates" || _all == null) return;
            var copy = new List<OnlineMod>(_all);
            SortUpdates(copy);
            BindAll(copy);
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
            if (_source != "updates") RefreshOwnedKeys();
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

        private void HandleShowAdultToggle()
        {
            if (ChkShowAdult == null || _suppressAdultToggle) return;
            if (_source == "updates")
            {
                _onlyUpdates = ChkShowAdult.IsChecked == true;
                ApplyFilter();
                SetStatus(_onlyUpdates ? "仅显示可更新的 Mod" : "显示全部已安装 Mod 的检查结果");
                return;
            }
            HandleAdultToggle();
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

        private static string NormalizeOwnedName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            var sb = new StringBuilder();
            foreach (char c in name.ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(c)) sb.Append(c);
            }
            return sb.ToString();
        }

        private static string OwnedSourceKey(string source)
        {
            if (string.IsNullOrEmpty(source)) return "";
            string s = source.ToLowerInvariant();
            if (s.Contains("gamebanana")) return "gamebanana";
            if (s.Contains("nexus")) return "nexus";
            return s;
        }

        private void RefreshOwnedKeys()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var m in ModService.ScanLibrary(_state))
                {
                    if (m == null) continue;
                    string id = (m.SourceId ?? "").Trim();
                    string src = OwnedSourceKey(m.Source);
                    if (id.Length > 0 && src.Length > 0)
                        set.Add("id|" + src + "|" + id);
                    string n = NormalizeOwnedName(m.Name);
                    if (n.Length > 0) set.Add("name|" + n);
                }
            }
            catch { }
            _ownedKeys = set;
        }

        private bool IsOwnedOnline(OnlineMod m)
        {
            if (m == null || _source == "updates") return false;
            string src = OwnedSourceKey(m.Source);
            string id = (m.Id ?? "").Trim();
            if (id.Length > 0 && src.Length > 0 && _ownedKeys.Contains("id|" + src + "|" + id))
                return true;
            string n = NormalizeOwnedName(m.Name);
            return n.Length > 0 && _ownedKeys.Contains("name|" + n);
        }

        private void ApplyFilter()
        {
            if (_view == null) return;
            _view.Refresh();
            int visible = 0;
            foreach (var o in _view) visible++;
            bool updates = _source == "updates";
            int hiddenAdult = 0;
            int hiddenOwned = 0;
            int can = 0;
            if (!updates && _all != null)
            {
                foreach (var m in _all)
                {
                    if (m == null) continue;
                    if (m.IsAdult && !_showAdult) hiddenAdult++;
                    else if (IsOwnedOnline(m)) hiddenOwned++;
                }
            }
            if (updates)
            {
                if (_all != null) foreach (var m in _all) if (m != null && m.CanUpdate) can++;
                CountText.Text = "显示 " + visible + " / " + _all.Count + " 个已安装 Mod（可更新 " + can + " 个）";
            }
            else
            {
                var hiddenParts = new List<string>();
                if (hiddenAdult > 0) hiddenParts.Add(hiddenAdult + " 个成人/敏感 Mod");
                if (hiddenOwned > 0) hiddenParts.Add(hiddenOwned + " 个已拥有 Mod");
                CountText.Text = "显示 " + visible + " / " + _all.Count + " 个 Mod"
                    + (hiddenParts.Count > 0 ? "（已隐藏 " + string.Join("，", hiddenParts.ToArray()) + "）" : "");
            }
            if (visible == 0)
            {
                string q = SearchBox.Text != null ? SearchBox.Text.Trim() : "";
                if (updates)
                {
                    if (_onlyUpdates && can > 0)
                        ListEmptyText.Text = "没有匹配「" + q + "」的可更新 Mod\n\n可换个关键词，或取消勾选「仅显示可更新」查看全部检查结果。";
                    else if (_onlyUpdates)
                        ListEmptyText.Text = "当前没有可更新的 Mod。\n\n所有已安装 Mod 都是最新版本、缺少来源信息，或检查失败。\n取消勾选上方「仅显示可更新」可查看全部 Mod 的检查结果。";
                    else
                        ListEmptyText.Text = string.IsNullOrEmpty(q) ? "Mod 库中没有已安装的 Mod" : "没有匹配「" + q + "」的已安装 Mod";
                }
                else if (hiddenAdult > 0 && hiddenOwned > 0 && string.IsNullOrEmpty(q))
                    ListEmptyText.Text = "已隐藏全部 " + hiddenAdult + " 个成人 / 敏感 Mod 和 " + hiddenOwned + " 个已拥有的 Mod。\n\n已拥有的 Mod 可到「可更新 Mod」页面查看；如需查看成人内容，请勾选上方「显示 R18 / 成人内容」并确认您已年满 18 周岁。";
                else if (hiddenAdult > 0 && hiddenOwned > 0)
                    ListEmptyText.Text = "没有匹配「" + q + "」的新 Mod\n（另有 " + hiddenAdult + " 个成人 / 敏感 Mod、" + hiddenOwned + " 个已拥有 Mod 已隐藏）";
                else if (hiddenAdult > 0 && string.IsNullOrEmpty(q))
                    ListEmptyText.Text = "已按安全设置隐藏全部 " + hiddenAdult + " 个成人 / 敏感 Mod。\n\n如需查看，请勾选上方「显示 R18 / 成人内容」并确认您已年满 18 周岁。";
                else if (hiddenAdult > 0)
                    ListEmptyText.Text = "没有匹配「" + q + "」的 Mod\n（另有 " + hiddenAdult + " 个成人 / 敏感 Mod 已隐藏）";
                else if (hiddenOwned > 0 && string.IsNullOrEmpty(q))
                    ListEmptyText.Text = "已隐藏全部 " + hiddenOwned + " 个已拥有的 Mod。\n\n已拥有的 Mod 可到「可更新 Mod」页面查看，或回到主界面查看 Mod 库。";
                else if (hiddenOwned > 0)
                    ListEmptyText.Text = "没有匹配「" + q + "」的新 Mod\n（另有 " + hiddenOwned + " 个已拥有 Mod 已隐藏）";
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
            if (_source == "updates")
            {
                if (_onlyUpdates && !m.CanUpdate) return false;
            }
            else
            {
                if (m.IsAdult && !_showAdult) return false;
                if (IsOwnedOnline(m)) return false;
            }
            string q = SearchBox != null && SearchBox.Text != null ? SearchBox.Text.Trim() : "";
            if (q.Length == 0) return true;
            string hay = ((m.Name ?? "") + " " + (m.Author ?? "") + " " + (m.Category ?? "") + " "
                + (m.Version ?? "") + " " + (m.InstalledVersion ?? "") + " " + (m.Summary ?? "") + " "
                + (m.Source ?? "") + " " + (m.UpdateStatus ?? "")).ToLowerInvariant();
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
                if (_source == "updates")
                {
                    if (token == _detailToken && ReferenceEquals(_selected, mod)) ShowDetailLoaded(mod);
                    return;
                }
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
            bool updates = _source == "updates";
            DetailTitle.Text = string.IsNullOrEmpty(mod.Name) ? "未命名 Mod" : mod.Name;
            DetailMeta.Text = JoinMeta(mod);
            DetailStats.Text = mod.StatsLine ?? "";
            ApplyDescription(mod, !updates);
            FileCombo.ItemsSource = mod.Files;
            FileCombo.SelectedIndex = mod.Files != null && mod.Files.Count > 0 ? 0 : -1;
            FileCombo.IsEnabled = mod.Files != null && mod.Files.Count > 0;
            if (updates)
            {
                DownloadHint.Text = string.IsNullOrEmpty(mod.UpdateNote)
                    ? "正在检查版本信息…" : mod.UpdateNote;
                BtnDownload.Content = mod.CanUpdate ? "更新此 Mod" : "无需更新";
            }
            else
            {
                DownloadHint.Text = _source == "gb"
                    ? (mod.Files.Count > 0 ? "支持 zip / 7z / rar，下载后自动解压并导入 Mod 库" : "正在读取文件列表…")
                    : "免费账号无法 API 直链下载：请点「打开网页」手动下载，再用「导入本地压缩包」";
                BtnDownload.Content = _source == "gb" ? "下载并导入 Mod" : "下载并导入（API）";
            }
            BtnOpenPage.IsEnabled = true;
            UpdateDownloadState();

            int token = _detailToken;
            LoadDetailImageAsync(mod, token);
        }

        private void ShowDetailLoaded(OnlineMod mod)
        {
            bool updates = _source == "updates";
            DetailTitle.Text = string.IsNullOrEmpty(mod.Name) ? "未命名 Mod" : mod.Name;
            DetailMeta.Text = JoinMeta(mod);
            DetailStats.Text = mod.StatsLine ?? "";
            ApplyDescription(mod, false);
            FileCombo.ItemsSource = mod.Files;
            FileCombo.SelectedIndex = mod.Files != null && mod.Files.Count > 0 ? 0 : -1;
            FileCombo.IsEnabled = !_busy && mod.Files != null && mod.Files.Count > 0;
            if (updates)
            {
                DownloadHint.Text = string.IsNullOrEmpty(mod.UpdateNote)
                    ? "请选择要下载的更新文件。" : mod.UpdateNote;
                BtnDownload.Content = mod.CanUpdate ? "更新此 Mod" : "无需更新";
            }
            else if (_source == "gb")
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
            if (mod.IsUpdateItem)
            {
                if (!string.IsNullOrWhiteSpace(mod.AuthorLine)) parts.Add(mod.AuthorLine);
                if (!string.IsNullOrWhiteSpace(mod.MetaLine)) parts.Add(mod.MetaLine);
                return string.Join(" · ", parts.ToArray());
            }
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
            DetailDesc.Text = _source == "updates"
                ? "从左侧选择一个已安装的 Mod，即可查看已安装版本与来源最新版本，并直接下载覆盖更新。"
                : "从左侧选择一个 Mod，即可查看它的介绍、文件列表并下载导入。在 Nexus Mods 页还可以把手动下载的压缩包用上方「导入本地压缩包」导入。";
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
            if (!string.IsNullOrEmpty(mod.LocalPreviewPath))
            {
                var localBmp = ModService.LoadBitmap(mod.LocalPreviewPath, 1280);
                if (localBmp != null && token == _detailToken && ReferenceEquals(_selected, mod))
                {
                    DetailImage.Source = localBmp;
                    DetailImage.Visibility = Visibility.Visible;
                    DetailImagePlaceholder.Visibility = Visibility.Collapsed;
                    return;
                }
            }
            string url = !string.IsNullOrEmpty(mod.PreviewUrl) ? mod.PreviewUrl : mod.ThumbUrl;
            if (string.IsNullOrEmpty(url))
            {
                DetailImagePlaceholder.Text = "该 Mod 暂无预览图";
                return;
            }
            try
            {
                if (url.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
                {
                    string localPath = null;
                    try { localPath = new Uri(url).LocalPath; } catch { }
                    var localBmp = ModService.LoadBitmap(localPath, 1280);
                    if (localBmp != null && token == _detailToken && ReferenceEquals(_selected, mod))
                    {
                        DetailImage.Source = localBmp;
                        DetailImage.Visibility = Visibility.Visible;
                        DetailImagePlaceholder.Visibility = Visibility.Collapsed;
                        return;
                    }
                }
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
            if (_source == "updates")
            {
                bool can = _selected != null && _selected.CanUpdate && file != null;
                BtnDownload.IsEnabled = !_busy && can;
                BtnOpenPage.IsEnabled = !_busy && _selected != null && !string.IsNullOrEmpty(_selected.ProfileUrl);
                BtnDownload.Content = _selected != null && _selected.CanUpdate ? "更新此 Mod" : "无需更新";
                return;
            }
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
                string version = !string.IsNullOrWhiteSpace(mod.Version) ? mod.Version : ((file.Version ?? "").Trim());
                string link = mod.ProfileUrl ?? "";
                string desc = mod.Description ?? mod.Summary ?? "";
                string src = _source == "gb" ? "GameBanana" : "Nexus";
                string srcId = mod.Id ?? "";
                long updatedUnix = mod.UpdatedUnix;
                string fileId = file.Id ?? "";
                string fileName = file.FileName ?? "";
                string finalName = await Task.Run(() => ModService.ImportArchiveAsMod(
                    _state, tempFile, cleanName, author, version, link, desc, src, srcId,
                    previewBytes, overwrite, null, updatedUnix, fileId, fileName));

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
                if (overwrite && _state.Enabled.Any(x => string.Equals(x, finalName, StringComparison.OrdinalIgnoreCase)))
                {
                    _state.PendingUpdate = true;
                    ModService.SaveState(_state);
                }
                if (_onLibraryChanged != null) _onLibraryChanged(finalName);
                string msg = "下载并导入成功！\n\n已导入到 Mod 库：" + finalName
                    + (autoEnable ? "\n已自动启用，请回到主界面点击「应用更改」使其生效。" : "\n请回到主界面启用它，再点击「应用更改」使其生效。");
                SetStatus("已导入 Mod 库：" + finalName + (autoEnable ? "（已启用，等待应用更改）" : "（尚未启用）"));
                MessageBox.Show(_win, msg, "在线获取 Mod", MessageBoxButton.OK, MessageBoxImage.Information);
                RefreshOwnedKeys();
                ApplyFilter();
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

        private async Task UpdateSelectedAsync()
        {
            if (_busy || _selected == null) return;
            var mod = _selected;
            if (!mod.CanUpdate)
            {
                MessageBox.Show(_win, "当前选中的 Mod 没有可用更新。", "可更新 Mod", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var file = FileCombo.SelectedItem as DownloadFile;
            if (file == null)
            {
                MessageBox.Show(_win, "请先选择一个要下载的更新文件。", "可更新 Mod", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            string folderName = Path.GetFileName((mod.ModDir ?? "").TrimEnd('\\'));
            if (string.IsNullOrEmpty(folderName)) folderName = mod.Name;
            string dest = Path.Combine(_state.LibraryDir, folderName);
            if (!Directory.Exists(dest))
            {
                MessageBox.Show(_win, "在 Mod 库中找不到要更新的文件夹：\n\n" + dest + "\n\n请回到主界面刷新 Mod 库后重试。", "可更新 Mod", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            string apiKey = (_state.NexusApiKey ?? "").Trim();
            if (mod.Source == "Nexus" && apiKey.Length == 0)
            {
                MessageBox.Show(_win, "请先填写 Nexus Mods API Key 并点击「保存并加载」。", "需要 API Key", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string installedText = OnlineService.VersionText(mod.InstalledVersion);
            string latestText = OnlineService.VersionText(!string.IsNullOrWhiteSpace(mod.Version) ? mod.Version : file.Version);
            var confirm = MessageBox.Show(_win,
                "确定更新这个 Mod 吗？\n\n"
                + "Mod：" + folderName + "\n"
                + "已安装：" + installedText + "\n"
                + "来源最新：" + latestText + "\n"
                + "更新文件：" + (file.FileName ?? file.DisplayText ?? "") + "\n\n"
                + "将下载所选文件并覆盖 Mod 库中的现有文件夹；启用状态会保留。",
                "更新 Mod", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;

            string tempDir = Path.Combine(Path.GetTempPath(), "SPMM_update_dl_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            string ext = Path.GetExtension(file.FileName);
            if (string.IsNullOrEmpty(ext) || ext.Length > 10) ext = ".zip";
            string tempFile = Path.Combine(tempDir, "update" + ext.ToLowerInvariant());
            SetBusy(true, "准备更新 " + folderName + "…");
            DownloadProgress.Visibility = Visibility.Visible;
            DownloadProgress.IsIndeterminate = false;
            DownloadProgress.Value = 0;
            try
            {
                string dlUrl = file.Url;
                if (mod.Source == "Nexus")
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
                            "Nexus Mods 免费账号无法通过 API 直接下载更新文件。\n\n是否现在打开该 Mod 的下载页面？\n下载压缩包后，可在「在线获取 Mod」窗口用「导入本地压缩包」导入，再按提示覆盖。\n\n" + ex.Message,
                            "需要手动下载", MessageBoxButton.YesNo, MessageBoxImage.Information);
                        if (r == MessageBoxResult.Yes) OpenUrl((mod.ProfileUrl ?? "") + "?tab=files");
                        return;
                    }
                }
                if (string.IsNullOrWhiteSpace(dlUrl)) throw new Exception("没有可用的下载地址");

                SetStatus("正在下载更新：" + folderName);
                Action<long, long> prog = (done, total) =>
                {
                    _win.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (total > 0)
                        {
                            double pct = Math.Min(100.0, done * 100.0 / total);
                            DownloadProgress.IsIndeterminate = false;
                            DownloadProgress.Value = pct;
                            SetStatus("正在下载更新：" + folderName + "  " + ModService.FormatSize(done) + " / " + ModService.FormatSize(total) + "（" + pct.ToString("0") + "%）");
                        }
                        else
                        {
                            DownloadProgress.IsIndeterminate = true;
                            SetStatus("正在下载更新：" + folderName + "  " + ModService.FormatSize(done));
                        }
                    }));
                };
                await OnlineService.DownloadFileAsync(dlUrl, tempFile, prog);
                DownloadProgress.IsIndeterminate = false;
                DownloadProgress.Value = 100;

                SetStatus("下载完成，正在读取预览图…");
                byte[] previewBytes = null;
                string previewUrl = !string.IsNullOrEmpty(mod.PreviewUrl) ? mod.PreviewUrl : mod.ThumbUrl;
                if (!string.IsNullOrEmpty(previewUrl)
                    && previewUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                {
                    try { previewBytes = await OnlineService.DownloadBytesAsync(previewUrl, 6 * 1024 * 1024); }
                    catch { }
                }

                SetStatus("正在解压并替换旧版本…");
                DownloadProgress.IsIndeterminate = true;
                string author = mod.Author ?? "";
                string version = !string.IsNullOrWhiteSpace(file.Version) ? file.Version : (mod.Version ?? "");
                string link = mod.ProfileUrl ?? "";
                string desc = mod.Description ?? mod.Summary ?? "";
                string src = mod.Source ?? "";
                string srcId = mod.Id ?? "";
                long updatedUnix = mod.UpdatedUnix;
                string fileId = file.Id ?? "";
                string fileName = file.FileName ?? "";
                string finalName = await Task.Run(() => ModService.UpdateModFromArchive(
                    _state, tempFile, folderName, author, version, link, desc, src, srcId,
                    previewBytes, updatedUnix, fileId, fileName));

                bool enabled = _state.Enabled.Any(x => string.Equals(x, finalName, StringComparison.OrdinalIgnoreCase));
                if (enabled)
                {
                    _state.PendingUpdate = true;
                    ModService.SaveState(_state);
                }

                mod.InstalledVersion = version;
                mod.Version = version;
                mod.CanUpdate = false;
                mod.UpdateStatus = "已是最新";
                mod.UpdateNote = "已在 " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " 更新到 " + OnlineService.VersionText(version) + "。";
                mod.MetaLine = "已安装 " + OnlineService.VersionText(version) + " → 来源最新 " + OnlineService.VersionText(version) + " · 刚刚更新";
                mod.StatsLine = "已是最新 · 当前 " + OnlineService.VersionText(version);
                mod.Raise("AuthorLine");
                mod.Raise("MetaLine");
                mod.Raise("StatsLine");
                if (_onLibraryChanged != null) _onLibraryChanged(finalName);

                string tail = enabled
                    ? "该 Mod 处于启用状态，请回到主界面点击「应用更改」使新版本写入 AuroraMods。"
                    : "该 Mod 处于停用状态，启用后点击「应用更改」即可使用新版本。";
                SetStatus("更新完成：" + finalName + " → " + OnlineService.VersionText(version));
                MessageBox.Show(_win,
                    "更新成功！\n\nMod：" + finalName + "\n版本：" + OnlineService.VersionText(version) + "\n\n" + tail,
                    "可更新 Mod", MessageBoxButton.OK, MessageBoxImage.Information);

                ApplyFilter();
                if (_selected == mod && !FilterPredicate(mod))
                {
                    _selected = null;
                    ShowDetailEmpty();
                }
            }
            catch (NexusAuthException ex)
            {
                SetStatus(ex.Message);
                MessageBox.Show(_win, ex.Message, "Nexus Mods", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                SetStatus("更新失败：" + ex.Message);
                MessageBox.Show(_win, "更新失败：\n\n" + ex.Message + "\n\n旧版本仍保留在 Mod 库中，未被删除。", "可更新 Mod", MessageBoxButton.OK, MessageBoxImage.Error);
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
                    RefreshOwnedKeys();
                    ApplyFilter();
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
            TabUpdates.IsEnabled = !busy;
            SortCombo.IsEnabled = !busy;
            ResultList.IsHitTestVisible = !busy;
            ResultList.Focusable = !busy;
            ResultList.IsTabStop = !busy;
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
            if (_source == "updates")
            {
                if (_selected != null) OpenUrl(_selected.ProfileUrl);
                return;
            }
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