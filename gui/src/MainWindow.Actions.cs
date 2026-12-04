using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using NestOfNET.Engine;
using Path = System.IO.Path;

namespace NestOfNET
{
    internal sealed partial class MainWindow
    {
        private async void PrimaryActionAsync()
        {
            if (_busy) return;
            if (_snap != null && _snap.Running) await DisconnectAsync();
            else await ConnectAsync();
        }

        private async Task ConnectAsync()
        {
            if (_busy) return;
            SetBusy(true, "Bağlanıyor");
            try
            {
                if (_scope == null) _scope = ScopeModel.Default(_snap, _browser);
                _scope.SaveLocal();
                bool ok = false;
                string message = "";

                if (_snap != null && _snap.Installed && _engine.HostOnline)
                {
                    var extra = new JsonObject();
                    extra["mode"] = _scope.Mode;
                    extra["scope"] = _scope.ToJson();
                    JsonObject result = await Task.Run(delegate { return _engine.Command("connect", extra); });
                    ok = result != null && result.GetBool("ok", false);
                    message = result == null ? "Motor yanıt vermedi" : result.GetString("message", "");
                }
                else
                {
                    string temp = Path.Combine(Path.GetTempPath(), "nest-scope-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".json");
                    Json.WriteFile(temp, _scope.ToJson());
                    string args = "--connect --mode " + _scope.Mode + " --scope " + Quote(temp) + " --json";
                    int code = await Task.Run(delegate { return _engine.RunCliElevated(args, 180000); });
                    try { File.Delete(temp); } catch { }
                    ok = code == 0;
                    if (code == -2) message = L10n.T("İşlem iptal edildi");
                    else if (code == -1) message = _engine.LastProgress();
                    else if (code != 0) message = "Motor çıkış kodu: " + code;
                }

                _snap = await Task.Run(delegate { return _engine.Status(); });
                ApplySnapshot(_snap);
                if (ok)
                {
                    Toast("Bağlandı", "Tünel hazır. Discord ve tarayıcı sekmelerini yenile.");
                    _lastEventSeq = 0;
                    PollEvents();
                }
                else
                {
                    ToastError(string.IsNullOrEmpty(message) ? "Bağlantı kurulamadı" : Fmt.Clip(message, 140));
                }
            }
            catch (Exception ex)
            {
                ToastError(ex.Message);
            }
            finally
            {
                SetBusy(false, "");
                PollAsync();
            }
        }

        private async Task DisconnectAsync()
        {
            if (_busy) return;
            SetBusy(true, "Kesiliyor");
            try
            {
                bool ok = false;
                if (_engine.HostOnline)
                {
                    JsonObject result = await Task.Run(delegate { return _engine.Command("disconnect", null); });
                    ok = result != null && result.GetBool("ok", false);
                }
                else
                {
                    int code = await Task.Run(delegate { return _engine.RunCliElevated("--disconnect --json", 90000); });
                    ok = code == 0;
                }
                _snap = await Task.Run(delegate { return _engine.Status(); });
                ApplySnapshot(_snap);
                if (ok) Toast("Bağlantı kesildi", "NestOfNET tüneli kapatıldı.");
                else ToastError("Bağlantı kesilemedi");
            }
            finally
            {
                SetBusy(false, "");
                PollAsync();
            }
        }

        private async void RepairAsync()
        {
            if (_busy) return;
            SetBusy(true, "Onarılıyor");
            try
            {
                JsonObject result = null;
                if (_engine.HostOnline)
                {
                    result = await Task.Run(delegate { return _engine.Command("repair", null); });
                }
                else
                {
                    int code = await Task.Run(delegate { return _engine.RunCliElevated("--repair --json", 150000); });
                    result = new JsonObject().Add("ok", code == 0);
                }
                _snap = await Task.Run(delegate { return _engine.Status(); });
                ApplySnapshot(_snap);
                if (result != null && result.GetBool("ok", false)) Toast("Onarıldı", "Tünel yeniden kuruldu.");
                else ToastError("Onarım başarısız");
            }
            finally
            {
                SetBusy(false, "");
                PollAsync();
            }
        }

        private async void ReconnectAsync()
        {
            if (_busy || _snap == null || !_snap.Installed) return;
            SetBusy(true, "Yeniden bağlanıyor");
            try
            {
                JsonObject result = null;
                if (_engine.HostOnline)
                {
                    result = await Task.Run(delegate { return _engine.Command("reconnect", null); });
                }
                else
                {
                    int code = await Task.Run(delegate { return _engine.RunCliElevated("--connect --json", 180000); });
                    result = new JsonObject().Add("ok", code == 0);
                }
                _snap = await Task.Run(delegate { return _engine.Status(); });
                ApplySnapshot(_snap);
                if (result != null && result.GetBool("ok", false)) Toast("Yeniden bağlandı", "Tünel hazır.");
                else ToastError("Yeniden bağlanılamadı");
            }
            finally
            {
                SetBusy(false, "");
                PollAsync();
            }
        }

        private void SetBusy(bool busy, string stage)
        {
            _busy = busy;
            _busyStage = stage;
            if (busy)
            {
                _cancelAction.IsEnabled = true;
                _cancelAction.Visibility = Visibility.Visible;
                _primaryAction.IsEnabled = false;
                _primaryAction.Content = L10n.T("Çalışıyor…");
                _heroDetail.Text = stage + "…";
                if (_progressTimer != null) _progressTimer.Stop();
                _progressTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
                _progressTimer.Tick += delegate
                {
                    string progress = _engine.LastProgress();
                    if (!string.IsNullOrEmpty(progress))
                    {
                        _busyStage = progress;
                        _heroDetail.Text = progress;
                    }
                };
                _progressTimer.Start();
            }
            else
            {
                if (_progressTimer != null) { _progressTimer.Stop(); _progressTimer = null; }
                _cancelAction.Visibility = Visibility.Collapsed;
                _primaryAction.IsEnabled = true;
                if (_snap != null) ApplySnapshot(_snap);
            }
            _orb.SetState(_snap == null ? "not_installed" : _snap.State, busy);
        }

        private void OnScopeToggle(string id, bool enabled)
        {
            if (_suppress || _scope == null) return;
            _scope.SetEnabled(id, enabled);
            ApplyScopeAsync("Kapsam güncellendi");
        }

        private void OnAllApps(bool enabled)
        {
            if (_suppress || _scope == null) return;
            _scope.SetAllApps(enabled);
            ApplyScopeAsync(enabled ? "Tüm trafik tünele alındı" : "Kapsam daraltıldı");
        }

        private async void ApplyScopeAsync(string message)
        {
            _scope.SaveLocal();
            RefreshScopeUi();
            if (_engine != null && _engine.HostOnline && _snap != null && _snap.Installed)
            {
                try
                {
                    var extra = new JsonObject();
                    extra["scope"] = _scope.ToJson();
                    JsonObject result = await Task.Run(delegate { return _engine.Command("set-scope", extra); });
                    _snap = await Task.Run(delegate { return _engine.Status(); });
                    ApplySnapshot(_snap);
                    if (result != null && result.GetBool("ok", false)) Toast("Kapsam", message);
                    else ToastError("Kapsam uygulanamadı");
                }
                catch (Exception ex) { ToastError(ex.Message); }
            }
            else
            {
                Toast("Kapsam", "Kaydedildi; sonraki bağlantıda uygulanacak.");
            }
        }

        private async void OnModeSelected(string mode)
        {
            if (_suppress || _scope == null) return;
            _scope.SetMode(mode);
            _scope.SaveLocal();
            UpdateModeDescription(mode);
            if (_engine != null && _engine.HostOnline && _snap != null && _snap.Installed)
            {
                try
                {
                    var extra = new JsonObject();
                    extra["mode"] = mode;
                    JsonObject result = await Task.Run(delegate { return _engine.Command("set-mode", extra); });
                    _snap = await Task.Run(delegate { return _engine.Status(); });
                    ApplySnapshot(_snap);
                    Toast("Mod", mode == "auto" ? "Otomatik seçim" : mode.ToUpperInvariant());
                    if (result != null && !result.GetBool("ok", true)) ToastError(result.GetString("message", "Mod değişmedi"));
                }
                catch (Exception ex) { ToastError(ex.Message); }
            }
        }

        private void UpdateModeDescription(string mode)
        {
            if (mode == "warp")
                SetText(_modeDescription, "Cloudflare WARP tüneli · IP gizlenir · UDP dahil");
            else if (mode == "dpi")
                SetText(_modeDescription, "TLS parçalama · IP gizlenmez · Discord ve tarayıcı için SNI filtresini aşar");
            else
                SetText(_modeDescription, "WARP çalışıyorsa IP gizlenir; engelliyse TLS parçalama motoru devreye girer.");
        }

        private async void DetectBrowserAsync()
        {
            try
            {
                BrowserInfoView browser = null;
                if (_engine.HostOnline)
                {
                    JsonObject result = await Task.Run(delegate { return _engine.Command("detect-browser", null); });
                    if (result != null && result.GetObject("browser") != null)
                        browser = BrowserInfoView.From(result.GetObject("browser"));
                }
                else
                {
                    browser = await Task.Run(delegate { return _engine.DetectBrowser(); });
                }
                if (browser != null && browser.Ok)
                {
                    _browser = browser;
                    if (_scope != null) _scope.ApplyBrowser(browser);
                    _scope.SaveLocal();
                    RefreshScopeUi();
                    Toast("Tarayıcı", browser.Name + " yeniden tespit edildi.");
                    if (_engine.HostOnline && _scope != null)
                    {
                        var extra = new JsonObject();
                        extra["scope"] = _scope.ToJson();
                        await Task.Run(delegate { return _engine.Command("set-scope", extra); });
                    }
                }
                else
                {
                    ToastError("Varsayılan tarayıcı bulunamadı.");
                }
            }
            catch (Exception ex) { ToastError(ex.Message); }
        }

        private void AddApp()
        {
            var dialog = new OpenFileDialog();
            dialog.Title = "Tünele alınacak uygulamayı seç";
            dialog.Filter = "Uygulamalar (*.exe)|*.exe";
            dialog.CheckFileExists = true;
            if (dialog.ShowDialog(this) != true) return;
            if (_scope == null) _scope = ScopeModel.Default(_snap, _browser);
            ScopeProfileView profile = _scope.AddApp(dialog.FileName, null);
            if (profile == null)
            {
                ToastError("Bu uygulama zaten kapsamda.");
                return;
            }
            ApplyScopeAsync(profile.Name + " kapsama eklendi");
        }

        private void RefreshScopeUi()
        {
            if (_scope == null) return;
            _suppress = true;
            try
            {
                _browser = _browser ?? (_snap == null ? null : _snap.Browser);
                if (_browser != null && _browser.Ok)
                {
                    _browserName.Text = _browser.Name;
                    _browserState.Text = L10n.T("Tespit edildi");
                    _browserPath.Text = _browser.Exe;
                    _browserToggle.IsChecked = ProfileEnabled("browser");
                    DrawBrowserIcon(_browser.Exe);
                }
                else
                {
                    _browserName.Text = L10n.T("Tarayıcı");
                    _browserState.Text = L10n.T("Bulunamadı");
                    _browserPath.Text = "Windows varsayılan tarayıcı seçili değil.";
                    DrawBrowserIcon("");
                }
                _discordToggle.IsChecked = ProfileEnabled("discord");
                _allAppsToggle.IsChecked = _scope.AllApps;

                List<ScopeProfileView> profiles = _scope.Profiles();
                int custom = 0;
                var customProfiles = new List<ScopeProfileView>();
                foreach (ScopeProfileView profile in profiles)
                {
                    if (profile.Kind == "custom") { custom++; customProfiles.Add(profile); }
                }
                _customCount.Text = custom + " uygulama";
                _customAppsList.Children.Clear();
                if (customProfiles.Count == 0)
                {
                    var empty = new TextBlock();
                    empty.Text = "Henüz özel uygulama yok. Oyun, tarayıcı veya başka bir istemci ekleyebilirsin.";
                    empty.FontSize = 10.5;
                    empty.Foreground = new SolidColorBrush(Color.FromRgb(94, 112, 140));
                    empty.Margin = new Thickness(2, 4, 0, 4);
                    _customAppsList.Children.Add(empty);
                }
                foreach (ScopeProfileView profile in customProfiles)
                {
                    _customAppsList.Children.Add(MakeCustomRow(profile));
                }
                _scopePreview.Text = _scope.Summary() + "\n" + (custom + 2) + " profil · " + (_scope.AllApps ? "tüm trafik" : "seçili süreçler") +
                                     "\nmod: " + _scope.Mode;
                _scopeDetail.Text = _scope.AllApps ? L10n.T("Tüm uygulamalar") : L10n.T("Yalnızca seçili uygulamalar");
                UpdateModeDescription(_scope.Mode);
                _modeAuto.IsChecked = _scope.Mode == "auto";
                _modeWarp.IsChecked = _scope.Mode == "warp";
                _modeDpi.IsChecked = _scope.Mode == "dpi";
                RefreshScopeChips();
            }
            finally
            {
                _suppress = false;
            }
        }

        private bool ProfileEnabled(string id)
        {
            if (_scope == null) return false;
            foreach (ScopeProfileView profile in _scope.Profiles())
                if (profile.Id == id) return profile.Enabled;
            return false;
        }

        private void DrawBrowserIcon(string exe)
        {
            _browserIconHost.Children.Clear();
            ImageSource source = IconCache.Get(exe);
            if (source != null)
            {
                var image = new Image();
                image.Source = source;
                image.Width = 40;
                image.Height = 40;
                image.Stretch = Stretch.Uniform;
                _browserIconHost.Children.Add(image);
                return;
            }
            var border = new Border();
            border.Width = 40;
            border.Height = 40;
            border.CornerRadius = new CornerRadius(11);
            border.Background = new LinearGradientBrush(Color.FromRgb(77, 225, 193), Color.FromRgb(124, 140, 255), 45);
            var text = new TextBlock();
            text.Text = "?";
            text.FontSize = 18;
            text.FontWeight = FontWeights.SemiBold;
            text.Foreground = Brushes.White;
            text.HorizontalAlignment = HorizontalAlignment.Center;
            text.VerticalAlignment = VerticalAlignment.Center;
            border.Child = text;
            _browserIconHost.Children.Add(border);
        }

        private Border MakeCustomRow(ScopeProfileView profile)
        {
            var border = new Border();
            border.Style = (Style)Application.Current.Resources["FlatCard"];
            border.Padding = new Thickness(12, 9, 12, 9);
            border.Margin = new Thickness(0, 0, 0, 6);
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            ImageSource source = IconCache.Get(profile.Exe);
            if (source != null)
            {
                var image = new Image { Source = source, Width = 22, Height = 22, VerticalAlignment = VerticalAlignment.Center };
                grid.Children.Add(image);
            }
            else
            {
                var glyph = new TextBlock
                {
                    Text = "▣",
                    FontSize = 14,
                    Foreground = new SolidColorBrush(Color.FromRgb(124, 140, 255)),
                    VerticalAlignment = VerticalAlignment.Center
                };
                grid.Children.Add(glyph);
            }

            var text = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };
            text.Children.Add(new TextBlock { Text = profile.Name, FontSize = 11.5, Foreground = new SolidColorBrush(Color.FromRgb(233, 239, 250)) });
            text.Children.Add(new TextBlock { Text = Fmt.Clip(profile.Exe, 70), FontSize = 9, Foreground = new SolidColorBrush(Color.FromRgb(94, 112, 140)) });
            Grid.SetColumn(text, 1);
            grid.Children.Add(text);

            var remove = new Button();
            remove.Style = (Style)Application.Current.Resources["IconButton"];
            remove.Content = new TextBlock
            {
                Text = "\uE711",
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 10
            };
            remove.Width = 26;
            remove.Height = 26;
            remove.ToolTip = "Kapsamdan çıkar";
            remove.Click += delegate
            {
                _scope.RemoveApp(profile.Id);
                ApplyScopeAsync(profile.Name + " kapsamdan çıkarıldı");
            };
            Grid.SetColumn(remove, 2);
            grid.Children.Add(remove);

            border.Child = grid;
            return border;
        }

