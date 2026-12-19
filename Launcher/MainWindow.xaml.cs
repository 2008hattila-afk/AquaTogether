using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using AquaTogether.Client;
using AquaTogether.GameIntegration;
using AquaTogether.Launcher.Logic;
using AquaTogether.Shared;
using Microsoft.Win32;

namespace AquaTogether.Launcher;

public partial class MainWindow : Window
{
    private LauncherSettings _settings = new();
    private List<InstallReport> _installs = new();
    private readonly ServerProcessManager _server = new();
    private AquaClient? _client;
    private readonly DispatcherTimer _uiTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private ScrollViewer[] _panels = Array.Empty<ScrollViewer>();
    private Button[] _navs = Array.Empty<Button>();
    private bool _suppressInstallEvents;

    public MainWindow()
    {
        InitializeComponent();
        _panels = new[] { PanelPlay, PanelCreate, PanelJoin, PanelList, PanelSettings, PanelAbout };
        _navs = new[] { NavPlay, NavCreate, NavJoin, NavList, NavSettings, NavAbout };
        for (int i = 2; i <= 8; i++) CmbSrvMax.Items.Add(i);
        _server.OutputLine += line => Dispatcher.BeginInvoke(() => AppendServerLog(line));
        _uiTimer.Tick += (_, _) => RefreshPlayerList();
        Loaded += OnLoaded;
    }

    // ------------------------------------------------------------------ startup
    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        _settings = LauncherSettings.Load();
        Loc.Lang = _settings.UiLang;
        ApplyLanguage();
        LoadSettingsIntoUi();
        if (_settings.Animations) StartBackgroundAnimation();
        ShowPanel(PanelPlay, NavPlay);

