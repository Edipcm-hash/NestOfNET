using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using NestOfNET.Engine;

namespace NestOfNET
{
    internal sealed partial class MainWindow : Window
    {
        private readonly UiSettings _settings;
        private readonly LaunchOptions _options;
        private Grid _root;
        private EngineClient _engine;
        private Snapshot _snap;
        private ScopeModel _scope;
        private BrowserInfoView _browser;
        private bool _busy;
        private bool _polling;
        private bool _exiting;
        private bool _suppress;
        private bool _renderMode;
        private bool _logsLoaded;
        private bool _demo;
        private string _busyStage = "";
        private string _currentPage = "dashboard";
        private string _logName = "engine";
        private string _logSignature = "";
        private int _lastEventSeq;
        private List<EventItem> _events = new List<EventItem>();
        private TrayIcon _tray;
        private DispatcherTimer _pollTimer;
        private DateTime _lastPollAt = DateTime.MinValue;
        private int _pollTick;
        private string _scopeChipsSignature = "";
        private DateTime _lastHistoryRefresh = DateTime.MinValue;
        private DispatcherTimer _eventTimer;
        private DispatcherTimer _logTimer;
        private DispatcherTimer _clockTimer;
        private DispatcherTimer _progressTimer;
        private List<PaletteItem> _paletteItems = new List<PaletteItem>();

        // controls
        private Image _brandLogo, _aboutLogo, _aboutLogo2;
        private TextBlock _titleVersion, _sideState, _sideMode, _sideHost, _sideEngine;
        private Ellipse _sideDot, _headerDot, _footerDot;
        private TextBlock _pageSubtitle, _headerStatus, _clockText;
        private Ellipse _orbEllipse;
        private Grid _orbHost, _trafficHost, _browserIconHost;
        private StatusOrb _orb;
        private TrafficGraph _graph;
        private TextBlock _heroState, _heroDetail, _heroMeta;
        private Button _primaryAction, _repairAction, _reconnectAction, _cancelAction;
        private TextBlock _latencyValue, _latencySub, _downValue, _downSub, _upValue, _upSub, _ipValue, _ipSub;
        private TextBlock _downRate, _upRate;
        private TextBlock _detailMode, _detailEndpoint, _detailTun, _detailDns, _detailFrag, _detailUptime, _detailProvider, _detailToday;
        private TextBlock _scopeDetail, _scopePreview, _customCount;
        private TextBlock _browserName, _browserState, _browserPath;
        private WrapPanel _scopeChips;
        private StackPanel _eventList, _customAppsList, _endpointList, _diagnosticsList;
        private Button _editScopeButton, _openLogsButton, _detectButton, _addAppButton, _runDiagnoseButton, _testEndpointsButton;
        private Button _copyLogsButton, _clearLogsButton, _installShortcutButton, _openDataButton, _resetStatsButton, _diagnoseBundleButton, _checkUpdateButton;
        private ToggleButton _browserToggle, _discordToggle, _allAppsToggle, _logAutoScroll;
        private ToggleButton _autoConnectToggle, _autoFallbackToggle, _killSwitchToggle, _trayToggle, _notificationsToggle;
        private TextBlock _killSwitchHint;
        private TextBlock _serviceStatusText;
        private TextBlock _detailHistory;
        private RadioButton _navDashboard, _navScope, _navProfiles, _navNetwork, _navLogs, _navSettings, _navAbout;
        private ScrollViewer _pageProfiles;
        private StackPanel _profileList;
        private TextBox _profileNameBox, _profileSsidBox, _profileStartBox, _profileEndBox;
        private TextBlock _profileAutoInfo;
        private Button _saveProfileButton, _profileAutoButton;
        private Button _purgeButton;
        private bool _purged;
        private JsonObject _profilesJson;
        private RadioButton _modeAuto, _modeWarp, _modeDpi, _langTr, _langEn;
        private RadioButton _logTabEngine, _logTabTunnel, _logTabFrag, _logTabGuard;
        private TextBlock _modeDescription, _netTun, _netDns, _netFrag, _netIpv6, _netProvider;
        private TextBlock _netControl, _netEngine, _netGuard;
        private TextBox _logSearch, _paletteInput;
        private RichTextBox _logText;
        private TextBlock _logPathText, _logStatusText;
        private TextBlock _updateText, _aboutEngine, _aboutBuild, _dataPathText;
        private Grid _paletteOverlay;
        private ListBox _paletteList;
        private Border _toast;
        private TextBlock _toastIcon, _toastText;
        private TextBlock _footerState, _footerEngine;
        private ScrollViewer _pageDashboard, _pageScope, _pageNetwork, _pageSettings, _pageAbout;
        private Grid _pageLogs;
        private Grid _titleBar;
        private Button _paletteButton, _topSettingsButton, _minButton, _maxButton, _closeButton;

        public MainWindow(UiSettings settings, LaunchOptions options)
        {
            _settings = settings;
            _options = options;
            _renderMode = options.RenderPath != null;
            _demo = options.Demo;

            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanResize;
            Background = new SolidColorBrush(Color.FromRgb(6, 9, 17));
            Title = "NestOfNET";
            MinWidth = 1080;
            MinHeight = 700;
            Width = options.Width > 0 ? options.Width : settings.Width;
            Height = options.Height > 0 ? options.Height : settings.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            var chrome = new WindowChrome();
            chrome.CaptionHeight = 0;
            chrome.ResizeBorderThickness = new Thickness(6);
            chrome.GlassFrameThickness = new Thickness(0);
            chrome.UseAeroCaptionButtons = false;
            chrome.CornerRadius = new CornerRadius(0);
            WindowChrome.SetWindowChrome(this, chrome);

            _root = Xaml.Load<Grid>("NestOfNET.MainWindow.xaml");
            Content = _root;

            BindElements();
            LoadBrand();
            WireEvents();
            SourceInitialized += delegate { ApplyWindowFx(); };
            Loaded += OnLoaded;
        }

