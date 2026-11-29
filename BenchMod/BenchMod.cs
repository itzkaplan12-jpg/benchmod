// BenchMod.cs - Quest mod for Unity IL2CPP games.
// Compiles against public NuGet references only. No game assemblies at build time.
// Finds the player, the hands and the monster candidates at runtime.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using MelonLoader;
using UnityEngine;

[assembly: MelonInfo(typeof(BenchMod.BenchMod), "BenchMod", "3.0.0", "olliE")]
[assembly: MelonGame(null, null)]

namespace BenchMod
{
    [Serializable]
    public class BenchConfig
    {
        public string playerClass = "";
        public string[] speedFields = new string[0];
        public float speedBase = 6.5f;

        public float speedMultiplier = 1.25f;
        public bool safeSpeed = true;
        public float safeSpeedMax = 1.35f;
        public bool instantSpeed = false;
        public float armScale = 1.45f;
        public bool espEnabled = true;
        public bool monsterOnly = false;

        public bool applyBounce = false;
        public float bounciness = 0.3f;
        public float friction = 0f;

        public string monsterClass = "";
        public string monsterNameField = "";
        public string[] monsterTagFields = new string[0];

        public bool autoBind = true;      // discover the player class on first scan
    }

    // Candidate a type that might be the thing we want to touch.
    public class Candidate
    {
        public Type Type;
        public int Instances;
        public string Why;
        public override string ToString() => Type.Name + "  (" + Instances + ")";
    }