        var started = Stopwatch.StartNew();
        await RefreshInstallsAsync();
        var remaining = 900 - (int)started.ElapsedMilliseconds;   // keep the loading screen visible briefly
        if (remaining > 0 && _settings.Animations) await Task.Delay(remaining);
        FadeOutOverlay();
        _uiTimer.Start();
        LauncherLog.Write("INFO", $"Launcher started (language {_settings.Language}, {_installs.Count} installation candidate(s))");
    }

    private void StartBackgroundAnimation()
    {
        var a = new DoubleAnimation(0.15, 0.55, TimeSpan.FromSeconds(9)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever };
        var b = new DoubleAnimation(0.85, 0.55, TimeSpan.FromSeconds(9)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever };
        StopA.BeginAnimation(System.Windows.Media.GradientStop.OffsetProperty, a);
        StopB.BeginAnimation(System.Windows.Media.GradientStop.OffsetProperty, b);
    }

    private void FadeOutOverlay()
    {
        if (!_settings.Animations) { LoadingOverlay.Visibility = Visibility.Collapsed; return; }
        var anim = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(450));
        anim.Completed += (_, _) => LoadingOverlay.Visibility = Visibility.Collapsed;
        LoadingOverlay.BeginAnimation(OpacityProperty, anim);
    }

    // ------------------------------------------------------------------ localisation
    private void ApplyLanguage()
    {
        NavPlay.Content = Loc.T("nav.play"); NavCreate.Content = Loc.T("nav.create"); NavJoin.Content = Loc.T("nav.join");
        NavList.Content = Loc.T("nav.list"); NavSettings.Content = Loc.T("nav.settings"); NavAbout.Content = Loc.T("nav.about");
        NavExit.Content = Loc.T("nav.exit");
        TxtTagline.Text = Loc.T("tagline"); TxtLoading.Text = Loc.T("loading");

        PlayTitle.Text = Loc.T("play.title"); PlayInstallsLabel.Text = Loc.T("play.installs");
        BtnRescan.Content = Loc.T("play.rescan"); BtnBrowse.Content = Loc.T("play.browse");
        BtnInstallPlugin.Content = Loc.T("play.installplugin");
        TxtIntegration.Text = Loc.T("play.integration"); TxtSupported.Text = Loc.T("play.supported");

        CreateTitle.Text = Loc.T("srv.title"); LblSrvName.Text = Loc.T("srv.name"); LblSrvWorld.Text = Loc.T("srv.world");
        LblSrvPassword.Text = Loc.T("srv.password"); LblSrvMax.Text = Loc.T("srv.max"); LblSrvPort.Text = Loc.T("srv.port");
        BtnSrvStart.Content = Loc.T("srv.start"); BtnSrvStop.Content = Loc.T("srv.stop"); BtnSrvSave.Content = Loc.T("srv.save");
        TxtSrvHelp.Text = Loc.T("srv.help");
        UpdateServerUi();

        JoinTitle.Text = Loc.T("join.title"); LblJoinHost.Text = Loc.T("join.host"); LblJoinPort.Text = Loc.T("join.port");
        LblJoinName.Text = Loc.T("join.name"); LblJoinPassword.Text = Loc.T("join.password");
        BtnJoinConnect.Content = Loc.T("join.connect"); BtnJoinDisconnect.Content = Loc.T("join.disconnect"); BtnJoinFav.Content = Loc.T("join.addfav");
        LblJoinPlayers.Text = Loc.T("join.players"); LblJoinChat.Text = Loc.T("join.chat"); LblJoinLog.Text = Loc.T("join.log");
        UpdateClientStatusUi(_client?.Status ?? ClientStatus.Disconnected);

        ListTitle.Text = Loc.T("list.title"); TxtListNote.Text = Loc.T("list.note");
        BtnFavUse.Content = Loc.T("list.use"); BtnFavRemove.Content = Loc.T("list.remove");

        SetTitle.Text = Loc.T("set.title"); LblSetLang.Text = Loc.T("set.language"); LblSetGameDir.Text = Loc.T("set.gamedir");
        ChkAnimations.Content = Loc.T("set.graphics"); LblSetNetwork.Text = Loc.T("set.network"); LblSetDefPort.Text = Loc.T("set.defport");
        ChkAutoReconnect.Content = Loc.T("set.autoreconnect"); TxtSetAudio.Text = Loc.T("set.audio"); BtnSetSave.Content = Loc.T("set.save");
        LblSetTrouble.Text = Loc.T("set.trouble"); BtnOpenLogs.Content = Loc.T("set.openlogs"); BtnDiag.Content = Loc.T("set.diag");
        BtnRefreshLog.Content = Loc.T("set.refresh"); LblSetLogs.Text = Loc.T("set.logs");

        AboutTitle.Text = Loc.T("about.title"); LblFeatures.Text = Loc.T("about.features");
        TxtAbout.Text = Loc.T("about.text", typeof(MainWindow).Assembly.GetName().Version?.ToString(3) ?? ProtocolInfo.AppVersion);
        TxtFeatures.Text = BuildFeatureText();
        RefreshFavorites();
        if (CmbInstalls.SelectedItem != null) ShowSelectedInstall();
    }

    private static string BuildFeatureText()
    {
        var sb = new StringBuilder();
        foreach (var f in FeatureCatalog.All)
        {
            var name = Loc.Lang == UiLanguage.Hungarian ? f.Hu : f.En;
            var note = Loc.Lang == UiLanguage.Hungarian ? f.NoteHu : f.NoteEn;
            var mark = f.State == FeatureState.Implemented ? "✔" : f.State == FeatureState.Partial ? "◐" : "○";
            sb.AppendLine($"{mark} [{Loc.T("state." + f.State)}] {name}");
            if (!string.IsNullOrEmpty(note)) sb.AppendLine("      " + note);
        }
        return sb.ToString();
    }

    // ------------------------------------------------------------------ navigation
    private void Nav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b) return;
        var panel = b == NavPlay ? PanelPlay : b == NavCreate ? PanelCreate : b == NavJoin ? PanelJoin
                  : b == NavList ? PanelList : b == NavSettings ? PanelSettings : PanelAbout;
        ShowPanel(panel, b);
        if (panel == PanelSettings) TxtLauncherLog.Text = LauncherLog.Tail(200);
    }

    private void ShowPanel(ScrollViewer panel, Button nav)
    {
        foreach (var p in _panels) p.Visibility = p == panel ? Visibility.Visible : Visibility.Collapsed;
        foreach (var n in _navs) n.Tag = n == nav ? "active" : null;
        if (_settings.Animations)
            panel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)));
    }

    private void NavExit_Click(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(CancelEventArgs e)
    {
        _uiTimer.Stop();
        try { _client?.Disconnect(); _client?.Dispose(); } catch { }
        try { _server.Stop(); } catch (Exception ex) { LauncherLog.Write("WARN", "Server stop on exit: " + ex.Message); }
        base.OnClosing(e);
    }

    // ------------------------------------------------------------------ installations (PLAY)
    private async Task RefreshInstallsAsync()
    {
        var extras = new List<string>();
        if (!string.IsNullOrWhiteSpace(_settings.GameDirectory)) extras.Add(_settings.GameDirectory);
        var lang = Loc.Lang;
        try { _installs = await Task.Run(() => InstallationDetector.FindAll(lang, extras)); }
        catch (Exception ex) { LauncherLog.Write("ERROR", "Installation scan failed: " + ex); _installs = new(); }
        FillInstallCombo(_settings.GameDirectory);
    }

    private void FillInstallCombo(string? preferredPath)
    {
        _suppressInstallEvents = true;
        CmbInstalls.Items.Clear();
        foreach (var r in _installs) CmbInstalls.Items.Add($"{(r.Compatible ? "✔" : "✗")}  {r.Path}  [{r.Layout}]");
        int idx = _installs.FindIndex(r => string.Equals(r.Path.TrimEnd('\\', '/'), (preferredPath ?? "").TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase));
        if (idx < 0) idx = _installs.FindIndex(r => r.Compatible);
        if (idx < 0 && _installs.Count > 0) idx = 0;
        _suppressInstallEvents = false;
        if (idx >= 0) CmbInstalls.SelectedIndex = idx; else ShowSelectedInstall();
    }

    private void CmbInstalls_Changed(object sender, SelectionChangedEventArgs e) { if (!_suppressInstallEvents) ShowSelectedInstall(); }

    private void ShowSelectedInstall()
    {
        int i = CmbInstalls.SelectedIndex;
        if (i < 0 || i >= _installs.Count)
        {
            TxtCompat.Text = Loc.T("play.none");
            TxtCompat.Foreground = System.Windows.Media.Brushes.Orange;
            TxtInstallDetails.Text = "";
            return;
        }
        var r = _installs[i];
        TxtCompat.Text = r.Compatible ? Loc.T("play.compat.ok") : Loc.T("play.compat.bad");
        TxtCompat.Foreground = r.Compatible ? System.Windows.Media.Brushes.LightGreen : System.Windows.Media.Brushes.Salmon;
        var sb = new StringBuilder(r.ToDisplayString());
        if (r.UnityPlayerVersion != null) sb.AppendLine().AppendLine($"  Unity player: {r.UnityPlayerVersion}");
        if (r.AssemblyCSharpSha256 != null) sb.AppendLine($"  Assembly-CSharp.dll SHA-256: {r.AssemblyCSharpSha256}");
        TxtInstallDetails.Text = sb.ToString();
    }

    private async void BtnRescan_Click(object sender, RoutedEventArgs e)
    {
        BtnRescan.IsEnabled = false;
        await RefreshInstallsAsync();
        BtnRescan.IsEnabled = true;
    }

    private void BtnBrowse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "Subnautica.exe", Filter = "Subnautica|Subnautica.exe;SubnauticaZero.exe|EXE|*.exe", CheckFileExists = true };
        if (dlg.ShowDialog(this) != true) return;
        var dir = System.IO.Path.GetDirectoryName(dlg.FileName);
        if (string.IsNullOrEmpty(dir)) return;
        var report = InstallationDetector.Validate(dir, Loc.Lang, Loc.Lang == UiLanguage.Hungarian ? "kézzel megadva" : "user supplied");
        _installs.RemoveAll(r => string.Equals(r.Path, report.Path, StringComparison.OrdinalIgnoreCase));
        _installs.Insert(0, report);
        _settings.GameDirectory = dir;
        TrySaveSettings();
        TxtSetGameDir.Text = dir;
        FillInstallCombo(dir);
    }

    private async void BtnInstallPlugin_Click(object sender, RoutedEventArgs e)
    {
        int i = CmbInstalls.SelectedIndex;
        if (i < 0 || i >= _installs.Count || !_installs[i].Compatible)
        {
            MessageBox.Show(Loc.T("play.none"), Loc.T("err.title"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var rep = _installs[i];
        if (!rep.BepInExPresent)
        {
            MessageBox.Show(Loc.T("play.plugin.nobep"), Loc.T("err.title"), MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var sourceCandidates = new[]
        {
            System.IO.Path.Combine(AppContext.BaseDirectory, "Plugin", "AquaTogether.Plugin.dll"),
            System.IO.Path.GetFullPath(System.IO.Path.Combine(AppContext.BaseDirectory, "..", "Plugin", "AquaTogether.Plugin.dll")),
        };
        var src = sourceCandidates.FirstOrDefault(File.Exists);
        if (src == null)
        {
            MessageBox.Show(Loc.T("play.plugin.nobuild"), Loc.T("err.title"), MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        try
        {
            var destDir = System.IO.Path.Combine(rep.Path, "BepInEx", "plugins", "AquaTogether");
            Directory.CreateDirectory(destDir);
            var dest = System.IO.Path.Combine(destDir, "AquaTogether.Plugin.dll");
            File.Copy(src, dest, overwrite: true);
            LauncherLog.Write("INFO", $"Installed plugin to {dest}");
            MessageBox.Show(Loc.T("play.plugin.copied", dest), "AquaTogether", MessageBoxButton.OK, MessageBoxImage.Information);
            await RefreshInstallsAsync();
        }
        catch (Exception ex)
        {
            LauncherLog.Write("ERROR", "Plugin install failed: " + ex);
            MessageBox.Show(ex.Message, Loc.T("err.title"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // ------------------------------------------------------------------ server (CREATE SERVER)
    private void ShowSrvError(string? msg)
    {
        if (string.IsNullOrEmpty(msg)) { SrvErrorBanner.Visibility = Visibility.Collapsed; TxtSrvError.Text = ""; }
        else { TxtSrvError.Text = msg; SrvErrorBanner.Visibility = Visibility.Visible; }
    }

    private void ShowJoinError(string? msg)
    {
        if (string.IsNullOrEmpty(msg)) { JoinErrorBanner.Visibility = Visibility.Collapsed; TxtJoinError.Text = ""; }
        else { TxtJoinError.Text = msg; JoinErrorBanner.Visibility = Visibility.Visible; }
    }

    private void AppendJoinLog(string line)
    {
        TxtJoinLog.AppendText($"[{DateTime.Now:HH:mm:ss}] {line}{Environment.NewLine}");
        if (TxtJoinLog.LineCount > 250)
        {
            var kept = TxtJoinLog.Text.Split('\n').Skip(TxtJoinLog.LineCount - 200);
            TxtJoinLog.Text = string.Join("\n", kept);
        }
        TxtJoinLog.ScrollToEnd();
    }

    private void AppendServerLog(string line)
    {
        TxtSrvLog.AppendText(line + Environment.NewLine);
        if (TxtSrvLog.LineCount > 400)
        {
            var kept = TxtSrvLog.Text.Split('\n').Skip(TxtSrvLog.LineCount - 300);
            TxtSrvLog.Text = string.Join("\n", kept);
        }
        TxtSrvLog.ScrollToEnd();
        if (line.Contains("[server process exited]")) UpdateServerUi();
    }

    private void UpdateServerUi()
    {
        bool running = _server.IsRunning;
        BtnSrvStart.IsEnabled = !running; BtnSrvStop.IsEnabled = running; BtnSrvSave.IsEnabled = running;
        int shownPort = _server.RunningPort ?? (int.TryParse(TxtSrvPort.Text.Trim(), out int p) ? p : _settings.DefaultPort);
        TxtSrvStatus.Text = running ? Loc.T("srv.running", shownPort) : Loc.T("srv.stopped");
        SrvStatusDot.Fill = running ? System.Windows.Media.Brushes.LightGreen : System.Windows.Media.Brushes.SlateGray;
    }

    private void BtnSrvStart_Click(object sender, RoutedEventArgs e)
    {
        ShowSrvError(null);
        if (!int.TryParse(TxtSrvPort.Text.Trim(), out int port) || port is < 1 or > 65535) { ShowSrvError(Loc.T("err.port")); return; }
        var name = TxtSrvName.Text.Trim(); if (name.Length == 0) name = "AquaTogether Server";
        var world = TxtSrvWorld.Text.Trim();
        if (world.Length == 0 || world.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0) { ShowSrvError(Loc.T("err.world")); return; }
        int max = CmbSrvMax.SelectedItem is int m ? m : 4;
        try
        {
            _server.Start(name, world, PwdSrv.Password, max, port);
            _settings.ServerName = name; _settings.WorldName = world; _settings.MaxPlayers = max; _settings.DefaultPort = port;
            TrySaveSettings();
        }
        catch (FileNotFoundException ex) { ShowSrvError(Loc.T("srv.notfound", ex.Message)); }
        catch (Exception ex) { LauncherLog.Write("ERROR", ex.ToString()); ShowSrvError(Loc.T("srv.needdotnet", ex.Message)); }
        UpdateServerUi();
    }

    private async void BtnSrvStop_Click(object sender, RoutedEventArgs e)
    {
        BtnSrvStop.IsEnabled = false;
        await Task.Run(() => _server.Stop());
        UpdateServerUi();
    }

    private void BtnSrvSave_Click(object sender, RoutedEventArgs e) => _server.SendCommand("save");

    // ------------------------------------------------------------------ client (JOIN SERVER)
    private void UpdateClientStatusUi(ClientStatus status)
    {
        TxtJoinStatus.Text = Loc.T("join.status", Loc.T("status." + status));
        JoinStatusDot.Fill = status switch
        {
            ClientStatus.Connected => System.Windows.Media.Brushes.LightGreen,
            ClientStatus.Connecting or ClientStatus.Authenticating or ClientStatus.Reconnecting => System.Windows.Media.Brushes.Gold,
            _ => System.Windows.Media.Brushes.SlateGray,
        };
        bool active = status is ClientStatus.Connected or ClientStatus.Connecting or ClientStatus.Authenticating or ClientStatus.Reconnecting;
        BtnJoinConnect.IsEnabled = !active;
        BtnJoinDisconnect.IsEnabled = active;
        TxtChatInput.IsEnabled = status == ClientStatus.Connected;
        if (status != ClientStatus.Connected) TxtJoinMeta.Text = "";
    }

    private bool ValidateJoinInputs(out string host, out int port, out string name)
    {
        host = TxtJoinHost.Text.Trim();
        name = TxtJoinName.Text.Trim();
        port = 0;
        if (host.Length == 0) { ShowJoinError(Loc.T("err.host")); return false; }
        if (!int.TryParse(TxtJoinPort.Text.Trim(), out port) || port is < 1 or > 65535) { ShowJoinError(Loc.T("err.port")); return false; }
        if (!NameRules.TryNormalize(name, out name)) { ShowJoinError(Loc.T("err.name")); return false; }
        return true;
    }

    private async void BtnJoinConnect_Click(object sender, RoutedEventArgs e)
    {
        ShowJoinError(null);
        if (!ValidateJoinInputs(out string host, out int port, out string name)) return;

        _client?.Dispose();
        var client = new AquaClient(new FileTokenStore(System.IO.Path.Combine(LauncherSettings.DataDir, "tokens.json"))) { AutoReconnect = _settings.AutoReconnect };
        _client = client;
        client.StatusChanged += s => Dispatcher.BeginInvoke(() => { UpdateClientStatusUi(s); AppendJoinLog(Loc.T("status." + s)); });
        client.ChatReceived += (n, t) => Dispatcher.BeginInvoke(() => { TxtChatLog.AppendText($"{n}: {t}{Environment.NewLine}"); TxtChatLog.ScrollToEnd(); });
        client.Disconnected += reason => Dispatcher.BeginInvoke(() => { UpdateClientStatusUi(client.Status); AppendJoinLog($"Disconnected: {reason}"); LauncherLog.Write("INFO", "Disconnected: " + reason); });
        client.PlayerJoined += p => Dispatcher.BeginInvoke(() => { AppendJoinLog($"+ {p.Name} (id {p.Id})"); RefreshPlayerList(); });
        client.PlayerLeft += p => Dispatcher.BeginInvoke(() => { AppendJoinLog($"- {p.Name}"); RefreshPlayerList(); });
        client.StateCorrected += s => Dispatcher.BeginInvoke(() => AppendJoinLog($"Server corrected position -> ({s.Position.X:F1}, {s.Position.Y:F1}, {s.Position.Z:F1})"));

        BtnJoinConnect.IsEnabled = false; JoinProgress.Visibility = Visibility.Visible;
        AppendJoinLog($"Connecting to {host}:{port} as '{name}'...");
        ConnectResult result;
        try { result = await client.ConnectAsync(host, port, name, PwdJoin.Password); }
        catch (Exception ex) { LauncherLog.Write("ERROR", ex.ToString()); result = new ConnectResult(false, null, ex.Message); }
        JoinProgress.Visibility = Visibility.Collapsed;

        if (result.Success)
        {
            TxtJoinStatus.Text = Loc.T("join.ok", client.ServerName);
            JoinStatusDot.Fill = System.Windows.Media.Brushes.LightGreen;
            _settings.PlayerName = name; _settings.LastHost = host; _settings.LastPort = port; TrySaveSettings();
            LauncherLog.Write("INFO", $"Connected to {host}:{port} as {name} (protocol v{ProtocolInfo.Version})");
            AppendJoinLog(Loc.T("join.ok", client.ServerName));
            UpdateClientStatusUi(client.Status);
            RefreshPlayerList();
        }
        else
        {
            var errMsg = Loc.Reject(result.Reason, result.Message);
            ShowJoinError(Loc.T("join.fail", errMsg));
            UpdateClientStatusUi(ClientStatus.Disconnected);
            AppendJoinLog(Loc.T("join.fail", errMsg));
            LauncherLog.Write("WARN", $"Connect to {host}:{port} failed: {result.Reason} {result.Message}");
        }
    }

    private void BtnJoinDisconnect_Click(object sender, RoutedEventArgs e)
    {
        ShowJoinError(null);
        _client?.Disconnect();
        LstPlayers.Items.Clear();
        UpdateClientStatusUi(ClientStatus.Disconnected);
    }

    private void RefreshPlayerList()
    {
        var c = _client;
        if (c == null || c.Status != ClientStatus.Connected)
        {
            if (LstPlayers.Items.Count > 0 && (c == null || c.Status == ClientStatus.Disconnected)) LstPlayers.Items.Clear();
            return;
        }
        TxtJoinMeta.Text = Loc.T("join.meta", c.RoundTripMs, c.WorldTime, ProtocolInfo.Version);
        LstPlayers.Items.Clear();
        LstPlayers.Items.Add($"★ {TxtJoinName.Text.Trim()}  (id {c.LocalId}, ping {c.RoundTripMs} ms)");
        foreach (var p in c.Players.Values.OrderBy(p => p.Id))
            LstPlayers.Items.Add($"{p.Name}  ({p.State.Position.X:F0}, {p.State.Position.Y:F0}, {p.State.Position.Z:F0})");
    }

    private void TxtChatInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        _client?.SendChat(TxtChatInput.Text);
        TxtChatInput.Clear();
    }

    private void BtnJoinFav_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(TxtJoinPort.Text.Trim(), out int port) || TxtJoinHost.Text.Trim().Length == 0) return;
        var host = TxtJoinHost.Text.Trim();
        if (_settings.Favorites.Any(f => f.Host.Equals(host, StringComparison.OrdinalIgnoreCase) && f.Port == port)) return;
        _settings.Favorites.Add(new FavoriteServer { Name = _client?.ServerName is { Length: > 0 } n ? n : host, Host = host, Port = port });
        TrySaveSettings();
        RefreshFavorites();
    }

    // ------------------------------------------------------------------ server list
    private void RefreshFavorites()
    {
        LstFavorites.Items.Clear();
        foreach (var f in _settings.Favorites) LstFavorites.Items.Add(f);
    }

    private void BtnFavUse_Click(object sender, RoutedEventArgs e)
    {
        if (LstFavorites.SelectedItem is not FavoriteServer f) return;
        TxtJoinHost.Text = f.Host; TxtJoinPort.Text = f.Port.ToString();
        ShowPanel(PanelJoin, NavJoin);
    }

    private void BtnFavRemove_Click(object sender, RoutedEventArgs e)
    {
        if (LstFavorites.SelectedItem is not FavoriteServer f) return;
        _settings.Favorites.Remove(f);
        TrySaveSettings();
        RefreshFavorites();
    }

    // ------------------------------------------------------------------ settings
    private void LoadSettingsIntoUi()
    {
        CmbLanguage.SelectedIndex = _settings.Language == "en" ? 1 : 0;
        TxtSetGameDir.Text = _settings.GameDirectory;
        ChkAnimations.IsChecked = _settings.Animations;
        ChkAutoReconnect.IsChecked = _settings.AutoReconnect;
        TxtSetDefPort.Text = _settings.DefaultPort.ToString();
        TxtSrvName.Text = _settings.ServerName; TxtSrvWorld.Text = _settings.WorldName; TxtSrvPort.Text = _settings.DefaultPort.ToString();
        CmbSrvMax.SelectedItem = Math.Clamp(_settings.MaxPlayers, 2, 8);
        TxtJoinHost.Text = _settings.LastHost; TxtJoinPort.Text = (_settings.LastPort is >= 1 and <= 65535 ? _settings.LastPort : _settings.DefaultPort).ToString(); TxtJoinName.Text = _settings.PlayerName;
        UpdateServerUi();
        UpdateClientStatusUi(_client?.Status ?? ClientStatus.Disconnected);
    }

    private void TrySaveSettings()
    {
        try { _settings.Save(); }
        catch (Exception ex) { LauncherLog.Write("ERROR", "Settings save failed: " + ex.Message); }
    }

    private async void BtnSetSave_Click(object sender, RoutedEventArgs e)
    {
        var langTag = (CmbLanguage.SelectedItem as ComboBoxItem)?.Tag as string ?? "hu";
        bool langChanged = langTag != _settings.Language;
        _settings.Language = langTag;
        _settings.GameDirectory = TxtSetGameDir.Text.Trim();
        _settings.Animations = ChkAnimations.IsChecked == true;
        _settings.AutoReconnect = ChkAutoReconnect.IsChecked == true;
        if (int.TryParse(TxtSetDefPort.Text.Trim(), out int p) && p is >= 1 and <= 65535) _settings.DefaultPort = p;
        TrySaveSettings();
        if (_client != null) _client.AutoReconnect = _settings.AutoReconnect;
        Loc.Lang = _settings.UiLang;
        ApplyLanguage();
        TxtSetSaved.Text = Loc.T("set.saved");
        if (langChanged || !string.IsNullOrEmpty(_settings.GameDirectory)) await RefreshInstallsAsync();
    }

    private void BtnOpenLogs_Click(object sender, RoutedEventArgs e)
    {
        try { Directory.CreateDirectory(LauncherSettings.LogDir); Process.Start(new ProcessStartInfo("explorer.exe", $"\"{LauncherSettings.LogDir}\"") { UseShellExecute = true }); }
        catch (Exception ex) { LauncherLog.Write("WARN", "Open logs: " + ex.Message); }
    }

    private void BtnRefreshLog_Click(object sender, RoutedEventArgs e) => TxtLauncherLog.Text = LauncherLog.Tail(200);

    private void BtnDiag_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine($"AquaTogether diagnostics {DateTime.Now:O}");
            sb.AppendLine($"Launcher {typeof(MainWindow).Assembly.GetName().Version}; OS {Environment.OSVersion}; .NET {Environment.Version}");
            sb.AppendLine($"Language {_settings.Language}; GameDirectory '{_settings.GameDirectory}'");
            sb.AppendLine($"Server binary: {(ServerProcessManager.LocateServer(out var searched) is { } s ? s.FileName + " " + s.Prefix : "NOT FOUND (searched: " + searched + ")")}");
            sb.AppendLine().AppendLine("== Installations ==");
            foreach (var r in _installs) sb.AppendLine(r.ToDisplayString()).AppendLine();
            sb.AppendLine("== Launcher log (tail) ==").AppendLine(LauncherLog.Tail(100));
            var path = System.IO.Path.Combine(LauncherSettings.DataDir, $"diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
            Directory.CreateDirectory(LauncherSettings.DataDir);
            File.WriteAllText(path, sb.ToString());
            TxtSetSaved.Text = Loc.T("set.diagsaved", path);
        }
        catch (Exception ex) { TxtSetSaved.Text = ex.Message; }
    }
}