        private T F<T>(string name) where T : class
        {
            object found = _root.FindName(name);
            var typed = found as T;
            if (typed == null)
            {
                throw new InvalidOperationException("Arayüz öğesi bulunamadı: " + name);
            }
            return typed;
        }

        private void BindElements()
        {
            _brandLogo = F<Image>("BrandLogo");
            _aboutLogo = F<Image>("AboutLogo");
            _aboutLogo2 = F<Image>("AboutLogo2");
            _titleVersion = F<TextBlock>("TitleVersion");
            _sideDot = F<Ellipse>("SideDot");
            _sideState = F<TextBlock>("SideState");
            _sideMode = F<TextBlock>("SideMode");
            _sideHost = F<TextBlock>("SideHost");
            _sideEngine = F<TextBlock>("SideEngine");
            _headerDot = F<Ellipse>("HeaderDot");
            _headerStatus = F<TextBlock>("HeaderStatus");
            _pageSubtitle = F<TextBlock>("PageSubtitle");
            _clockText = F<TextBlock>("ClockText");
            _orbHost = F<Grid>("OrbHost");
            _trafficHost = F<Grid>("TrafficHost");
            _heroState = F<TextBlock>("HeroState");
            _heroDetail = F<TextBlock>("HeroDetail");
            _heroMeta = F<TextBlock>("HeroMeta");
            _primaryAction = F<Button>("PrimaryAction");
            _repairAction = F<Button>("RepairAction");
            _reconnectAction = F<Button>("ReconnectAction");
            _cancelAction = F<Button>("CancelAction");
            _latencyValue = F<TextBlock>("LatencyValue");
            _latencySub = F<TextBlock>("LatencySub");
            _downValue = F<TextBlock>("DownValue");
            _downSub = F<TextBlock>("DownSub");
            _upValue = F<TextBlock>("UpValue");
            _upSub = F<TextBlock>("UpSub");
            _ipValue = F<TextBlock>("IpValue");
            _ipSub = F<TextBlock>("IpSub");
            _downRate = F<TextBlock>("DownRate");
            _upRate = F<TextBlock>("UpRate");
            _detailMode = F<TextBlock>("DetailMode");
            _detailEndpoint = F<TextBlock>("DetailEndpoint");
            _detailTun = F<TextBlock>("DetailTun");
            _detailDns = F<TextBlock>("DetailDns");
            _detailFrag = F<TextBlock>("DetailFrag");
            _detailUptime = F<TextBlock>("DetailUptime");
            _detailProvider = F<TextBlock>("DetailProvider");
            _detailToday = F<TextBlock>("DetailToday");
            _scopeDetail = F<TextBlock>("ScopeDetail");
            _scopeChips = F<WrapPanel>("ScopeChips");
            _eventList = F<StackPanel>("EventList");
            _editScopeButton = F<Button>("EditScopeButton");
            _openLogsButton = F<Button>("OpenLogsButton");
            _pageDashboard = F<ScrollViewer>("PageDashboard");
            _pageScope = F<ScrollViewer>("PageScope");
            _pageProfiles = F<ScrollViewer>("PageProfiles");
            _pageNetwork = F<ScrollViewer>("PageNetwork");
            _pageLogs = F<Grid>("PageLogs");
            _pageSettings = F<ScrollViewer>("PageSettings");
            _pageAbout = F<ScrollViewer>("PageAbout");
            _browserToggle = F<ToggleButton>("BrowserToggle");
            _browserIconHost = F<Grid>("BrowserIconHost");
            _browserName = F<TextBlock>("BrowserName");
            _browserState = F<TextBlock>("BrowserState");
            _browserPath = F<TextBlock>("BrowserPath");
            _detectButton = F<Button>("DetectButton");
            _discordToggle = F<ToggleButton>("DiscordToggle");
            _allAppsToggle = F<ToggleButton>("AllAppsToggle");
            _addAppButton = F<Button>("AddAppButton");
            _customCount = F<TextBlock>("CustomCount");
            _customAppsList = F<StackPanel>("CustomAppsList");
            _scopePreview = F<TextBlock>("ScopePreview");
            _modeAuto = F<RadioButton>("ModeAuto");
            _modeWarp = F<RadioButton>("ModeWarp");
            _modeDpi = F<RadioButton>("ModeDpi");
            _modeDescription = F<TextBlock>("ModeDescription");
            _runDiagnoseButton = F<Button>("RunDiagnoseButton");
            _testEndpointsButton = F<Button>("TestEndpointsButton");
            _endpointList = F<StackPanel>("EndpointList");
            _diagnosticsList = F<StackPanel>("DiagnosticsList");
            _netTun = F<TextBlock>("NetTun");
            _netDns = F<TextBlock>("NetDns");
            _netFrag = F<TextBlock>("NetFrag");
            _netIpv6 = F<TextBlock>("NetIpv6");
            _netProvider = F<TextBlock>("NetProvider");
            _netControl = F<TextBlock>("NetControl");
            _netEngine = F<TextBlock>("NetEngine");
            _netGuard = F<TextBlock>("NetGuard");
            _logTabEngine = F<RadioButton>("LogTabEngine");
            _logTabTunnel = F<RadioButton>("LogTabTunnel");
            _logTabFrag = F<RadioButton>("LogTabFrag");
            _logTabGuard = F<RadioButton>("LogTabGuard");
            _logSearch = F<TextBox>("LogSearch");
            _logAutoScroll = F<ToggleButton>("LogAutoScroll");
            _logText = F<RichTextBox>("LogText");
            _logPathText = F<TextBlock>("LogPathText");
            _logStatusText = F<TextBlock>("LogStatusText");
            _copyLogsButton = F<Button>("CopyLogsButton");
            _clearLogsButton = F<Button>("ClearLogsButton");
            _langTr = F<RadioButton>("LangTr");
            _langEn = F<RadioButton>("LangEn");
            _autoConnectToggle = F<ToggleButton>("AutoConnectToggle");
            _autoFallbackToggle = F<ToggleButton>("AutoFallbackToggle");
            _killSwitchToggle = F<ToggleButton>("KillSwitchToggle");
            _killSwitchHint = F<TextBlock>("KillSwitchHint");
            _serviceStatusText = F<TextBlock>("ServiceStatusText");
            _detailHistory = F<TextBlock>("DetailHistory");
            _trayToggle = F<ToggleButton>("TrayToggle");
            _notificationsToggle = F<ToggleButton>("NotificationsToggle");
            _installShortcutButton = F<Button>("InstallShortcutButton");
            _openDataButton = F<Button>("OpenDataButton");
            _resetStatsButton = F<Button>("ResetStatsButton");
            _diagnoseBundleButton = F<Button>("DiagnoseBundleButton");
            _dataPathText = F<TextBlock>("DataPathText");
            _updateText = F<TextBlock>("UpdateText");
            _checkUpdateButton = F<Button>("CheckUpdateButton");
            _aboutEngine = F<TextBlock>("AboutEngine");
            _aboutBuild = F<TextBlock>("AboutBuild");
            _navDashboard = F<RadioButton>("NavDashboard");
            _navScope = F<RadioButton>("NavScope");
            _navProfiles = F<RadioButton>("NavProfiles");
            _navNetwork = F<RadioButton>("NavNetwork");
            _navLogs = F<RadioButton>("NavLogs");
            _navSettings = F<RadioButton>("NavSettings");
            _navAbout = F<RadioButton>("NavAbout");
            _footerDot = F<Ellipse>("FooterDot");
            _footerState = F<TextBlock>("FooterState");
            _footerEngine = F<TextBlock>("FooterEngine");
            _paletteOverlay = F<Grid>("PaletteOverlay");
            _paletteInput = F<TextBox>("PaletteInput");
            _paletteList = F<ListBox>("PaletteList");
            _profileList = F<StackPanel>("ProfileList");
            _profileNameBox = F<TextBox>("ProfileNameBox");
            _profileSsidBox = F<TextBox>("ProfileSsidBox");
            _profileStartBox = F<TextBox>("ProfileStartBox");
            _profileEndBox = F<TextBox>("ProfileEndBox");
            _profileAutoInfo = F<TextBlock>("ProfileAutoInfo");
            _saveProfileButton = F<Button>("SaveProfileButton");
            _profileAutoButton = F<Button>("ProfileAutoButton");
            _purgeButton = F<Button>("PurgeButton");
            _toast = F<Border>("Toast");
            _toastIcon = F<TextBlock>("ToastIcon");
            _toastText = F<TextBlock>("ToastText");
            _paletteButton = F<Button>("PaletteButton");
            _topSettingsButton = F<Button>("TopSettingsButton");
            _minButton = F<Button>("MinButton");
            _maxButton = F<Button>("MaxButton");
            _closeButton = F<Button>("CloseButton");
            _titleBar = F<Grid>("TitleBar");

            _orb = new StatusOrb();
            _orbHost.Children.Add(_orb);
            _graph = new TrafficGraph();
            _trafficHost.Children.Add(_graph);
        }

