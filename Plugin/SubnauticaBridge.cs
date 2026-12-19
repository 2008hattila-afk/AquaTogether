using System;
using System.Reflection;
using BepInEx.Logging;
using UnityEngine;

namespace AquaTogether.Plugin
{
    /// <summary>
    /// Reflection-safe adapter to read the local Subnautica player's transform and vitals.
    /// Does not hard-crash if a specific Subnautica (2018) build differs slightly in internal field/property names.
    /// Unverified members degrade gracefully and are logged once.
    /// </summary>
    public sealed class SubnauticaBridge
    {
        private readonly ManualLogSource _log;
        private bool _resolved;
        private bool _warnedMissingPlayer;

        private Type _playerType;
        private FieldInfo _playerMainField;
        private PropertyInfo _playerMainProp;
        private FieldInfo _liveMixinField;
        private PropertyInfo _healthProp;
        private FieldInfo _healthField;
        private FieldInfo _oxygenMgrField;
        private MethodInfo _getOxygenAvailableMethod;
        private MethodInfo _isUnderwaterMethod;
        private MethodInfo _isInsideMethod;
        private MethodInfo _getVehicleMethod;
        private Component _cachedSurvival;
        private FieldInfo _foodField;
        private FieldInfo _waterField;

        private Vector3 _lastPos;
        private bool _hasLastPos;
        private float _lastSampleTime;

        public bool IsPlayerAvailable { get; private set; }
        public Vector3 LocalPosition { get; private set; }

        public SubnauticaBridge(ManualLogSource log)
        {
            _log = log;
        }

        private void EnsureResolved()
        {
            if (_resolved) return;
            _resolved = true;

            try
            {
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (asm.GetName().Name == "Assembly-CSharp")
                    {
                        _playerType = asm.GetType("Player");
                        break;
                    }
                }
                if (_playerType == null)
                {
                    _log.LogWarning("SubnauticaBridge: 'Player' type not found in Assembly-CSharp. Falling back to Camera.main.");
                    return;
                }

                const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
                _playerMainField = _playerType.GetField("main", flags);
                _playerMainProp = _playerType.GetProperty("main", flags);
                _liveMixinField = _playerType.GetField("liveMixin", flags);
                _oxygenMgrField = _playerType.GetField("oxygenMgr", flags);
                _isUnderwaterMethod = _playerType.GetMethod("IsUnderwater", flags, null, Type.EmptyTypes, null);
                _isInsideMethod = _playerType.GetMethod("IsInside", flags, null, Type.EmptyTypes, null);
                _getVehicleMethod = _playerType.GetMethod("GetVehicle", flags, null, Type.EmptyTypes, null);

                _log.LogInfo($"SubnauticaBridge resolved Player type (main={(_playerMainField != null || _playerMainProp != null)}, liveMixin={_liveMixinField != null}, oxygenMgr={_oxygenMgrField != null}).");
            }
            catch (Exception ex)
            {
                _log.LogWarning("SubnauticaBridge resolve warning: " + ex.Message);
            }
        }

        public bool TryReadLocalPlayer(out NetPlayerState state)
        {
            EnsureResolved();
            state = NetPlayerState.Default;

            object playerObj = GetPlayerInstance();
            Transform tf = null;

            if (playerObj is Component playerComp)
            {
                tf = playerComp.transform;
                IsPlayerAvailable = true;
            }
            else
            {
                var cam = Camera.main;
                if (cam == null)
                {
                    IsPlayerAvailable = false;
                    return false;
                }
                if (!_warnedMissingPlayer)
                {
                    _warnedMissingPlayer = true;
                    _log.LogDebug("SubnauticaBridge: Player.main not yet active (e.g., main menu) – using Camera.main only if in world.");
                }
                IsPlayerAvailable = false;
                return false;
            }

            Vector3 pos = tf.position;
            Quaternion rot = Camera.main != null ? Camera.main.transform.rotation : tf.rotation;

            float now = Time.unscaledTime;
            Vector3 vel = Vector3.zero;
            if (_hasLastPos)
            {
                float dt = now - _lastSampleTime;
                if (dt > 0.001f && dt < 2f)
                    vel = (pos - _lastPos) / dt;
            }
            _lastPos = pos;
            _lastSampleTime = now;
            _hasLastPos = true;

            state.Position = pos;
            state.Velocity = vel;
            state.Rotation = rot;
            LocalPosition = pos;

            // Vitals (best-effort reflection, defaults remain safe if a member differs in a patch)
            TryReadHealth(playerObj, ref state);
            TryReadOxygen(playerObj, ref state);
            TryReadSurvival(playerObj as Component, ref state);
            TryReadFlags(playerObj, ref state);

            return true;
        }

