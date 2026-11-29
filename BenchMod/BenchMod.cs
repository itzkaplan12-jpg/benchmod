// BenchMod.cs - Gorilla Tag (Quest, il2cpp) plugin for LemonLoader / MelonLoader
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using MelonLoader;
using UnityEngine;
using GorillaLocomotion;
using GorillaTag;

[assembly: MelonInfo(typeof(BenchMod.BenchMod), "BenchMod", "1.0.0", "olliE")]
[assembly: MelonGame(null, null)]

namespace BenchMod
{
    public class BenchMod : MelonMod
    {
        // ---- toggles ----
        public static bool SpeedOn;
        public static float SpeedMul = 2.0f;      // clamped 1.0 - 3.0
        public static bool LongArmsOn;
        public static float ArmScale = 1.45f;     // clamped 1.0 - 2.2
        public static bool EspOn = true;
        public static bool MonsterOnly;
        public static bool MenuOpen = true;

        private static MelonPreferences_Category _cfg;
        private static MelonPreferences_Entry<float> _pSpeed, _pArm;
        private static MelonPreferences_Entry<bool> _pEsp;

        private static readonly List<VRRig> _rigs = new List<VRRig>(32);
        private float _rigScan;
        private GUIStyle _lbl, _hdr;
        private Rect _menu = new Rect(24, 24, 300, 340);
        private bool _prevBtn;

        private static FieldInfo _fMaxSpeed, _fJumpMul, _fVelLimit;
        private static PropertyInfo _pInstance;
        private static bool _speedResolved;

        public override void OnInitializeMelon()
        {
            _cfg = MelonPreferences.CreateCategory("BenchMod");
            _pSpeed = _cfg.CreateEntry("SpeedMul", 2.0f);
            _pArm   = _cfg.CreateEntry("ArmScale", 1.45f);
            _pEsp   = _cfg.CreateEntry("EspOn", true);
            SpeedMul = Mathf.Clamp(_pSpeed.Value, 1f, 3f);
            ArmScale = Mathf.Clamp(_pArm.Value, 1f, 2.2f);
            EspOn    = _pEsp.Value;

            new HarmonyLib.Harmony("bench.gorillatag").PatchAll(typeof(BenchMod).Assembly);
            ResolvePlayerFields();
            LoggerInstance.Msg("bench mod up");
        }

        public override void OnDeinitializeMelon()
        {
            _pSpeed.Value = SpeedMul;
            _pArm.Value   = ArmScale;
            _pEsp.Value   = EspOn;
            MelonPreferences.Save();
        }

        private static void ResolvePlayerFields()
        {
            if (_speedResolved) return;
            var t = typeof(Player);
            const BindingFlags Pub = BindingFlags.Public | BindingFlags.Static;
            _pInstance = t.GetProperty("Instance", Pub) ?? t.GetProperty("instance", Pub);
            const BindingFlags AnyInst = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            _fMaxSpeed = t.GetField("maxSpeed", AnyInst);
            _fJumpMul  = t.GetField("jumpMultiplier", AnyInst);
            _fVelLimit = t.GetField("velocityLimit", AnyInst);
            _speedResolved = _pInstance != null;
            if (!_speedResolved) MelonLogger.Warning("Player.Instance not found - speed disabled");
        }

        private static object PlayerInst()
        {
            return _pInstance?.GetValue(null);
        }

        public override void OnUpdate()
        {
            bool btn = false;
            try { btn = ControllerInputPoller.instance.rightControllerPrimaryButton; } catch { }
            if (btn && !_prevBtn) MenuOpen = !MenuOpen;
            _prevBtn = btn;

            if (SpeedOn) ApplySpeed();
            if (Time.time - _rigScan > 0.5f) { _rigScan = Time.time; ScanRigs(); }
        }

        private void ApplySpeed()
        {
            ResolvePlayerFields();
            var p = PlayerInst();
            if (p == null) return;
            try
            {
                const float baseSpeed = 6.5f;
                if (_fMaxSpeed != null) _fMaxSpeed.SetValue(p, baseSpeed * SpeedMul);
                if (_fVelLimit != null) _fVelLimit.SetValue(p, baseSpeed * SpeedMul * 1.15f);
                // jump capped low so terrain steps stay stable
                if (_fJumpMul != null)  _fJumpMul.SetValue(p, Mathf.Min(SpeedMul, 1.6f));
            }
            catch (Exception e)
            {
                MelonLogger.Warning("speed: " + e.Message);
                SpeedOn = false;
            }
        }