        private void LoadBrand()
        {
            ImageSource logo = LoadImage("NestOfNET.Assets.nest-64.png");
            _brandLogo.Source = logo;
            _aboutLogo.Source = LoadImage("NestOfNET.Assets.nest-256.png");
            _aboutLogo2.Source = LoadImage("NestOfNET.Assets.nest-256.png");
            _titleVersion.Text = "v" + GuiPaths.Version;
            _dataPathText.Text = GuiPaths.DataDir;
            _aboutEngine.Text = "NestCore v" + GuiPaths.Version + " · Cable Engine / .NET Framework 4.8";
        }

        private static ImageSource LoadImage(string resource)
        {
            try
            {
                using (Stream stream = typeof(MainWindow).Assembly.GetManifestResourceStream(resource))
                {
                    if (stream == null) return null;
                    var image = new BitmapImage();
                    image.BeginInit();
                    image.CacheOption = BitmapCacheOption.OnLoad;
                    image.StreamSource = stream;
                    image.EndInit();
                    image.Freeze();
                    return image;
                }
            }
            catch { return null; }
        }

        private void WireEvents()
        {
            _navDashboard.Checked += delegate { if (!_suppress) ShowPage("dashboard"); };
            _navScope.Checked += delegate { if (!_suppress) ShowPage("scope"); };
            _navProfiles.Checked += delegate { if (!_suppress) ShowPage("profiles"); };
            _navNetwork.Checked += delegate { if (!_suppress) ShowPage("network"); };
            _navLogs.Checked += delegate { if (!_suppress) ShowPage("logs"); };
            _navSettings.Checked += delegate { if (!_suppress) ShowPage("settings"); };
            _navAbout.Checked += delegate { if (!_suppress) ShowPage("about"); };

            _paletteButton.Click += delegate { OpenPalette(""); };
            _topSettingsButton.Click += delegate { ShowPage("settings"); };
            _minButton.Click += delegate { WindowState = WindowState.Minimized; };
            _maxButton.Click += delegate { ToggleMaximize(); };
            _closeButton.Click += delegate { Close(); };
            _titleBar.MouseLeftButtonDown += TitleBar_MouseLeftButtonDown;

            _primaryAction.Click += delegate { PrimaryActionAsync(); };
            _repairAction.Click += delegate { RepairAsync(); };
            _reconnectAction.Click += delegate { ReconnectAsync(); };
            _cancelAction.Click += delegate { _cancelAction.IsEnabled = false; SetBusy(false, ""); };
            _editScopeButton.Click += delegate { ShowPage("scope"); };
            _openLogsButton.Click += delegate { ShowPage("logs"); };
            _saveProfileButton.Click += delegate { SaveCurrentProfile(); };
            _profileAutoButton.Click += delegate { SetProfileAuto(); };
            _purgeButton.Click += delegate { PurgeAsync(); };

            _detectButton.Click += delegate { DetectBrowserAsync(); };
            _addAppButton.Click += delegate { AddApp(); };
            _browserToggle.Checked += delegate { OnScopeToggle("browser", true); };
            _browserToggle.Unchecked += delegate { OnScopeToggle("browser", false); };
            _discordToggle.Checked += delegate { OnScopeToggle("discord", true); };
            _discordToggle.Unchecked += delegate { OnScopeToggle("discord", false); };
            _allAppsToggle.Checked += delegate { OnAllApps(true); };
            _allAppsToggle.Unchecked += delegate { OnAllApps(false); };

            _modeAuto.Checked += delegate { OnModeSelected("auto"); };
            _modeWarp.Checked += delegate { OnModeSelected("warp"); };
            _modeDpi.Checked += delegate { OnModeSelected("dpi"); };

            _runDiagnoseButton.Click += delegate { RunDiagnosticsAsync(); };
            _testEndpointsButton.Click += delegate { TestEndpointsAsync(); };

            _logTabEngine.Checked += delegate { SetLogTab("engine"); };
            _logTabTunnel.Checked += delegate { SetLogTab("tunnel"); };
            _logTabFrag.Checked += delegate { SetLogTab("frag"); };
            _logTabGuard.Checked += delegate { SetLogTab("guard"); };
            _logSearch.TextChanged += delegate { _logSignature = ""; LoadLogs(); };
            _copyLogsButton.Click += delegate { CopyLogs(); };
            _clearLogsButton.Click += delegate { _logText.Document.Blocks.Clear(); _logSignature = ""; };
            _logAutoScroll.Checked += delegate { ScrollLogsToEnd(); };
            _logAutoScroll.Unchecked += delegate { };

            _langTr.Checked += delegate { SetLanguage("tr"); };
            _langEn.Checked += delegate { SetLanguage("en"); };
            _autoConnectToggle.Checked += delegate { SaveEngineToggle(true, _settings.AutoFallback, _settings.KillSwitch); };
            _autoConnectToggle.Unchecked += delegate { SaveEngineToggle(false, _settings.AutoFallback, _settings.KillSwitch); };
            _autoFallbackToggle.Checked += delegate { SaveEngineToggle(_settings.AutoConnect, true, _settings.KillSwitch); };
            _autoFallbackToggle.Unchecked += delegate { SaveEngineToggle(_settings.AutoConnect, false, _settings.KillSwitch); };
            _killSwitchToggle.Checked += delegate { SaveEngineToggle(_settings.AutoConnect, _settings.AutoFallback, true); };
            _killSwitchToggle.Unchecked += delegate { SaveEngineToggle(_settings.AutoConnect, _settings.AutoFallback, false); };
            _trayToggle.Checked += delegate { _settings.TrayEnabled = true; _settings.Save(); CreateTray(); };
            _trayToggle.Unchecked += delegate { _settings.TrayEnabled = false; _settings.Save(); DestroyTray(); };
            _notificationsToggle.Checked += delegate { _settings.Notifications = true; _settings.Save(); if (_tray != null) _tray.Notifications = true; };
            _notificationsToggle.Unchecked += delegate { _settings.Notifications = false; _settings.Save(); if (_tray != null) _tray.Notifications = false; };
            _installShortcutButton.Click += delegate { InstallShortcut(); };
            _openDataButton.Click += delegate { OpenDataFolder(); };
            _resetStatsButton.Click += delegate { ResetStats(); };
            _diagnoseBundleButton.Click += delegate { CreateBundle(); };
            _checkUpdateButton.Click += delegate { CheckUpdate(); };

            _paletteInput.TextChanged += delegate { FilterPalette(); };
            _paletteInput.PreviewKeyDown += PaletteInput_PreviewKeyDown;
            _paletteList.MouseDoubleClick += delegate { RunSelectedPalette(); };
            _paletteOverlay.MouseLeftButtonDown += delegate { ClosePalette(); };

            KeyDown += MainWindow_KeyDown;
            StateChanged += MainWindow_StateChanged;
            Closing += MainWindow_Closing;
            SizeChanged += delegate
            {
                if (!_renderMode && WindowState == WindowState.Normal)
                {
                    _settings.Width = Width;
                    _settings.Height = Height;
                }
            };
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (_renderMode)
            {
                ConfigureRender();
                return;
            }

            L10n.SetLanguage(_settings.Language);
            L10n.Apply(_root);
            _langTr.IsChecked = L10n.Lang == "tr";
            _langEn.IsChecked = L10n.Lang == "en";
            _autoConnectToggle.IsChecked = _settings.AutoConnect;
            _autoFallbackToggle.IsChecked = _settings.AutoFallback;
            _killSwitchToggle.IsChecked = _settings.KillSwitch;
            _trayToggle.IsChecked = _settings.TrayEnabled;
            _notificationsToggle.IsChecked = _settings.Notifications;
            _dataPathText.Text = GuiPaths.DataDir;
            _logSearch.Text = "ara…";
            _logSearch.GotFocus += delegate
            {
                if (_logSearch.Text == "ara…") _logSearch.Text = "";
            };
            _logSearch.LostFocus += delegate
            {
                if (string.IsNullOrEmpty(_logSearch.Text)) _logSearch.Text = "ara…";
            };

            _engine = new EngineClient();
            _engine.Discover();
            _snap = _engine.Status();
            _browser = _snap.Browser;
            _scope = ScopeModel.LoadOrCreate(_snap, _browser);
            _autoConnectToggle.IsChecked = _snap.AutoConnect;
            _autoFallbackToggle.IsChecked = _snap.AutoFallback;
            _killSwitchToggle.IsChecked = _snap.KillSwitch;

            CreateTray();
            StartTimers();
            ApplySnapshot(_snap);
            RefreshScopeUi();
            ShowPage(string.IsNullOrEmpty(_settings.LastPage) ? "dashboard" : _settings.LastPage);
            ApplyWindowFx();
            if (_settings.Maximized) WindowState = WindowState.Maximized;
            if (!_snap.Browser.Ok && !_snap.Installed) DetectBrowserAsync();

            PollAsync();
        }

