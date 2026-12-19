using UnityEngine;

namespace AquaTogether.Plugin
{
    /// <summary>
    /// Client-side visual representation of another player inside Subnautica.
    /// Built purely from Unity primitives (zero copyrighted game assets copied) with colliders stripped
    /// so it cannot interfere with local physics. Uses velocity dead-reckoning + exponential smoothing.
    /// </summary>
    public sealed class RemotePlayerAvatar
    {
        public ushort PlayerId { get; }
        public string PlayerName { get; }
        public GameObject Root { get; }

        private readonly TextMesh _nameLabel;
        private readonly Renderer _suitRenderer;
        private readonly Renderer _visorRenderer;
        private NetPlayerState _targetState;
        private Vector3 _smoothedPos;
        private Quaternion _smoothedRot = Quaternion.identity;
        private long _lastUpdateTicksUtc;
        private bool _initialized;

        public RemotePlayerAvatar(ushort playerId, string playerName, NetPlayerState initialState)
        {
            PlayerId = playerId;
            PlayerName = playerName;
            _targetState = initialState;
            _smoothedPos = initialState.Position;
            _smoothedRot = initialState.Rotation;
            _lastUpdateTicksUtc = System.DateTime.UtcNow.Ticks;

            Root = new GameObject($"AquaTogether_RemotePlayer_{playerId}_{playerName}");
            Object.DontDestroyOnLoad(Root);

            var suitColor = new Color(0.95f, 0.45f, 0.1f);     // High-visibility dive suit orange
            var trimColor = new Color(0.15f, 0.22f, 0.28f);    // Dark wetsuit trim
            var visorColor = new Color(0.0f, 0.9f, 1.0f);      // Cyan glowing visor

            // Torso
            var torso = CreatePart(PrimitiveType.Capsule, "Torso", new Vector3(0f, 0.9f, 0f), new Vector3(0.55f, 0.58f, 0.42f), suitColor);
            _suitRenderer = torso.GetComponent<Renderer>();

            // Helmet
            CreatePart(PrimitiveType.Sphere, "Helmet", new Vector3(0f, 1.68f, 0f), new Vector3(0.42f, 0.42f, 0.42f), trimColor);

            // Visor (faces +Z forward)
            var visor = CreatePart(PrimitiveType.Cube, "Visor", new Vector3(0f, 1.69f, 0.17f), new Vector3(0.30f, 0.16f, 0.14f), visorColor);
            _visorRenderer = visor.GetComponent<Renderer>();

            // Oxygen tank (on back, -Z)
            CreatePart(PrimitiveType.Cylinder, "OxygenTank", new Vector3(0f, 1.15f, -0.26f), new Vector3(0.24f, 0.34f, 0.20f), Color.yellow);

            // Flippers
            CreatePart(PrimitiveType.Cube, "FlipperL", new Vector3(-0.16f, 0.08f, -0.10f), new Vector3(0.18f, 0.06f, 0.46f), trimColor);
            CreatePart(PrimitiveType.Cube, "FlipperR", new Vector3(0.16f, 0.08f, -0.10f), new Vector3(0.18f, 0.06f, 0.46f), trimColor);

            // Floating nameplate facing local camera
            var labelObj = new GameObject("NameLabel");
            labelObj.transform.SetParent(Root.transform, false);
            labelObj.transform.localPosition = new Vector3(0f, 2.28f, 0f);
            _nameLabel = labelObj.AddComponent<TextMesh>();
            _nameLabel.text = playerName;
            _nameLabel.fontSize = 42;
            _nameLabel.characterSize = 0.06f;
            _nameLabel.anchor = TextAnchor.MiddleCenter;
            _nameLabel.alignment = TextAlignment.Center;
            _nameLabel.color = new Color(0.7f, 0.96f, 1f);

            Root.transform.position = _smoothedPos;
            Root.transform.rotation = _smoothedRot;
        }

        private GameObject CreatePart(PrimitiveType primitive, string name, Vector3 localPos, Vector3 localScale, Color color)
        {
            var go = GameObject.CreatePrimitive(primitive);
            go.name = name;
            go.transform.SetParent(Root.transform, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;

            // Remove physics collider so remote avatar never pushes/blocks the local player
            var col = go.GetComponent<Collider>();
            if (col != null) Object.Destroy(col);

            var r = go.GetComponent<Renderer>();
            if (r != null && r.material != null)
            {
                r.material.color = color;
            }
            return go;
        }

        public void ApplyNetworkState(NetPlayerState state, long receivedTicksUtc)
        {
            _targetState = state;
            _lastUpdateTicksUtc = receivedTicksUtc;
            if (!_initialized)
            {
                _initialized = true;
                _smoothedPos = state.Position;
                _smoothedRot = NormalizeSafe(state.Rotation);
            }
        }

        public void Update(float deltaTime, float interpSpeed, Camera localCamera)
        {
            if (Root == null) return;

            // Short dead-reckoning capped at 250 ms so stalled peers don't drift away forever
            float elapsed = Mathf.Clamp((float)(System.DateTime.UtcNow.Ticks - _lastUpdateTicksUtc) / System.TimeSpan.TicksPerSecond, 0f, 0.25f);
            Vector3 predictedPos = _targetState.Position + _targetState.Velocity * elapsed;
            Quaternion targetRot = NormalizeSafe(_targetState.Rotation);

            if (Vector3.Distance(_smoothedPos, predictedPos) > 50f)
            {
                // Large jump (respawn / teleport) -> snap immediately
                _smoothedPos = predictedPos;
                _smoothedRot = targetRot;
            }
            else
            {
                float t = 1f - Mathf.Exp(-Mathf.Max(1f, interpSpeed) * deltaTime);
                _smoothedPos = Vector3.Lerp(_smoothedPos, predictedPos, t);
                _smoothedRot = Quaternion.Slerp(_smoothedRot, targetRot, t);
            }

            Root.transform.position = _smoothedPos;
            Root.transform.rotation = _smoothedRot;

            // Visual cue for dead state
            bool dead = (_targetState.Flags & RemotePlayerFlags.Dead) != 0;
            if (_suitRenderer != null && _suitRenderer.material != null)
                _suitRenderer.material.color = dead ? new Color(0.55f, 0.1f, 0.1f) : new Color(0.95f, 0.45f, 0.1f);
            if (_visorRenderer != null && _visorRenderer.material != null)
                _visorRenderer.material.color = dead ? Color.red : new Color(0.0f, 0.9f, 1.0f);

            // Billboard nameplate toward camera + show distance
            if (_nameLabel != null && localCamera != null)
            {
                float dist = Vector3.Distance(localCamera.transform.position, _smoothedPos);
                string tag = (_targetState.Flags & RemotePlayerFlags.InVehicle) != 0 ? " [V]" : dead ? " [X]" : "";
                _nameLabel.text = $"{PlayerName}{tag} ({dist:F0}m)";
                _nameLabel.transform.rotation = Quaternion.LookRotation(_nameLabel.transform.position - localCamera.transform.position);
            }
        }

        private static Quaternion NormalizeSafe(Quaternion q)
        {
            float lenSq = q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w;
            if (lenSq < 0.0001f) return Quaternion.identity;
            float inv = 1f / Mathf.Sqrt(lenSq);
            return new Quaternion(q.x * inv, q.y * inv, q.z * inv, q.w * inv);
        }

        public void Destroy()
        {
            if (Root != null) Object.Destroy(Root);
        }
    }
}
