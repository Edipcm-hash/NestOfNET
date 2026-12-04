using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using NestOfNET.Engine;
using Path = System.IO.Path;

namespace NestOfNET
{
    internal sealed partial class MainWindow
    {
        private async void RunDiagnosticsAsync()
        {
            if (_busy) return;
            SetBusy(true, "Tanı çalışıyor");
            try
            {
                JsonObject result = null;
                if (_engine.HostOnline)
                {
                    JsonObject response = await Task.Run(delegate { return _engine.Command("diagnose", null); });
                    if (response != null) result = response.GetObject("diagnostics");
                }
                if (result == null)
                {
                    CliResult cli = await Task.Run(delegate { return _engine.RunCli("--diagnose --json", 90000); });
                    if (cli.ExitCode == 0) result = Json.TryParseObject(cli.StdOut);
                }
                ShowDiagnostics(result);
                if (result != null) Toast("Tanı", result.GetInt("passed", 0) + "/" + result.GetInt("total", 0) + " kontrol geçti.");
                else ToastError("Tanı çalıştırılamadı.");
            }
            finally
            {
                SetBusy(false, "");
            }
        }

        private void ShowDiagnostics(JsonObject result)
        {
            _diagnosticsList.Children.Clear();
            if (result == null)
            {
                AddDiagnosticRow(false, "Tanı", "yanıt yok", "");
                return;
            }
            foreach (object item in result.GetArray("checks"))
            {
                JsonObject check = item as JsonObject;
                if (check == null) continue;
                AddDiagnosticRow(check.GetBool("ok", false), check.GetString("label", ""),
                    check.GetString("detail", ""), check.GetInt("ms", -1) > 0 ? check.GetInt("ms", -1) + " ms" : "");
            }
        }