    public static class Discovery
    {
        private static readonly Regex SpeedField = new Regex(
            "(max)?(move|walk|run|sprint|swim|fly)?speed|velocity|movespeed|speedmult|movementspeed",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex PlayerType = new Regex(
            "player|rig|avatar|localplayer|body|character|controller|gorilla|gilla|monkey|ape",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex MonsterType = new Regex(
            "monster|enemy|creature|mob|hunter|stalker|beast|npc|ai|bot|chaser|killer|ghost",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex HandName = new Regex(
            "hand|palm|wrist|controller|finger|arm",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly List<Type> _allTypes = new List<Type>(4096);
        private static bool _loaded;

        public static IReadOnlyList<Type> AllTypes
        {
            get { if (!_loaded) Load(); return _allTypes; }
        }

        private static void Load()
        {
            _loaded = true;
            _allTypes.Clear();
            var asms = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < asms.Length; i++)
            {
                string an;
                try { an = asms[i].GetName().Name; } catch { continue; }
                // skip framework + our own assembly; game types are what matter
                if (an.StartsWith("System") || an.StartsWith("mscorlib") ||
                    an.StartsWith("netstandard") || an.StartsWith("Microsoft") ||
                    an.StartsWith("MelonLoader") || an.StartsWith("Il2Cpp") ||
                    an.StartsWith("BenchMod") || an.StartsWith("0Harmony")) continue;

                Type[] types;
                try { types = asms[i].GetTypes(); } catch { continue; }
                for (int j = 0; j < types.Length; j++)
                    if (types[j] != null && types[j].IsClass && !types[j].IsAbstract)
                        _allTypes.Add(types[j]);
            }
        }

        public static void Reset() { _loaded = false; _allTypes.Clear(); }

        // Float fields that look like a movement speed.
        public static List<FieldInfo> SpeedFieldsOf(Type t)
        {
            var hits = new List<FieldInfo>(4);
            if (t == null) return hits;
            FieldInfo[] fs;
            try { fs = t.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); }
            catch { return hits; }

            for (int i = 0; i < fs.Length; i++)
            {
                if (fs[i].FieldType != typeof(float)) continue;
                if (!SpeedField.IsMatch(fs[i].Name)) continue;
                hits.Add(fs[i]);
                if (hits.Count >= 6) break;
            }
            return hits;
        }

        public static int InstanceCount(Type t)
        {
            try
            {
                if (!typeof(Component).IsAssignableFrom(t)) return 0;
                var found = UnityEngine.Object.FindObjectsOfType(t);
                return found == null ? 0 : found.Length;
            }
            catch { return 0; }
        }

        // Player candidates: live components that own at least one speed-ish float.
        public static List<Candidate> PlayerCandidates(int max)
        {
            var list = new List<Candidate>(32);
            var types = AllTypes;
            for (int i = 0; i < types.Count && list.Count < 200; i++)
            {
                var t = types[i];
                if (!typeof(Component).IsAssignableFrom(t)) continue;
                var fields = SpeedFieldsOf(t);
                if (fields.Count == 0) continue;

                int n = InstanceCount(t);
                if (n == 0) continue;

                int score = fields.Count;
                if (PlayerType.IsMatch(t.Name)) score += 10;
                list.Add(new Candidate { Type = t, Instances = n, Why = "speed:" + fields[0].Name });
                _ = score;
            }
            list.Sort((a, b) => b.Instances.CompareTo(a.Instances));
            if (list.Count > max) list.RemoveRange(max, list.Count - max);
            return list;
        }

        // Monster candidates: live components whose type name looks hostile.
        public static List<Candidate> MonsterCandidates(int max)
        {
            var list = new List<Candidate>(32);
            var types = AllTypes;
            for (int i = 0; i < types.Count && list.Count < 400; i++)
            {
                var t = types[i];
                if (!typeof(Component).IsAssignableFrom(t)) continue;
                if (!MonsterType.IsMatch(t.Name)) continue;

                int n = InstanceCount(t);
                if (n == 0) continue;
                list.Add(new Candidate { Type = t, Instances = n, Why = "name match" });
            }
            list.Sort((a, b) => b.Instances.CompareTo(a.Instances));
            if (list.Count > max) list.RemoveRange(max, list.Count - max);
            return list;
        }

        // Hands: transforms under the camera or the player whose name looks like a hand.
        public static void CollectHands(Transform root, List<Transform> into, int depth)
        {
            if (root == null || depth > 6 || into.Count >= 8) return;
            for (int i = 0; i < root.childCount; i++)
            {
                var c = root.GetChild(i);
                if (c == null) continue;
                if (HandName.IsMatch(c.name) && !into.Contains(c)) into.Add(c);
                if (into.Count >= 8) return;
                CollectHands(c, into, depth + 1);
            }
        }

        public static List<Transform> AutoHands()
        {
            var hands = new List<Transform>(8);
            var cam = Camera.main;
            if (cam != null) CollectHands(cam.transform, hands, 0);
            if (hands.Count == 0)
            {
                var rigs = UnityEngine.Object.FindObjectsOfType<Transform>();
                int limit = Mathf.Min(rigs.Length, 400);
                for (int i = 0; i < limit && hands.Count < 8; i++)
                {
                    var t = rigs[i];
                    if (t == null) continue;
                    if (!HandName.IsMatch(t.name)) continue;
                    // a hand is a leaf-ish node, not the root of the whole scene
                    if (t.parent == null) continue;
                    hands.Add(t);
                }
            }
            return hands;
        }
    }

    public class BenchMod : MelonMod
    {
        public static bool SpeedOn;
        public static float SpeedMul = 1.25f;
        public static bool SafeSpeed = true;
        public static float SafeSpeedMax = 1.35f;
        public static bool InstantSpeed;
        public static bool ApplyBounce;
        public static float Bounciness = 0.3f;
        public static float Friction = 0f;
        private static float _appliedMul = 1f;
        public static bool LongArmsOn;
        public static float ArmScale = 1.45f;
        public static bool EspOn = true;
        public static bool MonsterOnly;
        public static bool MenuOpen = true;

        public static BenchConfig Cfg = new BenchConfig();

        private static readonly Dictionary<FieldInfo, float> _origFloat = new Dictionary<FieldInfo, float>();
        private static readonly Dictionary<Collider, PhysicMaterial> _origMat = new Dictionary<Collider, PhysicMaterial>();
        private static readonly List<Collider> _colliders = new List<Collider>(16);
        private static readonly List<Transform> _hands = new List<Transform>(8);
        private static readonly List<Component> _targets = new List<Component>(128);

        private static Component _player;
        private static Type _playerType, _monsterType;
        private static FieldInfo[] _speedFields = new FieldInfo[0];

        private static List<Candidate> _playerList = new List<Candidate>();
        private static List<Candidate> _monsterList = new List<Candidate>();
        private static string _status = "scanning...";
        private static int _tab;

        private float _rescan;
        private Vector2 _scroll;
        private GUIStyle _lbl, _hdr, _small;
        private Rect _menu = new Rect(20, 20, 460, 620);
        private bool _prevBtn;

        private static string ConfigDir
        {
            get
            {
                try { return Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "BenchMod"); }
                catch { return Path.Combine(Application.persistentDataPath, "BenchMod"); }
            }
        }
        private static string ConfigPath => Path.Combine(ConfigDir, "bench.json");

        public override void OnInitializeMelon()
        {
            // A mod must never be the reason the game dies on launch.
            try
            {
                Directory.CreateDirectory(ConfigDir);
                LoadConfig();
                LoggerInstance.Msg("bench up");
            }
            catch (Exception e)
            {
                try { LoggerInstance.Error("bench init failed: " + e); } catch { }
            }
        }

        public override void OnDeinitializeMelon()
        {
            foreach (var kv in _origFloat)
                if (kv.Key != null) { try { kv.Key.SetValue(_player, kv.Value); } catch { } }
            _origFloat.Clear();

            foreach (var kv in _origMat)
                if (kv.Key != null) { try { kv.Key.sharedMaterial = kv.Value; } catch { } }
            _origMat.Clear();
        }

        private void LoadConfig()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    Cfg = JsonUtility.FromJson<BenchConfig>(File.ReadAllText(ConfigPath)) ?? new BenchConfig();
                }
                else
                {
                    Cfg = new BenchConfig();
                    SaveConfig();
                }

