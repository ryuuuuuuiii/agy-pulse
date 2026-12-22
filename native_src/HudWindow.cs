using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;

namespace AGYPulse
{
    public class HudWindow : Window
    {
        private const double WidgetWidth = 392.0;
        private const double HeightFull = 748.0;
        private const double HeightCompact = 166.0;

        private static readonly string[] DaysId = { "Min", "Sen", "Sel", "Rab", "Kam", "Jum", "Sab" };
        private static readonly string[] MonthsId = { "Jan", "Feb", "Mar", "Apr", "Mei", "Jun", "Jul", "Agu", "Sep", "Okt", "Nov", "Des" };
        private static readonly FontFamily FontDisplay = new FontFamily("Segoe UI Variable Display, Segoe UI");
        private static readonly FontFamily FontBody = new FontFamily("Segoe UI Variable Small, Segoe UI");
        private static readonly FontFamily FontMono = new FontFamily("Consolas");

        private readonly AppConfig _cfg;
        private readonly AgyTelemetryEngine _telemetry = new AgyTelemetryEngine();
        private readonly WritesTracker _writesTracker = new WritesTracker();
        private AgySnapshot _agy;
        private SystemSnapshot _sys;
        private WritesSnapshot _writes;

        private HwndSource _hwndSource;
        private WinForms.NotifyIcon _tray;
        private WinForms.ToolStripMenuItem _trayToggleItem;

        private readonly DispatcherTimer _clockTimer = new DispatcherTimer();
        private readonly DispatcherTimer _pollTimer = new DispatcherTimer();
        private readonly DispatcherTimer _bgWriteTimer = new DispatcherTimer();
        private readonly DispatcherTimer _toastTimer = new DispatcherTimer();
        private readonly DispatcherTimer _noteSaveTimer = new DispatcherTimer();
        private readonly DispatcherTimer _moveSaveTimer = new DispatcherTimer();

        private bool _quitting;
        private bool _inSettings;
        private bool _overlayOpen = true;
        private bool _isRefreshing;
        private DateTime _lastSummonUtc = DateTime.UtcNow;

        // Visual roots & dynamic themed elements
        private Border _shell;
        private ScaleTransform _shellScale;
        private TranslateTransform _shellTrans;
        private Ellipse _auroraA;
        private Ellipse _auroraB;

        private Grid _mainView;
        private Grid _settingsView;
        private StackPanel _fullBody;
        private Border _compactStrip;

        // Header & Hero
        private TextBlock _brandTitle;
        private Border _statusPill;
        private Ellipse _statusDot;
        private TextBlock _statusText;
        private Border _btnLayerMode;
        private TextBlock _layerIconTxt;
        private TextBlock _layerLabelTxt;
        private TextBlock _btnCompactTxt;

        private TextBlock _clockHm;
        private TextBlock _clockSec;
        private TextBlock _streakTxt;
        private TextBlock _clockDate;
        private Ellipse _activeModelDot;
        private TextBlock _activeModelTxt;
        private Border _btnHotkeyHint;
        private TextBlock _hotkeyHintTxt;
        private TextBlock _batteryTxt;
        private TextBlock _convCountTxt;

        // Compact strip
        private TextBlock _compactTodayTxt;
        private TextBlock _compact5hTxt;
        private TextBlock _compactSysTxt;

        // Usage Card
        private readonly Dictionary<string, Border> _tfBtns = new Dictionary<string, Border>();
        private readonly Dictionary<string, Border> _metricBtns = new Dictionary<string, Border>();
        private TextBlock _usageCaption;
        private TextBlock _heroTokensTxt;
        private Border _heroActivePill;
        private TextBlock _heroActiveTxt;
        private Border _goalBarFill;
        private TextBlock _goalMetaTxt;
        private System.Windows.Shapes.Path _cacheArcPath;
        private TextBlock _cachePctTxt;
        private TextBlock _ringSubLbl;
        private TextBlock _lblMicro0, _lblMicro1, _lblMicro2, _lblMicro3;
        private TextBlock _statInput;
        private TextBlock _statOutput;
        private TextBlock _statTurns;
        private TextBlock _statTools;
        private TextBlock _chartTitle;
        private TextBlock _chartHover;
        private Grid _chartGrid;

        // Tabs
        private readonly Dictionary<string, Border> _tabBtns = new Dictionary<string, Border>();
        private readonly Dictionary<string, UIElement> _tabPanels = new Dictionary<string, UIElement>();

        // Overview: Models & Vitals
        private TextBlock _modelCountMeta;
        private StackPanel _modelsStack;
        private TextBlock _vDisk0Lbl, _vDisk1Lbl;
        private TextBlock _vCpuVal, _vRamVal, _vDiskCVal, _vDiskDVal;
        private Border _vCpuBar, _vRamBar, _vDiskCBar, _vDiskDBar;
        private Border _ssdStrip;
        private TextBlock _ssdWritesVal, _ssdMetaVal;
        private TextBlock _ssdReadsVal, _ssdPohVal;
        private TextBlock _agyTodayWriteVal, _agyWriteActionLbl;
        private Ellipse _netDot;
        private TextBlock _netTxt, _uptimeTxt, _scanMsTxt;

        // Sessions & Actions
        private TextBlock _sessionsSummary;
        private StackPanel _sessionsStack;
        private TextBlock _noteMetaTxt;
        private TextBox _noteBox;

        // Settings controls
        private readonly Dictionary<string, Border> _themeBtns = new Dictionary<string, Border>();
        private TextBox _displayNameBox;
        private Slider _opacitySlider;
        private TextBlock _opacityLbl;
        private Border _togBlur, _togAutoDismiss, _togStartup;
        private TextBlock _activeHkBadge;
        private readonly Dictionary<string, Border> _hkBtns = new Dictionary<string, Border>();
        private readonly Dictionary<string, Border> _modeBtns = new Dictionary<string, Border>();
        private readonly Dictionary<int, Border> _refreshBtns = new Dictionary<int, Border>();
        private readonly Dictionary<long, Border> _goalBtns = new Dictionary<long, Border>();

        // Toast
        private Border _toastBorder;
        private TextBlock _toastTxt;