        private void AddDiagnosticRow(bool ok, string label, string detail, string right)
        {
            var grid = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var dot = new Ellipse
            {
                Width = 6,
                Height = 6,
                VerticalAlignment = VerticalAlignment.Center,
                Fill = new SolidColorBrush(ok ? Color.FromRgb(77, 225, 193) : Color.FromRgb(255, 184, 107))
            };
            grid.Children.Add(dot);
            var name = new TextBlock { Text = label, FontSize = 10.5, Foreground = new SolidColorBrush(Color.FromRgb(233, 239, 250)) };
            Grid.SetColumn(name, 1);
            grid.Children.Add(name);
            var value = new TextBlock
            {
                Text = Fmt.Clip(detail, 80),
                FontSize = 10,
                Foreground = new SolidColorBrush(Color.FromRgb(145, 162, 191)),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(value, 2);
            grid.Children.Add(value);
            if (!string.IsNullOrEmpty(right))
            {
                var ms = new TextBlock { Text = right, FontSize = 9.5, Foreground = new SolidColorBrush(Color.FromRgb(94, 112, 140)) };
                Grid.SetColumn(ms, 3);
                grid.Children.Add(ms);
            }
            _diagnosticsList.Children.Add(grid);
        }

        private async void TestEndpointsAsync()
        {
            if (!_engine.HostOnline)
            {
                ToastError("Uç testi için önce bağlan.");
                return;
            }
            if (_busy) return;
            SetBusy(true, "Uçlar sınanıyor");
            try
            {
                JsonObject result = await Task.Run(delegate { return _engine.Command("test-endpoints", null); });
                _endpointList.Children.Clear();
                if (result != null && result.GetArray("endpoints").Count > 0)
                {
                    foreach (object item in result.GetArray("endpoints"))
                    {
                        JsonObject endpoint = item as JsonObject;
                        if (endpoint == null) continue;
                        _endpointList.Children.Add(MakeEndpointRow(endpoint.GetString("address", ""), endpoint.GetInt("port", 0),
                            endpoint.GetBool("ok", false), endpoint.GetBool("ok", false) ? endpoint.GetInt("ms", 0) + " ms" : endpoint.GetString("detail", "—")));
                    }
                }
                else
                {
                    ToastError("Uç testi sonuç vermedi.");
                }
            }
            finally
            {
                SetBusy(false, "");
            }
        }

        private void SyncSettingsUi()
        {
            if (_settings == null) return;
            _suppress = true;
            try
            {
                _langTr.IsChecked = L10n.Lang == "tr";
                _langEn.IsChecked = L10n.Lang == "en";
                _autoConnectToggle.IsChecked = _settings.AutoConnect;
                _autoFallbackToggle.IsChecked = _settings.AutoFallback;
                _trayToggle.IsChecked = _settings.TrayEnabled;
                _notificationsToggle.IsChecked = _settings.Notifications;
                _dataPathText.Text = GuiPaths.DataDir;
                _aboutBuild.Text = "MIT · imzasız derleme";
            }
            finally
            {
                _suppress = false;
            }
        }

        private async void PurgeAsync()
        {
            if (_busy || _purged || _renderMode) return;
            MessageBoxResult confirm = MessageBox.Show(
                "NestOfNET tamamen kapatılacak.\n\n" +
                "• Windows servisi ve görevleri silinecek\n" +
                "• TUN adaptörü, rota ve güvenlik duvarı kuralları kaldırılacak\n" +
                "• Tüm NestOfNET verileri, profilleri ve WARP hesabı silinecek\n" +
                "• Tek uygulama NestOfNET kalacak\n\n" +
                "Bu işlem geri alınamaz. Devam edilsin mi?",
                "Tamamen Kapat ve Sıfırla", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) return;

            SetBusy(true, "Sıfırlanıyor");
            if (_purgeButton != null) _purgeButton.IsEnabled = false;
            string tempEngine = null;
            try
            {
                string engine = GuiPaths.ResolveEngine();
                if (string.IsNullOrEmpty(engine) || !File.Exists(engine))
                    throw new InvalidOperationException("Motor bulunamadı.");
                tempEngine = Path.Combine(Path.GetTempPath(), "NestOfNET-purge-engine.exe");
                try { if (File.Exists(tempEngine)) File.Delete(tempEngine); } catch { }
                File.Copy(engine, tempEngine, true);

                var info = new ProcessStartInfo(tempEngine, "--purge --json");
                info.UseShellExecute = true;
                info.Verb = "runas";
                info.WindowStyle = ProcessWindowStyle.Hidden;
                int exitCode;
                using (Process process = Process.Start(info))
                {
                    if (process == null) throw new InvalidOperationException("Kaldırma işlemi başlatılamadı.");
                    await Task.Run(delegate { process.WaitForExit(); });
                    exitCode = process.ExitCode;
                }
                if (exitCode != 0)
                {
                    MessageBox.Show(
                        "Sıfırlama tamamlanamadı (çıkış " + exitCode + ").\n" +
                        "Bazı dosyalar kullanımda olabilir; uygulamayı kapatıp tekrar deneyin.",
                        "NestOfNET", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                _purged = true;
                _exiting = true;
                MessageBox.Show(
                    "NestOfNET tamamen kapatıldı.\n\n" +
                    "Servis, TUN adaptörü, firewall kuralları, görevler ve tüm NestOfNET verileri sıfırlandı. " +
                    "Bilgisayar normal bağlantısına döndü; tek uygulama NestOfNET.\n\n" +
                    "Uygulama klasörü (dist) silinmedi.",
                    "NestOfNET", MessageBoxButton.OK, MessageBoxImage.Information);
                Close();
            }
            catch (Win32Exception ex)
            {
                if (ex.NativeErrorCode != 1223)
                    MessageBox.Show("Sıfırlama başlatılamadı: " + ex.Message, "NestOfNET", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Sıfırlama hatası: " + ex.Message, "NestOfNET", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                try { if (!string.IsNullOrEmpty(tempEngine) && File.Exists(tempEngine)) File.Delete(tempEngine); } catch { }
                if (!_purged)
                {
                    SetBusy(false, "");
                    if (_purgeButton != null) _purgeButton.IsEnabled = true;
                }
            }
        }

        private void RefreshHistory()
        {
            if (_renderMode)
            {
                _detailHistory.Text = "↓ 2.4 GB · ↑ 318 MB";
                return;
            }
            if ((DateTime.Now - _lastHistoryRefresh).TotalSeconds < 15) return;
            _lastHistoryRefresh = DateTime.Now;
            if (_engine == null || !_engine.HostOnline)
            {
                _detailHistory.Text = "—";
                return;
            }
            try
            {
                JsonObject stats = _engine.Stats();
                if (stats == null) { _detailHistory.Text = "—"; return; }
                long rx = stats.GetLong("todayRx", 0);
                long tx = stats.GetLong("todayTx", 0);
                foreach (object item in stats.GetArray("history"))
                {
                    JsonObject row = item as JsonObject;
                    if (row == null) continue;
                    rx += row.GetLong("rx", 0);
                    tx += row.GetLong("tx", 0);
                }
                _detailHistory.Text = "↓ " + Fmt.Bytes(rx) + " · ↑ " + Fmt.Bytes(tx);
            }
            catch { _detailHistory.Text = "—"; }
        }

        private void RefreshProfilesUi()
        {
            if (_renderMode)
            {
                FillDemoProfiles();
                return;
            }
            try
            {
                _profilesJson = _engine == null || !_engine.HostOnline ? null : _engine.Profiles();
            }
            catch { _profilesJson = null; }
            if (_profilesJson == null)
            {
                _profileList.Children.Clear();
                _profileList.Children.Add(ProfileText("Motor çevrimdışı; profiller bağlanınca yüklenir.", true));
                return;
            }
            _profileList.Children.Clear();
            string active = _profilesJson.GetString("active", "");
            string ssid = _profilesJson.GetString("ssid", "");
            _profileSsidBox.Text = ssid;
            _profileAutoInfo.Text = string.IsNullOrEmpty(ssid)
                ? "Wi-Fi SSID bulunamadı; kablolu ağda otomatik geçiş için saat aralığı kullan."
                : "Geçerli ağ: " + ssid + " · aktif profil: " + active;
            foreach (object item in _profilesJson.GetArray("profiles"))
            {
                JsonObject row = item as JsonObject;
                if (row == null) continue;
                if (string.Equals(row.GetString("id", ""), active, StringComparison.OrdinalIgnoreCase))
                {
                    _profileStartBox.Text = row.GetString("start", "");
                    _profileEndBox.Text = row.GetString("end", "");
                    if (row.GetStrings("ssids").Count > 0) _profileSsidBox.Text = row.GetStrings("ssids")[0];
                    break;
                }
            }
            foreach (object item in _profilesJson.GetArray("profiles"))
            {
                JsonObject row = item as JsonObject;
                if (row == null) continue;
                _profileList.Children.Add(ProfileRow(row, active));
            }
        }

        private void FillDemoProfiles()
        {
            _profileList.Children.Clear();
            _profileList.Children.Add(ProfileText("Ev · varsayılan kapsam", false));
            _profileList.Children.Add(ProfileText("İş · tarayıcı + Discord", false));
            _profileList.Children.Add(ProfileText("Oyun · yalnız Discord", false));
            _profileSsidBox.Text = "EvWifi";
            _profileStartBox.Text = "09:00";
            _profileEndBox.Text = "18:00";
            _profileAutoInfo.Text = "Geçerli ağ: EvWifi · aktif profil: varsayılan";
        }

        private TextBlock ProfileText(string text, bool faint)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 11,
                Margin = new Thickness(0, 4, 0, 4),
                Foreground = (Brush)FindResource(faint ? "TextFaintBrush" : "TextBrush")
            };
        }

        private Border ProfileRow(JsonObject row, string active)
        {
            string id = row.GetString("id", "");
            string name = row.GetString("name", id);
            string summary = row.GetString("summary", "");
            bool isActive = string.Equals(id, active, StringComparison.OrdinalIgnoreCase);
            var border = new Border
            {
                Style = (Style)FindResource("FlatCard"),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 7),
                BorderBrush = isActive ? (Brush)FindResource("MintBrush") : (Brush)FindResource("CardBorderBrush")
            };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var text = new StackPanel();
            text.Children.Add(new TextBlock
            {
                Text = name + (isActive ? "  ·  AKTİF" : ""),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("TextBrush")
            });
            text.Children.Add(new TextBlock
            {
                Text = summary,
                FontSize = 9.5,
                Margin = new Thickness(0, 3, 0, 0),
                Foreground = (Brush)FindResource("TextFaintBrush")
            });
            grid.Children.Add(text);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (!isActive)
            {
                var select = new Button
                {
                    Content = "Geç",
                    Style = (Style)FindResource("GhostButton"),
                    Height = 26,
                    Padding = new Thickness(10, 2, 10, 2),
                    Margin = new Thickness(0, 0, 6, 0)
                };
                string captured = id;
                select.Click += delegate { SetProfile(captured); };
                actions.Children.Add(select);
            }
            if (id != "default")
            {
                var delete = new Button
                {
                    Content = "Sil",
                    Style = (Style)FindResource("GhostButton"),
                    Height = 26,
                    Padding = new Thickness(10, 2, 10, 2)
                };
                string captured = id;
                delete.Click += delegate { DeleteProfile(captured); };
                actions.Children.Add(delete);
            }
            Grid.SetColumn(actions, 1);
            grid.Children.Add(actions);
            border.Child = grid;
            return border;
        }

        private async void SetProfile(string id)
        {
            if (_engine == null || !_engine.HostOnline) return;
            var extra = new JsonObject();
            extra["id"] = id;
            JsonObject result = await Task.Run(delegate { return _engine.Command("set-profile", extra); });
            if (result == null || !result.GetBool("ok", false)) ShowToast("Profil değiştirilemedi", false);
            RefreshProfilesUi();
        }

        private async void SaveCurrentProfile()
        {
            string name = _profileNameBox == null ? "" : _profileNameBox.Text.Trim();
            if (name.Length == 0) { ShowToast("Profil adı gerekli", false); return; }
            if (_engine == null || !_engine.HostOnline) { ShowToast("Motor çevrimdışı", false); return; }
            var extra = new JsonObject();
            extra["name"] = name;
            JsonObject result = await Task.Run(delegate { return _engine.Command("save-profile", extra); });
            if (result != null && result.GetBool("ok", false))
            {
                _profileNameBox.Text = "";
                ShowToast("Profil kaydedildi", true);
                RefreshProfilesUi();
            }
            else ShowToast("Profil kaydedilemedi", false);
        }

        private async void DeleteProfile(string id)
        {
            if (MessageBox.Show("Bu profil silinsin mi?", "NestOfNET", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            if (_engine == null || !_engine.HostOnline) return;
            var extra = new JsonObject();
            extra["id"] = id;
            JsonObject result = await Task.Run(delegate { return _engine.Command("delete-profile", extra); });
            if (result != null && result.GetBool("ok", false)) { ShowToast("Profil silindi", true); RefreshProfilesUi(); }
            else ShowToast("Profil silinemedi", false);
        }

        private async void SetProfileAuto()
        {
            if (_profilesJson == null || _engine == null || !_engine.HostOnline) return;
            string ssid = _profileSsidBox.Text.Trim();
            string active = _profilesJson.GetString("active", "");
            if (ssid.Length == 0 || active.Length == 0) { ShowToast("SSID ve aktif profil gerekli", false); return; }
            var extra = new JsonObject();
            extra["id"] = active;
            extra["ssids"] = new object[] { ssid };
            extra["start"] = _profileStartBox.Text.Trim();
            extra["end"] = _profileEndBox.Text.Trim();
            JsonObject result = await Task.Run(delegate { return _engine.Command("set-profile-auto", extra); });
            if (result != null && result.GetBool("ok", false)) { ShowToast("Otomatik geçiş kaydedildi", true); RefreshProfilesUi(); }
            else ShowToast("Otomatik geçiş kaydedilemedi", false);
        }

        private void SaveEngineToggle(bool autoConnect, bool autoFallback, bool killSwitch)
        {
            SaveEngineToggle(autoConnect, autoFallback, killSwitch, _settings.LanAccess);
        }

        private async void SaveEngineToggle(bool autoConnect, bool autoFallback, bool killSwitch, bool lanAccess)
        {
            if (_suppress) return;
            _settings.AutoConnect = autoConnect;
            _settings.AutoFallback = autoFallback;
            _settings.KillSwitch = killSwitch;
            _settings.LanAccess = lanAccess;
            _settings.Save();
            if (_engine == null || !_engine.HostOnline) return;
            var extra = new JsonObject();
            extra["autoConnect"] = autoConnect;
            extra["autoFallback"] = autoFallback;
            extra["killSwitch"] = killSwitch;
            extra["lanAccess"] = lanAccess;
            await Task.Run(delegate { return _engine.Command("set-settings", extra); });
            if (lanAccess) Toast("Mobil erişim", "LAN dinleyicisi yeniden başlatıldı.");
            else Toast("Mobil erişim", "LAN erişimi kapatıldı.");
        }

        private void SetLogTab(string name)
        {
            _logName = name;
            _logSignature = "";
            _logPathText.Text = GuiPaths.LogPath(name);
            if (IsPage("logs")) LoadLogs();
        }

        private void LoadLogs()
        {
            string[] lines = null;
            if (_engine != null && _engine.HostOnline)
            {
                JsonObject logs = _engine.Logs(_logName, 500);
                if (logs != null)
                {
                    var values = new List<string>();
                    foreach (object item in logs.GetArray("lines")) values.Add(Convert.ToString(item));
                    lines = values.ToArray();
                }
            }
            if (lines == null) lines = _logTail.Read(GuiPaths.LogPath(_logName), 500);
            string search = _logSearch.Text;
            if (search == "ara…") search = "";
            var filtered = new List<string>(lines.Length);
            foreach (string line in lines)
            {
                if (!string.IsNullOrEmpty(search) && line.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) continue;
                filtered.Add(line);
            }
            string signature = _logName + "|" + filtered.Count + "|" + (filtered.Count > 0 ? filtered[filtered.Count - 1] : "") + "|" + search;
            if (signature == _logSignature) return;
            _logSignature = signature;

            // Logs grow by appending; when the only change is a few new trailing lines, add
            // paragraphs instead of rebuilding (and re-coloring) up to 800 of them. When the
            // 500-line window has slid, the shared tail is detected and only the dropped
            // paragraphs are removed before the new ones are appended.
            bool sameView = _logsLoaded && search == _logRenderedSearch && _logName == _logRenderedName;
            int removeCount;
            int appendStart;
            LogDelta.Compute(_logRendered, filtered, sameView, out removeCount, out appendStart);

            FlowDocument document;
            if (removeCount >= 0)
            {
                document = _logText.Document;
                for (int i = 0; i < removeCount; i++)
                {
                    document.Blocks.Remove(document.Blocks.FirstBlock);
                    _logRendered.RemoveAt(0);
                }
                for (int i = appendStart; i < filtered.Count; i++)
                {
                    document.Blocks.Add(LogParagraph(filtered[i]));
                    _logRendered.Add(filtered[i]);
                }
            }
            else
            {
                document = new FlowDocument();
                document.PagePadding = new Thickness(0);
                document.FontFamily = new FontFamily("Cascadia Mono, Consolas, Courier New");
                document.FontSize = 11;
                int first = Math.Max(0, filtered.Count - 800);
                for (int i = first; i < filtered.Count; i++) document.Blocks.Add(LogParagraph(filtered[i]));
                _logRendered.Clear();
                for (int i = first; i < filtered.Count; i++) _logRendered.Add(filtered[i]);
                _logRenderedSearch = search;
                _logRenderedName = _logName;
            }

            if (filtered.Count == 0)
            {
                var paragraph = new Paragraph();
                var run = new Run("Bu günlük henüz boş. Tünel açıldığında satırlar burada akar.");
                run.Foreground = LineMutedBrush;
                paragraph.Inlines.Add(run);
                document.Blocks.Add(paragraph);
            }

            while (document.Blocks.Count > 800)
            {
                document.Blocks.Remove(document.Blocks.FirstBlock);
                _logRendered.RemoveAt(0);
            }

            if (!ReferenceEquals(_logText.Document, document)) _logText.Document = document;
            _logsLoaded = true;
            SetText(_logPathText, GuiPaths.LogPath(_logName));
            if (_logAutoScroll.IsChecked == true) ScrollLogsToEnd();
        }

        private static Paragraph LogParagraph(string line)
        {
            var paragraph = new Paragraph { Margin = new Thickness(0, 0, 0, 1) };
            var run = new Run(line);
            run.Foreground = LineBrush(line);
            paragraph.Inlines.Add(run);
            return paragraph;
        }

        private static readonly Brush LineErrorBrush = FrozenBrush(Color.FromRgb(255, 107, 129));
        private static readonly Brush LineWarnBrush = FrozenBrush(Color.FromRgb(255, 184, 107));
        private static readonly Brush LineOkBrush = FrozenBrush(Color.FromRgb(77, 225, 193));
        private static readonly Brush LineEventBrush = FrozenBrush(Color.FromRgb(124, 140, 255));
        private static readonly Brush LineMutedBrush = FrozenBrush(Color.FromRgb(145, 162, 191));

        private static Brush FrozenBrush(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        private static Brush LineBrush(string line)
        {
            if (line.IndexOf("[FAIL]", StringComparison.Ordinal) >= 0 || line.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0)
                return LineErrorBrush;
            if (line.IndexOf("[WARN]", StringComparison.Ordinal) >= 0)
                return LineWarnBrush;
            if (line.IndexOf("[ OK ]", StringComparison.Ordinal) >= 0)
                return LineOkBrush;
            if (line.IndexOf("====>", StringComparison.Ordinal) >= 0)
                return LineEventBrush;
            return LineMutedBrush;
        }

        private static string ReadControlToken()
        {
            try
            {
                if (!File.Exists(GuiPaths.TokenPath)) return "";
                return File.ReadAllText(GuiPaths.TokenPath).Trim();
            }
            catch { return ""; }
        }

        private void CopyLanToken()
        {
            string token = ReadControlToken();
            if (token.Length == 0) { Toast("Jeton yok", "Motor çalışınca jeton oluşturulur."); return; }
            try
            {
                Clipboard.SetText(token);
                Toast("Jeton kopyalandı", "Mobil istemcinin erişim jetonu alanına yapıştır.");
            }
            catch { ToastError("Panoya kopyalanamadı"); }
        }

        private void CopyLogs()
        {            try
            {
                string text = new TextRange(_logText.Document.ContentStart, _logText.Document.ContentEnd).Text;
                if (!string.IsNullOrEmpty(text)) Clipboard.SetText(text);
                Toast("Kopyalandı", "Günlük panoya alındı.");
            }
            catch { }
        }

        private void ScrollLogsToEnd()
        {
            try { _logText.ScrollToEnd(); } catch { }
        }

        private void PollEvents()
        {
            if (_engine == null || !_engine.HostOnline) return;
            JsonObject result = _engine.Events(_lastEventSeq);
            if (result == null) return;
            foreach (object item in result.GetArray("events"))
            {
                JsonObject json = item as JsonObject;
                if (json == null) continue;
                var record = new EventItem
                {
                    Seq = json.GetInt("seq", 0),
                    Time = json.GetString("time", ""),
                    Kind = json.GetString("kind", ""),
                    Text = json.GetString("text", "")
                };
                if (record.Seq > _lastEventSeq) _lastEventSeq = record.Seq;
                _events.Add(record);
            }
            if (_events.Count > 120) _events.RemoveRange(0, _events.Count - 120);
            RefreshEventList();
        }

        private void RefreshEventList()
        {
            _eventList.Children.Clear();
            if (_events.Count == 0)
            {
                var empty = new TextBlock
                {
                    Text = "Henüz olay yok. Bağlandığında burada canlı bir zaman çizgisi oluşur.",
                    FontSize = 10,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = new SolidColorBrush(Color.FromRgb(94, 112, 140)),
                    Margin = new Thickness(0, 4, 0, 0)
                };
                _eventList.Children.Add(empty);
                return;
            }
            int start = Math.Max(0, _events.Count - 4);
            for (int i = _events.Count - 1; i >= start; i--)
            {
                EventItem record = _events[i];
                var grid = new Grid { Margin = new Thickness(0, 0, 0, 7) };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var dot = new Ellipse
                {
                    Width = 5,
                    Height = 5,
                    VerticalAlignment = VerticalAlignment.Center,
                    Fill = new SolidColorBrush(EventColor(record.Kind))
                };
                grid.Children.Add(dot);
                var text = new TextBlock
                {
                    Text = record.Text,
                    FontSize = 10,
                    Foreground = new SolidColorBrush(Color.FromRgb(170, 184, 208)),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(5, 0, 8, 0)
                };
                Grid.SetColumn(text, 1);
                grid.Children.Add(text);
                var time = new TextBlock
                {
                    Text = record.Time,
                    FontFamily = new FontFamily("Cascadia Mono, Consolas"),
                    FontSize = 8.5,
                    Foreground = new SolidColorBrush(Color.FromRgb(94, 112, 140))
                };
                Grid.SetColumn(time, 2);
                grid.Children.Add(time);
                _eventList.Children.Add(grid);
            }
        }

        private static Color EventColor(string kind)
        {
            switch (kind)
            {
                case "connect": return Color.FromRgb(77, 225, 193);
                case "disconnect": return Color.FromRgb(145, 162, 191);
                case "heal": return Color.FromRgb(124, 140, 255);
                case "error": return Color.FromRgb(255, 107, 129);
                case "mode": return Color.FromRgb(197, 107, 255);
                default: return Color.FromRgb(94, 112, 140);
            }
        }

        private void InstallShortcut()
        {
            string error;
            bool ok = Shortcut.CreateStartMenu(Process.GetCurrentProcess().MainModule.FileName, out error);
            if (ok) Toast("Kısayol", "Başlat menüsüne NestOfNET eklendi.");
            else ToastError("Kısayol oluşturulamadı: " + error);
        }

        private void OpenDataFolder()
        {
            try
            {
                Directory.CreateDirectory(GuiPaths.DataDir);
                Process.Start("explorer.exe", "\"" + GuiPaths.DataDir + "\"");
            }
            catch (Exception ex) { ToastError(ex.Message); }
        }

        private async void ResetStats()
        {
            if (_engine.HostOnline)
            {
                await Task.Run(delegate { return _engine.Command("clear-stats", null); });
                Toast("Sayaçlar", "Trafik sayaçları sıfırlandı.");
                PollAsync();
            }
            else ToastError("Sayaçları sıfırlamak için motor açık olmalı.");
        }

        private async void CreateBundle()
        {
            try
            {
                string temp = Path.Combine(Path.GetTempPath(), "nest-bundle-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
                Directory.CreateDirectory(temp);
                foreach (string name in new string[] { "host", "tunnel", "frag", "guard" })
                {
                    string path = GuiPaths.LogPath(name);
                    if (File.Exists(path)) File.Copy(path, Path.Combine(temp, Path.GetFileName(path)), true);
                }
                if (File.Exists(GuiPaths.StatePath)) File.Copy(GuiPaths.StatePath, Path.Combine(temp, "state.json"), true);
                CliResult diag = await Task.Run(delegate { return _engine.RunCli("--diagnose --json", 90000); });
                if (!string.IsNullOrEmpty(diag.StdOut)) File.WriteAllText(Path.Combine(temp, "diagnostics.json"), diag.StdOut, new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(temp, "version.txt"),
                    "NestOfNET " + GuiPaths.Version + "\r\n" + Environment.OSVersion + "\r\n" + DateTime.Now, new UTF8Encoding(false));
                string zip = Path.Combine(Path.GetTempPath(), "NestOfNET-tani-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip");
                if (File.Exists(zip)) File.Delete(zip);
                ZipFile.CreateFromDirectory(temp, zip);
                try { Directory.Delete(temp, true); } catch { }
                Process.Start("explorer.exe", "/select,\"" + zip + "\"");
                Toast("Tanı paketi", "Zip oluşturuldu: " + Path.GetFileName(zip));
            }
            catch (Exception ex) { ToastError(ex.Message); }
        }

        private async void CheckUpdate()
        {
            _updateText.Text = "Denetleniyor…";
            try
            {
                using (var client = new HttpClient())
                {
                    client.Timeout = TimeSpan.FromSeconds(10);
                    client.DefaultRequestHeaders.UserAgent.ParseAdd("NestOfNET/1.0");
                    string body = await client.GetStringAsync("https://api.github.com/repos/Edipcm-hash/NestOfNET/releases/latest");
                    JsonObject json = Json.TryParseObject(body);
                    string tag = json == null ? "" : json.GetString("tag_name", "");
                    _updateText.Text = string.IsNullOrEmpty(tag)
                        ? "Güncelleme kanalı bulunamadı. Kurulu: v" + GuiPaths.Version
                        : "Son sürüm: " + tag + " · kurulu: v" + GuiPaths.Version;
                }
            }
            catch
            {
                _updateText.Text = "Güncelleme denetlenemedi (çevrimdışı). Kurulu: v" + GuiPaths.Version;
            }
        }

        // ------------------------------------------------------------- palette
        private void OpenPalette(string initial)
        {
            if (_paletteOverlay.Visibility == Visibility.Visible) { ClosePalette(); return; }
            BuildPalette();
            _paletteInput.Text = initial ?? "";
            _paletteOverlay.Visibility = Visibility.Visible;
            _paletteInput.Focus();
            _paletteInput.SelectAll();
            FilterPalette();
        }

        private void BuildPalette()
        {
            _paletteItems = new List<PaletteItem>();
            AddPalette("Genel Bakış", "sayfa", delegate { ShowPage("dashboard"); });
            AddPalette("Kapsam", "sayfa", delegate { ShowPage("scope"); });
            AddPalette("Ağ", "sayfa", delegate { ShowPage("network"); });
            AddPalette("Günlük", "sayfa", delegate { ShowPage("logs"); });
            AddPalette("Ayarlar", "sayfa", delegate { ShowPage("settings"); });
            if (_snap != null && _snap.Running)
            {
                AddPalette("Bağlantıyı kes", "işlem", delegate { PrimaryActionAsync(); });
                AddPalette("Yeniden bağlan", "işlem", delegate { ReconnectAsync(); });
            }
            else
            {
                AddPalette("Bağlan", "işlem", delegate { PrimaryActionAsync(); });
            }
            AddPalette("Onar", "işlem", delegate { RepairAsync(); });
            AddPalette("Tanı çalıştır", "işlem", delegate { RunDiagnosticsAsync(); });
            AddPalette("Tarayıcıyı yeniden tespit et", "kapsam", delegate { DetectBrowserAsync(); });
            AddPalette("Uygulama ekle", "kapsam", delegate { AddApp(); });
            AddPalette("Motor günlüğünü aç", "günlük", delegate { SetLogTab("engine"); ShowPage("logs"); });
            AddPalette("Veri klasörünü aç", "sistem", delegate { OpenDataFolder(); });
            AddPalette("Tanı paketi oluştur", "sistem", delegate { CreateBundle(); });
        }

        private void AddPalette(string title, string hint, Action action)
        {
            _paletteItems.Add(new PaletteItem { Title = L10n.T(title), Hint = hint, Run = action });
        }

        private void FilterPalette()
        {
            string query = _paletteInput.Text == null ? "" : _paletteInput.Text.Trim();
            var filtered = new List<PaletteItem>();
            foreach (PaletteItem item in _paletteItems)
            {
                if (query.Length == 0 || item.Title.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    item.Hint.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                    filtered.Add(item);
            }
            _paletteList.ItemsSource = null;
            _paletteList.ItemsSource = filtered;
            if (filtered.Count > 0) _paletteList.SelectedIndex = 0;
        }

        private void PaletteInput_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) { ClosePalette(); e.Handled = true; return; }
            if (e.Key == Key.Enter) { RunSelectedPalette(); e.Handled = true; return; }
            if (e.Key == Key.Down && _paletteList.Items.Count > 0)
            {
                _paletteList.SelectedIndex = Math.Min(_paletteList.Items.Count - 1, _paletteList.SelectedIndex + 1);
                _paletteList.ScrollIntoView(_paletteList.SelectedItem);
                e.Handled = true;
            }
            if (e.Key == Key.Up && _paletteList.Items.Count > 0)
            {
                _paletteList.SelectedIndex = Math.Max(0, _paletteList.SelectedIndex - 1);
                _paletteList.ScrollIntoView(_paletteList.SelectedItem);
                e.Handled = true;
            }
        }

        private void RunSelectedPalette()
        {
            var item = _paletteList.SelectedItem as PaletteItem;
            ClosePalette();
            if (item != null && item.Run != null) item.Run();
        }

        private void ClosePalette()
        {
            _paletteOverlay.Visibility = Visibility.Collapsed;
        }

        // --------------------------------------------------------------- toast
        private void Toast(string title, string message)
        {
            ShowToast(title + " · " + message, false);
        }

        private void ToastError(string message)
        {
            ShowToast(message, true);
        }

        private void ShowToast(string message, bool error)
        {
            _toastText.Text = message;
            _toastIcon.Text = error ? "\uE783" : "\uE73E";
            _toastIcon.Foreground = new SolidColorBrush(error ? Color.FromRgb(255, 107, 129) : Color.FromRgb(77, 225, 193));
            _toast.Visibility = Visibility.Visible;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.4) };
            timer.Tick += delegate
            {
                timer.Stop();
                _toast.Visibility = Visibility.Collapsed;
            };
            timer.Start();
        }

        private static string Quote(string value)
        {
            return "\"" + (value ?? "").Replace("\"", "\\\"") + "\"";
        }
    }
}

