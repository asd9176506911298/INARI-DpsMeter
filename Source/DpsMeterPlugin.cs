using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace InariDpsMeter
{
    public enum HudCorner
    {
        TopLeft,
        TopRight,
        BottomLeft,
        BottomRight,
        MiddleLeft,
        MiddleRight,
    }

    [BepInPlugin(PluginInfo.PLUGIN_GUID, PluginInfo.PLUGIN_NAME, PluginInfo.PLUGIN_VERSION)]
    public class DpsMeterPlugin : BaseUnityPlugin
    {
        public static DpsMeterPlugin Instance { get; private set; }

        private ConfigEntry<DpsResetMode> _resetMode;
        private ConfigEntry<bool> _updateOnHitsOnly;
        private ConfigEntry<bool> _countOverkill;
        private ConfigEntry<bool> _countUnsourced;
        private ConfigEntry<float> _idleReset;
        private ConfigEntry<bool> _resetOnScene;
        private ConfigEntry<bool> _showHud;
        private ConfigEntry<HudCorner> _hudCorner;
        private ConfigEntry<int> _hudFontSize;
        private ConfigEntry<bool> _showNumbers;
        private ConfigEntry<float> _numberHeight;
        private ConfigEntry<bool> _logHits;
        private ConfigEntry<KeyboardShortcut> _keyReset;
        private ConfigEntry<KeyboardShortcut> _keyPause;
        private ConfigEntry<KeyboardShortcut> _keyToggleHud;

        internal bool CountUnsourced { get { return _countUnsourced.Value; } }

        private readonly DpsTracker _tracker = new DpsTracker();
        private Harmony _harmony;

        private struct Popup
        {
            public Vector3 World;
            public string Text;
            public float Born;
        }
        private const float PopupLife = 1.6f;
        private readonly List<Popup> _popups = new List<Popup>();

        // IMGUI resources
        private GUIStyle _hudStyle;
        private GUIStyle _popupStyle;
        private int _hudStyleSize;

        private void Awake()
        {
            Instance = this;
            Log.Init(Logger);

            _resetMode = Config.Bind("General", "Reset Mode", DpsResetMode.LockToFirstEnemy,
                "ManualResets = only the reset key clears the stats\n" +
                "ResetOnEnemyChange = hitting a different enemy clears the stats\n" +
                "LockToFirstEnemy = only the first enemy you hit is tracked; when it dies, the next hit starts a new session");
            _updateOnHitsOnly = Config.Bind("General", "Only update DPS on hits", true,
                "true: DPS = damage / (last hit - first hit). false: damage / time since the first hit (keeps dropping while idle)");
            _countOverkill = Config.Bind("General", "Count overkill", false,
                "false: only damage that really reduced the HP bar is counted. true: count the raw damage amount (includes overkill)");
            _countUnsourced = Config.Bind("General", "Count unsourced damage", true,
                "Also count player-type damage whose DamageSender.Source is null (e.g. some projectiles/shurikens)");
            _idleReset = Config.Bind("General", "Auto reset after idle (s)", 0f,
                "Clear the stats after this many seconds without a hit. 0 = off");
            _resetOnScene = Config.Bind("General", "Reset on scene load", true,
                "Clear the stats when a new scene is loaded");

            _showHud = Config.Bind("HUD", "Show HUD", true, "Show the DPS panel");
            _hudCorner = Config.Bind("HUD", "Corner", HudCorner.MiddleRight, "Which screen corner the panel sticks to");
            _hudFontSize = Config.Bind("HUD", "Font size", 18, "Font size at 1080p (scaled with resolution)");
            _showNumbers = Config.Bind("HUD", "Show damage numbers", true, "Floating numbers above the enemy on each hit");
            _numberHeight = Config.Bind("HUD", "Damage number height", 1.5f, "World-space offset above the enemy pivot");

            _keyReset = Config.Bind("Shortcuts", "Reset", new KeyboardShortcut(KeyCode.Home), "Reset the DPS statistics");
            _keyPause = Config.Bind("Shortcuts", "Pause", new KeyboardShortcut(KeyCode.End), "Pause / resume tracking");
            _keyToggleHud = Config.Bind("Shortcuts", "Toggle HUD", new KeyboardShortcut(KeyCode.PageDown), "Show / hide the panel");

            _logHits = Config.Bind("Debug", "Log every hit", false, "Write each recorded hit to the BepInEx log");

            _harmony = new Harmony(PluginInfo.PLUGIN_GUID);
            _harmony.PatchAll(typeof(DpsMeterPlugin).Assembly);
            SceneManager.sceneLoaded += OnSceneLoaded;

            Logger.LogInfo(PluginInfo.PLUGIN_NAME + " " + PluginInfo.PLUGIN_VERSION + " loaded");
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (_harmony != null) _harmony.UnpatchSelf();
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (_resetOnScene.Value && mode == LoadSceneMode.Single)
            {
                _tracker.Reset();
                _popups.Clear();
            }
        }

        private void Update()
        {
            try
            {
                if (_keyReset.Value.IsDown()) { _tracker.Reset(); _popups.Clear(); Logger.LogInfo("DPS reset"); }
                if (_keyPause.Value.IsDown())
                {
                    _tracker.TogglePause();
                    Logger.LogInfo("DPS tracking " + (_tracker.Running ? "resumed" : "paused"));
                }
                if (_keyToggleHud.Value.IsDown()) _showHud.Value = !_showHud.Value;
            }
            catch (InvalidOperationException)
            {
                // legacy Input is not available -> hotkeys disabled, meter still works
            }

            _tracker.Update(Time.deltaTime, _idleReset.Value);
        }

        /// <summary>Called by the Harmony postfix for every damage the player dealt to an enemy/boss.</summary>
        internal void OnPlayerHit(InGameEntity target, AttackType type, float effective, float raw, bool fromPlayer)
        {
            string label = fromPlayer ? type.ToString() : type + " (no source)";
            float shown = _countOverkill.Value ? raw : effective;
            if (!_tracker.OnHit(target, label, effective, raw, _countOverkill.Value, _resetMode.Value)) return;

            if (_logHits.Value)
                Logger.LogInfo(string.Format("[Hit] {0} -> {1}: {2:0.##} (raw {3:0.##}) HP {4:0}/{5:0}",
                    label, target.name, effective, raw, target.Health, target.GetMaxHealth()));

            if (_showNumbers.Value)
            {
                if (_popups.Count > 64) _popups.RemoveAt(0);
                _popups.Add(new Popup
                {
                    World = target.transform.position + Vector3.up * _numberHeight.Value,
                    Text = shown.ToString("0.##"),
                    Born = Time.unscaledTime,
                });
            }
        }

        // ------------------------------------------------------------------ HUD

        private void EnsureStyles()
        {
            int size = Mathf.Max(8, _hudFontSize.Value);
            if (_hudStyle == null || _hudStyleSize != size)
            {
                _hudStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = size,
                    richText = true,
                    wordWrap = false,
                    alignment = TextAnchor.UpperLeft,
                };
                _hudStyleSize = size;
            }
            if (_popupStyle == null)
            {
                _popupStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 24,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    richText = false,
                };
            }
        }

        private static void DrawOutlined(Rect r, string text, GUIStyle style, Color color)
        {
            var old = GUI.color;
            GUI.color = new Color(0, 0, 0, color.a * 0.85f);
            var plain = StripTags(text);
            var shadowStyle = new GUIStyle(style) { richText = false };
            GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), plain, shadowStyle);
            GUI.color = color;
            GUI.Label(r, text, style);
            GUI.color = old;
        }

        private static string StripTags(string s)
        {
            var sb = new StringBuilder(s.Length);
            bool inTag = false;
            foreach (char c in s)
            {
                if (c == '<') inTag = true;
                else if (c == '>') inTag = false;
                else if (!inTag) sb.Append(c);
            }
            return sb.ToString();
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            try
            {
                EnsureStyles();
                float s = Screen.height / 1080f;
                var oldMatrix = GUI.matrix;
                GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
                float vw = Screen.width / s, vh = Screen.height / s;

                if (_showNumbers.Value) DrawPopups(s);
                if (_showHud.Value) DrawPanel(vw, vh);

                GUI.matrix = oldMatrix;
            }
            catch (Exception e)
            {
                Log.Error(e);
            }
        }

        private void DrawPopups(float s)
        {
            var cam = Camera.main;
            if (cam == null) { _popups.Clear(); return; }
            float now = Time.unscaledTime;
            for (int i = _popups.Count - 1; i >= 0; i--)
            {
                var p = _popups[i];
                float t = (now - p.Born) / PopupLife;
                if (t >= 1f) { _popups.RemoveAt(i); continue; }

                var sp = cam.WorldToScreenPoint(p.World);
                if (sp.z < 0f) continue;
                // screen px -> virtual GUI units (GUI y axis points down)
                float x = sp.x / s;
                float y = (Screen.height - sp.y) / s - t * 60f;
                var color = new Color(1f, 1f, 1f, 1f - t * t);
                float scale = t < 0.2f ? Mathf.Lerp(0.8f, 1.2f, t / 0.2f) : Mathf.Lerp(1.2f, 1f, (t - 0.2f) / 0.8f);

                var old = GUI.matrix;
                GUIUtility.ScaleAroundPivot(new Vector2(scale, scale), new Vector2(x, y));
                DrawOutlined(new Rect(x - 100f, y - 20f, 200f, 40f), p.Text, _popupStyle, color);
                GUI.matrix = old;
            }
        }

        private static float Percent(float part, float total) { return total > 0f ? part / total * 100f : 0f; }

        private string BuildPanelText()
        {
            var hits = _tracker.Hits;
            if (hits.Count == 0)
                return _tracker.Running ? "<color=#9aa3b2>DPS: waiting for a hit...</color>"
                                         : "<color=#ffb347>DPS: paused</color>";

            float total = 0f;
            for (int i = 0; i < hits.Count; i++) total += hits[i].Effective;

            var groups = hits.GroupBy(h => h.Type)
                .Select(g => new { Type = g.Key, Sum = g.Sum(h => h.Effective), Count = g.Count() })
                .OrderByDescending(g => g.Sum)
                .ToList();

            // largest-remainder rounding so the percentages add up to 100
            var floor = groups.Select(g => (int)Percent(g.Sum, total)).ToArray();
            int missing = 100 - floor.Sum();
            var order = Enumerable.Range(0, groups.Count)
                .OrderByDescending(i => Percent(groups[i].Sum, total) - floor[i])
                .Take(Mathf.Max(0, missing));
            foreach (int i in order) floor[i]++;

            var sb = new StringBuilder();
            var target = _tracker.LastTarget;
            if (target != null)
            {
                string name = target.name.Replace("(Clone)", "").Trim();
                sb.AppendFormat("<color=#ff6b7a>{0}</color>  {1:0}/{2:0}\n", name, target.Health, target.GetMaxHealth());
            }
            sb.AppendFormat("<b>Total: {0:0.##}</b>\n", total);
            for (int i = 0; i < groups.Count; i++)
                sb.AppendFormat("{0}: {1:0.##}  {2}%  <color=#9aa3b2>x{3}</color>\n", groups[i].Type, groups[i].Sum, floor[i], groups[i].Count);

            float duration = _updateOnHitsOnly.Value ? hits[hits.Count - 1].Time - hits[0].Time : _tracker.ActiveTime;
            if (duration > 0.001f)
                sb.AppendFormat("<color=#5ad4a8><b>DPS: {0:0.0}</b></color>", total / duration);
            else
                sb.Append("<color=#5ad4a8><b>DPS: -</b></color>");
            sb.AppendFormat("   <color=#9aa3b2>hits {0}  max {1:0.##}  {2:0.0}s</color>", hits.Count, _tracker.MaxHit, duration);
            if (!_tracker.Running) sb.Append("\n<color=#ffb347>paused</color>");
            return sb.ToString();
        }

        private void DrawPanel(float vw, float vh)
        {
            string text = BuildPanelText();
            var content = new GUIContent(text);
            Vector2 size = _hudStyle.CalcSize(content);
            const float margin = 16f;
            float x, y;
            switch (_hudCorner.Value)
            {
                case HudCorner.TopLeft: x = margin; y = margin; break;
                case HudCorner.TopRight: x = vw - size.x - margin; y = margin; break;
                case HudCorner.MiddleLeft: x = margin; y = (vh - size.y) * 0.5f; break;
                case HudCorner.MiddleRight: x = vw - size.x - margin; y = (vh - size.y) * 0.5f; break;
                case HudCorner.BottomLeft: x = margin; y = vh - size.y - margin; break;
                default: x = vw - size.x - margin; y = vh - size.y - margin; break;
            }
            DrawOutlined(new Rect(x, y, size.x + 4f, size.y + 4f), text, _hudStyle, Color.white);
        }
    }
}