        public HudWindow()
        {
            _cfg = ConfigStore.Load();

            Title = "AGY Pulse";
            Width = WidgetWidth;
            Height = _cfg.Compact ? HeightCompact : HeightFull;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = false;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Background = Brushes.Transparent;
            Topmost = (_cfg.LayerMode == "top" || _cfg.LayerMode == "overlay");
            FontFamily = FontBody;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);

            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                GlassFrameThickness = new Thickness(-1),
                CaptionHeight = 0,
                CornerRadius = new CornerRadius(0),
                ResizeBorderThickness = new Thickness(0),
                UseAeroCaptionButtons = false
            });

            PlaceInitialPosition();
            BuildUi();
            ApplyThemeVisuals();
            UpdateLayerModeVisuals();
            UpdateCompactVisuals(false);
            UpdateTabVisuals();
            UpdateTimeframeVisuals();

            // Prime system CPU baseline early
            WinGlass.CollectSystem();

            // Timers
            _clockTimer.Interval = TimeSpan.FromSeconds(1);
            _clockTimer.Tick += (s, e) => UpdateClock();
            _clockTimer.Start();
            UpdateClock();

            _pollTimer.Interval = TimeSpan.FromSeconds(Math.Max(2, _cfg.RefreshSec));
            _pollTimer.Tick += (s, e) => PollTelemetryAsync(false);

            // Ultra-light 30s background sampler keeps AGY + SSD Disk Writes accurate even while overlay is hidden
            _bgWriteTimer.Interval = TimeSpan.FromSeconds(30);
            _bgWriteTimer.Tick += (s, e) =>
            {
                if (!IsVisible)
                {
                    Task.Run(() =>
                    {
                        var sys = WinGlass.CollectSystem(false);
                        _writes = _writesTracker.Sample(sys.Ssd);
                    });
                }
            };
            _bgWriteTimer.Start();

            _toastTimer.Interval = TimeSpan.FromSeconds(2.2);
            _toastTimer.Tick += (s, e) => { _toastTimer.Stop(); _toastBorder.Visibility = Visibility.Collapsed; };

            _noteSaveTimer.Interval = TimeSpan.FromMilliseconds(500);
            _noteSaveTimer.Tick += (s, e) =>
            {
                _noteSaveTimer.Stop();
                _cfg.QuickNote = _noteBox.Text;
                ConfigStore.Save(_cfg);
                _noteMetaTxt.Text = "Tersimpan";
            };

            _moveSaveTimer.Interval = TimeSpan.FromMilliseconds(550);
            _moveSaveTimer.Tick += (s, e) =>
            {
                _moveSaveTimer.Stop();
                _cfg.X = Left;
                _cfg.Y = Top;
                ConfigStore.Save(_cfg);
            };

            LocationChanged += (s, e) => { _moveSaveTimer.Stop(); _moveSaveTimer.Start(); };
            KeyDown += OnWindowKeyDown;
            Deactivated += OnWindowDeactivated;
            StateChanged += OnWindowStateChanged;
            Closing += (s, e) =>
            {
                if (!_quitting)
                {
                    e.Cancel = true;
                    DismissOverlay();
                }
            };
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            _hwndSource = HwndSource.FromHwnd(hwnd);
            if (_hwndSource != null)
            {
                _hwndSource.AddHook(WndProc);
            }

            WinGlass.ApplyGlass(this, _cfg.BlurEnabled);
            RegisterConfiguredHotkey();
            SetupTrayIcon();

            if (_cfg.LayerMode == "overlay")
            {
                _overlayOpen = true;
                _lastSummonUtc = DateTime.UtcNow;
                WinGlass.BringOverlayFront(this);
                PlayPopInAnimation();
                ShowToast("Overlay aktif! Tekan " + WinGlass.FindPreset(_cfg.Hotkey).Label + " kapan saja");
            }
            else
            {
                WinGlass.ApplyLayerMode(this, _cfg.LayerMode);
                if (_cfg.LayerMode == "desktop") _overlayOpen = false;
            }

            PollTelemetryAsync(false);
            _pollTimer.Start();
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WinGlass.WM_HOTKEY && wParam.ToInt32() == WinGlass.HOTKEY_ID)
            {
                ToggleOverlay();
                handled = true;
            }
            return IntPtr.Zero;
        }

        private void RegisterConfiguredHotkey()
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            WinGlass.UnregisterHotKey(hwnd, WinGlass.HOTKEY_ID);

            var pref = WinGlass.FindPreset(_cfg.Hotkey);
            if (WinGlass.RegisterHotKey(hwnd, WinGlass.HOTKEY_ID, pref.Modifiers, pref.Vk))
            {
                _cfg.Hotkey = pref.Id;
                UpdateHotkeyVisuals();
                return;
            }
            foreach (var p in WinGlass.Presets)
            {
                if (p.Id != pref.Id && WinGlass.RegisterHotKey(hwnd, WinGlass.HOTKEY_ID, p.Modifiers, p.Vk))
                {
                    _cfg.Hotkey = p.Id;
                    ConfigStore.Save(_cfg);
                    UpdateHotkeyVisuals();
                    return;
                }
            }
        }

        private bool TryRebindHotkey(string id)
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return false;
            var prev = WinGlass.FindPreset(_cfg.Hotkey);
            var next = WinGlass.FindPreset(id);

            WinGlass.UnregisterHotKey(hwnd, WinGlass.HOTKEY_ID);
            if (WinGlass.RegisterHotKey(hwnd, WinGlass.HOTKEY_ID, next.Modifiers, next.Vk))
            {
                _cfg.Hotkey = next.Id;
                ConfigStore.Save(_cfg);
                UpdateHotkeyVisuals();
                UpdateTrayHotkeyLabel();
                return true;
            }
            // Restore previous
            WinGlass.RegisterHotKey(hwnd, WinGlass.HOTKEY_ID, prev.Modifiers, prev.Vk);
            return false;
        }

        private void PlaceInitialPosition()
        {
            var wa = SystemParameters.WorkArea;
            if (_cfg.X.HasValue && _cfg.Y.HasValue)
            {
                Left = Math.Max(wa.Left - 40, Math.Min(wa.Right - 120, _cfg.X.Value));
                Top = Math.Max(wa.Top, Math.Min(wa.Bottom - 80, _cfg.Y.Value));
            }
            else
            {
                Left = Math.Max(wa.Left + 12, wa.Right - WidgetWidth - 24);
                Top = wa.Top + 24;
            }
        }

        private void ResetPosition()
        {
            var wa = SystemParameters.WorkArea;
            Left = Math.Max(wa.Left + 12, wa.Right - WidgetWidth - 24);
            Top = wa.Top + 24;
            _cfg.X = Left;
            _cfg.Y = Top;
            ConfigStore.Save(_cfg);
            ShowToast("Posisi direset ke kanan atas");
        }

        private void SetupTrayIcon()
        {
            try
            {
                _tray = new WinForms.NotifyIcon();
                if (File.Exists(ConfigStore.IconPath))
                    _tray.Icon = new System.Drawing.Icon(ConfigStore.IconPath);
                else
                    _tray.Icon = System.Drawing.SystemIcons.Application;

                var hk = WinGlass.FindPreset(_cfg.Hotkey);
                _tray.Text = "AGY Pulse (" + hk.Label + ")";
                _tray.Visible = true;

                var menu = new WinForms.ContextMenuStrip();
                _trayToggleItem = new WinForms.ToolStripMenuItem("Buka / Tutup Overlay (" + hk.Label + ")");
                _trayToggleItem.Click += (s, e) => Dispatcher.BeginInvoke(new Action(ToggleOverlay));
                menu.Items.Add(_trayToggleItem);

                var miCompact = new WinForms.ToolStripMenuItem("Toggle Compact / Full HUD");
                miCompact.Click += (s, e) => Dispatcher.BeginInvoke(new Action(ToggleCompact));
                menu.Items.Add(miCompact);

                menu.Items.Add(new WinForms.ToolStripSeparator());

                var miOverlay = new WinForms.ToolStripMenuItem("Mode: Overlay (Shortcut Win+G)");
                miOverlay.Click += (s, e) => Dispatcher.BeginInvoke(new Action(() => SetLayerMode("overlay")));
                menu.Items.Add(miOverlay);

                var miDesk = new WinForms.ToolStripMenuItem("Mode: Desktop Home (Belakang)");
                miDesk.Click += (s, e) => Dispatcher.BeginInvoke(new Action(() => SetLayerMode("desktop")));
                menu.Items.Add(miDesk);

                var miTop = new WinForms.ToolStripMenuItem("Mode: Always on Top (Pin)");
                miTop.Click += (s, e) => Dispatcher.BeginInvoke(new Action(() => SetLayerMode("top")));
                menu.Items.Add(miTop);

                menu.Items.Add(new WinForms.ToolStripSeparator());

                var miAgy = new WinForms.ToolStripMenuItem("Buka Antigravity App");
                miAgy.Click += (s, e) => LaunchAntigravity();
                menu.Items.Add(miAgy);

                var miReset = new WinForms.ToolStripMenuItem("Reset Posisi Kanan Atas");
                miReset.Click += (s, e) => Dispatcher.BeginInvoke(new Action(ResetPosition));
                menu.Items.Add(miReset);

                menu.Items.Add(new WinForms.ToolStripSeparator());

                var miQuit = new WinForms.ToolStripMenuItem("Keluar AGY Pulse");
                miQuit.Click += (s, e) => Dispatcher.BeginInvoke(new Action(QuitApp));
                menu.Items.Add(miQuit);

                _tray.ContextMenuStrip = menu;
                _tray.DoubleClick += (s, e) => Dispatcher.BeginInvoke(new Action(ToggleOverlay));
            }
            catch { }
        }

        private void UpdateTrayHotkeyLabel()
        {
            try
            {
                if (_tray == null) return;
                var hk = WinGlass.FindPreset(_cfg.Hotkey);
                _tray.Text = "AGY Pulse (" + hk.Label + ")";
                if (_trayToggleItem != null)
                    _trayToggleItem.Text = "Buka / Tutup Overlay (" + hk.Label + ")";
            }
            catch { }
        }

        private bool _firstTrimDone;

        public void SummonOverlay()
        {
            _overlayOpen = true;
            _lastSummonUtc = DateTime.UtcNow;
            WinGlass.BringOverlayFront(this);
            WinGlass.ApplyGlass(this, _cfg.BlurEnabled);
            PlayPopInAnimation();
            if (!_clockTimer.IsEnabled) _clockTimer.Start();
            if (!_pollTimer.IsEnabled) _pollTimer.Start();
            UpdateClock();
            PollTelemetryAsync(false);
        }

        public void DismissOverlay()
        {
            _overlayOpen = false;
            if (_cfg.LayerMode == "desktop")
            {
                WinGlass.SendToDesktopBottom(this);
            }
            else
            {
                Hide();
                // Zero-CPU + ultra-low RAM sleep while hidden waiting for Win+J
                _pollTimer.Stop();
                _clockTimer.Stop();
                Task.Run(() => WinGlass.TrimMemory());
            }
        }

        public void ToggleOverlay()
        {
            if (_cfg.LayerMode == "desktop")
            {
                if (_overlayOpen && IsVisible) DismissOverlay();
                else SummonOverlay();
            }
            else
            {
                if (IsVisible) DismissOverlay();
                else SummonOverlay();
            }
        }

        private void OnWindowKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                if (_inSettings) CloseSettings();
                else DismissOverlay();
                e.Handled = true;
            }
        }

        private void OnWindowDeactivated(object sender, EventArgs e)
        {
            if (_quitting || _inSettings) return;
            if ((DateTime.UtcNow - _lastSummonUtc).TotalMilliseconds < 420) return;
            if (WinGlass.IsForegroundOwnedByCurrentProcess()) return;

            if (_cfg.LayerMode == "overlay" && _cfg.AutoDismiss)
            {
                _overlayOpen = false;
                Hide();
                _pollTimer.Stop();
                _clockTimer.Stop();
                Task.Run(() => WinGlass.TrimMemory());
            }
            else if (_cfg.LayerMode == "desktop")
            {
                _overlayOpen = false;
                WinGlass.SendToDesktopBottom(this);
            }
        }

        private void OnWindowStateChanged(object sender, EventArgs e)
        {
            if (_cfg.LayerMode == "desktop" && WindowState == WindowState.Minimized && !_quitting)
            {
                WindowState = WindowState.Normal;
                WinGlass.SendToDesktopBottom(this);
            }
        }

        private void PlayPopInAnimation()
        {
            if (_shell == null || _shellScale == null || _shellTrans == null) return;
            var dur = new Duration(TimeSpan.FromMilliseconds(210));
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

            _shell.BeginAnimation(OpacityProperty, new DoubleAnimation(0.18, 1.0, dur) { EasingFunction = ease });
            _shellScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.955, 1.0, dur) { EasingFunction = ease });
            _shellScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.955, 1.0, dur) { EasingFunction = ease });
            _shellTrans.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-9.0, 0.0, dur) { EasingFunction = ease });
        }

        private void QuitApp()
        {
            _quitting = true;
            _writesTracker.Flush();
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero) WinGlass.UnregisterHotKey(hwnd, WinGlass.HOTKEY_ID);
            }
            catch { }
            if (_tray != null) { _tray.Visible = false; _tray.Dispose(); _tray = null; }
            Application.Current.Shutdown();
        }

        // ==================== UI BUILDER ====================
        private void BuildUi()
        {
            _shellScale = new ScaleTransform(1.0, 1.0);
            _shellTrans = new TranslateTransform(0.0, 0.0);
            var tg = new TransformGroup();
            tg.Children.Add(_shellScale);
            tg.Children.Add(_shellTrans);

            _shell = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                ClipToBounds = true,
                RenderTransformOrigin = new Point(1.0, 0.0),
                RenderTransform = tg
            };

            var rootLayer = new Grid();

            // Subtle cosmic aurora blobs behind content
            var auroraCanvas = new Canvas { IsHitTestVisible = false, ClipToBounds = true };
            _auroraA = new Ellipse { Width = 240, Height = 240, Effect = new BlurEffect { Radius = 58 } };
            Canvas.SetLeft(_auroraA, -80); Canvas.SetTop(_auroraA, -85);
            _auroraB = new Ellipse { Width = 250, Height = 250, Effect = new BlurEffect { Radius = 64 } };
            Canvas.SetLeft(_auroraB, 195); Canvas.SetTop(_auroraB, 515);
            auroraCanvas.Children.Add(_auroraA);
            auroraCanvas.Children.Add(_auroraB);
            rootLayer.Children.Add(auroraCanvas);

            // Top luminous glass specular line
            var topSpecular = new Border
            {
                Height = 1,
                VerticalAlignment = VerticalAlignment.Top,
                IsHitTestVisible = false,
                Background = new LinearGradientBrush(
                    new GradientStopCollection
                    {
                        new GradientStop(Color.FromArgb(20, 255, 255, 255), 0.0),
                        new GradientStop(Color.FromArgb(115, 255, 255, 255), 0.5),
                        new GradientStop(Color.FromArgb(20, 255, 255, 255), 1.0)
                    }, 0)
            };
            rootLayer.Children.Add(topSpecular);

            // Inner padded container
            var padGrid = new Grid { Margin = new Thickness(12, 11, 12, 11) };
            _mainView = BuildMainView();
            _settingsView = BuildSettingsView();
            _settingsView.Visibility = Visibility.Collapsed;
            padGrid.Children.Add(_mainView);
            padGrid.Children.Add(_settingsView);

            // Floating Toast
            _toastTxt = new TextBlock
            {
                Foreground = Brushes.White,
                FontSize = 11,
                FontWeight = FontWeights.Medium
            };
            _toastBorder = new Border
            {
                Child = _toastTxt,
                Background = new SolidColorBrush(Color.FromArgb(236, 8, 15, 34)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(130, 148, 206, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(12, 5, 12, 5),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 4),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            padGrid.Children.Add(_toastBorder);

            rootLayer.Children.Add(padGrid);
            _shell.Child = rootLayer;
            Content = _shell;
        }

        private Grid BuildMainView()
        {
            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Header
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Hero Clock
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Compact strip
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Full body

            // 1. HEADER (Draggable)
            var header = new Grid { Height = 28, Margin = new Thickness(0, 0, 0, 7), Background = Brushes.Transparent };
            header.MouseLeftButtonDown += (s, e) =>
            {
                if (e.LeftButton == MouseButtonState.Pressed)
                {
                    try { DragMove(); } catch { }
                }
            };

            var brandSp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            brandSp.Children.Add(BuildOrbLogo());

            _brandTitle = new TextBlock
            {
                Text = "AGY PULSE",
                FontFamily = FontDisplay,
                FontWeight = FontWeights.Bold,
                FontSize = 12.5,
                Margin = new Thickness(7, 0, 7, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            brandSp.Children.Add(_brandTitle);

            var stSp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _statusDot = new Ellipse { Width = 6, Height = 6, Fill = BrushHex("#6E809F"), Margin = new Thickness(0, 0, 5, 0) };
            _statusText = new TextBlock { Text = "SYNC", FontFamily = FontMono, FontSize = 9.5, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#A8B7CF") };
            stSp.Children.Add(_statusDot);
            stSp.Children.Add(_statusText);
            _statusPill = new Border
            {
                Child = stSp,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(7, 2, 7, 2),
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(35, 255, 255, 255)),
                VerticalAlignment = VerticalAlignment.Center
            };
            brandSp.Children.Add(_statusPill);
            header.Children.Add(brandSp);

            // Header Right Action Buttons
            var actSp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            var modeSp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _layerIconTxt = new TextBlock { Text = "⚡", FontSize = 10.5, Margin = new Thickness(0, 0, 3, 0), Foreground = Brushes.White };
            _layerLabelTxt = new TextBlock { Text = "HUD", FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White };
            modeSp.Children.Add(_layerIconTxt);
            modeSp.Children.Add(_layerLabelTxt);
            _btnLayerMode = MakePillButton(modeSp, 24, new Thickness(7, 0, 7, 0), "Ganti mode (Overlay HUD / Desktop Home / Always Top)", () =>
            {
                string next = _cfg.LayerMode == "overlay" ? "desktop" : (_cfg.LayerMode == "desktop" ? "top" : "overlay");
                SetLayerMode(next);
                string msg = next == "overlay" ? ("Mode Overlay (" + WinGlass.FindPreset(_cfg.Hotkey).Label + ")")
                           : (next == "desktop" ? "Mode Desktop Home" : "Mode Always on Top");
                ShowToast(msg);
            });
            actSp.Children.Add(_btnLayerMode);

            _btnCompactTxt = new TextBlock { Text = "−", FontSize = 13, Foreground = BrushHex("#CBD5E1"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            actSp.Children.Add(MakeIconButton(_btnCompactTxt, "Compact / Full HUD", ToggleCompact, false));
            actSp.Children.Add(MakeIconButton(new TextBlock { Text = "⚙", FontSize = 12, Foreground = BrushHex("#CBD5E1"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, "Setelan Glass & Shortcut", OpenSettings, false));
            actSp.Children.Add(MakeIconButton(new TextBlock { Text = "×", FontSize = 14, Foreground = BrushHex("#CBD5E1"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, "Tutup Overlay (Esc)", DismissOverlay, true));
            header.Children.Add(actSp);
            Grid.SetRow(header, 0);
            g.Children.Add(header);

            // 2. HERO CLOCK & ACTIVE MODEL
            var heroWrap = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            var hero = new Grid { Margin = new Thickness(2, 0, 2, 9) };

            var clockSp = new StackPanel();
            var cRow = new StackPanel { Orientation = Orientation.Horizontal };
            _clockHm = new TextBlock { Text = "00:00", FontFamily = FontDisplay, FontSize = 27, FontWeight = FontWeights.Bold, Foreground = BrushHex("#F8FAFC"), LineHeight = 28 };
            _clockSec = new TextBlock { Text = ":00", FontFamily = FontMono, FontSize = 11, Foreground = BrushHex("#6E809F"), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(2, 0, 7, 3) };
            _streakTxt = new TextBlock { Text = "🔥 0d", FontFamily = FontMono, FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#FDE68A") };
            var streakPill = new Border
            {
                Child = _streakTxt,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(6, 2, 6, 2),
                Background = new SolidColorBrush(Color.FromArgb(36, 251, 191, 36)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(78, 251, 191, 36)),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center
            };
            cRow.Children.Add(_clockHm);
            cRow.Children.Add(_clockSec);
            cRow.Children.Add(streakPill);
            _clockDate = new TextBlock { Text = "Memuat...", FontSize = 11, Foreground = BrushHex("#A8B7CF"), Margin = new Thickness(0, 3, 0, 0) };
            clockSp.Children.Add(cRow);
            clockSp.Children.Add(_clockDate);
            hero.Children.Add(clockSp);

            var heroRight = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            var mSp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _activeModelDot = new Ellipse { Width = 7, Height = 7, Fill = BrushHex("#38BDF8"), Margin = new Thickness(0, 0, 6, 0) };
            _activeModelTxt = new TextBlock { Text = "Memindai...", FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#F1F5F9"), MaxWidth = 152, TextTrimming = TextTrimming.CharacterEllipsis };
            mSp.Children.Add(_activeModelDot);
            mSp.Children.Add(_activeModelTxt);
            var modelPill = new Border
            {
                Child = mSp,
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(9, 4, 9, 4),
                Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Right
            };
            heroRight.Children.Add(modelPill);

            var powerSp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 5, 0, 0) };
            _hotkeyHintTxt = new TextBlock { Text = "Win+J", FontFamily = FontMono, FontSize = 9.5, FontWeight = FontWeights.SemiBold };
            _btnHotkeyHint = new Border
            {
                Child = _hotkeyHintTxt,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(6, 1, 6, 1),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 5, 0),
                Cursor = Cursors.Hand,
                ToolTip = "Shortcut Overlay (klik untuk ganti)"
            };
            _btnHotkeyHint.MouseLeftButtonUp += (s, e) => OpenSettings();
            powerSp.Children.Add(_btnHotkeyHint);

            _batteryTxt = new TextBlock { Text = "⚡ --%", FontFamily = FontMono, FontSize = 10, Foreground = BrushHex("#A8B7CF") };
            powerSp.Children.Add(MakeMetaChip(_batteryTxt));
            _convCountTxt = new TextBlock { Text = "0 sesi", FontFamily = FontMono, FontSize = 10, Foreground = BrushHex("#A8B7CF") };
            powerSp.Children.Add(MakeMetaChip(_convCountTxt));

            heroRight.Children.Add(powerSp);
            hero.Children.Add(heroRight);
            heroWrap.Children.Add(hero);

            // Smooth gradient divider
            heroWrap.Children.Add(MakeGradientDivider());
            Grid.SetRow(heroWrap, 1);
            g.Children.Add(heroWrap);

            // 3. COMPACT STRIP
            _compactStrip = MakeGlassCard(new Thickness(11, 8, 11, 8));
            _compactStrip.Visibility = Visibility.Collapsed;
            var cmpGrid = new Grid();
            cmpGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cmpGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            cmpGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cmpGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            cmpGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _compactTodayTxt = new TextBlock { Text = "0", FontFamily = FontMono, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#F8FAFC") };
            _compact5hTxt = new TextBlock { Text = "0", FontFamily = FontMono, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#F8FAFC") };
            _compactSysTxt = new TextBlock { Text = "0% · 0%", FontFamily = FontMono, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#F8FAFC") };

            var c1 = MakeCompactCol("AI HARI INI", _compactTodayTxt);
            var c2 = MakeCompactCol("5 JAM", _compact5hTxt);
            var c3 = MakeCompactCol("CPU / RAM", _compactSysTxt);
            Grid.SetColumn(c1, 0); cmpGrid.Children.Add(c1);
            var d1 = MakeVertDivider(); Grid.SetColumn(d1, 1); cmpGrid.Children.Add(d1);
            Grid.SetColumn(c2, 2); cmpGrid.Children.Add(c2);
            var d2 = MakeVertDivider(); Grid.SetColumn(d2, 3); cmpGrid.Children.Add(d2);
            Grid.SetColumn(c3, 4); cmpGrid.Children.Add(c3);
            _compactStrip.Child = cmpGrid;
            Grid.SetRow(_compactStrip, 2);
            g.Children.Add(_compactStrip);

            // 4. FULL BODY
            var fullContainer = new Grid();
            fullContainer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Usage Card
            fullContainer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Segmented Tabs
            fullContainer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Tab Content

            var usageCard = BuildUsageCard();
            Grid.SetRow(usageCard, 0);
            fullContainer.Children.Add(usageCard);

            var segNav = BuildSegmentedNav();
            Grid.SetRow(segNav, 1);
            fullContainer.Children.Add(segNav);

            var tabHost = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            var ov = BuildOverviewTab();
            var se = BuildSessionsTab();
            var ac = BuildActionsTab();
            _tabPanels["overview"] = ov;
            _tabPanels["sessions"] = se;
            _tabPanels["actions"] = ac;
            tabHost.Children.Add(ov);
            tabHost.Children.Add(se);
            tabHost.Children.Add(ac);
            Grid.SetRow(tabHost, 2);
            fullContainer.Children.Add(tabHost);

            _fullBody = new StackPanel(); // Wrapper reference toggled in compact mode
            var fullHost = new Grid();
            fullHost.Children.Add(fullContainer);
            // Replace _fullBody reference with wrapper grid via Tag/direct field
            _fullBody.Tag = fullHost;
            Grid.SetRow(fullHost, 3);
            g.Children.Add(fullHost);

            return g;
        }

        private UIElement BuildOrbLogo()
        {
            var c = new Canvas { Width = 22, Height = 22, VerticalAlignment = VerticalAlignment.Center };
            var ring = new Ellipse
            {
                Width = 18, Height = 18,
                Stroke = BrushHex("#38BDF8"),
                StrokeThickness = 1.8,
                StrokeDashArray = new DoubleCollection { 10, 3 }
            };
            Canvas.SetLeft(ring, 2); Canvas.SetTop(ring, 2);
            var core = new Ellipse
            {
                Width = 7, Height = 7,
                Fill = BrushHex("#38BDF8"),
                Effect = new DropShadowEffect { Color = ConfigStore.ColorFromHex("#38BDF8"), BlurRadius = 8, ShadowDepth = 0, Opacity = 0.85 }
            };
            Canvas.SetLeft(core, 7.5); Canvas.SetTop(core, 7.5);
            var inner = new Ellipse { Width = 3, Height = 3, Fill = Brushes.White };
            Canvas.SetLeft(inner, 9.5); Canvas.SetTop(inner, 9.5);
            var sat = new Ellipse { Width = 4, Height = 4, Fill = BrushHex("#34D399") };
            Canvas.SetLeft(sat, 15.5); Canvas.SetTop(sat, 4.5);
            c.Children.Add(ring); c.Children.Add(core); c.Children.Add(inner); c.Children.Add(sat);
            return c;
        }

        private Border BuildUsageCard()
        {
            var card = MakeGlassCard(new Thickness(11, 10, 11, 10));
            var sp = new StackPanel();

            // Timeframe pills + Metric Switcher (Token | Writes) + Refresh
            var topRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            var tfWrap = new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(2),
                Background = new SolidColorBrush(Color.FromArgb(115, 4, 7, 18)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            var tfSp = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var item in new[] { Tuple.Create("5h", "5J"), Tuple.Create("today", "Hari"), Tuple.Create("7d", "7H"), Tuple.Create("all", "All") })
            {
                string key = item.Item1;
                var tb = new TextBlock { Text = item.Item2, FontSize = 9.8, FontWeight = FontWeights.Medium, Foreground = BrushHex("#A8B7CF") };
                var b = new Border
                {
                    Child = tb,
                    CornerRadius = new CornerRadius(6.5),
                    Padding = new Thickness(6.5, 3, 6.5, 3),
                    Cursor = Cursors.Hand,
                    Background = Brushes.Transparent
                };
                b.MouseLeftButtonUp += (s, e) =>
                {
                    _cfg.Timeframe = key;
                    ConfigStore.Save(_cfg);
                    UpdateTimeframeVisuals();
                    RenderAgy();
                };
                _tfBtns[key] = b;
                tfSp.Children.Add(b);
            }
            tfWrap.Child = tfSp;
            topRow.Children.Add(tfWrap);

            // Right group: [Token | Tulis | Baca] pill + refresh icon
            var rightTools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            var metWrap = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(2),
                Margin = new Thickness(0, 0, 5, 0),
                Background = new SolidColorBrush(Color.FromArgb(115, 4, 7, 18)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)),
                BorderThickness = new Thickness(1)
            };
            var metSp = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var mi in new[] { Tuple.Create("tokens", "Token"), Tuple.Create("writes", "Tulis"), Tuple.Create("reads", "Baca") })
            {
                string mKey = mi.Item1;
                var tb = new TextBlock { Text = mi.Item2, FontSize = 9.8, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#A8B7CF") };
                var b = new Border
                {
                    Child = tb,
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(6.5, 3, 6.5, 3),
                    Cursor = Cursors.Hand,
                    Background = Brushes.Transparent
                };
                b.MouseLeftButtonUp += (s, e) =>
                {
                    _cfg.MetricMode = mKey;
                    ConfigStore.Save(_cfg);
                    UpdateTimeframeVisuals();
                    RenderAgy();
                };
                _metricBtns[mKey] = b;
                metSp.Children.Add(b);
            }
            metWrap.Child = metSp;
            rightTools.Children.Add(metWrap);

            var refBtn = MakeIconButton(new TextBlock { Text = "↻", FontSize = 13, Foreground = BrushHex("#A8B7CF"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, "Sinkron ulang data AGY & SSD", () =>
            {
                PollTelemetryAsync(true);
                ShowToast("Data AGY & Host Writes tersinkron");
            }, false);
            refBtn.Margin = new Thickness(0);
            rightTools.Children.Add(refBtn);
            topRow.Children.Add(rightTools);
            sp.Children.Add(topRow);

            // Hero Token Numbers + Cache Ring
            var heroGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var numSp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            _usageCaption = new TextBlock { Text = "TOTAL TOKEN DIPROSES · HARI INI", FontSize = 9.5, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#6E809F") };
            numSp.Children.Add(_usageCaption);

            var bigRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) };
            _heroTokensTxt = new TextBlock { Text = "0", FontFamily = FontDisplay, FontSize = 29, FontWeight = FontWeights.Bold, Foreground = Brushes.White, LineHeight = 31 };
            _heroActiveTxt = new TextBlock { Text = "0 aktif", FontFamily = FontMono, FontSize = 10, FontWeight = FontWeights.Medium };
            _heroActivePill = new Border
            {
                Child = _heroActiveTxt,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(6, 2, 6, 2),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(8, 0, 0, 4),
                VerticalAlignment = VerticalAlignment.Bottom
            };
            bigRow.Children.Add(_heroTokensTxt);
            bigRow.Children.Add(_heroActivePill);
            numSp.Children.Add(bigRow);

            // Goal Progress bar
            var goalRow = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            goalRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            goalRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var goalTrack = new Border { Height = 5, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)), VerticalAlignment = VerticalAlignment.Center, ClipToBounds = true };
            _goalBarFill = new Border { Height = 5, Width = 0, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left };
            goalTrack.Child = _goalBarFill;
            _goalMetaTxt = new TextBlock { Text = "0% target", FontFamily = FontMono, FontSize = 9.5, Foreground = BrushHex("#A8B7CF"), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(goalTrack, 0); goalRow.Children.Add(goalTrack);
            Grid.SetColumn(_goalMetaTxt, 1); goalRow.Children.Add(_goalMetaTxt);
            numSp.Children.Add(goalRow);

            Grid.SetColumn(numSp, 0);
            heroGrid.Children.Add(numSp);

            // Cache Hit Radial Ring (62x62)
            var ringGrid = new Grid { Width = 62, Height = 62, ToolTip = "Efisiensi Context Cache Antigravity" };
            var bgRing = new Ellipse { Width = 54, Height = 54, Stroke = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)), StrokeThickness = 5 };
            ringGrid.Children.Add(bgRing);

            _cacheArcPath = new System.Windows.Shapes.Path
            {
                Stroke = BrushHex("#34D399"),
                StrokeThickness = 5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Effect = new DropShadowEffect { Color = ConfigStore.ColorFromHex("#34D399"), BlurRadius = 8, ShadowDepth = 0, Opacity = 0.6 }
            };
            ringGrid.Children.Add(_cacheArcPath);

            var ringCenter = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            _cachePctTxt = new TextBlock { Text = "0%", FontFamily = FontMono, FontSize = 11.5, FontWeight = FontWeights.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center };
            _ringSubLbl = new TextBlock { Text = "CACHE", FontSize = 7.8, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#6E809F"), HorizontalAlignment = HorizontalAlignment.Center };
            ringCenter.Children.Add(_cachePctTxt);
            ringCenter.Children.Add(_ringSubLbl);
            ringGrid.Children.Add(ringCenter);

            Grid.SetColumn(ringGrid, 1);
            heroGrid.Children.Add(ringGrid);
            sp.Children.Add(heroGrid);

            // 4 Micro Stat Chips (dynamic labels for Token vs Disk Writes mode)
            var microGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            for (int i = 0; i < 4; i++) microGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _lblMicro0 = new TextBlock { Text = "Input", FontSize = 9, Foreground = BrushHex("#6E809F"), HorizontalAlignment = HorizontalAlignment.Center };
            _lblMicro1 = new TextBlock { Text = "Output", FontSize = 9, Foreground = BrushHex("#6E809F"), HorizontalAlignment = HorizontalAlignment.Center };
            _lblMicro2 = new TextBlock { Text = "Turns", FontSize = 9, Foreground = BrushHex("#6E809F"), HorizontalAlignment = HorizontalAlignment.Center };
            _lblMicro3 = new TextBlock { Text = "Tools", FontSize = 9, Foreground = BrushHex("#6E809F"), HorizontalAlignment = HorizontalAlignment.Center };
            _statInput = new TextBlock { Text = "0", FontFamily = FontMono, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#F1F5F9"), HorizontalAlignment = HorizontalAlignment.Center };
            _statOutput = new TextBlock { Text = "0", FontFamily = FontMono, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#F1F5F9"), HorizontalAlignment = HorizontalAlignment.Center };
            _statTurns = new TextBlock { Text = "0", FontFamily = FontMono, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#F1F5F9"), HorizontalAlignment = HorizontalAlignment.Center };
            _statTools = new TextBlock { Text = "0", FontFamily = FontMono, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#F1F5F9"), HorizontalAlignment = HorizontalAlignment.Center };

            var m0 = MakeMicroTile(_lblMicro0, _statInput, new Thickness(0, 0, 4, 0));
            var m1 = MakeMicroTile(_lblMicro1, _statOutput, new Thickness(2, 0, 2, 0));
            var m2 = MakeMicroTile(_lblMicro2, _statTurns, new Thickness(2, 0, 2, 0));
            var m3 = MakeMicroTile(_lblMicro3, _statTools, new Thickness(4, 0, 0, 0));
            Grid.SetColumn(m0, 0); microGrid.Children.Add(m0);
            Grid.SetColumn(m1, 1); microGrid.Children.Add(m1);
            Grid.SetColumn(m2, 2); microGrid.Children.Add(m2);
            Grid.SetColumn(m3, 3); microGrid.Children.Add(m3);
            sp.Children.Add(microGrid);

            // Interactive Activity Chart
            var chHead = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            _chartTitle = new TextBlock { Text = "Aktivitas Hari Ini (00–23)", FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#A8B7CF") };
            _chartHover = new TextBlock { Text = "Arahkan ke grafik", FontFamily = FontMono, FontSize = 9.5, Foreground = BrushHex("#38BDF8"), HorizontalAlignment = HorizontalAlignment.Right };
            chHead.Children.Add(_chartTitle);
            chHead.Children.Add(_chartHover);
            sp.Children.Add(chHead);

            _chartGrid = new Grid { Height = 54 };
            sp.Children.Add(_chartGrid);

            card.Child = sp;
            return card;
        }

        private Border BuildSegmentedNav()
        {
            var nav = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(3),
                Margin = new Thickness(0, 8, 0, 0),
                Background = new SolidColorBrush(Color.FromArgb(128, 5, 9, 22)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)),
                BorderThickness = new Thickness(1)
            };
            var g = new Grid();
            for (int i = 0; i < 3; i++) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var tabs = new[] { Tuple.Create("overview", "Overview"), Tuple.Create("sessions", "Sesi"), Tuple.Create("actions", "Aksi") };
            for (int i = 0; i < tabs.Length; i++)
            {
                string key = tabs[i].Item1;
                var tb = new TextBlock { Text = tabs[i].Item2, FontFamily = FontDisplay, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#A8B7CF"), HorizontalAlignment = HorizontalAlignment.Center };
                var b = new Border { Child = tb, CornerRadius = new CornerRadius(7), Padding = new Thickness(6, 5, 6, 5), Cursor = Cursors.Hand };
                b.MouseLeftButtonUp += (s, e) =>
                {
                    _cfg.ActiveTab = key;
                    ConfigStore.Save(_cfg);
                    UpdateTabVisuals();
                };
                _tabBtns[key] = b;
                Grid.SetColumn(b, i);
                g.Children.Add(b);
            }
            nav.Child = g;
            return nav;
        }

        private Grid BuildOverviewTab()
        {
            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Models Card
            var mCard = MakeGlassCard(new Thickness(11, 9, 11, 9));
            var mGrid = new Grid();
            mGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            mGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var mh = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            mh.Children.Add(new TextBlock { Text = "Distribusi Model AI", FontFamily = FontDisplay, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#F1F5F9") });
            _modelCountMeta = new TextBlock { Text = "0 model", FontFamily = FontMono, FontSize = 9.5, Foreground = BrushHex("#6E809F"), HorizontalAlignment = HorizontalAlignment.Right };
            mh.Children.Add(_modelCountMeta);
            Grid.SetRow(mh, 0); mGrid.Children.Add(mh);

            _modelsStack = new StackPanel();
            Grid.SetRow(_modelsStack, 1); mGrid.Children.Add(_modelsStack);
            mCard.Child = mGrid;
            Grid.SetRow(mCard, 0);
            g.Children.Add(mCard);

            // Vitals Card
            var vCard = MakeGlassCard(new Thickness(11, 9, 11, 9));
            vCard.Margin = new Thickness(0, 8, 0, 0);
            var vSp = new StackPanel();

            var vg = new Grid();
            vg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            vg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(11) });
            vg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            vg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            vg.RowDefinitions.Add(new RowDefinition { Height = new GridLength(7) });
            vg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _vCpuVal = MakeVitalVal(); _vCpuBar = MakeVitalBar("#38BDF8", "#818CF8");
            _vRamVal = MakeVitalVal(); _vRamBar = MakeVitalBar("#A78BFA", "#F472B6");
            _vDisk0Lbl = new TextBlock { Text = "Drive C:", FontSize = 10, Foreground = BrushHex("#A8B7CF") };
            _vDisk1Lbl = new TextBlock { Text = "Drive D:", FontSize = 10, Foreground = BrushHex("#A8B7CF") };
            _vDiskCVal = MakeVitalVal(); _vDiskCBar = MakeVitalBar("#34D399", "#22D3EE");
            _vDiskDVal = MakeVitalVal(); _vDiskDBar = MakeVitalBar("#22D3EE", "#38BDF8");

            var vc0 = MakeVitalCell(new TextBlock { Text = "CPU", FontSize = 10, Foreground = BrushHex("#A8B7CF") }, _vCpuVal, _vCpuBar); Grid.SetRow(vc0, 0); Grid.SetColumn(vc0, 0); vg.Children.Add(vc0);
            var vc1 = MakeVitalCell(new TextBlock { Text = "RAM", FontSize = 10, Foreground = BrushHex("#A8B7CF") }, _vRamVal, _vRamBar); Grid.SetRow(vc1, 0); Grid.SetColumn(vc1, 2); vg.Children.Add(vc1);
            var vc2 = MakeVitalCell(_vDisk0Lbl, _vDiskCVal, _vDiskCBar); Grid.SetRow(vc2, 2); Grid.SetColumn(vc2, 0); vg.Children.Add(vc2);
            var vc3 = MakeVitalCell(_vDisk1Lbl, _vDiskDVal, _vDiskDBar); Grid.SetRow(vc3, 2); Grid.SetColumn(vc3, 2); vg.Children.Add(vc3);
            vSp.Children.Add(vg);

            // NVMe SSD Total Host Writes + Host Reads + Today's AGY W/R Strip (clickable to cycle Token/Tulis/Baca!)
            var ssdStack = new StackPanel();

            var ssdWRow = new Grid();
            var ssdWLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            ssdWLeft.Children.Add(new TextBlock { Text = "Host Writes", FontSize = 9.8, Foreground = BrushHex("#A8B7CF"), Width = 66, VerticalAlignment = VerticalAlignment.Center });
            _ssdWritesVal = new TextBlock { Text = "--", FontFamily = FontMono, FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#38BDF8"), VerticalAlignment = VerticalAlignment.Center };
            ssdWLeft.Children.Add(_ssdWritesVal);
            _ssdMetaVal = new TextBlock { Text = "--", FontFamily = FontMono, FontSize = 9.5, Foreground = BrushHex("#34D399"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            ssdWRow.Children.Add(ssdWLeft);
            ssdWRow.Children.Add(_ssdMetaVal);
            ssdStack.Children.Add(ssdWRow);

            var ssdRRow = new Grid { Margin = new Thickness(0, 3, 0, 0) };
            var ssdRLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            ssdRLeft.Children.Add(new TextBlock { Text = "Host Reads", FontSize = 9.8, Foreground = BrushHex("#A8B7CF"), Width = 66, VerticalAlignment = VerticalAlignment.Center });
            _ssdReadsVal = new TextBlock { Text = "--", FontFamily = FontMono, FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#A78BFA"), VerticalAlignment = VerticalAlignment.Center };
            ssdRLeft.Children.Add(_ssdReadsVal);
            _ssdPohVal = new TextBlock { Text = "--", FontFamily = FontMono, FontSize = 9.5, Foreground = BrushHex("#6E809F"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            ssdRRow.Children.Add(ssdRLeft);
            ssdRRow.Children.Add(_ssdPohVal);
            ssdStack.Children.Add(ssdRRow);

            var agyWRow = new Grid { Margin = new Thickness(0, 4, 0, 0) };
            var agyWLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            agyWLeft.Children.Add(new TextBlock { Text = "AGY Hari Ini", FontSize = 9.5, Foreground = BrushHex("#6E809F"), Width = 66, VerticalAlignment = VerticalAlignment.Center });
            _agyTodayWriteVal = new TextBlock { Text = "--", FontFamily = FontMono, FontSize = 9.8, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#F1F5F9"), VerticalAlignment = VerticalAlignment.Center };
            agyWLeft.Children.Add(_agyTodayWriteVal);
            _agyWriteActionLbl = new TextBlock { Text = "Grafik ›", FontSize = 9.5, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#38BDF8"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            agyWRow.Children.Add(agyWLeft);
            agyWRow.Children.Add(_agyWriteActionLbl);
            ssdStack.Children.Add(agyWRow);

            _ssdStrip = new Border
            {
                Child = ssdStack,
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 5, 8, 5),
                Margin = new Thickness(0, 7, 0, 0),
                Background = new SolidColorBrush(Color.FromArgb(105, 6, 10, 24)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                ToolTip = "Klik untuk ganti grafik Token / Tulis / Baca"
            };
            _ssdStrip.MouseLeftButtonUp += (s, e) =>
            {
                _cfg.MetricMode = _cfg.MetricMode == "tokens" ? "writes" : (_cfg.MetricMode == "writes" ? "reads" : "tokens");
                ConfigStore.Save(_cfg);
                UpdateTimeframeVisuals();
                RenderAgy();
            };
            vSp.Children.Add(_ssdStrip);

            // Footer strip
            var fDiv = new Border { Height = 1, Background = new SolidColorBrush(Color.FromArgb(22, 255, 255, 255)), Margin = new Thickness(0, 8, 0, 6) };
            vSp.Children.Add(fDiv);
            var foot = new Grid();
            var netSp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _netDot = new Ellipse { Width = 6, Height = 6, Fill = BrushHex("#34D399"), Margin = new Thickness(0, 0, 5, 0) };
            _netTxt = new TextBlock { Text = "Online", FontFamily = FontMono, FontSize = 9.5, Foreground = BrushHex("#A8B7CF") };
            netSp.Children.Add(_netDot); netSp.Children.Add(_netTxt);
            _uptimeTxt = new TextBlock { Text = "Up --", FontFamily = FontMono, FontSize = 9.5, Foreground = BrushHex("#A8B7CF"), HorizontalAlignment = HorizontalAlignment.Center };
            _scanMsTxt = new TextBlock { Text = "Sync --ms", FontFamily = FontMono, FontSize = 9.5, Foreground = BrushHex("#A8B7CF"), HorizontalAlignment = HorizontalAlignment.Right };
            foot.Children.Add(netSp); foot.Children.Add(_uptimeTxt); foot.Children.Add(_scanMsTxt);
            vSp.Children.Add(foot);

            vCard.Child = vSp;
            Grid.SetRow(vCard, 1);
            g.Children.Add(vCard);

            return g;
        }

        private Border BuildSessionsTab()
        {
            var card = MakeGlassCard(new Thickness(11, 9, 11, 9));
            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var head = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            head.Children.Add(new TextBlock { Text = "Sesi Antigravity Terbaru", FontFamily = FontDisplay, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#F1F5F9") });
            _sessionsSummary = new TextBlock { Text = "0 aktif", FontFamily = FontMono, FontSize = 9.5, Foreground = BrushHex("#6E809F"), HorizontalAlignment = HorizontalAlignment.Right };
            head.Children.Add(_sessionsSummary);
            Grid.SetRow(head, 0); g.Children.Add(head);

            _sessionsStack = new StackPanel();
            var sc = new ScrollViewer { Content = _sessionsStack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            Grid.SetRow(sc, 1); g.Children.Add(sc);
            card.Child = g;
            return card;
        }

        private Grid BuildActionsTab()
        {
            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var actGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            for (int i = 0; i < 4; i++) actGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var b0 = MakeActionTile("✦", "Antigravity", LaunchAntigravity, new Thickness(0, 0, 4, 0));
            var b1 = MakeActionTile("◈", "Data AGY", OpenAgyDataDir, new Thickness(2, 0, 2, 0));
            var b2 = MakeActionTile("▤", "Export", ExportUsageReport, new Thickness(2, 0, 2, 0));
            var b3 = MakeActionTile("↻", "Deep Sync", () => { PollTelemetryAsync(true); ShowToast("Deep sync selesai"); }, new Thickness(4, 0, 0, 0));
            Grid.SetColumn(b0, 0); actGrid.Children.Add(b0);
            Grid.SetColumn(b1, 1); actGrid.Children.Add(b1);
            Grid.SetColumn(b2, 2); actGrid.Children.Add(b2);
            Grid.SetColumn(b3, 3); actGrid.Children.Add(b3);
            Grid.SetRow(actGrid, 0); g.Children.Add(actGrid);

            var noteCard = MakeGlassCard(new Thickness(11, 9, 11, 9));
            var ng = new Grid();
            ng.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            ng.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var nh = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            nh.Children.Add(new TextBlock { Text = "Catatan Cepat Desktop", FontFamily = FontDisplay, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#F1F5F9") });
            _noteMetaTxt = new TextBlock { Text = "Tersimpan", FontFamily = FontMono, FontSize = 9.5, Foreground = BrushHex("#6E809F"), HorizontalAlignment = HorizontalAlignment.Right };
            nh.Children.Add(_noteMetaTxt);
            Grid.SetRow(nh, 0); ng.Children.Add(nh);

            _noteBox = new TextBox
            {
                Text = _cfg.QuickNote ?? "",
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                Background = new SolidColorBrush(Color.FromArgb(120, 5, 9, 22)),
                Foreground = BrushHex("#F1F5F9"),
                CaretBrush = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromArgb(28, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 7, 8, 7),
                FontSize = 11.5,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            _noteBox.TextChanged += (s, e) =>
            {
                _noteMetaTxt.Text = "Menyimpan...";
                _noteSaveTimer.Stop();
                _noteSaveTimer.Start();
            };
            Grid.SetRow(_noteBox, 1); ng.Children.Add(_noteBox);
            noteCard.Child = ng;
            Grid.SetRow(noteCard, 1); g.Children.Add(noteCard);

            return g;
        }

        private Grid BuildSettingsView()
        {
            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Settings Header (draggable)
            var head = new Grid { Height = 30, Margin = new Thickness(0, 0, 0, 8), Background = Brushes.Transparent };
            head.MouseLeftButtonDown += (s, e) => { if (e.LeftButton == MouseButtonState.Pressed) { try { DragMove(); } catch { } } };
            var backBtn = MakePillButton(new TextBlock { Text = "← Kembali", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White }, 26, new Thickness(10, 0, 10, 0), "Kembali ke HUD", CloseSettings);
            backBtn.HorizontalAlignment = HorizontalAlignment.Left;
            head.Children.Add(backBtn);
            head.Children.Add(new TextBlock { Text = "Setelan AGY Pulse", FontFamily = FontDisplay, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#F1F5F9"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center });
            Grid.SetRow(head, 0); g.Children.Add(head);

            var sp = new StackPanel();

            // 1. Theme swatches
            var c1 = MakeGlassCard(new Thickness(11, 9, 11, 9));
            var s1 = new StackPanel();
            s1.Children.Add(new TextBlock { Text = "Tema Cahaya Glass", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#F1F5F9"), Margin = new Thickness(0, 0, 0, 7) });
            var swGrid = new Grid();
            for (int i = 0; i < 4; i++) swGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            int ti = 0;
            foreach (var kv in ConfigStore.Themes)
            {
                var pal = kv.Value;
                var colSp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                colSp.Children.Add(new Ellipse
                {
                    Width = 16, Height = 16, Margin = new Thickness(0, 0, 0, 4),
                    Fill = new LinearGradientBrush(pal.Accent1, pal.Accent2, 45)
                });
                colSp.Children.Add(new TextBlock { Text = pal.Label, FontSize = 10, Foreground = BrushHex("#CBD5E1"), HorizontalAlignment = HorizontalAlignment.Center });
                var b = new Border
                {
                    Child = colSp,
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(4, 6, 4, 6),
                    Margin = new Thickness(ti == 0 ? 0 : 3, 0, ti == 3 ? 0 : 3, 0),
                    BorderThickness = new Thickness(1),
                    Background = new SolidColorBrush(Color.FromArgb(115, 6, 10, 24)),
                    Cursor = Cursors.Hand
                };
                string tid = pal.Id;
                b.MouseLeftButtonUp += (s, e) =>
                {
                    _cfg.Theme = tid;
                    ConfigStore.Save(_cfg);
                    ApplyThemeVisuals();
                    RenderAgy();
                };
                _themeBtns[tid] = b;
                Grid.SetColumn(b, ti++);
                swGrid.Children.Add(b);
            }
            s1.Children.Add(swGrid);
            c1.Child = s1;
            sp.Children.Add(c1);

            // 2. Opacity + Blur
            var c2 = MakeGlassCard(new Thickness(11, 9, 11, 9));
            c2.Margin = new Thickness(0, 8, 0, 0);
            var s2 = new StackPanel();
            var opRow = new Grid();
            var opLblSp = new StackPanel();
            opLblSp.Children.Add(new TextBlock { Text = "Opasitas Kaca", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#F1F5F9") });
            opLblSp.Children.Add(new TextBlock { Text = "Transparansi panel di atas wallpaper", FontSize = 9.8, Foreground = BrushHex("#6E809F") });
            _opacityLbl = new TextBlock { Text = Math.Round(_cfg.GlassOpacity * 100) + "%", FontFamily = FontMono, FontSize = 11, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
            opRow.Children.Add(opLblSp); opRow.Children.Add(_opacityLbl);
            s2.Children.Add(opRow);

            _opacitySlider = new Slider { Minimum = 22, Maximum = 88, Value = Math.Round(_cfg.GlassOpacity * 100), Margin = new Thickness(0, 6, 0, 6), IsMoveToPointEnabled = true };
            _opacitySlider.ValueChanged += (s, e) =>
            {
                _cfg.GlassOpacity = Math.Round(e.NewValue) / 100.0;
                _opacityLbl.Text = Math.Round(e.NewValue) + "%";
                ApplyGlassOpacityOnly();
            };
            _opacitySlider.PreviewMouseLeftButtonUp += (s, e) => ConfigStore.Save(_cfg);
            s2.Children.Add(_opacitySlider);

            s2.Children.Add(MakeGradientDivider(new Thickness(0, 2, 0, 7)));
            _togBlur = MakePillToggle(_cfg.BlurEnabled, (val) =>
            {
                _cfg.BlurEnabled = val;
                ConfigStore.Save(_cfg);
                WinGlass.ApplyGlass(this, val);
                ShowToast(val ? "Acrylic Blur Aktif" : "Acrylic Blur Mati");
            });
            s2.Children.Add(MakeToggleRow("Blur Acrylic Win11", "Efek kaca buram real-time ke desktop", _togBlur));
            c2.Child = s2;
            sp.Children.Add(c2);

            // 3. Shortcut Overlay (Win+G style) + Auto-Dismiss
            var c3 = MakeGlassCard(new Thickness(11, 9, 11, 9));
            c3.Margin = new Thickness(0, 8, 0, 0);
            var s3 = new StackPanel();
            var hkRow = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            var hkSp = new StackPanel();
            hkSp.Children.Add(new TextBlock { Text = "Shortcut Overlay (Gaya Win+G)", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#F1F5F9") });
            hkSp.Children.Add(new TextBlock { Text = "Tekan kapan saja dari aplikasi mana pun", FontSize = 9.8, Foreground = BrushHex("#6E809F") });
            _activeHkBadge = new TextBlock { Text = WinGlass.FindPreset(_cfg.Hotkey).Label, FontFamily = FontMono, FontSize = 10.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            hkRow.Children.Add(hkSp); hkRow.Children.Add(_activeHkBadge);
            s3.Children.Add(hkRow);

            var hkWrap = new WrapPanel();
            foreach (var p in WinGlass.Presets)
            {
                string pid = p.Id;
                var tb = new TextBlock { Text = p.Label, FontFamily = FontMono, FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#A8B7CF"), HorizontalAlignment = HorizontalAlignment.Center };
                var b = new Border
                {
                    Child = tb,
                    CornerRadius = new CornerRadius(7),
                    Padding = new Thickness(9, 5, 9, 5),
                    Margin = new Thickness(0, 0, 5, 5),
                    BorderThickness = new Thickness(1),
                    Background = new SolidColorBrush(Color.FromArgb(120, 6, 10, 24)),
                    Cursor = Cursors.Hand
                };
                b.MouseLeftButtonUp += (s, e) =>
                {
                    if (TryRebindHotkey(pid)) ShowToast("Shortcut aktif: " + WinGlass.FindPreset(pid).Label);
                    else ShowToast("Shortcut dipakai sistem");
                };
                _hkBtns[pid] = b;
                hkWrap.Children.Add(b);
            }
            s3.Children.Add(hkWrap);

            s3.Children.Add(MakeGradientDivider(new Thickness(0, 3, 0, 7)));
            _togAutoDismiss = MakePillToggle(_cfg.AutoDismiss, (val) =>
            {
                _cfg.AutoDismiss = val;
                ConfigStore.Save(_cfg);
                ShowToast(val ? "Auto-tutup klik luar aktif" : "Overlay tetap terbuka");
            });
            s3.Children.Add(MakeToggleRow("Auto-Tutup Klik Luar", "Tutup overlay otomatis saat klik luar (ala Win+G)", _togAutoDismiss));
            c3.Child = s3;
            sp.Children.Add(c3);

            // 4. Layer Mode + Auto-Start Windows
            var c4 = MakeGlassCard(new Thickness(11, 9, 11, 9));
            c4.Margin = new Thickness(0, 8, 0, 0);
            var s4 = new StackPanel();
            s4.Children.Add(new TextBlock { Text = "Mode Tampilan Layar", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#F1F5F9"), Margin = new Thickness(0, 0, 0, 7) });
            var mg = new Grid();
            for (int i = 0; i < 3; i++) mg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var modes = new[] { Tuple.Create("overlay", "Overlay HUD"), Tuple.Create("desktop", "Desktop Home"), Tuple.Create("top", "Always Top") };
            for (int i = 0; i < modes.Length; i++)
            {
                string mk = modes[i].Item1;
                var tb = new TextBlock { Text = modes[i].Item2, FontSize = 10.5, FontWeight = FontWeights.Medium, Foreground = BrushHex("#A8B7CF"), HorizontalAlignment = HorizontalAlignment.Center };
                var b = new Border
                {
                    Child = tb,
                    CornerRadius = new CornerRadius(7),
                    Padding = new Thickness(4, 6, 4, 6),
                    Margin = new Thickness(i == 0 ? 0 : 3, 0, i == 2 ? 0 : 3, 0),
                    BorderThickness = new Thickness(1),
                    Background = new SolidColorBrush(Color.FromArgb(115, 6, 10, 24)),
                    Cursor = Cursors.Hand
                };
                b.MouseLeftButtonUp += (s, e) => SetLayerMode(mk);
                _modeBtns[mk] = b;
                Grid.SetColumn(b, i);
                mg.Children.Add(b);
            }
            s4.Children.Add(mg);

            s4.Children.Add(MakeGradientDivider(new Thickness(0, 8, 0, 7)));
            _togStartup = MakePillToggle(WinGlass.IsAutoStartEnabled(), (val) =>
            {
                WinGlass.SetAutoStart(val);
                bool actual = WinGlass.IsAutoStartEnabled();
                SetPillToggleVisual(_togStartup, actual);
                ShowToast(actual ? "Auto-Start Windows aktif" : "Auto-Start dimatikan");
            });
            s4.Children.Add(MakeToggleRow("Auto-Start Windows", "Aktif otomatis tiap nyala laptop", _togStartup));
            c4.Child = s4;
            sp.Children.Add(c4);

            // 5. Refresh Interval & Daily Goal Pills
            var c5 = MakeGlassCard(new Thickness(11, 9, 11, 9));
            c5.Margin = new Thickness(0, 8, 0, 0);
            var s5 = new StackPanel();
            s5.Children.Add(new TextBlock { Text = "Interval Sync AGY", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#F1F5F9"), Margin = new Thickness(0, 0, 0, 5) });
            var rSp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            foreach (int sec in new[] { 2, 4, 8, 15 })
            {
                int sv = sec;
                var tb = new TextBlock { Text = sv + "d", FontFamily = FontMono, FontSize = 10, Foreground = BrushHex("#A8B7CF") };
                var b = new Border { Child = tb, CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 5, 0), BorderThickness = new Thickness(1), Cursor = Cursors.Hand };
                b.MouseLeftButtonUp += (s, e) =>
                {
                    _cfg.RefreshSec = sv;
                    ConfigStore.Save(_cfg);
                    _pollTimer.Interval = TimeSpan.FromSeconds(sv);
                    UpdateSettingsSelectionVisuals();
                    ShowToast("Sync tiap " + sv + " detik");
                };
                _refreshBtns[sv] = b;
                rSp.Children.Add(b);
            }
            s5.Children.Add(rSp);

            s5.Children.Add(new TextBlock { Text = "Target Token Harian", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#F1F5F9"), Margin = new Thickness(0, 0, 0, 5) });
            var gSp = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var gp in new[] { Tuple.Create(25000000L, "25M"), Tuple.Create(50000000L, "50M"), Tuple.Create(100000000L, "100M"), Tuple.Create(250000000L, "250M") })
            {
                long gv = gp.Item1;
                var tb = new TextBlock { Text = gp.Item2, FontFamily = FontMono, FontSize = 10, Foreground = BrushHex("#A8B7CF") };
                var b = new Border { Child = tb, CornerRadius = new CornerRadius(6), Padding = new Thickness(9, 4, 9, 4), Margin = new Thickness(0, 0, 5, 0), BorderThickness = new Thickness(1), Cursor = Cursors.Hand };
                b.MouseLeftButtonUp += (s, e) =>
                {
                    _cfg.DailyTokenGoal = gv;
                    ConfigStore.Save(_cfg);
                    UpdateSettingsSelectionVisuals();
                    RenderAgy();
                };
                _goalBtns[gv] = b;
                gSp.Children.Add(b);
            }
            s5.Children.Add(gSp);

            s5.Children.Add(MakeGradientDivider(new Thickness(0, 9, 0, 7)));
            var nameRow = new Grid();
            nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
            var nl = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            nl.Children.Add(new TextBlock { Text = "Nama Panggilan", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#F1F5F9") });
            nl.Children.Add(new TextBlock { Text = "Ditampilkan di sapaan jam", FontSize = 9.5, Foreground = BrushHex("#6E809F") });
            Grid.SetColumn(nl, 0); nameRow.Children.Add(nl);

            _displayNameBox = new TextBox
            {
                Text = _cfg.DisplayName ?? Environment.UserName,
                MaxLength = 22,
                Background = new SolidColorBrush(Color.FromArgb(145, 5, 9, 22)),
                Foreground = BrushHex("#F1F5F9"),
                CaretBrush = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(7, 4, 7, 4),
                FontSize = 11,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            _displayNameBox.TextChanged += (s, e) =>
            {
                string val = _displayNameBox.Text.Trim();
                _cfg.DisplayName = string.IsNullOrEmpty(val) ? Environment.UserName : val;
                ConfigStore.Save(_cfg);
                UpdateClock();
            };
            Grid.SetColumn(_displayNameBox, 1); nameRow.Children.Add(_displayNameBox);
            s5.Children.Add(nameRow);

            c5.Child = s5;
            sp.Children.Add(c5);

            // Footer buttons
            var fGrid = new Grid { Margin = new Thickness(0, 9, 0, 4) };
            fGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            fGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            fGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var btnReset = new Border
            {
                Child = new TextBlock { Text = "Reset Posisi", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#F1F5F9"), HorizontalAlignment = HorizontalAlignment.Center },
                CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 8, 8, 8),
                Background = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(42, 255, 255, 255)),
                BorderThickness = new Thickness(1), Cursor = Cursors.Hand
            };
            btnReset.MouseLeftButtonUp += (s, e) => ResetPosition();
            Grid.SetColumn(btnReset, 0); fGrid.Children.Add(btnReset);

            var btnQuit = new Border
            {
                Child = new TextBlock { Text = "Keluar Widget", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#FDA4AF"), HorizontalAlignment = HorizontalAlignment.Center },
                CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 8, 8, 8),
                Background = new SolidColorBrush(Color.FromArgb(44, 244, 63, 94)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(95, 244, 63, 94)),
                BorderThickness = new Thickness(1), Cursor = Cursors.Hand
            };
            btnQuit.MouseLeftButtonUp += (s, e) => QuitApp();
            Grid.SetColumn(btnQuit, 2); fGrid.Children.Add(btnQuit);
            sp.Children.Add(fGrid);

            var sc = new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            Grid.SetRow(sc, 1);
            g.Children.Add(sc);

            return g;
        }

        // ==================== LIVE DATA & RENDERING ====================
        private void UpdateClock()
        {
            var now = DateTime.Now;
            _clockHm.Text = now.ToString("HH:mm");
            _clockSec.Text = ":" + now.ToString("ss");
            string greet = now.Hour < 5 ? "Dini hari" : (now.Hour < 11 ? "Pagi" : (now.Hour < 15 ? "Siang" : (now.Hour < 18 ? "Sore" : "Malam")));
            _clockDate.Text = string.Format("{0}, {1} · {2}, {3} {4}", greet, _cfg.DisplayName, DaysId[(int)now.DayOfWeek], now.Day, MonthsId[now.Month - 1]);
        }

        private async void PollTelemetryAsync(bool forceRescan)
        {
            if (_isRefreshing) return;
            _isRefreshing = true;
            try
            {
                var result = await Task.Run(() =>
                {
                    var agy = _telemetry.Collect(forceRescan);
                    var sys = WinGlass.CollectSystem(forceRescan);
                    var wr = _writesTracker.Sample(sys.Ssd);
                    return Tuple.Create(agy, sys, wr);
                });
                _agy = result.Item1;
                _sys = result.Item2;
                _writes = result.Item3;
                RenderSystem();
                RenderAgy();
                if (!_firstTrimDone)
                {
                    _firstTrimDone = true;
                    ScheduleMemoryTrim();
                }
            }
            catch { }
            finally
            {
                _isRefreshing = false;
            }
        }

        private void RenderSystem()
        {
            if (_sys == null) return;
            _vCpuVal.Text = Math.Round(_sys.CpuPercent) + "%";
            SetBarRatio(_vCpuBar, _sys.CpuPercent / 100.0);

            _vRamVal.Text = string.Format(CultureInfo.InvariantCulture, "{0:0.0}/{1:0.0}G", _sys.MemUsedGb, _sys.MemTotalGb);
            SetBarRatio(_vRamBar, _sys.MemPercent / 100.0);

            _compactSysTxt.Text = string.Format("{0}% · {1}%", Math.Round(_sys.CpuPercent), _sys.MemPercent);
            _batteryTxt.Text = _sys.BatteryPresent
                ? ((_sys.Charging ? "⚡ " : "🔋 ") + _sys.BatteryPercent + "%")
                : "⚡ AC";

            var d0 = _sys.Disks.Count > 0 ? _sys.Disks[0] : null;
            if (d0 != null)
            {
                _vDisk0Lbl.Text = "Drive " + d0.Drive;
                _vDiskCVal.Text = string.Format(CultureInfo.InvariantCulture, "{0:0.#}G free", d0.FreeGb);
                SetBarRatio(_vDiskCBar, d0.Percent / 100.0);
                if (d0.Percent >= 90 || d0.FreeGb < 15)
                {
                    _vDiskCVal.Foreground = BrushHex("#FB7185");
                    _vDiskCBar.Background = new LinearGradientBrush(ConfigStore.ColorFromHex("#FB7185"), ConfigStore.ColorFromHex("#EF4444"), 0);
                }
                else if (d0.Percent >= 80 || d0.FreeGb < 30)
                {
                    _vDiskCVal.Foreground = BrushHex("#FBBF24");
                    _vDiskCBar.Background = new LinearGradientBrush(ConfigStore.ColorFromHex("#FBBF24"), ConfigStore.ColorFromHex("#FB923C"), 0);
                }
                else
                {
                    _vDiskCVal.Foreground = BrushHex("#F1F5F9");
                    _vDiskCBar.Background = new LinearGradientBrush(ConfigStore.ColorFromHex("#34D399"), ConfigStore.ColorFromHex("#22D3EE"), 0);
                }
            }

            var d1 = _sys.Disks.Count > 1 ? _sys.Disks[1] : null;
            if (d1 != null)
            {
                _vDisk1Lbl.Text = "Drive " + d1.Drive;
                _vDiskDVal.Text = string.Format(CultureInfo.InvariantCulture, "{0:0.#}G free", d1.FreeGb);
                SetBarRatio(_vDiskDBar, d1.Percent / 100.0);
                if (d1.Percent >= 92 || d1.FreeGb < 8)
                {
                    _vDiskDVal.Foreground = BrushHex("#FBBF24");
                    _vDiskDBar.Background = new LinearGradientBrush(ConfigStore.ColorFromHex("#FBBF24"), ConfigStore.ColorFromHex("#FB923C"), 0);
                }
                else
                {
                    _vDiskDVal.Foreground = BrushHex("#F1F5F9");
                    _vDiskDBar.Background = new LinearGradientBrush(ConfigStore.ColorFromHex("#22D3EE"), ConfigStore.ColorFromHex("#38BDF8"), 0);
                }
            }
            else if (d0 != null)
            {
                _vDisk1Lbl.Text = "Storage " + d0.Drive;
                _vDiskDVal.Text = string.Format(CultureInfo.InvariantCulture, "{0:0.#}%", d0.Percent);
                SetBarRatio(_vDiskDBar, d0.Percent / 100.0);
            }

            if (_sys.Ssd != null && _sys.Ssd.Available)
            {
                string wStr = _sys.Ssd.HostWritesGb >= 1024.0
                    ? string.Format(CultureInfo.InvariantCulture, "{0} GB ({1:0.00} TB)", ConfigStore.FmtInt((long)Math.Round(_sys.Ssd.HostWritesGb)), _sys.Ssd.HostWritesTb)
                    : string.Format(CultureInfo.InvariantCulture, "{0:0.0} GB", _sys.Ssd.HostWritesGb);
                string rStr = _sys.Ssd.HostReadsGb >= 1024.0
                    ? string.Format(CultureInfo.InvariantCulture, "{0} GB ({1:0.00} TB)", ConfigStore.FmtInt((long)Math.Round(_sys.Ssd.HostReadsGb)), _sys.Ssd.HostReadsTb)
                    : string.Format(CultureInfo.InvariantCulture, "{0:0.0} GB", _sys.Ssd.HostReadsGb);

                _ssdWritesVal.Text = wStr;
                _ssdReadsVal.Text = rStr;
                _ssdMetaVal.Text = _sys.Ssd.TempC > 0
                    ? string.Format("{0}% · {1}°C", _sys.Ssd.HealthPct, _sys.Ssd.TempC)
                    : string.Format("{0}% OK", _sys.Ssd.HealthPct);
                _ssdPohVal.Text = ConfigStore.FmtInt(_sys.Ssd.PowerOnHours) + " jam";

                if (_sys.Ssd.HealthPct < 30) _ssdMetaVal.Foreground = BrushHex("#FB7185");
                else if (_sys.Ssd.HealthPct < 70) _ssdMetaVal.Foreground = BrushHex("#FBBF24");
                else _ssdMetaVal.Foreground = BrushHex("#34D399");

                _ssdStrip.ToolTip = string.Format(
                    CultureInfo.InvariantCulture,
                    "NVMe SSD SMART ({0} drive) — Klik untuk ganti grafik Token/Tulis/Baca\nTotal Host Writes: {1} GB ({2:0.00} TB)\nTotal Host Reads: {3} GB ({4:0.00} TB)\nHealth: {5}% ({6}% wear) · Spare: {7}%\nTemp: {8}°C · Power On: {9} jam",
                    _sys.Ssd.DriveCount,
                    ConfigStore.FmtInt((long)Math.Round(_sys.Ssd.HostWritesGb)), _sys.Ssd.HostWritesTb,
                    ConfigStore.FmtInt((long)Math.Round(_sys.Ssd.HostReadsGb)), _sys.Ssd.HostReadsTb,
                    _sys.Ssd.HealthPct, _sys.Ssd.PercentUsed, _sys.Ssd.AvailSpare,
                    _sys.Ssd.TempC, ConfigStore.FmtInt(_sys.Ssd.PowerOnHours)
                );
            }
            else
            {
                _ssdWritesVal.Text = "N/A (Non-NVMe)";
                _ssdReadsVal.Text = "N/A";
                _ssdMetaVal.Text = "--";
                _ssdPohVal.Text = "--";
                _ssdMetaVal.Foreground = BrushHex("#6E809F");
                _ssdStrip.ToolTip = "SMART NVMe tidak terdeteksi pada drive ini";
            }

            _netDot.Fill = _sys.Online ? BrushHex("#34D399") : BrushHex("#FB7185");
            _netTxt.Text = _sys.Online ? "Online" : "Offline";
            _uptimeTxt.Text = "Up " + ConfigStore.FmtDuration(_sys.UptimeSec);
        }

        private void RenderAgy()
        {
            if (_agy == null) return;
            var pal = ConfigStore.GetTheme(_cfg.Theme);

            // Status pill
            bool agyRunning = _sys != null && _sys.AgyRunning;
            if (_agy.ActiveAgents > 0)
            {
                _statusPill.Background = new SolidColorBrush(Color.FromArgb(46, 56, 189, 248));
                _statusPill.BorderBrush = new SolidColorBrush(Color.FromArgb(115, 56, 189, 248));
                _statusDot.Fill = BrushHex("#38BDF8");
                _statusText.Foreground = BrushHex("#7DD3FC");
                _statusText.Text = "AKTIF · " + _agy.ActiveAgents;
            }
            else if (agyRunning)
            {
                _statusPill.Background = new SolidColorBrush(Color.FromArgb(38, 52, 211, 153));
                _statusPill.BorderBrush = new SolidColorBrush(Color.FromArgb(95, 52, 211, 153));
                _statusDot.Fill = BrushHex("#34D399");
                _statusText.Foreground = BrushHex("#6EE7B7");
                _statusText.Text = "LIVE";
            }
            else
            {
                _statusPill.Background = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255));
                _statusPill.BorderBrush = new SolidColorBrush(Color.FromArgb(35, 255, 255, 255));
                _statusDot.Fill = BrushHex("#6E809F");
                _statusText.Foreground = BrushHex("#A8B7CF");
                _statusText.Text = "STANDBY";
            }

            _activeModelTxt.Text = _agy.ActiveModelLabel ?? "Antigravity";
            _activeModelDot.Fill = BrushHex(_agy.ActiveModelColor ?? "#38BDF8");
            _streakTxt.Text = "🔥 " + _agy.StreakDays + "d";
            _convCountTxt.Text = (_agy.TotalConversationsDb > 0 ? _agy.TotalConversationsDb : _agy.TranscriptCount) + " sesi";
            _scanMsTxt.Text = string.Format(CultureInfo.InvariantCulture, "Sync {0:0.#}ms", _agy.ScanMs);

            UsageBucket bToday, b5h, bucket;
            if (_agy.Buckets.TryGetValue("today", out bToday)) _compactTodayTxt.Text = ConfigStore.FmtTokens(bToday.TotalTokens);
            if (_agy.Buckets.TryGetValue("5h", out b5h)) _compact5hTxt.Text = ConfigStore.FmtTokens(b5h.TotalTokens);

            // Update AGY Today Disk Writes & Reads line on Vitals SSD Strip
            if (_writes != null)
            {
                WriteBucket wtToday;
                bool hasToday = _writes.Buckets.TryGetValue("today", out wtToday);
                long todayW = hasToday ? wtToday.AgyBytes : 0L;
                long todayR = hasToday ? wtToday.AgyReadBytes : 0L;
                _agyTodayWriteVal.Text = "W " + ConfigStore.FmtBytes(todayW) + " · R " + ConfigStore.FmtBytes(todayR);
                _agyWriteActionLbl.Text = _cfg.MetricMode == "tokens" ? "Tulis ›"
                                        : (_cfg.MetricMode == "writes" ? "Baca ›" : "Token ›");
            }

            string tf = _cfg.Timeframe ?? "today";
            if (!_agy.Buckets.TryGetValue(tf, out bucket)) bucket = bToday;
            if (bucket == null) return;

            if ((_cfg.MetricMode == "writes" || _cfg.MetricMode == "reads") && _writes != null)
            {
                bool isRead = _cfg.MetricMode == "reads";
                WriteBucket wb;
                if (!_writes.Buckets.TryGetValue(tf, out wb)) wb = new WriteBucket();

                long mainBytes = isRead ? wb.AgyReadBytes : wb.AgyBytes;
                long ssdDelta = isRead ? wb.SsdReadBytes : wb.SsdBytes;
                long ops = isRead ? wb.AgyReadOps : wb.AgyOps;
                long liveSes = isRead ? _writes.LiveSessionAgyReadBytes : _writes.LiveSessionAgyBytes;

                string kindCap = isRead ? "AGY DISK READS" : "AGY DISK WRITES";
                _usageCaption.Text = tf == "5h" ? (kindCap + " · 5 JAM BERJALAN")
                                   : (tf == "today" ? (kindCap + " · HARI INI")
                                   : (tf == "7d" ? (kindCap + " · 7 HARI") : (kindCap + " · TERCATAT")));
                _heroTokensTxt.Text = ConfigStore.FmtBytes(mainBytes);
                _heroActiveTxt.Text = ConfigStore.FmtBytes(liveSes) + " sesi";

                double goalBytes = tf == "5h" ? (4.0 * 1073741824.0)
                                 : (tf == "today" ? (10.0 * 1073741824.0)
                                 : (tf == "7d" ? (70.0 * 1073741824.0) : Math.Max(1.0, mainBytes)));
                double wPct = Math.Min(1.0, mainBytes / goalBytes);
                string wMeta = ssdDelta > 0
                    ? ("SSD +" + ConfigStore.FmtBytes(ssdDelta))
                    : (_writes.LiveAgyProcCount + " proses AGY");
                SetBarRatio(_goalBarFill, mainBytes > 0 ? Math.Max(0.05, wPct) : 0.0, 155.0);
                _goalMetaTxt.Text = wMeta;

                // Ring shows SSD Health % in Disk I/O Mode
                double ssdHealth = (_sys != null && _sys.Ssd != null && _sys.Ssd.Available) ? _sys.Ssd.HealthPct : 0.0;
                _ringSubLbl.Text = "SSD OK";
                UpdateCacheRing(ssdHealth);

                _lblMicro0.Text = isRead ? "AGY Read" : "AGY Write";
                _lblMicro1.Text = "SSD +Δ";
                _lblMicro2.Text = isRead ? "File Baca" : "File Edit";
                _lblMicro3.Text = isRead ? "Read Ops" : "Write Ops";
                _statInput.Text = ConfigStore.FmtBytes(mainBytes);
                _statOutput.Text = ssdDelta > 0 ? ("+" + ConfigStore.FmtBytes(ssdDelta)) : "0 B";
                _statTurns.Text = ConfigStore.FmtInt(isRead ? bucket.FileReads : bucket.FileEdits);
                _statTools.Text = ConfigStore.FmtTokens(ops);

                RenderIoChart(wb.Series, tf, pal, isRead);
            }
            else
            {
                _usageCaption.Text = tf == "5h" ? "WINDOW 5 JAM BERJALAN"
                                   : (tf == "today" ? "TOTAL TOKEN DIPROSES · HARI INI"
                                   : (tf == "7d" ? "TOTAL TOKEN DIPROSES · 7 HARI" : "TOTAL TOKEN DIPROSES · SEMUA WAKTU"));
                _heroTokensTxt.Text = ConfigStore.FmtTokens(bucket.TotalTokens);
                _heroActiveTxt.Text = ConfigStore.FmtTokens(bucket.ActiveTokens) + " aktif";

                // Goal bar
                double pct = 0;
                string meta = "";
                if (tf == "5h")
                {
                    double fiveGoal = Math.Max(10000000.0, _cfg.DailyTokenGoal * 0.45);
                    pct = Math.Min(1.0, bucket.TotalTokens / fiveGoal);
                    meta = _agy.Window5hResetSec > 0 ? ("Reset ~" + ConfigStore.FmtDuration(_agy.Window5hResetSec)) : "Window segar";
                }
                else if (tf == "today")
                {
                    pct = Math.Min(1.0, (double)bucket.TotalTokens / _cfg.DailyTokenGoal);
                    meta = Math.Round(pct * 100) + "% dari " + ConfigStore.FmtTokens(_cfg.DailyTokenGoal);
                }
                else if (tf == "7d")
                {
                    pct = Math.Min(1.0, (double)bucket.TotalTokens / (_cfg.DailyTokenGoal * 7.0));
                    meta = bucket.Conversations + " sesi · " + Math.Round(pct * 100) + "%";
                }
                else
                {
                    pct = 1.0;
                    meta = bucket.Conversations + " sesi tercatat";
                }
                SetBarRatio(_goalBarFill, bucket.TotalTokens > 0 ? Math.Max(0.04, pct) : 0.0, 155.0);
                _goalMetaTxt.Text = meta;

                // Cache Hit Arc Ring
                _ringSubLbl.Text = "CACHE";
                UpdateCacheRing(bucket.CacheHitPct);

                // Micro stats
                _lblMicro0.Text = "Input";
                _lblMicro1.Text = "Output";
                _lblMicro2.Text = "Turns";
                _lblMicro3.Text = "Tools";
                _statInput.Text = ConfigStore.FmtTokens(bucket.InputTokens);
                _statOutput.Text = ConfigStore.FmtTokens(bucket.OutputTokens);
                _statTurns.Text = ConfigStore.FmtInt(bucket.Turns);
                _statTools.Text = ConfigStore.FmtInt(bucket.ToolCalls);

                RenderChart(bucket.Series, tf, pal);
            }

            RenderModels(bucket.Models);
            RenderSessions(_agy.Sessions, _agy.ActiveAgents);
        }

        private void UpdateCacheRing(double pct)
        {
            double clamped = Math.Max(0.0, Math.Min(99.9, pct));
            _cachePctTxt.Text = Math.Round(pct) + "%";
            if (clamped <= 0.5)
            {
                _cacheArcPath.Data = null;
                return;
            }
            double cx = 31.0, cy = 31.0, r = 24.5;
            double angleRad = (clamped / 100.0) * 2.0 * Math.PI - (Math.PI / 2.0);
            Point start = new Point(cx, cy - r);
            Point end = new Point(cx + r * Math.Cos(angleRad), cy + r * Math.Sin(angleRad));
            bool isLarge = clamped > 50.0;

            var fig = new PathFigure { StartPoint = start, IsClosed = false };
            fig.Segments.Add(new ArcSegment(end, new Size(r, r), 0, isLarge, SweepDirection.Clockwise, true));
            var geo = new PathGeometry();
            geo.Figures.Add(fig);
            _cacheArcPath.Data = geo;
        }

        private void RenderChart(List<SeriesPoint> series, string tf, ThemePalette pal)
        {
            _chartTitle.Text = tf == "5h" ? "Ritme 5 Jam Terakhir (per 30m)"
                             : (tf == "today" ? "Aktivitas Hari Ini (00–23)"
                             : (tf == "7d" ? "Tren 7 Hari Terakhir" : "Tren 14 Hari Terakhir"));
            _chartHover.Text = "Arahkan ke grafik";
            _chartGrid.Children.Clear();
            _chartGrid.ColumnDefinitions.Clear();
            if (series == null || series.Count == 0) return;

            long maxTok = Math.Max(1L, series.Max(x => x.Tokens));
            int showEvery = series.Count > 16 ? 4 : (series.Count > 10 ? 3 : 1);
            var barBrush = new LinearGradientBrush(pal.Accent1, pal.Accent2, 90);
            var emptyBrush = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255));

            for (int i = 0; i < series.Count; i++)
            {
                _chartGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var pt = series[i];
                double h = pt.Tokens > 0 ? Math.Max(5.0, ((double)pt.Tokens / maxTok) * 38.0) : 3.0;

                var col = new Grid { Background = Brushes.Transparent, Cursor = Cursors.Hand };
                col.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                col.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                var bar = new Border
                {
                    Height = h,
                    MaxWidth = 17,
                    Margin = new Thickness(1.5, 0, 1.5, 3),
                    VerticalAlignment = VerticalAlignment.Bottom,
                    CornerRadius = new CornerRadius(3.5, 3.5, 1.5, 1.5),
                    Background = pt.Tokens > 0 ? (Brush)barBrush : emptyBrush,
                    Opacity = pt.Tokens > 0 ? 0.78 : 0.6
                };
                Grid.SetRow(bar, 0);
                col.Children.Add(bar);

                bool showLbl = (i % showEvery == 0) || (i == series.Count - 1);
                var lbl = new TextBlock
                {
                    Text = showLbl ? pt.Label : "",
                    FontFamily = FontMono,
                    FontSize = 8,
                    Foreground = BrushHex("#6E809F"),
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                Grid.SetRow(lbl, 1);
                col.Children.Add(lbl);

                var capturedPt = pt;
                col.MouseEnter += (s, e) =>
                {
                    bar.Opacity = 1.0;
                    string tag = string.IsNullOrEmpty(capturedPt.DateText) ? capturedPt.Label : (capturedPt.Label + " (" + capturedPt.DateText + ")");
                    _chartHover.Text = string.Format("{0} · {1} · {2}t", tag, ConfigStore.FmtTokens(capturedPt.Tokens), capturedPt.Turns);
                };
                col.MouseLeave += (s, e) =>
                {
                    bar.Opacity = capturedPt.Tokens > 0 ? 0.78 : 0.6;
                    _chartHover.Text = "Arahkan ke grafik";
                };

                Grid.SetColumn(col, i);
                _chartGrid.Children.Add(col);
            }
        }

        private void RenderIoChart(List<WriteSeriesPoint> series, string tf, ThemePalette pal, bool isRead)
        {
            string verb = isRead ? "Baca" : "Tulis";
            _chartTitle.Text = tf == "5h" ? (verb + " AGY 5 Jam (per 30m)")
                             : (tf == "today" ? (verb + " AGY Hari Ini (00–23)")
                             : (tf == "7d" ? ("Tren " + verb + " 7 Hari") : ("Tren " + verb + " 14 Hari")));
            _chartHover.Text = "Arahkan ke grafik";
            _chartGrid.Children.Clear();
            _chartGrid.ColumnDefinitions.Clear();
            if (series == null || series.Count == 0) return;

            long maxB = Math.Max(1L, series.Max(x => isRead ? x.AgyReadBytes : x.AgyBytes));
            int showEvery = series.Count > 16 ? 4 : (series.Count > 10 ? 3 : 1);
            var barBrush = isRead
                ? new LinearGradientBrush(pal.Accent2, pal.Accent1, 90)
                : new LinearGradientBrush(pal.Accent3, pal.Accent1, 90);
            var emptyBrush = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255));

            for (int i = 0; i < series.Count; i++)
            {
                _chartGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var pt = series[i];
                long val = isRead ? pt.AgyReadBytes : pt.AgyBytes;
                long ssdVal = isRead ? pt.SsdReadBytes : pt.SsdBytes;
                double h = val > 0 ? Math.Max(5.0, ((double)val / maxB) * 38.0) : 3.0;

                var col = new Grid { Background = Brushes.Transparent, Cursor = Cursors.Hand };
                col.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                col.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                var bar = new Border
                {
                    Height = h,
                    MaxWidth = 17,
                    Margin = new Thickness(1.5, 0, 1.5, 3),
                    VerticalAlignment = VerticalAlignment.Bottom,
                    CornerRadius = new CornerRadius(3.5, 3.5, 1.5, 1.5),
                    Background = val > 0 ? (Brush)barBrush : emptyBrush,
                    Opacity = val > 0 ? 0.84 : 0.6
                };
                Grid.SetRow(bar, 0);
                col.Children.Add(bar);

                bool showLbl = (i % showEvery == 0) || (i == series.Count - 1);
                var lbl = new TextBlock
                {
                    Text = showLbl ? pt.Label : "",
                    FontFamily = FontMono,
                    FontSize = 8,
                    Foreground = BrushHex("#6E809F"),
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                Grid.SetRow(lbl, 1);
                col.Children.Add(lbl);

                var capturedPt = pt;
                long capVal = val;
                long capSsd = ssdVal;
                col.MouseEnter += (s, e) =>
                {
                    bar.Opacity = 1.0;
                    string tag = string.IsNullOrEmpty(capturedPt.DateText) ? capturedPt.Label : (capturedPt.Label + " (" + capturedPt.DateText + ")");
                    string ssdPart = capSsd > 0 ? (" · SSD +" + ConfigStore.FmtBytes(capSsd)) : "";
                    _chartHover.Text = tag + " · " + ConfigStore.FmtBytes(capVal) + ssdPart;
                };
                col.MouseLeave += (s, e) =>
                {
                    bar.Opacity = capVal > 0 ? 0.84 : 0.6;
                    _chartHover.Text = "Arahkan ke grafik";
                };

                Grid.SetColumn(col, i);
                _chartGrid.Children.Add(col);
            }
        }

        private void RenderModels(List<ModelStat> models)
        {
            _modelsStack.Children.Clear();
            int count = models != null ? models.Count : 0;
            _modelCountMeta.Text = count + " model";
            if (count == 0)
            {
                _modelsStack.Children.Add(new TextBlock { Text = "Belum ada pemakaian model di rentang ini", FontSize = 11, Foreground = BrushHex("#6E809F"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 0) });
                return;
            }

            foreach (var m in models)
            {
                var row = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
                var top = new Grid { Margin = new Thickness(0, 0, 0, 3) };
                var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                left.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = BrushHex(m.ColorHex), Margin = new Thickness(0, 0, 6, 0) });
                left.Children.Add(new TextBlock { Text = m.Name, FontSize = 11, FontWeight = FontWeights.Medium, Foreground = BrushHex("#F1F5F9") });
                var stat = new TextBlock
                {
                    Text = string.Format(CultureInfo.InvariantCulture, "{0} · {1:0.#}%", ConfigStore.FmtTokens(m.Tokens), m.Share),
                    FontFamily = FontMono, FontSize = 10, Foreground = BrushHex("#A8B7CF"), HorizontalAlignment = HorizontalAlignment.Right
                };
                top.Children.Add(left); top.Children.Add(stat);
                row.Children.Add(top);

                var track = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromArgb(22, 255, 255, 255)), ClipToBounds = true };
                double w = Math.Max(6.0, (Math.Min(100.0, m.Share) / 100.0) * 340.0);
                track.Child = new Border { Height = 4, Width = w, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Background = BrushHex(m.ColorHex) };
                row.Children.Add(track);
                _modelsStack.Children.Add(row);
            }
        }

        private void RenderSessions(List<SessionItem> sessions, int activeAgents)
        {
            _sessionsStack.Children.Clear();
            int count = sessions != null ? sessions.Count : 0;
            _sessionsSummary.Text = activeAgents > 0 ? (activeAgents + " berjalan") : (count + " terbaru");
            if (count == 0)
            {
                _sessionsStack.Children.Add(new TextBlock { Text = "Belum ada riwayat sesi Antigravity", FontSize = 11, Foreground = BrushHex("#6E809F"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 20, 0, 0) });
                return;
            }

            var pal = ConfigStore.GetTheme(_cfg.Theme);
            foreach (var s in sessions)
            {
                var item = new Border
                {
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(9, 7, 9, 7),
                    Margin = new Thickness(0, 0, 2, 6),
                    BorderThickness = new Thickness(1),
                    Background = s.Running ? new SolidColorBrush(Color.FromArgb(130, 14, 34, 66)) : new SolidColorBrush(Color.FromArgb(112, 6, 10, 24)),
                    BorderBrush = s.Running ? new SolidColorBrush(Color.FromArgb(115, 56, 189, 248)) : new SolidColorBrush(Color.FromArgb(22, 255, 255, 255))
                };
                var sp = new StackPanel();
                var top = new Grid();
                top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var tLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                tLeft.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = s.Running ? BrushHex("#38BDF8") : BrushHex("#6E809F"), Margin = new Thickness(0, 0, 6, 0) });
                tLeft.Children.Add(new TextBlock { Text = s.Title, FontSize = 11, FontWeight = FontWeights.Medium, Foreground = BrushHex("#F1F5F9"), MaxWidth = 235, TextTrimming = TextTrimming.CharacterEllipsis });
                Grid.SetColumn(tLeft, 0); top.Children.Add(tLeft);

                var tok = new TextBlock
                {
                    Text = s.TotalTokens > 0 ? ConfigStore.FmtTokens(s.TotalTokens) : (s.Steps + " step"),
                    FontFamily = FontMono, FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(pal.Accent1), Margin = new Thickness(6, 0, 0, 0)
                };
                Grid.SetColumn(tok, 1); top.Children.Add(tok);
                sp.Children.Add(top);

                var meta = new Grid { Margin = new Thickness(0, 3, 0, 0) };
                string leftMeta = s.Workspace + (string.IsNullOrEmpty(s.Model) ? "" : (" · " + s.Model));
                meta.Children.Add(new TextBlock { Text = leftMeta, FontSize = 9.5, Foreground = BrushHex("#6E809F") });
                meta.Children.Add(new TextBlock { Text = s.Running ? "LIVE" : ConfigStore.FmtRelTime(s.ModifiedTs), FontFamily = FontMono, FontSize = 9.5, Foreground = s.Running ? BrushHex("#38BDF8") : BrushHex("#6E809F"), HorizontalAlignment = HorizontalAlignment.Right });
                sp.Children.Add(meta);

                item.Child = sp;
                _sessionsStack.Children.Add(item);
            }
        }

        // ==================== STATE & THEME HELPERS ====================
        private void ApplyGlassOpacityOnly()
        {
            double a = Math.Max(0.22, Math.Min(0.88, _cfg.GlassOpacity));
            byte aTop = (byte)(Math.Max(0.14, a - 0.04) * 255);
            byte aMid = (byte)(Math.Min(0.95, a + 0.04) * 255);
            byte aBot = (byte)(Math.Min(0.96, a + 0.09) * 255);
            _shell.Background = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(aTop, 16, 28, 60), 0.0),
                    new GradientStop(Color.FromArgb(aMid, 9, 15, 34), 0.48),
                    new GradientStop(Color.FromArgb(aBot, 6, 10, 24), 1.0)
                }, 148);
        }

        private void ApplyThemeVisuals()
        {
            var pal = ConfigStore.GetTheme(_cfg.Theme);
            ApplyGlassOpacityOnly();
            _shell.BorderBrush = new SolidColorBrush(pal.Rim);
            _auroraA.Fill = new RadialGradientBrush(pal.Aurora1, Color.FromArgb(0, pal.Accent1.R, pal.Accent1.G, pal.Accent1.B));
            _auroraB.Fill = new RadialGradientBrush(pal.Aurora2, Color.FromArgb(0, pal.Accent2.R, pal.Accent2.G, pal.Accent2.B));

            _brandTitle.Foreground = new LinearGradientBrush(Colors.White, pal.Accent1, 0);
            _heroTokensTxt.Foreground = new LinearGradientBrush(Colors.White, pal.Accent1, 15);
            _heroActiveTxt.Foreground = new SolidColorBrush(pal.Accent1);
            _heroActivePill.Background = new SolidColorBrush(Color.FromArgb(36, pal.Accent1.R, pal.Accent1.G, pal.Accent1.B));
            _heroActivePill.BorderBrush = new SolidColorBrush(Color.FromArgb(78, pal.Accent1.R, pal.Accent1.G, pal.Accent1.B));
            _goalBarFill.Background = new LinearGradientBrush(pal.Accent1, pal.Accent2, 0);
            _chartHover.Foreground = new SolidColorBrush(pal.Accent1);
            _opacityLbl.Foreground = new SolidColorBrush(pal.Accent1);
            _activeHkBadge.Foreground = new SolidColorBrush(pal.Accent1);
            if (_ssdWritesVal != null) _ssdWritesVal.Foreground = new SolidColorBrush(pal.Accent1);
            if (_ssdReadsVal != null) _ssdReadsVal.Foreground = new SolidColorBrush(pal.Accent2);
            if (_agyWriteActionLbl != null) _agyWriteActionLbl.Foreground = new SolidColorBrush(pal.Accent1);

            _hotkeyHintTxt.Foreground = new SolidColorBrush(pal.Accent1);
            _btnHotkeyHint.Background = new SolidColorBrush(Color.FromArgb(38, pal.Accent1.R, pal.Accent1.G, pal.Accent1.B));
            _btnHotkeyHint.BorderBrush = new SolidColorBrush(Color.FromArgb(95, pal.Accent1.R, pal.Accent1.G, pal.Accent1.B));

            UpdateTimeframeVisuals();
            UpdateHotkeyVisuals();
            UpdateLayerModeVisuals();
            UpdateSettingsSelectionVisuals();
            SetPillToggleVisual(_togBlur, _cfg.BlurEnabled);
            SetPillToggleVisual(_togAutoDismiss, _cfg.AutoDismiss);
            SetPillToggleVisual(_togStartup, WinGlass.IsAutoStartEnabled());
        }

        private void UpdateHotkeyVisuals()
        {
            var p = WinGlass.FindPreset(_cfg.Hotkey);
            var pal = ConfigStore.GetTheme(_cfg.Theme);
            _hotkeyHintTxt.Text = p.ShortLabel;
            _activeHkBadge.Text = p.Label;
            foreach (var kv in _hkBtns)
            {
                bool active = kv.Key == p.Id;
                kv.Value.BorderBrush = active ? new SolidColorBrush(pal.Accent1) : new SolidColorBrush(Color.FromArgb(32, 255, 255, 255));
                kv.Value.Background = active
                    ? (Brush)new LinearGradientBrush(Color.FromArgb(76, pal.Accent1.R, pal.Accent1.G, pal.Accent1.B), Color.FromArgb(56, pal.Accent2.R, pal.Accent2.G, pal.Accent2.B), 135)
                    : new SolidColorBrush(Color.FromArgb(120, 6, 10, 24));
                ((TextBlock)kv.Value.Child).Foreground = active ? Brushes.White : BrushHex("#A8B7CF");
            }
        }

        private void UpdateLayerModeVisuals()
        {
            var pal = ConfigStore.GetTheme(_cfg.Theme);
            if (_cfg.LayerMode == "overlay") { _layerIconTxt.Text = "⚡"; _layerLabelTxt.Text = "HUD"; }
            else if (_cfg.LayerMode == "desktop") { _layerIconTxt.Text = "⌂"; _layerLabelTxt.Text = "Home"; }
            else { _layerIconTxt.Text = "▲"; _layerLabelTxt.Text = "Pin"; }

            bool hi = _cfg.LayerMode == "overlay" || _cfg.LayerMode == "top";
            _btnLayerMode.Background = hi ? new SolidColorBrush(Color.FromArgb(50, pal.Accent1.R, pal.Accent1.G, pal.Accent1.B)) : new SolidColorBrush(Color.FromArgb(20, 255, 255, 255));
            _btnLayerMode.BorderBrush = hi ? new SolidColorBrush(Color.FromArgb(120, pal.Accent1.R, pal.Accent1.G, pal.Accent1.B)) : new SolidColorBrush(Color.FromArgb(34, 255, 255, 255));

            foreach (var kv in _modeBtns)
            {
                bool active = kv.Key == _cfg.LayerMode;
                kv.Value.BorderBrush = active ? new SolidColorBrush(pal.Accent1) : new SolidColorBrush(Color.FromArgb(30, 255, 255, 255));
                kv.Value.Background = active
                    ? (Brush)new LinearGradientBrush(Color.FromArgb(70, pal.Accent1.R, pal.Accent1.G, pal.Accent1.B), Color.FromArgb(55, pal.Accent2.R, pal.Accent2.G, pal.Accent2.B), 135)
                    : new SolidColorBrush(Color.FromArgb(115, 6, 10, 24));
                ((TextBlock)kv.Value.Child).Foreground = active ? Brushes.White : BrushHex("#A8B7CF");
            }
        }

        private void UpdateTimeframeVisuals()
        {
            var pal = ConfigStore.GetTheme(_cfg.Theme);
            foreach (var kv in _tfBtns)
            {
                bool active = kv.Key == _cfg.Timeframe;
                kv.Value.Background = active
                    ? (Brush)new LinearGradientBrush(Color.FromArgb(78, pal.Accent1.R, pal.Accent1.G, pal.Accent1.B), Color.FromArgb(68, pal.Accent2.R, pal.Accent2.G, pal.Accent2.B), 135)
                    : Brushes.Transparent;
                ((TextBlock)kv.Value.Child).Foreground = active ? Brushes.White : BrushHex("#A8B7CF");
            }
            foreach (var kv in _metricBtns)
            {
                bool active = kv.Key == (_cfg.MetricMode ?? "tokens");
                kv.Value.Background = active
                    ? (Brush)new LinearGradientBrush(Color.FromArgb(88, pal.Accent3.R, pal.Accent3.G, pal.Accent3.B), Color.FromArgb(66, pal.Accent1.R, pal.Accent1.G, pal.Accent1.B), 135)
                    : Brushes.Transparent;
                ((TextBlock)kv.Value.Child).Foreground = active ? Brushes.White : BrushHex("#A8B7CF");
            }
        }

        private void UpdateTabVisuals()
        {
            foreach (var kv in _tabBtns)
            {
                bool active = kv.Key == _cfg.ActiveTab;
                kv.Value.Background = active ? new SolidColorBrush(Color.FromArgb(38, 255, 255, 255)) : Brushes.Transparent;
                ((TextBlock)kv.Value.Child).Foreground = active ? Brushes.White : BrushHex("#A8B7CF");
            }
            foreach (var kv in _tabPanels)
            {
                kv.Value.Visibility = kv.Key == _cfg.ActiveTab ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void UpdateSettingsSelectionVisuals()
        {
            var pal = ConfigStore.GetTheme(_cfg.Theme);
            foreach (var kv in _themeBtns)
            {
                bool active = kv.Key == _cfg.Theme;
                kv.Value.BorderBrush = active ? new SolidColorBrush(pal.Accent1) : new SolidColorBrush(Color.FromArgb(30, 255, 255, 255));
                kv.Value.Background = active ? new SolidColorBrush(Color.FromArgb(34, 255, 255, 255)) : new SolidColorBrush(Color.FromArgb(115, 6, 10, 24));
            }
            foreach (var kv in _refreshBtns)
            {
                bool active = kv.Key == _cfg.RefreshSec;
                kv.Value.BorderBrush = active ? new SolidColorBrush(pal.Accent1) : new SolidColorBrush(Color.FromArgb(30, 255, 255, 255));
                kv.Value.Background = active ? new SolidColorBrush(Color.FromArgb(62, pal.Accent1.R, pal.Accent1.G, pal.Accent1.B)) : new SolidColorBrush(Color.FromArgb(115, 6, 10, 24));
                ((TextBlock)kv.Value.Child).Foreground = active ? Brushes.White : BrushHex("#A8B7CF");
            }
            foreach (var kv in _goalBtns)
            {
                bool active = kv.Key == _cfg.DailyTokenGoal;
                kv.Value.BorderBrush = active ? new SolidColorBrush(pal.Accent1) : new SolidColorBrush(Color.FromArgb(30, 255, 255, 255));
                kv.Value.Background = active ? new SolidColorBrush(Color.FromArgb(62, pal.Accent1.R, pal.Accent1.G, pal.Accent1.B)) : new SolidColorBrush(Color.FromArgb(115, 6, 10, 24));
                ((TextBlock)kv.Value.Child).Foreground = active ? Brushes.White : BrushHex("#A8B7CF");
            }
        }

        private void SetLayerMode(string mode)
        {
            _cfg.LayerMode = mode;
            ConfigStore.Save(_cfg);
            if (!IsVisible) Show();
            WinGlass.ApplyGlass(this, _cfg.BlurEnabled);
            WinGlass.ApplyLayerMode(this, mode);
            _overlayOpen = (mode != "desktop");
            _lastSummonUtc = DateTime.UtcNow;
            UpdateLayerModeVisuals();
        }

        private void ToggleCompact()
        {
            _cfg.Compact = !_cfg.Compact;
            ConfigStore.Save(_cfg);
            UpdateCompactVisuals(true);
        }

        private void UpdateCompactVisuals(bool resizeWin)
        {
            var fullHost = _fullBody.Tag as UIElement;
            if (fullHost != null) fullHost.Visibility = _cfg.Compact ? Visibility.Collapsed : Visibility.Visible;
            _compactStrip.Visibility = _cfg.Compact ? Visibility.Visible : Visibility.Collapsed;
            _btnCompactTxt.Text = _cfg.Compact ? "+" : "−";
            if (_cfg.Compact && _inSettings) CloseSettings();
            if (resizeWin) Height = _cfg.Compact ? HeightCompact : HeightFull;
        }

        private void OpenSettings()
        {
            if (_cfg.Compact) ToggleCompact();
            _inSettings = true;
            _mainView.Visibility = Visibility.Collapsed;
            _settingsView.Visibility = Visibility.Visible;
            SetPillToggleVisual(_togStartup, WinGlass.IsAutoStartEnabled());
        }

        private void CloseSettings()
        {
            _inSettings = false;
            _settingsView.Visibility = Visibility.Collapsed;
            _mainView.Visibility = Visibility.Visible;
        }

        private void ShowToast(string msg)
        {
            _toastTxt.Text = msg;
            _toastBorder.Visibility = Visibility.Visible;
            _toastTimer.Stop();
            _toastTimer.Start();
        }

        private void ScheduleMemoryTrim()
        {
            Task.Run(() => WinGlass.TrimMemory());
        }

        // ==================== QUICK LAUNCH ACTIONS ====================
        private void LaunchAntigravity()
        {
            try
            {
                string exe = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Antigravity", "Antigravity.exe");
                if (File.Exists(exe)) { Process.Start(exe); ShowToast("Membuka Antigravity..."); }
                else
                {
                    Process.Start(new ProcessStartInfo("cmd.exe", "/c start \"\" antigravity") { CreateNoWindow = true, UseShellExecute = false });
                    ShowToast("Mencoba membuka Antigravity...");
                }
            }
            catch (Exception ex) { ShowToast(ex.Message); }
        }

        private void OpenAgyDataDir()
        {
            try
            {
                string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".gemini", "antigravity");
                if (Directory.Exists(dir)) { Process.Start("explorer.exe", dir); ShowToast("Membuka folder data AGY"); }
                else ShowToast("Folder .gemini\\antigravity belum ada");
            }
            catch (Exception ex) { ShowToast(ex.Message); }
        }

        private void ExportUsageReport()
        {
            try
            {
                if (_agy == null) { ShowToast("Data belum siap"); return; }
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string outFile = System.IO.Path.Combine(desktop, "agy-usage-report.json");
                var report = new Dictionary<string, object>
                {
                    { "exported_at", DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ssK") },
                    { "active_model", _agy.ActiveModelLabel },
                    { "streak_days", _agy.StreakDays },
                    { "total_conversations", _agy.TotalConversationsDb },
                    { "ssd_smart", _sys != null ? _sys.Ssd : null },
                    { "agy_writes", _writes },
                    { "buckets", _agy.Buckets }
                };
                var ser = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
                File.WriteAllText(outFile, ser.Serialize(report), System.Text.Encoding.UTF8);
                ShowToast("Diekspor ke Desktop: agy-usage-report.json");
            }
            catch (Exception ex) { ShowToast(ex.Message); }
        }

        // ==================== MICRO COMPONENT FACTORIES ====================
        private static SolidColorBrush BrushHex(string hex) { return new SolidColorBrush(ConfigStore.ColorFromHex(hex)); }

        private static Border MakeGlassCard(Thickness pad)
        {
            return new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = pad,
                Background = new SolidColorBrush(Color.FromArgb(90, 13, 22, 46)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)),
                BorderThickness = new Thickness(1)
            };
        }

        private static Border MakeGradientDivider(Thickness? margin = null)
        {
            return new Border
            {
                Height = 1,
                Margin = margin.HasValue ? margin.Value : new Thickness(0),
                Background = new LinearGradientBrush(
                    new GradientStopCollection
                    {
                        new GradientStop(Colors.Transparent, 0.0),
                        new GradientStop(Color.FromArgb(58, 148, 206, 255), 0.5),
                        new GradientStop(Colors.Transparent, 1.0)
                    }, 0)
            };
        }

        private static Border MakeVertDivider()
        {
            return new Border
            {
                Width = 1, Height = 22, Margin = new Thickness(6, 0, 6, 0),
                Background = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255))
            };
        }

        private static Border MakeMetaChip(UIElement child)
        {
            return new Border
            {
                Child = child,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(6, 1, 6, 1),
                Margin = new Thickness(0, 0, 0, 0),
                Background = new SolidColorBrush(Color.FromArgb(16, 255, 255, 255))
            };
        }

        private static StackPanel MakeCompactCol(string lbl, TextBlock val)
        {
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = lbl, FontSize = 8.8, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#6E809F"), Margin = new Thickness(0, 0, 0, 2) });
            sp.Children.Add(val);
            return sp;
        }

        private static Border MakeMicroTile(TextBlock labelBlock, TextBlock val, Thickness margin)
        {
            var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            sp.Children.Add(labelBlock);
            sp.Children.Add(val);
            return new Border
            {
                Child = sp,
                Margin = margin,
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(4, 5, 4, 5),
                Background = new SolidColorBrush(Color.FromArgb(108, 6, 10, 24)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)),
                BorderThickness = new Thickness(1)
            };
        }

        private static TextBlock MakeVitalVal()
        {
            return new TextBlock { Text = "--", FontFamily = FontMono, FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#F1F5F9"), HorizontalAlignment = HorizontalAlignment.Right };
        }

        private static Border MakeVitalBar(string hex1, string hex2)
        {
            return new Border
            {
                Height = 4, Width = 0, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left,
                Background = new LinearGradientBrush(ConfigStore.ColorFromHex(hex1), ConfigStore.ColorFromHex(hex2), 0)
            };
        }

        private static StackPanel MakeVitalCell(TextBlock labelBlock, TextBlock val, Border bar)
        {
            var sp = new StackPanel();
            var r = new Grid { Margin = new Thickness(0, 0, 0, 3) };
            r.Children.Add(labelBlock);
            r.Children.Add(val);
            sp.Children.Add(r);
            var tr = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)), ClipToBounds = true };
            tr.Child = bar;
            sp.Children.Add(tr);
            return sp;
        }

        private static void SetBarRatio(Border bar, double ratio, double maxPx = 160.0)
        {
            double clamped = Math.Max(0.0, Math.Min(1.0, ratio));
            bar.Width = Math.Round(clamped * maxPx);
        }

        private static Border MakePillButton(UIElement child, double height, Thickness pad, string tip, Action onClick)
        {
            var b = new Border
            {
                Child = child, Height = height, Padding = pad,
                CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(Color.FromArgb(22, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(36, 255, 255, 255)),
                Cursor = Cursors.Hand, ToolTip = tip
            };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; onClick(); };
            return b;
        }

        private static Border MakeIconButton(UIElement child, string tip, Action onClick, bool isDanger)
        {
            var normalBg = new SolidColorBrush(Color.FromArgb(18, 255, 255, 255));
            var hoverBg = isDanger ? new SolidColorBrush(Color.FromArgb(72, 244, 63, 94)) : new SolidColorBrush(Color.FromArgb(44, 255, 255, 255));
            var b = new Border
            {
                Child = child, Width = 24, Height = 24, Margin = new Thickness(4, 0, 0, 0),
                CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
                Background = normalBg, BorderBrush = new SolidColorBrush(Color.FromArgb(32, 255, 255, 255)),
                Cursor = Cursors.Hand, ToolTip = tip
            };
            b.MouseEnter += (s, e) => b.Background = hoverBg;
            b.MouseLeave += (s, e) => b.Background = normalBg;
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; onClick(); };
            return b;
        }

        private Border MakeActionTile(string ico, string lbl, Action onClick, Thickness margin)
        {
            var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            sp.Children.Add(new TextBlock { Text = ico, FontSize = 15, Foreground = new SolidColorBrush(ConfigStore.GetTheme(_cfg.Theme).Accent1), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 4) });
            sp.Children.Add(new TextBlock { Text = lbl, FontSize = 10, FontWeight = FontWeights.Medium, Foreground = BrushHex("#CBD5E1"), HorizontalAlignment = HorizontalAlignment.Center });
            var normalBg = new SolidColorBrush(Color.FromArgb(90, 13, 22, 46));
            var hoverBg = new SolidColorBrush(Color.FromArgb(132, 24, 38, 76));
            var b = new Border
            {
                Child = sp, Margin = margin, CornerRadius = new CornerRadius(11), Padding = new Thickness(4, 10, 4, 10),
                Background = normalBg, BorderBrush = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)),
                BorderThickness = new Thickness(1), Cursor = Cursors.Hand
            };
            b.MouseEnter += (s, e) => b.Background = hoverBg;
            b.MouseLeave += (s, e) => b.Background = normalBg;
            b.MouseLeftButtonUp += (s, e) => onClick();
            return b;
        }

        private Border MakePillToggle(bool initial, Action<bool> onChanged)
        {
            var knob = new Ellipse { Width = 14, Height = 14, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2, 0, 0, 0) };
            var pill = new Border
            {
                Width = 38, Height = 20, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1),
                Child = knob, Cursor = Cursors.Hand, Tag = initial
            };
            SetPillToggleVisual(pill, initial);
            pill.MouseLeftButtonUp += (s, e) =>
            {
                bool next = !((bool)pill.Tag);
                SetPillToggleVisual(pill, next);
                onChanged(next);
            };
            return pill;
        }

        private void SetPillToggleVisual(Border pill, bool on)
        {
            if (pill == null) return;
            var pal = ConfigStore.GetTheme(_cfg.Theme);
            pill.Tag = on;
            pill.Background = on ? (Brush)new LinearGradientBrush(pal.Accent1, pal.Accent2, 135) : new SolidColorBrush(Color.FromArgb(38, 255, 255, 255));
            pill.BorderBrush = on ? new SolidColorBrush(pal.Accent1) : new SolidColorBrush(Color.FromArgb(48, 255, 255, 255));
            var knob = pill.Child as Ellipse;
            if (knob != null) knob.Margin = on ? new Thickness(20, 0, 0, 0) : new Thickness(2, 0, 0, 0);
        }

        private static Grid MakeToggleRow(string title, string sub, Border toggle)
        {
            var r = new Grid();
            var l = new StackPanel();
            l.Children.Add(new TextBlock { Text = title, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#F1F5F9") });
            l.Children.Add(new TextBlock { Text = sub, FontSize = 9.8, Foreground = BrushHex("#6E809F") });
            toggle.HorizontalAlignment = HorizontalAlignment.Right;
            toggle.VerticalAlignment = VerticalAlignment.Center;
            r.Children.Add(l);
            r.Children.Add(toggle);
            return r;
        }
    }
}
