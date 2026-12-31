using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using Ellipse = System.Windows.Shapes.Ellipse;
using System.Windows.Shell;
using System.Windows.Threading;

namespace SilverPalaceModManager
{
    public class MainWindow
    {
        private Window _win;
        private readonly AppState _state;
        private List<ModItem> _mods = new List<ModItem>();
        private ICollectionView _view;
        private ModItem _selected;
        private int _filter = 0;
        private bool _busy = false;
        private bool _syncingToggles = false;
        private DispatcherTimer _timer;

        private TextBox SearchBox;
        private TextBlock SearchPlaceholder;
        private Button BtnOnline, BtnUpdates, BtnImport, BtnOpenLib, BtnApply, BtnMin, BtnMax, BtnClose;
        private TextBlock ApplyText, LibCountText, PendingText, StatusText, GameStatus;
        private Ellipse StatusDot, GameDot;
        private RadioButton ChipAll, ChipOn, ChipOff;
        private Button BtnEnableAll, BtnDisableAll;
        private ListBox ModList;
        private StackPanel EmptyHint;
        private Image DetailImage;
        private Border PreviewEmpty, ImageHint, BtnFullscreen, DetailStatusBadge, DetailConflictBadge, WarnBox;
        private StackPanel LinkRow;
        private TextBlock DetailTitle, DetailStatusText, DetailTypeText, DetailMeta, DetailDesc, WarnText, DetailFiles, DetailPath, DetailLink;
        private Button BtnToggleDetail, BtnOpenFolder, BtnDelete;
        private FrameworkElement TopBar, RootGrid, PreviewHost;
        private ScrollViewer DetailScroll;
        private ScaleTransform _imgScale;
        private TranslateTransform _imgTrans;

        private double _zoom = 1.0;
        private Point _pan = new Point(0, 0);
        private bool _dragging;
        private Point _dragStartPix;
        private Point _panStart;

        // 颜色
        private static readonly Brush AccentBrush = MakeBrush(0xE8, 0xB4, 0x4C);
        private static readonly Brush AccentFgBrush = MakeBrush(0x1A, 0x13, 0x05);
        private static readonly Brush DarkBadgeBrush = MakeBrush(0x1C, 0x24, 0x35);
        private static readonly Brush TextSecondaryBrush = MakeBrush(0xA3, 0xAE, 0xC2);
        private static readonly Brush GreenBrush = MakeBrush(0x34, 0xD3, 0x99);
        private static readonly Brush YellowBrush = MakeBrush(0xFB, 0xBF, 0x24);
        private static readonly Brush RedBrush = MakeBrush(0xF8, 0x71, 0x71);

        private static Brush MakeBrush(byte r, byte g, byte b)
        {
            var br = new SolidColorBrush(Color.FromRgb(r, g, b));
            br.Freeze();
            return br;
        }

        public Window WpfWindow { get { return _win; } }

        public MainWindow(AppState state)
        {
            _state = state;
            var asm = Assembly.GetExecutingAssembly();
            using (var s = asm.GetManifestResourceStream("UI.xaml"))
            {
                if (s == null) throw new Exception("缺少界面资源 UI.xaml");
                _win = (Window)System.Windows.Markup.XamlReader.Load(s);
            }
            SetupWindow();
            BindControls();
            AttachEvents();

            ReloadLibrary(null);
            UpdateGameStatus();
            SetStatus("就绪 · 在右侧可预览 Mod 模型图（滚轮缩放 / 双击全屏）", true);

            _timer = new DispatcherTimer();
            _timer.Interval = TimeSpan.FromSeconds(2);
            _timer.Tick += (s, e) => { UpdateGameStatus(); };
            _timer.Start();
        }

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
            double w = Math.Min(Math.Max(_state.WindowWidth, 1120), Math.Max(1120, wa.Width - 20));
            double h = Math.Min(Math.Max(_state.WindowHeight, 700), Math.Max(700, wa.Height - 20));
            _win.Width = w;
            _win.Height = h;

            _win.StateChanged += (s, e) =>
            {
                if (_win.WindowState == WindowState.Maximized)
                {
                    RootGrid.Margin = new Thickness(7);
                    BtnMax.Content = "\uE923";
                }
                else
                {
                    RootGrid.Margin = new Thickness(0);
                    BtnMax.Content = "\uE922";
                }
            };
            _win.Closing += Window_Closing;
        }