        internal static void PushArms(VRRig rig)
        {
            if (rig == null) return;
            var head = rig.head;
            if (head == null) return;
            var lh = rig.leftHand;
            var rh = rig.rightHand;
            if (lh != null) lh.position = head.position + (lh.position - head.position) * ArmScale;
            if (rh != null) rh.position = head.position + (rh.position - head.position) * ArmScale;
        }

        [HarmonyPatch(typeof(VRRig), "PostTick")]
        private static class Patch_PostTick
        {
            private static void Postfix(VRRig __instance)
            {
                if (!LongArmsOn || __instance == null) return;
                PushArms(__instance);
            }
        }

        private static void ScanRigs()
        {
            _rigs.Clear();
            try
            {
                var cache = VRRigCache.Instance;
                if (cache != null)
                {
                    const BindingFlags AnyInst = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                    var f = cache.GetType().GetField("rigs", AnyInst) ?? cache.GetType().GetField("_rigs", AnyInst);
                    if (f?.GetValue(cache) is IList<VRRig> list)
                    {
                        for (int i = 0; i < list.Count; i++) if (list[i] != null) _rigs.Add(list[i]);
                        return;
                    }
                }
            }
            catch { }

            // bounded scene fallback, capped so a corrupted cache cannot hang the frame
            var all = UnityEngine.Object.FindObjectsOfType<VRRig>();
            int n = Mathf.Min(all.Length, 64);
            for (int i = 0; i < n; i++) if (all[i] != null) _rigs.Add(all[i]);
        }

        private static bool IsMonster(VRRig rig)
        {
            try
            {
                var mgr = GorillaTagManager.instance;
                if (mgr == null) return false;
                var m = mgr.GetType().GetMethod("IsInfected", BindingFlags.Public | BindingFlags.Instance);
                if (m != null && m.Invoke(mgr, new object[] { rig }) is bool b) return b;
                var f = mgr.GetType().GetField("currentInfected", BindingFlags.Public | BindingFlags.Instance);
                if (f?.GetValue(mgr) is IList inf && inf.Contains(rig)) return true;
            }
            catch { }
            return false;
        }

        public override void OnGUI()
        {
            if (_lbl == null)
            {
                _lbl = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold };
                _lbl.normal.textColor = Color.white;
                _hdr = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
                _hdr.normal.textColor = Color.cyan;
            }

            var cam = Camera.main;
            if (EspOn && cam != null)
            {
                var self = PlayerInst() as Player;
                var ownRig = self != null ? self.offlineVRRig : null;

                for (int i = 0; i < _rigs.Count; i++)
                {
                    var rig = _rigs[i];
                    if (rig == null || rig.head == null) continue;
                    if (ownRig != null && rig == ownRig) continue;

                    bool monster = IsMonster(rig);
                    if (MonsterOnly && !monster) continue;

                    var wp = rig.head.position;
                    var sp = cam.WorldToScreenPoint(wp);
                    if (sp.z <= 0f) continue;

                    float d = Vector3.Distance(cam.transform.position, wp);
                    string name = "gorilla";
                    try { if (!string.IsNullOrEmpty(rig.playerName)) name = rig.playerName; } catch { }
                    string txt = name + " [" + d.ToString("F0") + "m]" + (monster ? "  <MONSTER>" : "");

                    _lbl.normal.textColor = monster ? Color.red : Color.white;
                    GUI.Label(new Rect(sp.x - 60f, Screen.height - sp.y - 20f, 240f, 24f), txt, _lbl);
                }
            }

            if (!MenuOpen) return;
            _menu = GUI.Window(0x42, _menu, DrawMenu, "BENCH");
        }

        private void DrawMenu(int id)
        {
            GUILayout.BeginVertical();
            GUILayout.Label("movement", _hdr);
            SpeedOn = GUILayout.Toggle(SpeedOn, "speed");
            SpeedMul = GUILayout.HorizontalSlider(SpeedMul, 1f, 3f);
            GUILayout.Label("  x" + SpeedMul.ToString("F2"));
            LongArmsOn = GUILayout.Toggle(LongArmsOn, "long arms");
            ArmScale = GUILayout.HorizontalSlider(ArmScale, 1f, 2.2f);
            GUILayout.Label("  x" + ArmScale.ToString("F2"));
            GUILayout.Space(8);
            GUILayout.Label("esp", _hdr);
            EspOn = GUILayout.Toggle(EspOn, "esp on");
            MonsterOnly = GUILayout.Toggle(MonsterOnly, "monster only");
            GUILayout.EndVertical();
            GUI.DragWindow();
        }
    }
}