        private object GetPlayerInstance()
        {
            if (_playerType == null) return null;
            try
            {
                if (_playerMainField != null) return _playerMainField.GetValue(null);
                if (_playerMainProp != null) return _playerMainProp.GetValue(null, null);
            }
            catch { }
            return null;
        }

        private void TryReadHealth(object playerObj, ref NetPlayerState state)
        {
            if (_liveMixinField == null) return;
            try
            {
                var lm = _liveMixinField.GetValue(playerObj);
                if (lm == null) return;
                if (_healthProp == null && _healthField == null)
                {
                    var t = lm.GetType();
                    _healthProp = t.GetProperty("health", BindingFlags.Public | BindingFlags.Instance);
                    _healthField = t.GetField("health", BindingFlags.Public | BindingFlags.Instance);
                }
                if (_healthProp != null) state.Health = Convert.ToSingle(_healthProp.GetValue(lm, null));
                else if (_healthField != null) state.Health = Convert.ToSingle(_healthField.GetValue(lm));
                if (state.Health <= 0f) state.Flags |= RemotePlayerFlags.Dead;
            }
            catch { }
        }

        private void TryReadOxygen(object playerObj, ref NetPlayerState state)
        {
            if (_oxygenMgrField == null) return;
            try
            {
                var ox = _oxygenMgrField.GetValue(playerObj);
                if (ox == null) return;
                if (_getOxygenAvailableMethod == null)
                    _getOxygenAvailableMethod = ox.GetType().GetMethod("GetOxygenAvailable", BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
                if (_getOxygenAvailableMethod != null)
                    state.Oxygen = Convert.ToSingle(_getOxygenAvailableMethod.Invoke(ox, null));
            }
            catch { }
        }

        private void TryReadSurvival(Component playerComp, ref NetPlayerState state)
        {
            if (playerComp == null) return;
            try
            {
                if (_cachedSurvival == null)
                {
                    _cachedSurvival = playerComp.GetComponent("Survival");
                    if (_cachedSurvival != null)
                    {
                        var t = _cachedSurvival.GetType();
                        _foodField = t.GetField("food", BindingFlags.Public | BindingFlags.Instance);
                        _waterField = t.GetField("water", BindingFlags.Public | BindingFlags.Instance);
                    }
                }
                if (_cachedSurvival != null)
                {
                    if (_foodField != null) state.Food = Convert.ToSingle(_foodField.GetValue(_cachedSurvival));
                    if (_waterField != null) state.Water = Convert.ToSingle(_waterField.GetValue(_cachedSurvival));
                }
            }
            catch { }
        }

        private void TryReadFlags(object playerObj, ref NetPlayerState state)
        {
            try
            {
                if (_isUnderwaterMethod != null && _isUnderwaterMethod.Invoke(playerObj, null) is bool uw && uw)
                    state.Flags |= RemotePlayerFlags.Swimming;
                if (_isInsideMethod != null && _isInsideMethod.Invoke(playerObj, null) is bool ins && ins)
                    state.Flags |= RemotePlayerFlags.InBase;
                if (_getVehicleMethod != null && _getVehicleMethod.Invoke(playerObj, null) != null)
                    state.Flags |= RemotePlayerFlags.InVehicle;
            }
            catch { }
        }
    }
}