        private void BindControls()
        {
            TopBar = F<FrameworkElement>("TopBar");
            RootGrid = F<FrameworkElement>("RootGrid");
            SearchBox = F<TextBox>("SearchBox");
            SearchPlaceholder = F<TextBlock>("SearchPlaceholder");
            BtnOnline = F<Button>("BtnOnline");
            BtnUpdates = F<Button>("BtnUpdates");
            BtnImport = F<Button>("BtnImport");
            BtnOpenLib = F<Button>("BtnOpenLib");
            BtnApply = F<Button>("BtnApply");
            ApplyText = F<TextBlock>("ApplyText");
            BtnMin = F<Button>("BtnMin");
            BtnMax = F<Button>("BtnMax");
            BtnClose = F<Button>("BtnClose");
            LibCountText = F<TextBlock>("LibCountText");
            ChipAll = F<RadioButton>("ChipAll");
            ChipOn = F<RadioButton>("ChipOn");
            ChipOff = F<RadioButton>("ChipOff");
            BtnEnableAll = F<Button>("BtnEnableAll");
            BtnDisableAll = F<Button>("BtnDisableAll");
            ModList = F<ListBox>("ModList");
            EmptyHint = F<StackPanel>("EmptyHint");
            DetailImage = F<Image>("DetailImage");
            PreviewHost = F<FrameworkElement>("PreviewHost");
            PreviewEmpty = F<Border>("PreviewEmpty");
            ImageHint = F<Border>("ImageHint");
            BtnFullscreen = F<Border>("BtnFullscreen");
            DetailTitle = F<TextBlock>("DetailTitle");
            DetailStatusBadge = F<Border>("DetailStatusBadge");
            DetailStatusText = F<TextBlock>("DetailStatusText");
            DetailTypeText = F<TextBlock>("DetailTypeText");
            DetailConflictBadge = F<Border>("DetailConflictBadge");
            DetailMeta = F<TextBlock>("DetailMeta");
            DetailDesc = F<TextBlock>("DetailDesc");
            WarnBox = F<Border>("WarnBox");
            WarnText = F<TextBlock>("WarnText");
            DetailFiles = F<TextBlock>("DetailFiles");
            DetailPath = F<TextBlock>("DetailPath");
            LinkRow = F<StackPanel>("LinkRow");
            DetailLink = F<TextBlock>("DetailLink");
            BtnToggleDetail = F<Button>("BtnToggleDetail");
            BtnOpenFolder = F<Button>("BtnOpenFolder");
            BtnDelete = F<Button>("BtnDelete");
            DetailScroll = F<ScrollViewer>("DetailScroll");
            StatusDot = F<Ellipse>("StatusDot");
            StatusText = F<TextBlock>("StatusText");
            PendingText = F<TextBlock>("PendingText");
            GameDot = F<Ellipse>("GameDot");
            GameStatus = F<TextBlock>("GameStatus");

            var tg = DetailImage.RenderTransform as TransformGroup;
            if (tg != null && tg.Children.Count >= 2)
            {
                _imgScale = tg.Children[0] as ScaleTransform;
                _imgTrans = tg.Children[1] as TranslateTransform;
            }
        }

        private void AttachEvents()
        {
            TopBar.MouseLeftButtonDown += TitleBar_MouseDown;
            BtnMin.Click += (s, e) => { _win.WindowState = WindowState.Minimized; };
            BtnMax.Click += (s, e) => ToggleMaximize();
            BtnClose.Click += (s, e) => { _win.Close(); };

            BtnOnline.Click += (s, e) => OpenOnlineWindow();
            BtnUpdates.Click += (s, e) => OpenUpdatesWindow();
            BtnImport.Click += (s, e) => ImportFolderDialog();
            BtnOpenLib.Click += (s, e) => ModService.OpenInExplorer(_state.LibraryDir);
            BtnApply.Click += (s, e) => DoApply();

            ChipAll.Checked += (s, e) => { _filter = 0; RefreshViewForFilter(); };
            ChipOn.Checked += (s, e) => { _filter = 1; RefreshViewForFilter(); };
            ChipOff.Checked += (s, e) => { _filter = 2; RefreshViewForFilter(); };

            BtnEnableAll.Click += (s, e) => SetAllEnabled(true);
            BtnDisableAll.Click += (s, e) => SetAllEnabled(false);

            SearchBox.TextChanged += (s, e) =>
            {
                SearchPlaceholder.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
                if (_view != null) RefreshViewForFilter();
            };

            ModList.SelectionChanged += ModList_SelectionChanged;
            ModList.AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler(ModToggle_Changed));
            ModList.AddHandler(ToggleButton.UncheckedEvent, new RoutedEventHandler(ModToggle_Changed));

