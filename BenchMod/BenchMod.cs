// BenchMod.cs - config-driven Quest mod for Unity IL2CPP games
// Bind to any game by filling config/bench.json. No hardcoded game names.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using MelonLoader;
using UnityEngine;

[assembly: MelonInfo(typeof(BenchMod.BenchMod), "BenchMod", "2.0.0", "olliE")]
[assembly: MelonGame(null, null)]

namespace BenchMod
{
    [Serializable]
    public class BenchConfig
    {
        // --- player ---
        public string playerClass = "";          // e.g. "PlayerController"
        public string[] speedFields = new string[0];   // float fields to overwrite
        public float speedBase = 6.5f;           // game's natural speed, used as the multiplier base
        public string headTransform = "";        // optional, defaults to Camera.main

        // --- tuning ---
        public float speedMultiplier = 1.25f;    // 1.0 - 3.0
        public bool safeSpeed = true;            // cap + ease
        public float safeSpeedMax = 1.35f;       // ceiling when safeSpeed is on
        public bool instantSpeed = false;        // true = write the value on the first frame, no ramp
        public float armScale = 1.45f;           // 1.0 - 2.2
        public bool espEnabled = true;

        // --- physics ---
        public bool applyBounce = false;         // rewrite the player collider material
        public float bounciness = 0.6f;          // 0 = dead, 1 = trampoline
        public float friction = 0f;              // 0 = no wall grip, 1 = sticky

        // --- long arms ---
        public string[] leftHandTransforms = new string[0];
        public string[] rightHandTransforms = new string[0];

        // --- esp ---
        public string monsterClass = "";         // component to scan for
        public string monsterNameField = "";     // optional string field on it
        public string[] monsterTagFields = new string[0]; // bool fields that mark a monster
    }

    public class BenchMod : MelonMod
    {
        // ---- toggles ----
        public static bool SpeedOn;
        public static float SpeedMul = 1.25f;
        // SafeSpeed caps the multiplier and eases changes so movement stays plausible.
        public static bool SafeSpeed = true;
        public static float SafeSpeedMax = 1.35f;
        public static bool InstantSpeed;
        public static bool ApplyBounce;
        public static float Bounciness = 0.6f;
        public static float Friction = 0f;
        private static float _appliedMul = 1f;
        public static bool LongArmsOn;
        public static float ArmScale = 1.45f;
        public static bool EspOn = true;
        public static bool MonsterOnly;
        public static bool MenuOpen = true;

        public static BenchConfig Cfg = new BenchConfig();

        private static readonly Dictionary<string, Type> _typeCache = new Dictionary<string, Type>(StringComparer.Ordinal);
        private static readonly List<Component> _targets = new List<Component>(64);
        private static readonly Dictionary<FieldInfo, float> _origFloat = new Dictionary<FieldInfo, float>();
        private static readonly List<Transform> _hands = new List<Transform>(4);
        private static Component _player;
        private static Type _playerType, _monsterType;

        private float _rescan;
        private GUIStyle _lbl, _hdr;
        private Rect _menu = new Rect(24, 24, 320, 400);
        private bool _prevBtn;
        private string _status = "config not loaded";

        private static string ConfigPath =>
            Path.Combine(MelonEnvironment.UserDataDirectory, "BenchMod", "bench.json");