        private void RefreshNetworkUi()
        {
            if (_snap == null) return;
            SetText(_netTun, _snap.Tun.Present ? AppInfoName + " · Up" : "—");
            SetText(_netDns, _snap.Dns.Ok ? "1.1.1.1 · DoH" + (_snap.Dns.Ms > 0 ? " · " + _snap.Dns.Ms + " ms" : "") : "—");
            SetText(_netFrag, _snap.FragPort > 0 ? "127.0.0.1:" + _snap.FragPort : "—");
            SetText(_netProvider, Fmt.Provider(_snap.Provider));
            SetText(_netControl, "127.0.0.1:" + (_snap.Host.ControlPort > 0 ? _snap.Host.ControlPort : 9098));
            SetText(_netEngine, "NestCore " + GuiPaths.Version);
            SetText(_netGuard, "5 dk · " + _snap.Repairs + " onarım");
            if (_endpointList.Children.Count == 0 && _snap.Endpoint != null)
            {
                _endpointList.Children.Add(MakeEndpointRow(_snap.Endpoint.Address, _snap.Endpoint.Port,
                    _snap.Endpoint.Ms > 0, _snap.Endpoint.Ms > 0 ? _snap.Endpoint.Ms + " ms" : "—"));
            }
        }

        private Border MakeEndpointRow(string address, int port, bool ok, string detail)
        {
            var border = new Border();
            border.Style = (Style)Application.Current.Resources["FlatCard"];
            border.Padding = new Thickness(10, 7, 10, 7);
            border.Margin = new Thickness(0, 0, 0, 5);
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var dot = new Ellipse
            {
                Width = 6,
                Height = 6,
                VerticalAlignment = VerticalAlignment.Center,
                Fill = new SolidColorBrush(ok ? Color.FromRgb(77, 225, 193) : Color.FromRgb(94, 112, 140))
            };
            grid.Children.Add(dot);
            var text = new TextBlock
            {
                Text = address + ":" + port,
                FontFamily = new FontFamily("Cascadia Mono, Consolas"),
                FontSize = 10.5,
                Foreground = new SolidColorBrush(Color.FromRgb(233, 239, 250)),
                Margin = new Thickness(6, 0, 0, 0)
            };
            Grid.SetColumn(text, 1);
            grid.Children.Add(text);
            var right = new TextBlock
            {
                Text = detail,
                FontSize = 10,
                Foreground = new SolidColorBrush(ok ? Color.FromRgb(77, 225, 193) : Color.FromRgb(148, 162, 191))
            };
            Grid.SetColumn(right, 2);
            grid.Children.Add(right);
            border.Child = grid;
            return border;
        }
    }
}
