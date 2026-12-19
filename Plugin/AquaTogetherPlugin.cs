using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace AquaTogether.Plugin
{
    /// <summary>
    /// AquaTogether 0.2.0 – Subnautica (2018 / Unity Mono) BepInEx 5 + Harmony multiplayer plugin prototype.
    /// Primary milestone: two players see each other's synchronized position, rotation, and nameplate in real time.
    /// Press F8 (configurable) in-game to open the multiplayer connection & chat overlay.
    /// </summary>
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public sealed class AquaTogetherPlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.aquatogether.plugin";
        public const string PluginName = "AquaTogether";
        public const string PluginVersion = "0.2.0";

        private PluginConfig _cfg;
        private Harmony _harmony;
        private ProtocolV2Client _client;
        private SubnauticaBridge _bridge;
        private readonly Dictionary<ushort, RemotePlayerAvatar> _avatars = new Dictionary<ushort, RemotePlayerAvatar>();
        private readonly List<string> _chatLines = new List<string>();
        private readonly List<RemotePlayerSnapshot> _playerList = new List<RemotePlayerSnapshot>();
        private Vector2 _playerListScroll;

        private bool _showOverlay;
        private Rect _windowRect = new Rect(24, 24, 370, 440);
        private string _hostInput = "127.0.0.1";
        private string _portInput = "11000";
        private string _nameInput = "Diver";
        private string _passwordInput = "";
        private string _chatInput = "";
        private string _lastStatus = "Disconnected";
        private string _lastError = "";
        private float _sendAccumulator;
        private Vector2 _chatScroll;

        private bool IsHu => !string.Equals(_cfg.Language.Value, "en", StringComparison.OrdinalIgnoreCase);
        private string L(string hu, string en) => IsHu ? hu : en;

        private void Awake()
        {
            _cfg = new PluginConfig(Config);
            _hostInput = _cfg.Host.Value;
            _portInput = _cfg.Port.Value.ToString();
            _nameInput = _cfg.PlayerName.Value;
            _passwordInput = _cfg.Password.Value;

            _harmony = new Harmony(PluginGuid);
            try
            {
                _harmony.PatchAll();
            }
            catch (Exception ex)
            {
                Logger.LogWarning("Harmony PatchAll warning (no mandatory patches yet): " + ex.Message);
            }

            _bridge = new SubnauticaBridge(Logger);
            var tokenFile = Path.Combine(Paths.ConfigPath, "aquatogether_tokens.txt");
            _client = new ProtocolV2Client(tokenFile);

            _client.PlayerJoined += OnPlayerJoined;
            _client.PlayerLeft += OnPlayerLeft;
            _client.PlayerUpdated += OnPlayerUpdated;
            _client.ChatReceived += OnChatReceived;
            _client.StatusChanged += s => { _lastStatus = s; Logger.LogInfo($"[Net] Status: {s}"); };
            _client.ErrorOccurred += err => { _lastError = err; Logger.LogError($"[Net] {err}"); };
            _client.StateCorrected += corr => Logger.LogWarning($"[Net] Server corrected position to {corr.Position}");
            _client.PlayerListReceived += list =>
            {
                lock (_playerList) { _playerList.Clear(); _playerList.AddRange(list); };
            };

            Logger.LogInfo($"{PluginName} v{PluginVersion} loaded (Protocol v{ProtocolV2Client.ProtocolVersion}). Press {_cfg.ToggleOverlayKey.Value} in-game for overlay.");

            if (_cfg.AutoConnect.Value)
            {
                StartConnect();
            }
        }

        private void OnDestroy()
        {
            ClearAvatars();
            _client?.Dispose();
            try { _harmony?.UnpatchSelf(); } catch { }
        }

        private void Update()
        {
            if (Input.GetKeyDown(_cfg.ToggleOverlayKey.Value))
            {
                _showOverlay = !_showOverlay;
            }

            _client.PumpMainThread();

            float dt = Time.unscaledDeltaTime;
            var cam = Camera.main;
            foreach (var avatar in _avatars.Values)
            {
                avatar.Update(dt, _cfg.InterpolationSpeed.Value, cam);
            }

            if (_client.IsConnected)
            {
                float interval = 1f / Mathf.Clamp(_cfg.SendRateHz.Value, 5f, 30f);
                _sendAccumulator += dt;
                if (_sendAccumulator >= interval)
                {
                    _sendAccumulator = 0f;
                    if (_bridge.TryReadLocalPlayer(out var localState))
                    {
                        _client.SendState(localState);
                    }
                }
            }
        }

        private void StartConnect()
        {
            _lastError = "";
            if (!int.TryParse(_portInput.Trim(), out int port) || port < 1 || port > 65535)
            {
                _lastError = L("Érvénytelen port (1–65535).", "Invalid port (1–65535).");
                return;
            }
            _cfg.Host.Value = _hostInput.Trim();
            _cfg.Port.Value = port;
            _cfg.PlayerName.Value = _nameInput.Trim();
            _cfg.Password.Value = _passwordInput;
            _client.Connect(_hostInput.Trim(), port, _nameInput.Trim(), _passwordInput);
        }

        private void OnPlayerJoined(RemotePlayerSnapshot snap)
        {
            if (_avatars.TryGetValue(snap.Id, out var existing))
            {
                existing.ApplyNetworkState(snap.State, snap.ReceivedTicksUtc);
                return;
            }
            Logger.LogInfo($"[MP] Spawned remote avatar for '{snap.Name}' (id {snap.Id}) at {snap.State.Position}");
            _avatars[snap.Id] = new RemotePlayerAvatar(snap.Id, snap.Name, snap.State);
            AddChat($"* {snap.Name} {L("csatlakozott", "joined")}");
        }

        private void OnPlayerLeft(ushort id)
        {
            if (_avatars.TryGetValue(id, out var av))
            {
                AddChat($"* {av.PlayerName} {L("kilépett", "left")}");
                av.Destroy();
                _avatars.Remove(id);
            }
        }

        private void OnPlayerUpdated(RemotePlayerSnapshot snap)
        {
            if (_avatars.TryGetValue(snap.Id, out var av))
            {
                av.ApplyNetworkState(snap.State, snap.ReceivedTicksUtc);
            }
            else
            {
                _avatars[snap.Id] = new RemotePlayerAvatar(snap.Id, snap.Name, snap.State);
            }
        }

        private void OnChatReceived(string sender, string text)
        {
            AddChat($"{sender}: {text}");
        }

        private void AddChat(string line)
        {
            _chatLines.Add(line);
            if (_chatLines.Count > 50) _chatLines.RemoveAt(0);
            _chatScroll.y = float.MaxValue;
        }

        private void ClearAvatars()
        {
            foreach (var av in _avatars.Values) av.Destroy();
            _avatars.Clear();
        }

        private void OnGUI()
        {
            if (!_showOverlay) return;
            _windowRect = GUI.Window(948271, _windowRect, DrawWindow, $"AquaTogether v{PluginVersion} (F8)");
        }

        private void DrawWindow(int id)
        {
            GUILayout.BeginVertical();

            GUILayout.Label($"{L("Állapot", "Status")}: {_lastStatus}  |  Ping: {_client.RoundTripMs} ms  |  {L("Játékosok", "Players")}: {_avatars.Count + (_client.IsConnected ? 1 : 0)}  |  Proto v{_client.ServerVersion ?? "?"}");
            if (!string.IsNullOrEmpty(_lastError))
            {
                var prev = GUI.color;
                GUI.color = new Color(1f, 0.45f, 0.45f);
                GUILayout.Label(L("Hiba: ", "Error: ") + _lastError);
                GUI.color = prev;
            }

            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            GUILayout.Label(L("Szerver IP:", "Host:"), GUILayout.Width(80));
            _hostInput = GUILayout.TextField(_hostInput);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Port:", GUILayout.Width(80));
            _portInput = GUILayout.TextField(_portInput, GUILayout.Width(90));
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label(L("Név:", "Name:"), GUILayout.Width(80));
            _nameInput = GUILayout.TextField(_nameInput, 24);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label(L("Jelszó:", "Password:"), GUILayout.Width(80));
            _passwordInput = GUILayout.PasswordField(_passwordInput, '*');
            GUILayout.EndHorizontal();

            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            if (!_client.IsRunning)
            {
                if (GUILayout.Button(L("Csatlakozás", "Connect"))) StartConnect();
            }
            else
            {
                if (GUILayout.Button(L("Lecsatlakozás", "Disconnect")))
                {
                    _client.Disconnect();
                    ClearAvatars();
                }
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(L("Játékoslista frissítése", "Refresh player list"), GUILayout.Width(140)) && _client.IsConnected)
            {
                _client.RequestPlayerList();
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(4);
            GUILayout.Label(L("Játékoslista", "Player list") + $" ({_playerList.Count})");
            _playerListScroll = GUILayout.BeginScrollView(_playerListScroll, GUILayout.Height(80));
            lock (_playerList)
            {
                foreach (var p in _playerList)
                {
                    GUILayout.Label($"{p.Name} (id {p.Id})");
                }
            }
            GUILayout.EndScrollView();

            GUILayout.Space(6);
            GUILayout.Label(_bridge.IsPlayerAvailable
                ? L($"Helyi játékos: ({_bridge.LocalPosition.x:F0}, {_bridge.LocalPosition.y:F0}, {_bridge.LocalPosition.z:F0})",
                    $"Local player: ({_bridge.LocalPosition.x:F0}, {_bridge.LocalPosition.y:F0}, {_bridge.LocalPosition.z:F0})")
                : L("Helyi játékos: még nincs a világban", "Local player: not in world yet"));

            GUILayout.Space(4);
            GUILayout.Label("Chat:");
            _chatScroll = GUILayout.BeginScrollView(_chatScroll, GUILayout.Height(130));
            foreach (var line in _chatLines) GUILayout.Label(line);
            GUILayout.EndScrollView();

            GUILayout.BeginHorizontal();
            _chatInput = GUILayout.TextField(_chatInput, 200);
            if (GUILayout.Button(L("Küld", "Send"), GUILayout.Width(60)) && _client.IsConnected)
            {
                _client.SendChat(_chatInput);
                _chatInput = "";
            }
            GUILayout.EndHorizontal();

            GUILayout.EndVertical();
            GUI.DragWindow(new Rect(0, 0, 10000, 22));
        }
    }
}