        public override void OnInitializeMelon()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath));
            if (!File.Exists(ConfigPath)) WriteTemplate();
            LoadConfig();
            LoggerInstance.Msg("bench mod up");
        }

        public override void OnDeinitializeMelon()
        {
            // put the game back the way it was
            foreach (var kv in _origFloat)
                if (kv.Key != null) { try { kv.Key.SetValue(_player, kv.Value); } catch { } }
            _origFloat.Clear();

            foreach (var kv in _origMat)
                if (kv.Key != null) { try { kv.Key.sharedMaterial = kv.Value; } catch { } }
            _origMat.Clear();
        }

        private void WriteTemplate()
        {
            var t = new BenchConfig
            {
                playerClass = "FILL_player_class",
                speedFields = new[] { "FILL_speed_field" },
                speedBase = 6.5f,
                speedMultiplier = 1.25f,
                safeSpeed = true,
                safeSpeedMax = 1.35f,
                armScale = 1.45f,
                espEnabled = true,
                leftHandTransforms = new[] { "FILL_left_hand_path" },
                rightHandTransforms = new[] { "FILL_right_hand_path" },
                monsterClass = "FILL_monster_class",
                monsterNameField = "",
                monsterTagFields = new string[0]
            };
            File.WriteAllText(ConfigPath, JsonUtility.ToJson(t, true));
        }

        // Menu values written back to disk so a good setting survives a restart.
        private void SaveConfig()
        {
            Cfg.speedMultiplier = SpeedMul;
            Cfg.safeSpeed = SafeSpeed;
            Cfg.safeSpeedMax = SafeSpeedMax;
            Cfg.instantSpeed = InstantSpeed;
            Cfg.applyBounce = ApplyBounce;
            Cfg.bounciness = Bounciness;
            Cfg.friction = Friction;
            Cfg.armScale = ArmScale;
            Cfg.espEnabled = EspOn;
            try
            {
                File.WriteAllText(ConfigPath, JsonUtility.ToJson(Cfg, true));
                _status = "config saved";
            }
            catch (Exception e) { _status = "save failed: " + e.Message; }
        }

        private void LoadConfig()
        {
            try
            {
                Cfg = JsonUtility.FromJson<BenchConfig>(File.ReadAllText(ConfigPath)) ?? new BenchConfig();

                // config drives the initial state; the menu can still change it live
                SpeedMul   = Mathf.Clamp(Cfg.speedMultiplier, 1f, 3f);
                SafeSpeed  = Cfg.safeSpeed;
                SafeSpeedMax = Mathf.Clamp(Cfg.safeSpeedMax, 1f, 3f);
                InstantSpeed = Cfg.instantSpeed;
                ApplyBounce  = Cfg.applyBounce;
                Bounciness   = Mathf.Clamp(Cfg.bounciness, 0f, 1f);
                Friction     = Mathf.Clamp(Cfg.friction, 0f, 1f);
                ArmScale   = Mathf.Clamp(Cfg.armScale, 1f, 2.2f);
                EspOn      = Cfg.espEnabled;

                _typeCache.Clear();
                _playerType = null; _monsterType = null; _player = null; _hands.Clear();
                _status = string.IsNullOrEmpty(Cfg.playerClass) || Cfg.playerClass.StartsWith("FILL")
                    ? "config needs filling"
                    : "config loaded";
            }
            catch (Exception e)
            {
                _status = "config error: " + e.Message;
                LoggerInstance.Warning(_status);
            }
        }

        // ---- type resolution ----
        private static Type Resolve(string name)
        {
            if (string.IsNullOrEmpty(name) || name.StartsWith("FILL")) return null;
            if (_typeCache.TryGetValue(name, out var cached)) return cached;

            var asms = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < asms.Length; i++)
            {
                Type[] types;
                try { types = asms[i].GetTypes(); }
                catch { continue; }
                for (int j = 0; j < types.Length; j++)
                {
                    if (types[j].Name == name)
                    {
                        _typeCache[name] = types[j];
                        return types[j];
                    }
                }
            }
            _typeCache[name] = null;
            return null;
        }

        private static Component FindInstance(Type t)
        {
            if (t == null) return null;
            try
            {
                var found = UnityEngine.Object.FindObjectsOfType(t);
                return found != null && found.Length > 0 ? found[0] as Component : null;
            }
            catch { return null; }
        }

        public override void OnUpdate()
        {
            bool btn = ReadMenuButton();
            if (btn && !_prevBtn) MenuOpen = !MenuOpen;
            _prevBtn = btn;

            if (SpeedOn) ApplySpeed();
            if (LongArmsOn) ApplyArms();
            if (ApplyBounce) ApplyPhysics();
            if (Time.time - _rescan > 0.5f) { _rescan = Time.time; ScanTargets(); }
        }

        // Generic XR read so this works on any game, not just one studio's input wrapper.
        private static bool ReadMenuButton()
        {
            try
            {
                var dev = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.RightHand);
                if (dev.isValid &&
                    dev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out bool pressed))
                    return pressed;
            }
            catch { }

            try { return Input.GetKey(KeyCode.JoystickButton1); } catch { }
            return false;
        }

        private void ApplySpeed()
        {
            if (_playerType == null) { _playerType = Resolve(Cfg.playerClass); if (_playerType == null) return; }
            if (_player == null) { _player = FindInstance(_playerType); if (_player == null) return; }

            float ceiling = SafeSpeed ? SafeSpeedMax : 3f;
            float target = Mathf.Clamp(SpeedMul, 1f, ceiling);

            if (InstantSpeed)
            {
                // no ramp: the value is written on the frame the toggle flips
                _appliedMul = target;
            }
            else
            {
                // ease toward target so a slider move never snaps the value in one frame
                _appliedMul = Mathf.Lerp(_appliedMul, target, 0.08f);
                if (Mathf.Abs(_appliedMul - target) < 0.002f) _appliedMul = target;
            }

            float written = Cfg.speedBase * _appliedMul;

            for (int i = 0; i < Cfg.speedFields.Length; i++)
            {
                var f = _playerType.GetField(Cfg.speedFields[i],
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (f == null || f.FieldType != typeof(float)) continue;
                try
                {
                    if (!_origFloat.ContainsKey(f)) _origFloat[f] = (float)f.GetValue(_player);
                    f.SetValue(_player, written);
                }
                catch { }
            }
        }

        private void ApplyArms()
        {
            if (_player == null) return;
            var head = Camera.main != null ? Camera.main.transform : _player.transform;

            if (_hands.Count == 0) ResolveHands();
            for (int i = 0; i < _hands.Count; i++)
            {
                var h = _hands[i];
                if (h == null) continue;
                h.position = head.position + (h.position - head.position) * ArmScale;
            }
        }

        private void ResolveHands()
        {
            _hands.Clear();
            if (_player == null) return;
            Collect(_player.transform, Cfg.leftHandTransforms);
            Collect(_player.transform, Cfg.rightHandTransforms);
            if (Camera.main != null)
            {
                Collect(Camera.main.transform, Cfg.leftHandTransforms);
                Collect(Camera.main.transform, Cfg.rightHandTransforms);
            }
        }

        private void Collect(Transform root, string[] names)
        {
            for (int i = 0; i < names.Length; i++)
            {
                if (string.IsNullOrEmpty(names[i]) || names[i].StartsWith("FILL")) continue;
                var t = root.Find(names[i]);
                if (t != null && !_hands.Contains(t)) _hands.Add(t);
            }
        }

        // Wall grip lives on the player's collider material. Bounciness low + friction high
        // is what feels sticky; the fix is the opposite, applied to every collider on the rig.
        private static readonly List<Collider> _colliders = new List<Collider>(16);
        private static readonly Dictionary<Collider, PhysicMaterial> _origMat = new Dictionary<Collider, PhysicMaterial>();

        private void ApplyPhysics()
        {
            if (_player == null) return;
            if (_colliders.Count == 0) CollectColliders();

            for (int i = 0; i < _colliders.Count; i++)
            {
                var c = _colliders[i];
                if (c == null) continue;
                try
                {
                    if (!_origMat.ContainsKey(c)) _origMat[c] = c.sharedMaterial;

                    var m = c.sharedMaterial;
                    if (m == null)
                    {
                        m = new PhysicMaterial("bench");
                        c.sharedMaterial = m;
                    }

                    m.bounciness = Bounciness;
                    m.friction = Friction;
                    // Maximum/Minimum make the combine rule pick our value over the wall's
                    m.bounceCombine = PhysicMaterialCombine.Maximum;
                    m.frictionCombine = PhysicMaterialCombine.Minimum;
                }
                catch { }
            }
        }

        private void CollectColliders()
        {
            _colliders.Clear();
            try
            {
                var found = _player.GetComponentsInChildren<Collider>(true);
                int n = Mathf.Min(found.Length, 16);
                for (int i = 0; i < n; i++) if (found[i] != null) _colliders.Add(found[i]);
            }
            catch { }
        }

        private void ScanTargets()
        {
            _targets.Clear();
            if (_monsterType == null) { _monsterType = Resolve(Cfg.monsterClass); if (_monsterType == null) return; }
            try
            {
                var found = UnityEngine.Object.FindObjectsOfType(_monsterType);
                int n = Mathf.Min(found.Length, 128);
                for (int i = 0; i < n; i++)
                    if (found[i] is Component c) _targets.Add(c);
            }
            catch { }
        }

        private bool IsTagged(Component c)
        {
            if (Cfg.monsterTagFields.Length == 0) return false;
            var t = c.GetType();
            for (int i = 0; i < Cfg.monsterTagFields.Length; i++)
            {
                var f = t.GetField(Cfg.monsterTagFields[i], BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (f == null) continue;
                try { if (f.GetValue(c) is bool b && b) return true; } catch { }
            }
            return false;
        }

        private string NameOf(Component c)
        {
            if (string.IsNullOrEmpty(Cfg.monsterNameField)) return c.GetType().Name;
            var f = c.GetType().GetField(Cfg.monsterNameField, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (f == null) return c.GetType().Name;
            try { return f.GetValue(c) as string ?? c.GetType().Name; } catch { return c.GetType().Name; }
        }

        public override void OnGUI()
        {
            if (_lbl == null)
            {
                _lbl = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold };
                _lbl.normal.textColor = Color.white;
                _hdr = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold };
                _hdr.normal.textColor = Color.cyan;
            }

            var cam = Camera.main;
            if (EspOn && cam != null)
            {
                for (int i = 0; i < _targets.Count; i++)
                {
                    var c = _targets[i];
                    if (c == null) continue;
                    if (MonsterOnly && !IsTagged(c)) continue;

                    var wp = c.transform.position;
                    var sp = cam.WorldToScreenPoint(wp);
                    if (sp.z <= 0f) continue;

                    float d = Vector3.Distance(cam.transform.position, wp);
                    string txt = NameOf(c) + " [" + d.ToString("F0") + "m]";
                    _lbl.normal.textColor = IsTagged(c) ? Color.red : Color.white;
                    GUI.Label(new Rect(sp.x - 60f, Screen.height - sp.y - 20f, 240f, 24f), txt, _lbl);
                }
            }

            if (!MenuOpen) return;
            _menu = GUI.Window(0x42, _menu, DrawMenu, "BENCH");
        }

        private void DrawMenu(int id)
        {
            GUILayout.BeginVertical();
            GUILayout.Label(_status, GUI.skin.label);

            GUILayout.Label("movement", _hdr);
            SpeedOn = GUILayout.Toggle(SpeedOn, "speed");
            SafeSpeed = GUILayout.Toggle(SafeSpeed, "safe (cap 1.35x, eased)");
            float ceiling = SafeSpeed ? SafeSpeedMax : 3f;
            SpeedMul = GUILayout.HorizontalSlider(SpeedMul, 1f, ceiling);
            if (SpeedMul > ceiling) SpeedMul = ceiling;
            GUILayout.Label("  set x" + SpeedMul.ToString("F2") + "   live x" + _appliedMul.ToString("F2"));
            InstantSpeed = GUILayout.Toggle(InstantSpeed, "instant (no ramp)");

            GUILayout.Space(6);
            GUILayout.Label("physics", _hdr);
            ApplyBounce = GUILayout.Toggle(ApplyBounce, "bouncy walls");
            Bounciness = GUILayout.HorizontalSlider(Bounciness, 0f, 1f);
            GUILayout.Label("  bounce " + Bounciness.ToString("F2"));
            Friction = GUILayout.HorizontalSlider(Friction, 0f, 1f);
            GUILayout.Label("  friction " + Friction.ToString("F2"));

            GUILayout.Space(6);
            GUILayout.Label("arms", _hdr);
            LongArmsOn = GUILayout.Toggle(LongArmsOn, "long arms");
            ArmScale = GUILayout.HorizontalSlider(ArmScale, 1f, 2.2f);
            GUILayout.Label("  x" + ArmScale.ToString("F2"));

            GUILayout.Space(6);
            GUILayout.Label("esp", _hdr);
            EspOn = GUILayout.Toggle(EspOn, "esp on");
            MonsterOnly = GUILayout.Toggle(MonsterOnly, "tagged only");
            GUILayout.Label("  targets: " + _targets.Count);

            GUILayout.Space(6);
            if (GUILayout.Button("reload config")) { LoadConfig(); _rescan = 0f; }
            if (GUILayout.Button("save config")) { SaveConfig(); }
            GUILayout.EndVertical();
            GUI.DragWindow();
        }
    }
}