        private void StartTimers()
        {
            _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
            _pollTimer.Tick += delegate { PollAsync(); };
            _pollTimer.Start();

            _eventTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            _eventTimer.Tick += delegate { PollEvents(); if (IsPage("dashboard")) RefreshHistory(); };
            _eventTimer.Start();

            _logTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _logTimer.Tick += delegate { if (IsPage("logs")) LoadLogs(); };
            _logTimer.Start();

            _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _clockTimer.Tick += delegate { _clockText.Text = DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture); };
            _clockTimer.Start();
            _clockText.Text = DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        private void ApplyWindowFx()
        {
            try
            {
                IntPtr handle = new WindowInteropHelper(this).Handle;
                int dark = 1;
                DwmSetWindowAttribute(handle, 20, ref dark, 4);
                int rounded = 2;
                DwmSetWindowAttribute(handle, 33, ref rounded, 4);
            }
            catch { }
        }

        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                ToggleMaximize();
                return;
            }
            try { DragMove(); } catch { }
        }

        private void ToggleMaximize()
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }

        private void MainWindow_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.K && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                OpenPalette("");
                e.Handled = true;
                return;
            }
            if (e.Key == Key.OemComma && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                ShowPage("settings");
                e.Handled = true;
                return;
            }
            if (e.Key == Key.F5)
            {
                PollAsync();
                if (IsPage("logs")) { _logSignature = ""; LoadLogs(); }
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Escape && _paletteOverlay.Visibility == Visibility.Visible)
            {
                ClosePalette();
                e.Handled = true;
            }
        }

        private void MainWindow_StateChanged(object sender, EventArgs e)
        {
            if (WindowState == WindowState.Minimized)
            {
                if (_orb != null) _orb.StopAnimation();
                if (_settings.TrayEnabled && _tray != null && !_renderMode) Hide();
            }
            else if (_orb != null)
            {
                _orb.StartAnimation();
            }
        }

        private void MainWindow_Closing(object sender, CancelEventArgs e)
        {
            if (!_exiting && _settings.TrayEnabled && _tray != null && !_renderMode)
            {
                e.Cancel = true;
                Hide();
                if (_orb != null) _orb.StopAnimation();
                return;
            }
            if (!_purged) SaveUiState();
            if (_tray != null) { _tray.Dispose(); _tray = null; }
        }

        private void SaveUiState()
        {
            if (_renderMode) return;
            _settings.LastPage = _currentPage;
            if (WindowState == WindowState.Normal)
            {
                _settings.Width = Width;
                _settings.Height = Height;
            }
            _settings.Maximized = WindowState == WindowState.Maximized;
            _settings.Language = L10n.Lang;
            _settings.Save();
        }

        private void ShowPage(string key)
        {
            if (string.IsNullOrEmpty(key)) key = "dashboard";
            _currentPage = key;
            SetVisible(_pageDashboard, key == "dashboard");
            SetVisible(_pageScope, key == "scope");
            SetVisible(_pageProfiles, key == "profiles");
            SetVisible(_pageNetwork, key == "network");
            SetVisible(_pageLogs, key == "logs");
            SetVisible(_pageSettings, key == "settings");
            SetVisible(_pageAbout, key == "about");

            _suppress = true;
            _navDashboard.IsChecked = key == "dashboard";
            _navScope.IsChecked = key == "scope";
            _navProfiles.IsChecked = key == "profiles";
            _navNetwork.IsChecked = key == "network";
            _navLogs.IsChecked = key == "logs";
            _navSettings.IsChecked = key == "settings";
            _navAbout.IsChecked = key == "about";
            _suppress = false;

            if (key == "logs")
            {
                if (_renderMode) FillDemoLogs();
                else LoadLogs();
            }
            if (key == "settings") SyncSettingsUi();
            if (key == "network") RefreshNetworkUi();
            if (key == "scope") RefreshScopeUi();
            if (key == "profiles") RefreshProfilesUi();
            if (!_renderMode)
            {
                _settings.LastPage = key;
                _settings.Save();
            }
        }

        private static void SetVisible(UIElement element, bool visible)
        {
            if (element != null) element.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }

        private bool IsPage(string key) { return _currentPage == key; }

        private void SetLanguage(string lang)
        {
            if (_suppress) return;
            L10n.SetLanguage(lang);
            _settings.Language = lang;
            _settings.Save();
            L10n.Apply(_root);
            _suppress = true;
            _langTr.IsChecked = L10n.Lang == "tr";
            _langEn.IsChecked = L10n.Lang == "en";
            _suppress = false;
            if (_snap != null) ApplySnapshot(_snap);
            RefreshScopeUi();
            RefreshNetworkUi();
            SyncSettingsUi();
            RefreshEventList();
            if (_tray != null) _tray.RefreshLanguage();
            _logSignature = "";
        }

        // -------------------------------------------------------------- polling
        private void PollAsync()
        {
            if (_polling || _engine == null) return;
            if (!IsVisible && (DateTime.Now - _lastPollAt).TotalSeconds < 5) return;
            _lastPollAt = DateTime.Now;
            _polling = true;
            Task.Run(delegate
            {
                var result = new PollResult();
                try
                {
                    result.Status = _engine.Status();
                    if ((_pollTick++ & 1) == 0) result.Traffic = _engine.Traffic();
                }
                catch { }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _polling = false;
                    if (result.Status != null)
                    {
                        _snap = result.Status;
                        if (_browser == null || !_browser.Ok) _browser = _snap.Browser;
                        if (_scope == null) _scope = ScopeModel.LoadOrCreate(_snap, _browser);
                        ApplySnapshot(_snap);
                        if (result.Traffic != null) ApplyTraffic(result.Traffic);
                        if (IsPage("scope")) RefreshScopeUi();
                        if (IsPage("network")) RefreshNetworkUi();
                        if (IsPage("settings")) SyncSettingsUi();
                    }
                }));
            });
        }

        private void ApplySnapshot(Snapshot snapshot)
        {
            if (snapshot == null) return;
            _suppress = true;
            bool installed = snapshot.Installed;
            string state = snapshot.State;
            if (!installed) state = "not_installed";
            else if (snapshot.Running && snapshot.Healthy) state = "connected";
            else if (snapshot.Running) state = "degraded";
            else if (state == "connecting") state = "connecting";
            else state = "disconnected";

            Color color = StatusOrb.StateColor(state);
            SolidColorBrush brush = new SolidColorBrush(color);
            brush.Freeze();

            string label;
            switch (state)
            {
                case "connected": label = L10n.T("BAĞLI"); break;
                case "degraded": label = L10n.T("SORUN VAR"); break;
                case "connecting": label = L10n.T("BAĞLANIYOR"); break;
                case "not_installed": label = L10n.T("KURULU DEĞİL"); break;
                default: label = L10n.T("KAPALI"); break;
            }
            _heroState.Text = label;
            _heroState.Foreground = brush;
            _headerStatus.Text = label;
            _headerDot.Fill = brush;
            _sideState.Text = label;
            _sideDot.Fill = brush;
            _footerState.Text = label;
            _footerDot.Fill = brush;
            _orb.SetState(state, _busy);

            string detail;
            if (state == "connected")
            {
                detail = L10n.T("Tünel sağlıklı") + " · " + (snapshot.Mode == "warp" ? "WARP" : "DPI") +
                         (snapshot.Mode == "warp" ? " · " + L10n.T("IP gizli") : " · " + L10n.T("IP gizlenmiyor"));
            }
            else if (state == "degraded")
            {
                detail = string.IsNullOrEmpty(snapshot.LastError) ? L10n.T("Tünelde sorun var") + ". " + L10n.T("Onar") + "." : Fmt.Clip(snapshot.LastError, 120);
            }
            else if (state == "connecting")
            {
                detail = string.IsNullOrEmpty(_busyStage) ? L10n.T("Bağlanıyor…") : _busyStage;
            }
            else if (state == "not_installed")
            {
                detail = "NestOfNET bu makinede henüz kurulmadı; tek tıkla kurulur.";
            }
            else
            {
                detail = installed ? "Tünel kapalı. " + L10n.T("Bağlan") + " düğmesine bas." : "NestOfNET bu makinede henüz kurulmadı.";
            }
            _heroDetail.Text = detail;

            string meta = "Discord · tarayıcı · " + (snapshot.AllApps ? L10n.T("Tüm uygulamalar") : "özel uygulamalar");
            if (snapshot.PausedApps.Count > 0) meta = string.Join(" · ", snapshot.PausedApps.ToArray()) + " " + L10n.T("devralındı");
            _heroMeta.Text = meta;

            _latencyValue.Text = snapshot.Latency.Ms > 0 ? snapshot.Latency.Ms + " ms" : "—";
            _latencySub.Text = snapshot.Latency.Ms > 0 ? (snapshot.Mode == "warp" ? L10n.T("WARP üzerinden") : L10n.T("DPI üzerinden")) : L10n.T("ölçülmedi");
            _downValue.Text = Fmt.Rate(snapshot.Traffic.RxBps);
            _downSub.Text = L10n.T("Oturum") + " " + Fmt.Bytes(snapshot.Traffic.Rx);
            _upValue.Text = Fmt.Rate(snapshot.Traffic.TxBps);
            _upSub.Text = L10n.T("Oturum") + " " + Fmt.Bytes(snapshot.Traffic.Tx);
            _ipValue.Text = string.IsNullOrEmpty(snapshot.PublicIp) ? "—" : snapshot.PublicIp;
            _ipSub.Text = snapshot.Mode == "warp" && state == "connected" ? "Cloudflare WARP · " + L10n.T("IP gizli")
                : (state == "connected" ? L10n.T("DPI") + " · " + L10n.T("IP gizlenmiyor") : "—");

            _downRate.Text = Fmt.Rate(snapshot.Traffic.RxBps);
            _upRate.Text = Fmt.Rate(snapshot.Traffic.TxBps);
            _latencyValue.Foreground = snapshot.Latency.Ms > 0 && snapshot.Latency.Ms > 600
                ? new SolidColorBrush(Color.FromRgb(255, 184, 107)) : new SolidColorBrush(Color.FromRgb(233, 239, 250));

            _detailMode.Text = snapshot.ModeLabel + (snapshot.AutoMode ? " · " + L10n.T("otomatik") : "");
            _detailEndpoint.Text = snapshot.Endpoint == null ? "—" : snapshot.Endpoint.Address + ":" + snapshot.Endpoint.Port;
            _detailTun.Text = snapshot.Tun.Present ? "Up" : "Down";
            _detailDns.Text = snapshot.Dns.Ok ? "DoH · " + (snapshot.Dns.Ms > 0 ? snapshot.Dns.Ms + " ms" : "OK") : "—";
            _detailFrag.Text = snapshot.FragPort > 0 ? "127.0.0.1:" + snapshot.FragPort : "—";
            _detailUptime.Text = Fmt.Duration(snapshot.Host.Uptime);
            _detailProvider.Text = Fmt.Provider(snapshot.Provider);
            _detailToday.Text = "↓ " + Fmt.Bytes(snapshot.Traffic.TodayRx) + " · ↑ " + Fmt.Bytes(snapshot.Traffic.TodayTx);

            _sideMode.Text = L10n.T("Mod") + " · " + snapshot.ModeLabel + (snapshot.AutoMode ? " · " + L10n.T("otomatik") : "");
            _sideHost.Text = snapshot.Host.Running ? "NestCore · " + Fmt.Duration(snapshot.Host.Uptime) : L10n.T("Motor kapalı");
            _footerState.Text = state == "connected" ? L10n.T("Tünel sağlıklı") : label;
            _footerEngine.Text = _engine != null && _engine.EngineBeside ? L10n.T("klasör motoru") + " · " + GuiPaths.Version : L10n.T("gömülü motor") + " · " + GuiPaths.Version;
            _sideEngine.Text = _footerEngine.Text;
            _sideEngine.ToolTip = _engine == null ? "" : _engine.EnginePath;

            _primaryAction.Content = _busy ? L10n.T("Çalışıyor…") : (snapshot.Running ? L10n.T("Bağlantıyı Kes") : (installed ? L10n.T("Bağlan") : L10n.T("Kur ve Bağlan")));
            _primaryAction.IsEnabled = !_busy;
            _repairAction.IsEnabled = installed && !_busy;
            _reconnectAction.IsEnabled = installed && !_busy;
            _cancelAction.Visibility = _busy ? Visibility.Visible : Visibility.Collapsed;
            _cancelAction.IsEnabled = _busy;
            if (_busy && !string.IsNullOrEmpty(_busyStage)) _heroDetail.Text = _busyStage + "…";

            _scopeDetail.Text = snapshot.AllApps ? L10n.T("Tüm uygulamalar") : L10n.T("Yalnızca seçili uygulamalar");
            if (_scope != null) _scopePreview.Text = _scope.Summary() + "\nmod: " + _scope.Mode + " · " + (_scope.AllApps ? "tümü" : "kapsam") +
                                                      (_scope.AllApps ? "" : "");
            _browserToggle.IsChecked = snapshot.Profiles.Exists(delegate(ScopeProfileView p) { return p.Id == "browser" && p.Enabled; });
            _discordToggle.IsChecked = snapshot.Profiles.Exists(delegate(ScopeProfileView p) { return p.Id == "discord" && p.Enabled; });
            _allAppsToggle.IsChecked = snapshot.AllApps;

            _modeAuto.IsChecked = snapshot.AutoMode || snapshot.Mode == "auto";
            _modeWarp.IsChecked = !snapshot.AutoMode && snapshot.Mode == "warp";
            _modeDpi.IsChecked = !snapshot.AutoMode && snapshot.Mode == "dpi";
            _modeDescription.Text = snapshot.Mode == "warp"
                ? "Cloudflare WARP tüneli · IP gizlenir · UDP dahil"
                : (snapshot.Mode == "dpi" ? "TLS parçalama · IP gizlenmez · Discord ve tarayıcı için SNI filtresini aşar"
                    : "WARP çalışıyorsa IP gizlenir; engelliyse TLS parçalama motoru devreye girer.");

            _netTun.Text = snapshot.Tun.Present ? AppInfoName + " · Up" : "—";
            _netDns.Text = snapshot.Dns.Ok ? "1.1.1.1 · DoH" : "—";
            _netFrag.Text = snapshot.FragPort > 0 ? "127.0.0.1:" + snapshot.FragPort : "—";
            _netIpv6.Text = "otomatik algılanır";
            _netProvider.Text = Fmt.Provider(snapshot.Provider);
            _updateText.Text = "Kurulu sürüm: v" + GuiPaths.Version + " · son denetim yok";

            if (snapshot.Host.Running)
            {
                _autoConnectToggle.IsChecked = snapshot.AutoConnect;
                _autoFallbackToggle.IsChecked = snapshot.AutoFallback;
                _killSwitchToggle.IsChecked = snapshot.KillSwitch;
                _settings.AutoConnect = snapshot.AutoConnect;
                _settings.AutoFallback = snapshot.AutoFallback;
                _settings.KillSwitch = snapshot.KillSwitch;
                _killSwitchHint.Text = snapshot.LeakArmed
                    ? "Koruma etkin · " + snapshot.LeakRules + " kural"
                    : "Tünel düşünce kapsam uygulamalarının trafiğini keser.";
                _serviceStatusText.Text = snapshot.ServiceInstalled
                    ? "Windows servisi · " + (snapshot.ServiceRunning ? "çalışıyor" : "durdu")
                    : "Windows servisi · kurulu değil (görev yedeği)";
            }

            RefreshScopeChips();
            UpdateTray();
            _logStatusText.Text = snapshot.Host.Running ? L10n.T("canlı") : "dosya";
            if (!_logsLoaded) { _logPathText.Text = GuiPaths.LogPath(_logName); }
            _suppress = false;
        }

        private const string AppInfoName = "NestOfNET";

        private void ApplyTraffic(JsonObject traffic)
        {
            if (traffic == null) return;
            var down = new List<long>();
            var up = new List<long>();
            foreach (object item in traffic.GetArray("samples"))
            {
                JsonObject sample = item as JsonObject;
                if (sample == null) continue;
                down.Add(sample.GetLong("down", 0));
                up.Add(sample.GetLong("up", 0));
            }
            if (down.Count == 0) return;
            List<long> sliceDown = down.Count > 60 ? down.GetRange(down.Count - 60, 60) : down;
            List<long> sliceUp = up.Count > 60 ? up.GetRange(up.Count - 60, 60) : up;
            _graph.SetData(sliceDown, sliceUp);
        }

        private void RefreshScopeChips()
        {
            var signature = new StringBuilder();
            if (_scope != null)
            {
                signature.Append(_scope.AllApps ? "1" : "0");
                foreach (ScopeProfileView profile in _scope.Profiles())
                {
                    signature.Append('|').Append(profile.Id).Append(':').Append(profile.Enabled ? "1" : "0")
                        .Append(':').Append(profile.ProcessCount).Append(':').Append(profile.DomainCount);
                }
            }
            signature.Append('|').Append(L10n.Lang);
            signature.Append('|').Append(_browserName == null ? "" : _browserName.Text);
            string sig = signature.ToString();
            if (sig == _scopeChipsSignature && _scopeChips.Children.Count > 0) return;
            _scopeChipsSignature = sig;
            _scopeChips.Children.Clear();
            int custom = 0;
            if (_scope != null)
            {
                foreach (ScopeProfileView profile in _scope.Profiles())
                {
                    if (!profile.Enabled) continue;
                    if (profile.Kind == "custom") { custom++; continue; }
                    string detail = profile.ProcessCount + " " + L10n.T("süreç");
                    if (profile.DomainCount > 0) detail += " · " + profile.DomainCount + " " + L10n.T("alan adı");
                    _scopeChips.Children.Add(MakeChip(profile.Id == "browser" ? _browserName.Text : profile.Name,
                        detail, profile.Id));
                }
                if (custom > 0) _scopeChips.Children.Add(MakeChip("+ " + custom + " özel", "uygulama", "custom"));
                if (_scope.AllApps) _scopeChips.Children.Add(MakeChip("Tümü", "tüm trafik", "all"));
            }
            if (_scopeChips.Children.Count == 0)
            {
                TextBlock empty = new TextBlock();
                empty.Text = "Kapsam boş";
                empty.FontSize = 11;
                empty.Foreground = new SolidColorBrush(Color.FromRgb(94, 112, 140));
                _scopeChips.Children.Add(empty);
            }
        }

        private Border MakeChip(string name, string detail, string id)
        {
            var border = new Border();
            border.Style = (Style)Application.Current.Resources["Chip"];
            border.Margin = new Thickness(0, 0, 6, 6);
            var panel = new StackPanel { Orientation = Orientation.Horizontal };
            var dot = new Ellipse { Width = 5, Height = 5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            dot.Fill = id == "discord" ? new SolidColorBrush(Color.FromRgb(124, 140, 255)) : new SolidColorBrush(Color.FromRgb(77, 225, 193));
            var text = new TextBlock { Text = name, FontSize = 10.5, Foreground = new SolidColorBrush(Color.FromRgb(233, 239, 250)) };
            var sub = new TextBlock { Text = " · " + detail, FontSize = 9, Foreground = new SolidColorBrush(Color.FromRgb(94, 112, 140)), VerticalAlignment = VerticalAlignment.Center };
            panel.Children.Add(dot);
            panel.Children.Add(text);
            panel.Children.Add(sub);
            border.Child = panel;
            return border;
        }

        private void UpdateTray()
        {
            if (_tray == null) return;
            string state = _snap == null ? "not_installed" : _snap.State;
            string label = _snap == null ? "NestOfNET" : (_snap.Running ? (L10n.T("Tünel sağlıklı")) : L10n.T("Tünel kapalı"));
            _tray.SetState(state, "NestOfNET · " + label);
        }

        private void CreateTray()
        {
            if (_renderMode || !_settings.TrayEnabled || _tray != null) return;
            try
            {
                _tray = new TrayIcon(_settings.Notifications);
                _tray.OpenRequested += delegate { Dispatcher.BeginInvoke(new Action(RestoreFromTray)); };
                _tray.RepairRequested += delegate { Dispatcher.BeginInvoke(new Action(RepairAsync)); };
                _tray.ExitRequested += delegate { Dispatcher.BeginInvoke(new Action(delegate { _exiting = true; Close(); })); };
                _tray.RefreshLanguage();
            }
            catch { _tray = null; }
        }

        private void DestroyTray()
        {
            if (_tray == null) return;
            _tray.Dispose();
            _tray = null;
        }

        public void RestoreFromTray()
        {
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            if (_orb != null) _orb.StartAnimation();
            Activate();
            Topmost = true;
            Topmost = false;
            Focus();
        }
    }

    internal sealed class PollResult
    {
        public Snapshot Status;
        public JsonObject Traffic;
    }

    internal sealed class PaletteItem
    {
        public string Title = "";
        public string Hint = "";
        public Action Run;
        public override string ToString() { return Title + (string.IsNullOrEmpty(Hint) ? "" : "   " + Hint); }
    }
}




