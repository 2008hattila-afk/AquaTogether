using BepInEx.Configuration;
using UnityEngine;

namespace AquaTogether.Plugin
{
    public sealed class PluginConfig
    {
        public ConfigEntry<string> Host { get; private set; }
        public ConfigEntry<int> Port { get; private set; }
        public ConfigEntry<string> PlayerName { get; private set; }
        public ConfigEntry<string> Password { get; private set; }
        public ConfigEntry<bool> AutoConnect { get; private set; }
        public ConfigEntry<float> SendRateHz { get; private set; }
        public ConfigEntry<float> InterpolationSpeed { get; private set; }
        public ConfigEntry<KeyCode> ToggleOverlayKey { get; private set; }
        public ConfigEntry<string> Language { get; private set; }

        public PluginConfig(ConfigFile config)
        {
            Host = config.Bind("Network", "Host", "127.0.0.1", "AquaTogether server IP address or hostname.");
            Port = config.Bind("Network", "Port", 11000, new ConfigDescription("AquaTogether server TCP port.", new AcceptableValueRange<int>(1, 65535)));
            PlayerName = config.Bind("Player", "Name", "Diver", "Player display name (2-24 chars: letters, digits, space, _, -).");
            Password = config.Bind("Network", "Password", "", "Optional server password (leave empty if none).");
            AutoConnect = config.Bind("Network", "AutoConnect", false, "Connect automatically when the plugin initializes.");
            SendRateHz = config.Bind("Sync", "SendRateHz", 20f, new ConfigDescription("Local player state send frequency (Hz).", new AcceptableValueRange<float>(5f, 30f)));
            InterpolationSpeed = config.Bind("Sync", "InterpolationSpeed", 12f, new ConfigDescription("Remote avatar position/rotation smoothing speed.", new AcceptableValueRange<float>(2f, 30f)));
            ToggleOverlayKey = config.Bind("UI", "ToggleOverlayKey", KeyCode.F8, "Key to show/hide the AquaTogether in-game overlay.");
            Language = config.Bind("UI", "Language", "hu", "UI language: hu (Hungarian) or en (English).");
        }
    }
}