            BtnToggleDetail.Click += (s, e) => ToggleSelected();
            BtnOpenFolder.Click += (s, e) => { if (_selected != null) ModService.OpenInExplorer(_selected.Dir); };
            BtnDelete.Click += (s, e) => DeleteSelected();

            DetailLink.MouseLeftButtonDown += (s, e) =>
            {
                if (_selected == null || string.IsNullOrEmpty(_selected.Link)) return;
                try
                {
                    if (_selected.Link.StartsWith("http://") || _selected.Link.StartsWith("https://"))
                        Process.Start(_selected.Link);
                }
                catch { }
            };

            BtnFullscreen.MouseLeftButtonDown += (s, e) => { e.Handled = true; OpenFullscreen(); };
            DetailImage.MouseWheel += DetailImage_MouseWheel;
            DetailImage.MouseLeftButtonDown += DetailImage_MouseLeftButtonDown;
            DetailImage.MouseMove += DetailImage_MouseMove;
            DetailImage.MouseLeftButtonUp += DetailImage_MouseLeftButtonUp;
            DetailImage.LostMouseCapture += (s, e) => { _dragging = false; };
            PreviewHost.SizeChanged += (s, e) => { ClampPan(); ApplyZoom(); };

            _win.AllowDrop = true;
            _win.PreviewDragOver += (s, e) =>
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effects = DragDropEffects.Copy;
                else e.Effects = DragDropEffects.None;
                e.Handled = true;
            };
            _win.Drop += (s, e) =>
            {
                var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (paths != null && paths.Length > 0) StartImport(paths);
                e.Handled = true;
            };

            _win.KeyDown += (s, e) =>
            {
                if (e.Key == Key.F5)
                {
                    if (!_busy)
                    {
                        ReloadLibrary(null);
                        SetStatus("已刷新 Mod 库", true);
                    }
                    e.Handled = true;
                }
                else if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
                {
                    SearchBox.Focus();
                    SearchBox.SelectAll();
                    e.Handled = true;
                }
            };
        }

        // ------------------------------------------------------------------ 窗口行为
        private void TitleBar_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            if (e.ClickCount == 2) { ToggleMaximize(); return; }
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                try { _win.DragMove(); } catch { }
            }
        }

        private void ToggleMaximize()
        {
            _win.WindowState = _win.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }

        private void Window_Closing(object sender, CancelEventArgs e)
        {
            if (_busy)
            {
                e.Cancel = true;
                MessageBox.Show(_win, "正在部署 Mod，请等待完成后再关闭窗口。", "请稍候", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (_win.WindowState == WindowState.Normal)
            {
                _state.WindowWidth = _win.Width;
                _state.WindowHeight = _win.Height;
            }
            ModService.SaveState(_state);
        }

        // ------------------------------------------------------------------ 数据加载与刷新
        private void ReloadLibrary(string selectName)
        {
            string want = selectName;
            if (want == null && _selected != null) want = _selected.Name;

            _mods = ModService.ScanLibrary(_state);
            _view = CollectionViewSource.GetDefaultView(_mods);
            _view.Filter = FilterPredicate;
            _view.SortDescriptions.Clear();
            _view.SortDescriptions.Add(new SortDescription("Group", ListSortDirection.Ascending));
            _view.SortDescriptions.Add(new SortDescription("Name", ListSortDirection.Ascending));
            ModList.ItemsSource = _view;

            UpdateConflicts();
            UpdateCounters();
            UpdateEmptyHint();

            if (want != null)
            {
                var hit = _mods.FirstOrDefault(m => string.Equals(m.Name, want, StringComparison.OrdinalIgnoreCase));
                if (hit != null && FilterPredicate(hit))
                {
                    ModList.SelectedItem = hit;
                    return;
                }
            }
            if (ModList.Items.Count > 0)
            {
                ModList.SelectedIndex = 0;
            }
            else
            {
                _selected = null;
                ShowDetailEmpty();
            }
        }

        private bool FilterPredicate(object obj)
        {
            var m = obj as ModItem;
            if (m == null) return false;
            if (_filter == 1 && !m.IsEnabledMod) return false;
            if (_filter == 2 && m.IsEnabledMod) return false;
            string q = SearchBox != null && SearchBox.Text != null ? SearchBox.Text.Trim() : "";
            if (q.Length > 0)
            {
                string hay = (m.Name + " " + m.Group + " " + m.Variant + " " + m.Author + " " + m.TypeLabel + " " + (m.Description ?? "")).ToLowerInvariant();
                foreach (var token in q.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (!hay.Contains(token.ToLowerInvariant())) return false;
                }
            }
            return true;
        }

        private void RefreshViewForFilter()
        {
            if (_view == null) return;
            bool prevSync = _syncingToggles;
            _syncingToggles = true;
            try
            {
                _view.Refresh();
                UpdateEmptyHint();
                if (_selected != null && (!_mods.Contains(_selected) || !FilterPredicate(_selected)))
                {
                    ModItem next = null;
                    foreach (var o in _view) { next = o as ModItem; if (next != null) break; }
                    if (next != null)
                    {
                        ModList.SelectedItem = next;
                    }
                    else
                    {
                        ModList.SelectedItem = null;
                        _selected = null;
                        ShowDetailEmpty();
                    }
                }
                else if (_selected != null && ModList.SelectedItem != _selected)
                {
                    try { ModList.SelectedItem = _selected; } catch { }
                }
            }
            finally { _syncingToggles = prevSync; }
        }

        private void UpdateEmptyHint()
        {
            if (EmptyHint == null || ModList == null) return;
            EmptyHint.Visibility = ModList.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void UpdateConflicts()
        {
            var groups = _mods.GroupBy(m => m.Group ?? "");
            foreach (var g in groups)
            {
                var on = g.Where(m => m.IsEnabledMod).ToList();
                bool conflict = on.Count > 1;
                string note = "";
                if (conflict)
                {
                    var names = on.Select(x => x.Name).ToArray();
                    note = string.Format("同一角色 / 分组「{0}」已同时启用 {1} 个 Mod：\n{2}\n\n它们通常会修改同一套角色模型资源并互相覆盖，建议只保留其中一个。", g.Key, on.Count, string.Join("、", names));
                }
                foreach (var m in g)
                {
                    m.HasConflict = conflict && m.IsEnabledMod;
                    m.ConflictNote = note;
                }
            }
        }

        private int ComputePending(out int extras)
        {
            int pending = 0;
            extras = 0;
            string aurora = ModService.AuroraModsPath(_state.GameRoot);
            var names = new HashSet<string>(_mods.Select(m => m.Name), StringComparer.OrdinalIgnoreCase);
            var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (aurora != null && Directory.Exists(aurora))
            {
                try
                {
                    foreach (var e in Directory.GetFileSystemEntries(aurora))
                    {
                        string fn = Path.GetFileName(e);
                        if (names.Contains(fn) && Directory.Exists(e)) present.Add(fn);
                        else extras++;
                    }
                }
                catch { }
            }
            foreach (var m in _mods)
            {
                bool isPresent = present.Contains(m.Name);
                m.Deployed = isPresent;
                if (m.IsEnabledMod != isPresent) pending++;
            }
            if (_state.PendingUpdate) pending++;
            return pending + extras;
        }

        private void UpdateCounters()
        {
            int total = _mods.Count;
            int on = _mods.Count(m => m.IsEnabledMod);
            LibCountText.Text = string.Format("共 {0} 个 · 已启用 {1} · 已停用 {2}", total, on, total - on);

            int extras;
            int pending = ComputePending(out extras);
            if (pending > 0)
            {
                PendingText.Text = string.Format("有 {0} 项更改待应用", pending);
                PendingText.Foreground = YellowBrush;
                ApplyText.Text = string.Format("应用更改 ({0})", pending);
            }
            else
            {
                PendingText.Text = "已同步";
                PendingText.Foreground = GreenBrush;
                ApplyText.Text = "重新部署";
            }
            PendingText.ToolTip = extras > 0
                ? string.Format("AuroraMods 中还有 {0} 个不属于 Mod 库的外部项目，应用时会被一并清理", extras)
                : "以 Mod 库中标记为“已启用”的列表为准，同步到游戏 AuroraMods";
        }

        private void UpdateGameStatus()
        {
            bool running = ModService.IsGameRunning();
            GameDot.Fill = running ? RedBrush : GreenBrush;
            GameStatus.Text = running ? "游戏运行中 · 请先退出后再应用" : "游戏未运行";
            GameStatus.Foreground = running ? RedBrush : TextSecondaryBrush;
        }

        private void SetStatus(string text, bool ok)
        {
            StatusText.Text = text;
            StatusDot.Fill = ok ? GreenBrush : RedBrush;
        }

        // ------------------------------------------------------------------ 开关与启用列表
        private void SetEnabledInList(string name, bool enabled)
        {
            var list = _state.Enabled;
            list.RemoveAll(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase));
            if (enabled) list.Add(name);
        }

        private void ModToggle_Changed(object sender, RoutedEventArgs e)
        {
            if (_busy || _syncingToggles) return;
            var tb = e.OriginalSource as ToggleButton ?? e.Source as ToggleButton;
            if (tb == null || !tb.IsLoaded) return;
            var mod = tb.DataContext as ModItem;
            if (mod == null) return;
            bool val = tb.IsChecked == true;
            if (mod.IsEnabledMod != val) mod.IsEnabledMod = val;
            CommitToggle(mod);
        }

        private void CommitToggle(ModItem mod)
        {
            SetEnabledInList(mod.Name, mod.IsEnabledMod);
            ModService.SaveState(_state);
            UpdateConflicts();
            UpdateCounters();
            if (ReferenceEquals(_selected, mod)) ApplyDetailState();
            if (_filter != 0) RefreshViewForFilter();
            SetStatus(mod.IsEnabledMod ? string.Format("已启用「{0}」，点击「应用更改」后写入游戏目录", mod.Name) : string.Format("已停用「{0}」，点击「应用更改」后从游戏目录移除", mod.Name), true);
        }

        private void ToggleSelected()
        {
            if (_selected == null || _busy) return;
            _syncingToggles = true;
            try { _selected.IsEnabledMod = !_selected.IsEnabledMod; }
            finally { _syncingToggles = false; }
            CommitToggle(_selected);
        }

        private void SetAllEnabled(bool enable)
        {
            if (_busy || _mods.Count == 0) return;
            _syncingToggles = true;
            try
            {
                foreach (var m in _mods)
                {
                    if (m.IsEnabledMod != enable)
                    {
                        m.IsEnabledMod = enable;
                        SetEnabledInList(m.Name, enable);
                    }
                }
                ModService.SaveState(_state);
                UpdateConflicts();
                UpdateCounters();
                if (_selected != null) ApplyDetailState();
                RefreshViewForFilter();
            }
            finally { _syncingToggles = false; }
            SetStatus(enable ? "已全部标记为启用 · 点击「应用更改」后生效" : "已全部标记为停用 · 点击「应用更改」后清空 AuroraMods", true);
        }

        // ------------------------------------------------------------------ 详情与预览
        private void ModList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_busy) return;
            var m = ModList.SelectedItem as ModItem;
            if (m == null)
            {
                _selected = null;
                ShowDetailEmpty();
            }
            else
            {
                ShowDetail(m);
            }
        }

        private void ShowDetailEmpty()
        {
            _selected = null;
            DetailTitle.Text = "未选择 Mod";
            DetailStatusBadge.Background = DarkBadgeBrush;
            DetailStatusText.Foreground = TextSecondaryBrush;
            DetailStatusText.Text = "—";
            DetailTypeText.Text = "—";
            DetailConflictBadge.Visibility = Visibility.Collapsed;
            DetailMeta.Text = "";
            DetailDesc.Text = "从左侧选择一个 Mod，即可查看它的模型预览图和详细信息。";
            DetailFiles.Text = "";
            DetailPath.Text = "";
            WarnBox.Visibility = Visibility.Collapsed;
            LinkRow.Visibility = Visibility.Collapsed;
            DetailImage.Source = null;
            DetailImage.Visibility = Visibility.Collapsed;
            PreviewEmpty.Visibility = Visibility.Visible;
            ImageHint.Visibility = Visibility.Collapsed;
            BtnFullscreen.Visibility = Visibility.Collapsed;
            BtnToggleDetail.IsEnabled = false;
            BtnOpenFolder.IsEnabled = false;
            BtnDelete.IsEnabled = false;
            ResetZoom();
        }

        private void ShowDetail(ModItem m)
        {
            _selected = m;
            DetailTitle.Text = m.Name;
            DetailTypeText.Text = m.TypeLabel;
            string author = string.IsNullOrWhiteSpace(m.Author) ? "未知作者" : m.Author.Trim();
            string ver = string.IsNullOrWhiteSpace(m.Version) ? "—" : ("v" + m.Version.Trim());
            DetailMeta.Text = string.Format("作者：{0}   ·   版本：{1}   ·   {2}", author, ver, m.SizeText);
            DetailDesc.Text = m.Description;
            DetailFiles.Text = m.FilesSummary;
            DetailPath.Text = "所在位置：" + m.Dir;
            if (!string.IsNullOrEmpty(m.Link))
            {
                DetailLink.Text = m.Link;
                LinkRow.Visibility = Visibility.Visible;
            }
            else
            {
                LinkRow.Visibility = Visibility.Collapsed;
            }

            // 预览图（延迟加载）
            ImageSource src = null;
            if (!string.IsNullOrEmpty(m.PreviewPath))
            {
                if (m.PreviewImage == null) m.PreviewImage = ModService.LoadBitmap(m.PreviewPath, 1280);
                src = m.PreviewImage;
            }
            if (src != null)
            {
                DetailImage.Source = src;
                DetailImage.Visibility = Visibility.Visible;
                PreviewEmpty.Visibility = Visibility.Collapsed;
                ImageHint.Visibility = Visibility.Visible;
                BtnFullscreen.Visibility = Visibility.Visible;
            }
            else
            {
                DetailImage.Source = null;
                DetailImage.Visibility = Visibility.Collapsed;
                PreviewEmpty.Visibility = Visibility.Visible;
                ImageHint.Visibility = Visibility.Collapsed;
                BtnFullscreen.Visibility = Visibility.Collapsed;
            }
            ResetZoom();
            ApplyDetailState();
            DetailScroll.ScrollToTop();
        }

        private void ApplyDetailState()
        {
            if (_selected == null) return;
            var m = _selected;
            bool en = m.IsEnabledMod;
            DetailStatusBadge.Background = en ? AccentBrush : DarkBadgeBrush;
            DetailStatusText.Foreground = en ? AccentFgBrush : TextSecondaryBrush;
            DetailStatusText.Text = en ? "已启用" : "已停用";
            DetailConflictBadge.Visibility = m.HasConflict ? Visibility.Visible : Visibility.Collapsed;

            string warn = null;
            if (m.HasConflict) warn = m.ConflictNote;
            else if (m.TypeKind == "func")
                warn = en
                    ? "这是一个 DLL / UE4SS 功能类 Mod：管理器只会把整个文件夹原样复制到 AuroraMods，游戏不一定能直接读取；若需要它的功能，请按文件夹内自带的《安装方法》单独安装（本管理器会保留它在 Mod 库中，不会删除）。"
                    : "这是一个 DLL / UE4SS 功能类 Mod，不通过 Pak 机制加载；若需要它的功能，请查看文件夹内自带的安装说明。";
            if (!string.IsNullOrEmpty(warn))
            {
                WarnText.Text = warn;
                WarnBox.Visibility = Visibility.Visible;
            }
            else
            {
                WarnBox.Visibility = Visibility.Collapsed;
            }

            BtnToggleDetail.Content = en ? "停用此 Mod" : "启用此 Mod";
            BtnToggleDetail.IsEnabled = !_busy;
            BtnOpenFolder.IsEnabled = !_busy;
            BtnDelete.IsEnabled = !_busy;
        }

        private void ResetZoom()
        {
            _zoom = 1.0;
            _pan = new Point(0, 0);
            _dragging = false;
            ApplyZoom();
        }

        private void ClampPan()
        {
            double w = PreviewHost != null ? PreviewHost.ActualWidth : 0;
            double h = PreviewHost != null ? PreviewHost.ActualHeight : 0;
            double maxX = w * (_zoom - 1.0) / 2.0;
            double maxY = h * (_zoom - 1.0) / 2.0;
            _pan.X = Math.Max(-maxX, Math.Min(maxX, _pan.X));
            _pan.Y = Math.Max(-maxY, Math.Min(maxY, _pan.Y));
        }

        private void ApplyZoom()
        {
            if (_imgScale != null)
            {
                _imgScale.ScaleX = _zoom;
                _imgScale.ScaleY = _zoom;
            }
            if (_imgTrans != null)
            {
                _imgTrans.X = _pan.X;
                _imgTrans.Y = _pan.Y;
            }
        }

        private void DetailImage_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (DetailImage.Source == null) return;
            double factor = e.Delta > 0 ? 1.15 : 1.0 / 1.15;
            _zoom = Math.Max(1.0, Math.Min(6.0, _zoom * factor));
            if (_zoom <= 1.001) _pan = new Point(0, 0);
            ClampPan();
            ApplyZoom();
            e.Handled = true;
        }

        private void DetailImage_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (DetailImage.Source == null) return;
            if (e.ClickCount == 2)
            {
                ResetZoom();
                e.Handled = true;
                return;
            }
            if (_zoom <= 1.001) return;
            _dragging = true;
            _dragStartPix = e.GetPosition(PreviewHost);
            _panStart = _pan;
            DetailImage.CaptureMouse();
            e.Handled = true;
        }

        private void DetailImage_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_dragging) return;
            Point p = e.GetPosition(PreviewHost);
            _pan = new Point(_panStart.X + (p.X - _dragStartPix.X), _panStart.Y + (p.Y - _dragStartPix.Y));
            ClampPan();
            ApplyZoom();
        }

        private void DetailImage_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_dragging) return;
            _dragging = false;
            DetailImage.ReleaseMouseCapture();
        }

        private void OpenFullscreen()
        {
            if (_selected == null || DetailImage.Source == null) return;
            var w = new PreviewWindow(DetailImage.Source, _selected.Name, _win);
            w.ShowDialog();
        }

        // ------------------------------------------------------------------ 应用更改
        private void SetBusy(bool busy, string status)
        {
            _busy = busy;
            BtnApply.IsEnabled = !busy;
            BtnOnline.IsEnabled = !busy;
            BtnUpdates.IsEnabled = !busy;
            BtnImport.IsEnabled = !busy;
            BtnEnableAll.IsEnabled = !busy;
            BtnDisableAll.IsEnabled = !busy;
            BtnToggleDetail.IsEnabled = !busy && _selected != null;
            BtnOpenFolder.IsEnabled = !busy && _selected != null;
            BtnDelete.IsEnabled = !busy && _selected != null;
            ModList.IsEnabled = !busy;
            _win.Cursor = busy ? Cursors.Wait : Cursors.Arrow;
            if (status != null) SetStatus(status, true);
        }

        private void DoApply()
        {
            if (_busy) return;
            if (ModService.IsGameRunning())
            {
                MessageBox.Show(_win, "检测到《白银之城》正在运行。\n\n请先完全退出游戏客户端（启动器可以保留），再点击「应用更改」。", "无法应用", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (string.IsNullOrEmpty(_state.GameRoot) || !Directory.Exists(Path.Combine(_state.GameRoot, "Content", "Paks")))
            {
                MessageBox.Show(_win, "未找到《白银之城》的游戏目录，无法应用更改。\n\n请在 config.json 中检查 GameRoot 路径。", "无法应用", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            int extras;
            int pending = ComputePending(out extras);
            int enabledCount = _mods.Count(m => m.IsEnabledMod);
            string aurora = ModService.AuroraModsPath(_state.GameRoot);
            int existing = 0;
            if (aurora != null && Directory.Exists(aurora)) existing = Directory.GetFileSystemEntries(aurora).Length;

            string msg;
            if (pending == 0)
                msg = string.Format("当前 Mod 库与 AuroraMods 已同步。\n\n是否重新清空 AuroraMods 并部署 {0} 个已启用的 Mod？", enabledCount);
            else
                msg = string.Format("即将应用更改：\n\n• 清空 AuroraMods 中现有的 {0} 项内容\n• 复制 {1} 个已启用的 Mod 到游戏目录\n\n继续吗？", existing, enabledCount);

            if (MessageBox.Show(_win, msg, "应用更改", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

            var work = new List<ModItem>();
            foreach (var m in _mods)
            {
                var c = new ModItem();
                c.Name = m.Name;
                c.Dir = m.Dir;
                c.IsEnabledMod = m.IsEnabledMod;
                work.Add(c);
            }
            SetBusy(true, string.Format("正在部署 0/{0}…", enabledCount));
            Task.Factory.StartNew(() =>
            {
                ApplyResult r = ModService.Apply(_state, work, (i, n, name) =>
                {
                    _win.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (_busy) SetStatus(string.Format("正在部署 {0}/{1}：{2}", i, n, name), true);
                    }));
                });
                _win.Dispatcher.BeginInvoke(new Action(() => FinishApply(r)));
            });
        }

        private void FinishApply(ApplyResult r)
        {
            if (r.Success)
            {
                _state.PendingUpdate = false;
                ModService.SaveState(_state);
            }
            SetBusy(false, null);
            ReloadLibrary(null);
            if (r.Success)
            {
                string detail = string.Format("已清理 AuroraMods 原有 {0} 项内容，部署 {1} 个已启用的 Mod（{2}），耗时 {3:0.0} 秒。", r.RemovedEntries, r.Deployed, ModService.FormatSize(r.CopiedBytes), r.Seconds);
                SetStatus("部署完成 · " + detail, true);
                MessageBox.Show(_win, "应用成功！\n\n" + detail, "白银之城 Mod 管理器", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                SetStatus("部署失败：" + r.Error, false);
                MessageBox.Show(_win, "应用失败：\n\n" + r.Error, "应用更改失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ------------------------------------------------------------------ 在线获取 / 更新
        private void OpenOnlineWindow()
        {
            if (_busy) return;
            var dlg = new OnlineWindow(_state, _win, name =>
            {
                ReloadLibrary(name);
                SetStatus("已从在线源导入「" + name + "」到 Mod 库", true);
            });
            dlg.ShowDialog();
            string keep = _selected != null ? _selected.Name : null;
            ReloadLibrary(keep);
            UpdateCounters();
        }

        private void OpenUpdatesWindow()
        {
            if (_busy) return;
            var dlg = new OnlineWindow(_state, _win, name =>
            {
                ReloadLibrary(name);
                SetStatus("已更新「" + name + "」到新版本", true);
            }, "updates");
            dlg.ShowDialog();
            string keep = _selected != null ? _selected.Name : null;
            ReloadLibrary(keep);
            UpdateCounters();
        }

        // ------------------------------------------------------------------ 导入 / 移除
        private void ImportFolderDialog()
        {
            if (_busy) return;
            using (var dlg = new System.Windows.Forms.FolderBrowserDialog())
            {
                dlg.Description = "选择要导入的 Mod 文件夹（包含 mod.json 或 .pak / .ucas / .utoc 的 Mod 目录）";
                dlg.ShowNewFolderButton = false;
                if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                StartImport(new string[] { dlg.SelectedPath });
            }
        }

        private void StartImport(string[] paths)
        {
            if (_busy || paths == null || paths.Length == 0) return;
            SetBusy(true, "正在导入 Mod…");
            var list = paths.ToList();
            Task.Factory.StartNew(() =>
            {
                var added = new List<string>();
                var errors = new List<string>();
                try
                {
                    var looseFiles = list.Where(p =>
                    {
                        if (!File.Exists(p)) return false;
                        string e = Path.GetExtension(p).ToLowerInvariant();
                        return e != ".zip" && e != ".7z" && e != ".rar";
                    }).ToList();
                    foreach (var p in list)
                    {
                        if (looseFiles.Contains(p)) continue;
                        try { ModService.ImportPath(_state, p, added); }
                        catch (Exception ex) { errors.Add(Path.GetFileName(p) + "：" + ex.Message); }
                    }
                    if (looseFiles.Count > 0)
                    {
                        try { ModService.ImportFiles(_state, looseFiles, added); }
                        catch (Exception ex) { errors.Add("文件导入：" + ex.Message); }
                    }
                }
                catch (Exception ex) { errors.Add(ex.Message); }
                _win.Dispatcher.BeginInvoke(new Action(() =>
                {
                    string first = added.Count > 0 ? added[0] : null;
                    SetBusy(false, null);
                    ReloadLibrary(first);
                    if (added.Count > 0)
                        SetStatus(string.Format("已导入 {0} 个 Mod：{1}（默认停用，开启后点击「应用更改」生效）", added.Count, string.Join("、", added.ToArray())), true);
                    else
                        SetStatus("没有导入任何 Mod", false);
                    if (errors.Count > 0)
                        MessageBox.Show(_win, "部分内容导入失败：\n\n" + string.Join("\n", errors.ToArray()), "导入 Mod", MessageBoxButton.OK, MessageBoxImage.Warning);
                    else if (added.Count > 0)
                        MessageBox.Show(_win, string.Format("已导入 {0} 个 Mod 到 Mod 库：\n\n{1}\n\n它们默认处于停用状态，打开卡片上的开关后点击「应用更改」即可生效。", added.Count, string.Join("\n", added.ToArray())), "导入成功", MessageBoxButton.OK, MessageBoxImage.Information);
                }));
            });
        }

        private void DeleteSelected()
        {
            if (_busy || _selected == null) return;
            var m = _selected;
            string msg = string.Format("确定要把「{0}」移到回收站吗？\n\n• 该 Mod 会从 Mod 库中移除\n• 游戏 AuroraMods 里的副本会在下次「应用更改」时清理", m.Name);
            if (MessageBox.Show(_win, msg, "移除 Mod", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            try
            {
                string n = m.Name;
                ModService.DeleteModToRecycleBin(m.Dir);
                SetEnabledInList(n, false);
                ModService.SaveState(_state);
                _selected = null;
                ReloadLibrary(null);
                SetStatus("已移除「" + n + "」（已移到回收站）", true);
            }
            catch (Exception ex)
            {
                MessageBox.Show(_win, "移除失败：\n\n" + ex.Message, "移除 Mod", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}