                SpeedMul = Mathf.Clamp(Cfg.speedMultiplier, 1f, 3f);
                SafeSpeed = Cfg.safeSpeed;
                SafeSpeedMax = Mathf.Clamp(Cfg.safeSpeedMax, 1f, 3f);
                InstantSpeed = Cfg.instantSpeed;
                ApplyBounce = Cfg.applyBounce;
                Bounciness = Mathf.Clamp(Cfg.bounciness, 0f, 1f);
                Friction = Mathf.Clamp(Cfg.friction, 0f, 1f);
                ArmScale = Mathf.Clamp(Cfg.armScale, 1f, 2.2f);
                EspOn = Cfg.espEnabled;
                MonsterOnly = Cfg.monsterOnly;

                _playerType = null; _player = null; _monsterType = null;
                _hands.Clear(); _colliders.Clear(); _targets.Clear();
                _status = "config loaded";
            }
            catch (Exception e)
            {
                _status = "config error: " + e.Message;
                LoggerInstance.Warning(_status);
            }
        }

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
            Cfg.monsterOnly = MonsterOnly;
            Cfg.playerClass = _playerType != null ? _playerType.Name : Cfg.playerClass;
            Cfg.monsterClass = _monsterType != null ? _monsterType.Name : Cfg.monsterClass;
            try { File.WriteAllText(ConfigPath, JsonUtility.ToJson(Cfg, true)); }
            catch (Exception e) { _status = "save failed: " + e.Message; }
        }

        private static Type Resolve(string name)
        {
            if (string.IsNullOrEmpty(name) || name.StartsWith("FILL")) return null;
            var types = Discovery.AllTypes;
            for (int i = 0; i < types.Count; i++)
                if (types[i].Name == name) return types[i];
            return null;
        }

        private static Component FindInstance(Type t)
        {
            if (t == null) return null;
            try
            {
                var found = UnityEngine.Object.FindObjectsOfType(t);
                if (found == null) return null;
                for (int i = 0; i < found.Length; i++)
                    if (found[i] != null) return found[i] as Component;
                return null;
            }
            catch { return null; }
        }

        public override void OnUpdate()
        {
            // Every frame path is guarded: one broken reflection call must not kill the game.
            try
            {
                bool btn = ReadMenuButton();
                if (btn && !_prevBtn) MenuOpen = !MenuOpen;
                _prevBtn = btn;

                if (Time.time - _rescan > 1.0f)
                {
                    _rescan = Time.time;
                    Rescan();
                }

                if (SpeedOn) ApplySpeed();
                if (LongArmsOn) ApplyArms();
                if (ApplyBounce) ApplyPhysics();
            }
            catch { }
        }

        private void Rescan()
        {
            if (_playerType == null)
            {
                _playerType = Resolve(Cfg.playerClass);
                if (_playerType == null && Cfg.autoBind)
                {
                    var c = Discovery.PlayerCandidates(1);
                    if (c.Count > 0) { _playerType = c[0].Type; _status = "auto-bound " + _playerType.Name; }
                }
                if (_playerType != null) _speedFields = Discovery.SpeedFieldsOf(_playerType).ToArray();
            }

            if (_playerType != null && _player == null) _player = FindInstance(_playerType);

            if (_monsterType == null) _monsterType = Resolve(Cfg.monsterClass);
            if (_monsterType != null && EspOn) ScanTargets();
            else if (_monsterType == null && EspOn) ScanTargets();
        }

        private static bool ReadMenuButton()
        {
            try
            {
                var dev = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.RightHand);
                if (dev.isValid && dev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out bool p) && p)
                    return true;
            }
            catch { }
            try { return Input.GetKey(KeyCode.JoystickButton1); } catch { }
            return false;
        }

        private void ApplySpeed()
        {
            if (_playerType == null || _player == null) return;
            if (_speedFields.Length == 0) _speedFields = Discovery.SpeedFieldsOf(_playerType).ToArray();
            if (_speedFields.Length == 0) return;

            float ceiling = SafeSpeed ? SafeSpeedMax : 3f;
            float target = Mathf.Clamp(SpeedMul, 1f, ceiling);

            if (InstantSpeed) _appliedMul = target;
            else
            {
                _appliedMul = Mathf.Lerp(_appliedMul, target, 0.08f);
                if (Mathf.Abs(_appliedMul - target) < 0.002f) _appliedMul = target;
            }

            float written = Cfg.speedBase * _appliedMul;

            for (int i = 0; i < _speedFields.Length; i++)
            {
                var f = _speedFields[i];
                if (f == null) continue;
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
            if (_hands.Count == 0) _hands.AddRange(Discovery.AutoHands());
            if (_hands.Count == 0) return;

            var head = Camera.main != null ? Camera.main.transform : _player.transform;
            for (int i = 0; i < _hands.Count; i++)
            {
                var h = _hands[i];
                if (h == null) continue;
                h.position = head.position + (h.position - head.position) * ArmScale;
            }
        }

        private void ApplyPhysics()
        {
            if (_player == null) return;
            if (_colliders.Count == 0)
            {
                try
                {
                    var found = _player.GetComponentsInChildren<Collider>(true);
                    int n = Mathf.Min(found.Length, 16);
                    for (int i = 0; i < n; i++) if (found[i] != null) _colliders.Add(found[i]);
                }
                catch { }
            }

            for (int i = 0; i < _colliders.Count; i++)
            {
                var c = _colliders[i];
                if (c == null) continue;
                try
                {
                    if (!_origMat.ContainsKey(c)) _origMat[c] = c.sharedMaterial;
                    var m = c.sharedMaterial;
                    if (m == null) { m = new PhysicMaterial("bench"); c.sharedMaterial = m; }
                    m.bounciness = Bounciness;
                    // Unity 2021.3 dropped PhysicMaterial.friction; the two live knobs are these.
                    m.dynamicFriction = Friction;
                    m.staticFriction = Friction;
                    m.bounceCombine = PhysicMaterialCombine.Maximum;
                    m.frictionCombine = PhysicMaterialCombine.Minimum;
                }
                catch { }
            }
        }

        private void ScanTargets()
        {
            _targets.Clear();
            if (_monsterType == null) return;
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
            if (Cfg.monsterTagFields == null || Cfg.monsterTagFields.Length == 0) return false;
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
                _lbl = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold };
                _lbl.normal.textColor = Color.white;
                _hdr = new GUIStyle(GUI.skin.label) { fontSize = 17, fontStyle = FontStyle.Bold };
                _hdr.normal.textColor = Color.cyan;
                _small = new GUIStyle(GUI.skin.label) { fontSize = 13 };
                _small.normal.textColor = new Color(0.75f, 0.75f, 0.75f);
            }

            var cam = Camera.main;
            if (EspOn && cam != null)
            {
                for (int i = 0; i < _targets.Count; i++)
                {
                    var c = _targets[i];
                    if (c == null) continue;
                    bool tagged = IsTagged(c);
                    if (MonsterOnly && !tagged) continue;

                    var sp = cam.WorldToScreenPoint(c.transform.position);
                    if (sp.z <= 0f) continue;

                    float d = Vector3.Distance(cam.transform.position, c.transform.position);
                    _lbl.normal.textColor = tagged ? Color.red : Color.white;
                    GUI.Label(new Rect(sp.x - 60f, Screen.height - sp.y - 20f, 260f, 24f),
                              NameOf(c) + " [" + d.ToString("F0") + "m]", _lbl);
                }
            }

            if (!MenuOpen) return;
            _menu = GUI.Window(0x42, _menu, DrawMenu, "BENCH");
        }

        private void DrawMenu(int id)
        {
            GUILayout.BeginVertical();
            GUILayout.Label(_status, _small);

            GUILayout.BeginHorizontal();
            if (GUILayout.Toggle(_tab == 0, "bind", GUI.skin.button, GUILayout.Height(34))) _tab = 0;
            if (GUILayout.Toggle(_tab == 1, "move", GUI.skin.button, GUILayout.Height(34))) _tab = 1;
            if (GUILayout.Toggle(_tab == 2, "phys", GUI.skin.button, GUILayout.Height(34))) _tab = 2;
            if (GUILayout.Toggle(_tab == 3, "esp", GUI.skin.button, GUILayout.Height(34))) _tab = 3;
            GUILayout.EndHorizontal();
            GUILayout.Space(6);

            _scroll = GUILayout.BeginScrollView(_scroll, GUILayout.Height(430));

            if (_tab == 0) DrawBind();
            else if (_tab == 1) DrawMove();
            else if (_tab == 2) DrawPhys();
            else DrawEsp();

            GUILayout.EndScrollView();

            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("save", GUILayout.Height(32))) SaveConfig();
            if (GUILayout.Button("reload", GUILayout.Height(32))) { LoadConfig(); _rescan = 0f; }
            GUILayout.EndHorizontal();

            GUILayout.EndVertical();
            GUI.DragWindow(new Rect(0, 0, 10000, 24));
        }

        private void DrawBind()
        {
            GUILayout.Label("player", _hdr);
            GUILayout.Label("bound: " + (_playerType == null ? "none" : _playerType.Name) +
                            "   speed fields: " + _speedFields.Length, _small);

            if (GUILayout.Button("scan classes", GUILayout.Height(30)))
            {
                Discovery.Reset();
                _playerList = Discovery.PlayerCandidates(20);
                _monsterList = Discovery.MonsterCandidates(20);
                _status = "scan: " + _playerList.Count + " player / " + _monsterList.Count + " monster";
            }

            for (int i = 0; i < _playerList.Count; i++)
            {
                var c = _playerList[i];
                if (GUILayout.Button(c.ToString() + "   " + c.Why, GUILayout.Height(28)))
                {
                    _playerType = c.Type;
                    _speedFields = Discovery.SpeedFieldsOf(c.Type).ToArray();
                    _player = null; _origFloat.Clear();
                    Cfg.playerClass = c.Type.Name;
                    _status = "player = " + c.Type.Name + " (" + _speedFields.Length + " fields)";
                }
            }

            GUILayout.Space(8);
            GUILayout.Label("monster", _hdr);
            GUILayout.Label("bound: " + (_monsterType == null ? "none" : _monsterType.Name), _small);
            for (int i = 0; i < _monsterList.Count; i++)
            {
                var c = _monsterList[i];
                if (GUILayout.Button(c.ToString(), GUILayout.Height(28)))
                {
                    _monsterType = c.Type;
                    Cfg.monsterClass = c.Type.Name;
                    _status = "monster = " + c.Type.Name;
                }
            }

            GUILayout.Space(8);
            GUILayout.Label("speed base", _hdr);
            Cfg.speedBase = Mathf.Round(GUILayout.HorizontalSlider(Cfg.speedBase, 1f, 30f) * 10f) / 10f;
            GUILayout.Label("  " + Cfg.speedBase.ToString("F1") + "  (the game's normal speed)", _small);
        }

        private void DrawMove()
        {
            GUILayout.Label("speed", _hdr);
            SpeedOn = GUILayout.Toggle(SpeedOn, " speed on");
            SafeSpeed = GUILayout.Toggle(SafeSpeed, " safe (cap " + SafeSpeedMax.ToString("F2") + "x, eased)");
            float ceiling = SafeSpeed ? SafeSpeedMax : 3f;
            SpeedMul = GUILayout.HorizontalSlider(SpeedMul, 1f, ceiling);
            if (SpeedMul > ceiling) SpeedMul = ceiling;
            GUILayout.Label("  set x" + SpeedMul.ToString("F2") + "    live x" + _appliedMul.ToString("F2"));
            InstantSpeed = GUILayout.Toggle(InstantSpeed, " instant (no ramp)");
            SafeSpeedMax = Mathf.Round(GUILayout.HorizontalSlider(SafeSpeedMax, 1f, 3f) * 100f) / 100f;
            GUILayout.Label("  safe ceiling x" + SafeSpeedMax.ToString("F2"));

            GUILayout.Space(8);
            GUILayout.Label("arms", _hdr);
            LongArmsOn = GUILayout.Toggle(LongArmsOn, " long arms");
            ArmScale = GUILayout.HorizontalSlider(ArmScale, 1f, 2.2f);
            GUILayout.Label("  x" + ArmScale.ToString("F2") + "    hands found: " + _hands.Count);
            if (GUILayout.Button("re-find hands", GUILayout.Height(28)))
            {
                _hands.Clear();
                _hands.AddRange(Discovery.AutoHands());
                _status = "hands: " + _hands.Count;
            }
        }

        private void DrawPhys()
        {
            GUILayout.Label("walls", _hdr);
            ApplyBounce = GUILayout.Toggle(ApplyBounce, " bouncy walls");
            GUILayout.Label("low bounce + high friction = sticky. this does the opposite.", _small);
            Bounciness = GUILayout.HorizontalSlider(Bounciness, 0f, 1f);
            GUILayout.Label("  bounce " + Bounciness.ToString("F2"));
            Friction = GUILayout.HorizontalSlider(Friction, 0f, 1f);
            GUILayout.Label("  friction " + Friction.ToString("F2"));
            GUILayout.Label("  colliders: " + _colliders.Count, _small);
            if (GUILayout.Button("recapture colliders", GUILayout.Height(28)))
            {
                _colliders.Clear(); _origMat.Clear();
            }
        }

        private void DrawEsp()
        {
            GUILayout.Label("esp", _hdr);
            EspOn = GUILayout.Toggle(EspOn, " esp on");
            MonsterOnly = GUILayout.Toggle(MonsterOnly, " tagged only");
            GUILayout.Label("  targets: " + _targets.Count, _small);
            GUILayout.Label("bind a monster class on the bind tab.", _small);
        }
    }
}
