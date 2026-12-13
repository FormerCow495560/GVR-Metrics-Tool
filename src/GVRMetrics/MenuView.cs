using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace GVRMetrics
{
    public sealed class MenuView
    {
        private const float MenuW = 1000f;
        private const float MenuH = 640f;
        private const float Pad = 20f;
        private const float HeaderH = 64f;
        private const float TabH = 46f;
        private const float FooterH = 54f;
        private const float ContentTop = HeaderH + TabH + 10f;
        private const float ContentH = MenuH - ContentTop - FooterH - Pad;
        private const int MetricPageSize = 20;

        private readonly Settings _settings;
        private readonly MetricsCollector _collector;
        private readonly OverlayView _overlay;
        private readonly GraphPanel _graphs;
        private readonly Action _resetSession;
        private readonly string _version;

        private readonly List<MenuButton> _buttons = new List<MenuButton>();
        private readonly List<Action> _refreshers = new List<Action>();
        private readonly MenuButton[] _tabButtons = new MenuButton[5];

        private Canvas _canvas;
        private CanvasScaler _scaler;
        private RectTransform _root;
        private RectTransform _panel;
        private RectTransform _content;
        private Text _status;
        private Text _headerHint;
        private MenuButton _footerClose;
        private LineRenderer _ray;
        private Material _rayMaterial;
        private Camera _camera;
        private bool _open;
        private bool _vrLayout;
        private int _tab;
        private int _metricPage;
        private string _statusText;
        private float _statusUntil;
        private float _ignoreClickUntil;
        private bool _cursorWasVisible;
        private CursorLockMode _cursorWasLock;

        public MenuView(Settings settings, MetricsCollector collector, OverlayView overlay, GraphPanel graphs,
            Action resetSession, string version)
        {
            _settings = settings;
            _collector = collector;
            _overlay = overlay;
            _graphs = graphs;
            _resetSession = resetSession;
            _version = version;
        }

        public bool IsOpen
        {
            get { return _open; }
        }

        public void Build(Camera camera)
        {
            if (_root != null || camera == null)
            {
                return;
            }

            _camera = camera;
            _canvas = UIFactory.CreateCanvas("GVRMetrics_Menu", null, new Vector2(MenuW, MenuH), 1f, 300);
            _root = (RectTransform)_canvas.transform;
            _root.localRotation = Quaternion.identity;

            _scaler = _canvas.gameObject.AddComponent<CanvasScaler>();
            _scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            _scaler.referenceResolution = new Vector2(1920f, 1080f);
            _scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            _scaler.matchWidthOrHeight = 0.5f;
            _scaler.referencePixelsPerUnit = 100f;
            _scaler.enabled = false;

            _panel = UIFactory.CreatePanel(_root, "Panel", new Vector2(MenuW, MenuH), Vector2.zero, Palette.Bg, true);

            AddText(_panel, "Title", "GVR METRICS", 32, Palette.Accent, TextAnchor.MiddleLeft,
                -MenuW * 0.5f + Pad, MenuH * 0.5f - 30f, 460f, 40f, true);

            AddText(_panel, "Subtitle", "GORILLA VR PERFORMANCE OVERLAY  /  V" + _version, 14, Palette.TextDim, TextAnchor.MiddleLeft,
                -MenuW * 0.5f + Pad, MenuH * 0.5f - 53f, 560f, 22f, true);

            _headerHint = AddText(_panel, "HeaderHint", "M / DOUBLE Y TO CLOSE", 13, Palette.Muted, TextAnchor.MiddleRight,
                MenuW * 0.5f - Pad, MenuH * 0.5f - 34f, 320f, 22f, true);

            Image headerLine = UIFactory.CreateImage(_panel, "HeaderLine", 0f, MenuH * 0.5f - HeaderH, MenuW - Pad * 2f, 2f, Palette.Accent);
            headerLine.rectTransform.anchoredPosition = new Vector2(0f, MenuH * 0.5f - HeaderH);

            string[] tabs = { "OVERLAY", "METRICS", "GRAPHS", "PRESETS", "INFO" };
            float tabW = 184f;
            float tabGap = 6f;
            float firstX = -MenuW * 0.5f + Pad + tabW * 0.5f;
            float tabY = MenuH * 0.5f - HeaderH - TabH * 0.5f - 4f;
            for (int i = 0; i < tabs.Length; i++)
            {
                int index = i;
                MenuButton button = UIFactory.CreateButton(_panel, "Tab" + i, tabs[i],
                    firstX + i * (tabW + tabGap), tabY, tabW, 38f,
                    () => SetTab(index), _settings.Data.Shadow, 19);
                button.IsTab = true;
                button.Selected = i == _tab;
                button.OnColor = Palette.AccentDim;
                button.BaseColor = Palette.PanelAlt;
                UIFactory.ApplyTextEffect(button.Label, 1);
                _tabButtons[i] = button;
            }

            _content = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
            _content.SetParent(_panel, false);
            _content.anchorMin = new Vector2(0.5f, 0.5f);
            _content.anchorMax = new Vector2(0.5f, 0.5f);
            _content.pivot = new Vector2(0.5f, 0.5f);
            _content.anchoredPosition = new Vector2(0f, MenuH * 0.5f - ContentTop - ContentH * 0.5f);
            _content.sizeDelta = new Vector2(MenuW - Pad * 2f, ContentH);

            Image footerLine = UIFactory.CreateImage(_panel, "FooterLine", 0f, -MenuH * 0.5f + FooterH, MenuW - Pad * 2f, 1f, Palette.Border);
            footerLine.rectTransform.anchoredPosition = new Vector2(0f, -MenuH * 0.5f + FooterH);

            _status = AddText(_panel, "Status", "SETTINGS SAVE AUTOMATICALLY", 14, Palette.Muted, TextAnchor.MiddleLeft,
                -MenuW * 0.5f + Pad, -MenuH * 0.5f + FooterH * 0.5f, 650f, 24f, true);

            _footerClose = UIFactory.CreateButton(_panel, "Close", "CLOSE", 410f, -MenuH * 0.5f + FooterH * 0.5f, 150f, 34f,
                Close, _settings.Data.Shadow, 17);
            UIFactory.ApplyTextEffect(_footerClose.Label, 1);

            CreateRay(camera);
            RefreshMenuTextEffects();

            _root.gameObject.SetActive(false);
            _open = false;
        }

        private void CreateRay(Camera camera)
        {
            Shader shader = GVRMetricsPlugin.OverlayShader;
            if (shader == null)
            {
                shader = Shader.Find("Sprites/Default");
            }

            _rayMaterial = new Material(shader);
            _rayMaterial.name = "GVRMetrics_Ray";
            _rayMaterial.renderQueue = 4500;
            if (_rayMaterial.HasProperty("_Color"))
            {
                _rayMaterial.SetColor("_Color", Color.white);
            }

            var go = new GameObject("GVRMetrics_Ray");
            go.transform.SetParent(camera.transform, false);
            _ray = go.AddComponent<LineRenderer>();
            _ray.useWorldSpace = true;
            _ray.positionCount = 2;
            _ray.startWidth = 0.0025f;
            _ray.endWidth = 0.0025f;
            _ray.numCapVertices = 2;
            _ray.numCornerVertices = 2;
            _ray.alignment = LineAlignment.View;
            _ray.textureMode = LineTextureMode.Stretch;
            _ray.material = _rayMaterial;
            _ray.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _ray.receiveShadows = false;
            _ray.startColor = new Color(0.85f, 0.95f, 1f, 0.6f);
            _ray.endColor = new Color(0.85f, 0.95f, 1f, 0.6f);
            _ray.gameObject.SetActive(false);
        }

        public void Toggle(Camera camera, bool vr)
        {
            if (_open)
            {
                if (_vrLayout == vr)
                {
                    Close();
                }
                else
                {
                    SwitchMode(camera, vr);
                }
            }
            else
            {
                Open(camera, vr);
            }
        }

        public void Open(Camera camera, bool vr)
        {
            if (camera == null)
            {
                return;
            }

            if (_root == null)
            {
                Build(camera);
            }
            if (_root == null)
            {
                return;
            }

            _camera = camera;
            _vrLayout = vr;
            ConfigureMode(vr, camera);
            _open = true;
            _root.gameObject.SetActive(true);
            _cursorWasVisible = Cursor.visible;
            _cursorWasLock = Cursor.lockState;
            _ignoreClickUntil = Time.unscaledTime + 0.18f;
            InputCompat.ResetPointer();
            InputCompat.SetCursorVisible(true);
            if (vr)
            {
                PositionWorld(camera);
            }
            else
            {
                PositionScreen();
            }
            RebuildContent();
            SetStatus(vr ? "VR MENU" : "PC MENU");
        }

        private void SwitchMode(Camera camera, bool vr)
        {
            if (camera == null)
            {
                return;
            }

            _camera = camera;
            _vrLayout = vr;
            ConfigureMode(vr, camera);
            _ignoreClickUntil = Time.unscaledTime + 0.15f;
            InputCompat.ResetPointer();
            if (vr)
            {
                PositionWorld(camera);
            }
            else
            {
                PositionScreen();
            }
            SetStatus(vr ? "VR MENU" : "PC MENU");
        }

        public void Close()
        {
            bool wasOpen = _open;
            _open = false;
            if (_root != null)
            {
                _root.gameObject.SetActive(false);
            }
            if (_ray != null)
            {
                _ray.gameObject.SetActive(false);
            }

            if (wasOpen)
            {
                try
                {
                    Cursor.visible = _cursorWasVisible;
                    Cursor.lockState = _cursorWasLock;
                }
                catch
                {
                    // ignored
                }
            }

            _settings.Save();
            SetStatus(string.Empty);
        }

        public void Update(Camera camera, bool mouseDown, bool triggerDown)
        {
            if (!_open || _root == null)
            {
                return;
            }

            _camera = camera;
            if (camera != null)
            {
                InputCompat.SetCursorVisible(true);
            }

            UpdateStatus();
            UpdatePointer(camera, mouseDown, triggerDown);
        }

        private void ConfigureMode(bool vr, Camera camera)
        {
            if (_canvas == null || _root == null)
            {
                return;
            }

            _root.SetParent(null, false);
            if (vr)
            {
                _canvas.renderMode = RenderMode.WorldSpace;
                _canvas.worldCamera = camera;
                _canvas.sortingOrder = 300;
                _canvas.overrideSorting = false;
                _root.anchorMin = new Vector2(0.5f, 0.5f);
                _root.anchorMax = new Vector2(0.5f, 0.5f);
                _root.pivot = new Vector2(0.5f, 0.5f);
                _root.anchoredPosition = Vector2.zero;
                _root.sizeDelta = new Vector2(MenuW, MenuH);
                if (_scaler != null)
                {
                    _scaler.enabled = false;
                }
            }
            else
            {
                _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                _canvas.worldCamera = null;
                _canvas.sortingOrder = 32700;
                _canvas.overrideSorting = false;
                _root.localScale = Vector3.one;
                _root.localRotation = Quaternion.identity;
                if (_scaler != null)
                {
                    _scaler.enabled = true;
                }
            }

            if (_panel != null)
            {
                _panel.anchoredPosition = Vector2.zero;
            }
        }

        private void PositionWorld(Camera camera)
        {
            if (_root == null || camera == null)
            {
                return;
            }

            const float distance = 1.7f;

            // One canvas unit maps to one eye-texture pixel, so the font
            // atlas is shown at its native raster size instead of being
            // resampled at a fractional scale.
            float scale = UIFactory.PixelPerfectScale(camera, distance);

            Transform view = camera.transform;
            Vector3 forward = view.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f)
            {
                forward = view.forward;
            }
            forward.Normalize();

            Vector3 position = view.position + forward * distance;
            position.y = view.position.y - 0.015f;
            _root.position = position;
            _root.rotation = Quaternion.Euler(0f, Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg, 0f);
            _root.localScale = Vector3.one * scale;
        }

        private void PositionScreen()
        {
            if (_root == null)
            {
                return;
            }

            _root.localScale = Vector3.one;
            _root.localRotation = Quaternion.identity;
            if (_panel != null)
            {
                _panel.anchoredPosition = Vector2.zero;
            }
        }

        private void UpdatePointer(Camera camera, bool mouseDown, bool triggerDown)
        {
            if (!_vrLayout)
            {
                if (_ray != null && _ray.gameObject.activeSelf)
                {
                    _ray.gameObject.SetActive(false);
                }
                UpdateMousePointer(mouseDown);
                return;
            }

            Vector3 origin;
            Vector3 direction;
            bool rayValid = InputCompat.GetPointerRay(out origin, out direction);
            if (!rayValid)
            {
                SetHover(null);
                UpdateRay(false, false, Vector3.zero, Vector3.forward, Vector3.zero, false, false);
                return;
            }

            UpdateRayPointer(origin, direction.normalized, triggerDown, rayValid);
        }

        private void UpdateMousePointer(bool mouseDown)
        {
            Vector2 mouse = InputCompat.MousePosition;
            MenuButton hover = null;
            for (int i = 0; i < _buttons.Count; i++)
            {
                MenuButton button = _buttons[i];
                if (button != null && button.gameObject.activeInHierarchy &&
                    RectTransformUtility.RectangleContainsScreenPoint(button.Rect, mouse, null))
                {
                    hover = button;
                    break;
                }
            }

            SetHover(hover);
            if (mouseDown && hover != null && Time.unscaledTime >= _ignoreClickUntil)
            {
                hover.Click();
            }
        }

        private void UpdateRayPointer(Vector3 origin, Vector3 direction, bool triggerDown, bool rayValid)
        {
            Plane plane = new Plane(_root.forward, _root.position);
            float enter;
            bool hit = plane.Raycast(new Ray(origin, direction), out enter);
            if (enter < 0f)
            {
                hit = false;
            }

            Vector3 point = hit ? origin + direction * enter : origin + direction * 4f;
            bool inside = false;
            if (hit)
            {
                Vector3 local = _root.InverseTransformPoint(point);
                inside = Mathf.Abs(local.x) <= MenuW * 0.5f && Mathf.Abs(local.y) <= MenuH * 0.5f;
            }

            MenuButton hover = null;
            if (inside)
            {
                for (int i = 0; i < _buttons.Count; i++)
                {
                    MenuButton button = _buttons[i];
                    if (button != null && button.gameObject.activeInHierarchy && button.Contains(point))
                    {
                        hover = button;
                        break;
                    }
                }
            }

            SetHover(hover);
            bool clicked = triggerDown && Time.unscaledTime >= _ignoreClickUntil;
            if (clicked && hover != null)
            {
                hover.Click();
                UpdateRay(true, true, origin, direction, point, hit, false);
                return;
            }

            UpdateRay(true, rayValid, origin, direction, point, hit, hover != null);
        }

        private void SetHover(MenuButton hover)
        {
            for (int i = 0; i < _buttons.Count; i++)
            {
                MenuButton button = _buttons[i];
                if (button != null)
                {
                    button.SetHover(button == hover);
                }
            }
        }

        private void UpdateRay(bool vr, bool rayValid, Vector3 origin, Vector3 direction, Vector3 point, bool hit, bool hovering)
        {
            if (_ray == null)
            {
                return;
            }

            bool show = _open && vr && rayValid;
            if (_ray.gameObject.activeSelf != show)
            {
                _ray.gameObject.SetActive(show);
            }
            if (!show)
            {
                return;
            }

            Vector3 end = hit ? point : origin + direction * 3f;
            Color color = hovering ? Palette.Accent : new Color(0.82f, 0.92f, 1f, 0.55f);
            _ray.SetPosition(0, origin);
            _ray.SetPosition(1, end);
            _ray.startColor = color;
            _ray.endColor = color;
        }

        private void SetTab(int tab)
        {
            _tab = Mathf.Clamp(tab, 0, _tabButtons.Length - 1);
            for (int i = 0; i < _tabButtons.Length; i++)
            {
                _tabButtons[i].Selected = i == _tab;
                _tabButtons[i].Refresh();
            }
            RebuildContent();
            SetStatus("TAB: " + TabName(_tab));
        }

        private static string TabName(int tab)
        {
            switch (tab)
            {
                case 0: return "OVERLAY";
                case 1: return "METRICS";
                case 2: return "GRAPHS";
                case 3: return "PRESETS";
                default: return "INFO";
            }
        }

        private void RebuildContent()
        {
            if (_content == null)
            {
                return;
            }

            for (int i = _content.childCount - 1; i >= 0; i--)
            {
                GameObject child = _content.GetChild(i).gameObject;
                child.SetActive(false);
                UnityEngine.Object.Destroy(child);
            }

            _buttons.Clear();
            _refreshers.Clear();

            for (int i = 0; i < _tabButtons.Length; i++)
            {
                _buttons.Add(_tabButtons[i]);
                _refreshers.Add(_tabButtons[i].Refresh);
            }
            _buttons.Add(_footerClose);
            _refreshers.Add(_footerClose.Refresh);

            switch (_tab)
            {
                case 0:
                    BuildOverlayTab();
                    break;
                case 1:
                    BuildMetricsTab();
                    break;
                case 2:
                    BuildGraphsTab();
                    break;
                case 3:
                    BuildPresetsTab();
                    break;
                default:
                    BuildInfoTab();
                    break;
            }

            Refresh();
        }

        private void BuildOverlayTab()
        {
            AddText(_content, "AnchorTitle", "HUD ANCHOR", 14, Palette.Accent, TextAnchor.MiddleLeft,
                -460f, 200f, 420f, 22f, _settings.Data.Shadow);
            AddText(_content, "AppearanceTitle", "APPEARANCE", 14, Palette.Accent, TextAnchor.MiddleLeft,
                20f, 200f, 420f, 22f, _settings.Data.Shadow);

            string[] anchors = { "FIXED", "SPACE", "WRIST" };
            for (int i = 0; i < anchors.Length; i++)
            {
                string anchor = anchors[i];
                float x = -392f + i * 142f;
                MenuButton button = AddAction(_content, "Anchor" + i, anchor, x, 160f, 136f, 34f,
                    () =>
                    {
                        _settings.Data.Anchor = anchor;
                        ApplyChange("ANCHOR: " + anchor);
                        RebuildContent();
                    }, 15);
                button.IsOn = () => string.Equals(_settings.Data.Anchor, anchor, StringComparison.OrdinalIgnoreCase);
                button.Refresh();
            }

            bool space = string.Equals(_settings.Data.Anchor, "SPACE", StringComparison.OrdinalIgnoreCase);
            bool wrist = string.Equals(_settings.Data.Anchor, "WRIST", StringComparison.OrdinalIgnoreCase);
            if (space)
            {
                AddStepper(_content, "Pitch", "PITCH", -240f, 70f, 440f, -89f, 89f, 5f, true,
                    () => _settings.Data.Pitch,
                    v => _settings.Data.Pitch = v,
                    v => Mathf.RoundToInt(v) + " DEG");

                AddStepper(_content, "Yaw", "YAW", -240f, 30f, 440f, -360f, 360f, 15f, true,
                    () => _settings.Data.Yaw,
                    v => _settings.Data.Yaw = Mathf.Repeat(v, 360f),
                    v => Mathf.RoundToInt(v) + " DEG");
            }
            else
            {
                if (wrist)
                {
                    AddStepper(_content, "WristHand", "WRIST HAND", -240f, 110f, 440f, 0f, 1f, 1f, true,
                        () => string.Equals(_settings.Data.WristHand, "RIGHT", StringComparison.OrdinalIgnoreCase) ? 1f : 0f,
                        v => _settings.Data.WristHand = Mathf.RoundToInt(v) == 1 ? "RIGHT" : "LEFT",
                        v => Mathf.RoundToInt(v) == 1 ? "RIGHT" : "LEFT");
                }
                else
                {
                    // FIXED only: keep the panel upright (no Z twist)
                    // while it follows the view.
                    AddToggle(_content, "RollLock", "ROLL LOCK", -240f, 110f, 440f, 34f,
                        () => _settings.Data.FixedRollLock,
                        () => { _settings.Data.FixedRollLock = !_settings.Data.FixedRollLock; ApplyChange("ROLL LOCK " + OnOff(_settings.Data.FixedRollLock)); }, 15);
                }
                AddStepper(_content, "OffsetX", "X OFFSET", -240f, 70f, 440f, -2f, 2f, 0.02f, false,
                    () => _settings.Data.OffsetX,
                    v => _settings.Data.OffsetX = v,
                    v => v.ToString("0.00") + "M");

                AddStepper(_content, "OffsetY", "Y OFFSET", -240f, 30f, 440f, -2f, 2f, 0.02f, false,
                    () => _settings.Data.OffsetY,
                    v => _settings.Data.OffsetY = v,
                    v => v.ToString("0.00") + "M");
            }

            AddStepper(_content, "Distance", "DISTANCE", -240f, -10f, 440f, 0.10f, 4f, 0.05f, false,
                () => _settings.Data.Distance,
                v => _settings.Data.Distance = v,
                v => v.ToString("0.00") + "M");

            AddStepper(_content, "Scale", "SCALE", -240f, -50f, 440f, 0.10f, 4f, 0.05f, false,
                () => _settings.Data.TextScale,
                v => _settings.Data.TextScale = v,
                v => v.ToString("0.00") + "X");

            AddText(_content, "AnchorHint",
                space ? "PITCH / YAW IN DEGREES  /  0,0 = STRAIGHT AHEAD  /  1.0 = 1M" : "OFFSETS IN METERS  /  DISTANCE 1.0 = 1 METER",
                12, Palette.Muted, TextAnchor.MiddleLeft, -460f, -96f, 440f, 20f, _settings.Data.Shadow);

            AddAction(_content, "ResetLayout", "RESET LAYOUT", -240f, -138f, 440f, 34f,
                () =>
                {
                    _settings.ResetLayout();
                    _overlay.SetDirty();
                    ApplyChange("LAYOUT RESET");
                    RebuildContent();
                }, 16);

            AddStepper(_content, "BgOpacity", "BACKGROUND", 240f, 160f, 440f, 0f, 1f, 0.05f, false,
                () => _settings.Data.BgOpacity,
                v => _settings.Data.BgOpacity = v,
                v => Mathf.RoundToInt(v * 100f) + "%");

            AddStepper(_content, "Poll", "POLL RATE", 240f, 120f, 440f, 0.1f, 2f, 0.05f, false,
                () => _settings.Data.PollInterval,
                v => _settings.Data.PollInterval = v,
                v => v.ToString("0.00") + "S");

            AddStepper(_content, "GraphScale", "GRAPH SCALE", 240f, 80f, 440f, 0.5f, 2f, 0.05f, false,
                () => _settings.Data.GraphScale,
                v => _settings.Data.GraphScale = v,
                v => v.ToString("0.00") + "X");

            AddStepper(_content, "Sort", "SORT ORDER", 240f, 40f, 440f, 0f, 2f, 1f, true,
                () => _settings.Data.SortMode,
                v => _settings.Data.SortMode = Mathf.RoundToInt(v),
                v => SortName(Mathf.RoundToInt(v)));

            AddStepper(_content, "MaxRows", "MAX METRICS / COLUMN", 240f, 0f, 440f, 1f, 20f, 1f, true,
                () => _settings.Data.MaxMetricsPerColumn,
                v => _settings.Data.MaxMetricsPerColumn = Mathf.RoundToInt(v),
                v => Mathf.RoundToInt(v).ToString());

            MenuButton textEffectButton = AddAction(_content, "TextEffect", "TEXT: SHADOW", 130f, -40f, 210f, 32f,
                CycleTextEffect, 15);
            textEffectButton.LabelProvider = () => "TEXT: " + TextEffectName(_settings.TextEffect);
            textEffectButton.Refresh();

            AddToggle(_content, "Dynamic", "DYNAMIC COLORS", 350f, -40f, 210f, 32f,
                () => _settings.Data.DynamicColors,
                () => { _settings.Data.DynamicColors = !_settings.Data.DynamicColors; ApplyChange("COLORS " + OnOff(_settings.Data.DynamicColors)); }, 15);

            AddToggle(_content, "GraphsToggle", "GRAPHS", 130f, -76f, 210f, 32f,
                () => _settings.Data.Graphs, ToggleGraphs, 15);

            AddToggle(_content, "OverlayToggle", "OVERLAY", 350f, -76f, 210f, 32f,
                () => _settings.Data.OverlayEnabled,
                () => { _settings.Data.OverlayEnabled = !_settings.Data.OverlayEnabled; ApplyChange("OVERLAY " + OnOff(_settings.Data.OverlayEnabled)); }, 15);

            AddToggle(_content, "HeaderToggle", "HEADER", 130f, -112f, 210f, 32f,
                () => _settings.Data.ShowHeader,
                () => { _settings.Data.ShowHeader = !_settings.Data.ShowHeader; ApplyChange("HEADER " + OnOff(_settings.Data.ShowHeader)); }, 15);

            AddText(_content, "AppearanceHint", "ANCHOR AND SCALE CHANGES APPLY LIVE", 12, Palette.Muted, TextAnchor.MiddleLeft,
                20f, -148f, 440f, 20f, _settings.Data.Shadow);
        }

        private static MetricDef[] SortedMetrics()
        {
            MetricDef[] all = (MetricDef[])MetricCatalog.All.Clone();
            Array.Sort(all, (a, b) =>
            {
                int cmp = string.Compare(a.Label, b.Label, StringComparison.OrdinalIgnoreCase);
                return cmp != 0 ? cmp : string.Compare(a.FullName, b.FullName, StringComparison.OrdinalIgnoreCase);
            });
            return all;
        }

        private void BuildMetricsTab()
        {
            MetricDef[] all = SortedMetrics();
            int pages = Mathf.Max(1, Mathf.CeilToInt(all.Length / (float)MetricPageSize));
            _metricPage = Mathf.Clamp(_metricPage, 0, pages - 1);

            AddText(_content, "MetricsTitle", "VISIBLE METRICS  /  PAGE " + (_metricPage + 1) + " OF " + pages, 14, Palette.Accent, TextAnchor.MiddleLeft,
                -460f, 205f, 920f, 22f, _settings.Data.Shadow);

            int start = _metricPage * MetricPageSize;
            for (int i = 0; i < MetricPageSize; i++)
            {
                int index = start + i;
                if (index >= all.Length)
                {
                    break;
                }

                MetricDef def = all[index];
                int col = i / 10;
                int row = i % 10;
                float x = col == 0 ? -240f : 240f;
                float y = 165f - row * 36f;
                MetricId id = def.Id;
                AddToggle(_content, "Metric" + index, def.Label + "  " + def.FullName, x, y, 440f, 34f,
                    () => _settings.IsEnabled(id.ToString()),
                    () =>
                    {
                        _settings.Toggle(id.ToString());
                        _overlay.SetDirty();
                        ApplyChange("METRIC " + def.Label + " " + OnOff(_settings.IsEnabled(id.ToString())));
                    }, 14);
            }

            float bottom = -200f;
            AddAction(_content, "PrevPage", "PREV", -380f, bottom, 110f, 32f,
                () =>
                {
                    _metricPage = Mathf.Max(0, _metricPage - 1);
                    RebuildContent();
                    SetStatus("PAGE " + (_metricPage + 1));
                }, 15);

            AddText(_content, "PageLabel", (_metricPage + 1) + " / " + pages, 15, Palette.Text, TextAnchor.MiddleCenter,
                -240f, bottom, 140f, 32f, _settings.Data.Shadow);

            AddAction(_content, "NextPage", "NEXT", -100f, bottom, 110f, 32f,
                () =>
                {
                    _metricPage = Mathf.Min(pages - 1, _metricPage + 1);
                    RebuildContent();
                    SetStatus("PAGE " + (_metricPage + 1));
                }, 15);

            AddAction(_content, "AllMetrics", "ALL", 80f, bottom, 120f, 32f,
                () =>
                {
                    _settings.SetAll(true);
                    _overlay.SetDirty();
                    ApplyChange("ALL METRICS ON");
                    RebuildContent();
                }, 15);

            AddAction(_content, "NoMetrics", "NONE", 220f, bottom, 120f, 32f,
                () =>
                {
                    _settings.SetAll(false);
                    _overlay.SetDirty();
                    ApplyChange("ALL METRICS OFF");
                    RebuildContent();
                }, 15);

            AddAction(_content, "CompMetrics", "COMP SET", 370f, bottom, 150f, 32f,
                () =>
                {
                    if (_settings.ApplyPreset("COMP"))
                    {
                        _overlay.SetDirty();
                        ApplyChange("PRESET: COMP");
                        RebuildContent();
                    }
                }, 15);
        }

        private void BuildGraphsTab()
        {
            AddText(_content, "GraphTitle", "PERFORMANCE GRAPHS", 14, Palette.Accent, TextAnchor.MiddleLeft,
                -460f, 200f, 920f, 22f, _settings.Data.Shadow);

            AddToggle(_content, "GraphsEnabled", "ENABLE GRAPHS", 0f, 155f, 420f, 36f,
                () => _settings.Data.Graphs, ToggleGraphs, 17);

            AddToggle(_content, "GraphFps", "FPS", -300f, 105f, 280f, 34f,
                () => _settings.Data.GraphFps,
                () => { _settings.Data.GraphFps = !_settings.Data.GraphFps; ApplyChange("FPS GRAPH " + OnOff(_settings.Data.GraphFps)); }, 16);

            AddToggle(_content, "GraphFt", "FRAME TIME", 0f, 105f, 280f, 34f,
                () => _settings.Data.GraphFrameTime,
                () => { _settings.Data.GraphFrameTime = !_settings.Data.GraphFrameTime; ApplyChange("FT GRAPH " + OnOff(_settings.Data.GraphFrameTime)); }, 16);

            AddToggle(_content, "GraphPing", "PING", 300f, 105f, 280f, 34f,
                () => _settings.Data.GraphPing,
                () => { _settings.Data.GraphPing = !_settings.Data.GraphPing; ApplyChange("PING GRAPH " + OnOff(_settings.Data.GraphPing)); }, 16);

            AddToggle(_content, "GraphGft", "GFT", -300f, 65f, 280f, 34f,
                () => _settings.Data.GraphGpuFrameTime,
                () => { _settings.Data.GraphGpuFrameTime = !_settings.Data.GraphGpuFrameTime; ApplyChange("GFT GRAPH " + OnOff(_settings.Data.GraphGpuFrameTime)); }, 16);

            AddToggle(_content, "GraphCft", "CFT", 0f, 65f, 280f, 34f,
                () => _settings.Data.GraphCpuFrameTime,
                () => { _settings.Data.GraphCpuFrameTime = !_settings.Data.GraphCpuFrameTime; ApplyChange("CFT GRAPH " + OnOff(_settings.Data.GraphCpuFrameTime)); }, 16);

            AddToggle(_content, "GraphVel", "VEL", 300f, 65f, 280f, 34f,
                () => _settings.Data.GraphVelocity,
                () => { _settings.Data.GraphVelocity = !_settings.Data.GraphVelocity; ApplyChange("VEL GRAPH " + OnOff(_settings.Data.GraphVelocity)); }, 16);

            AddToggle(_content, "GraphGc", "GC ALC", -300f, 25f, 280f, 34f,
                () => _settings.Data.GraphGcAllocation,
                () => { _settings.Data.GraphGcAllocation = !_settings.Data.GraphGcAllocation; ApplyChange("GC GRAPH " + OnOff(_settings.Data.GraphGcAllocation)); }, 16);

            AddToggle(_content, "GraphCpuUse", "CPU %", 0f, 25f, 280f, 34f,
                () => _settings.Data.GraphCpuUsage,
                () => { _settings.Data.GraphCpuUsage = !_settings.Data.GraphCpuUsage; ApplyChange("CPU GRAPH " + OnOff(_settings.Data.GraphCpuUsage)); }, 16);

            AddToggle(_content, "GraphGpuUse", "GPU %", 300f, 25f, 280f, 34f,
                () => _settings.Data.GraphGpuUsage,
                () => { _settings.Data.GraphGpuUsage = !_settings.Data.GraphGpuUsage; ApplyChange("GPU GRAPH " + OnOff(_settings.Data.GraphGpuUsage)); }, 16);

            AddStepper(_content, "GraphScale2", "GRAPH SCALE", 0f, -20f, 440f, 0.5f, 2f, 0.05f, false,
                () => _settings.Data.GraphScale,
                v => _settings.Data.GraphScale = v,
                v => v.ToString("0.00") + "X");

            AddStepper(_content, "GraphSamples", "SAMPLES", 0f, -60f, 440f, 50f, 200f, 10f, true,
                () => _settings.Data.GraphSamples,
                v => _settings.Data.GraphSamples = Mathf.RoundToInt(v),
                v => Mathf.RoundToInt(v).ToString());

            AddStepper(_content, "MaxGraphs", "MAX GRAPHS / COLUMN", 0f, -100f, 440f, 1f, 5f, 1f, true,
                () => _settings.Data.MaxGraphsPerColumn,
                v => _settings.Data.MaxGraphsPerColumn = Mathf.RoundToInt(v),
                v => Mathf.RoundToInt(v).ToString());

            AddAction(_content, "ClearGraphs", "CLEAR GRAPH HISTORY", 0f, -145f, 440f, 36f,
                () =>
                {
                    _graphs.Clear();
                    SetStatus("GRAPH HISTORY CLEARED");
                }, 16);

            AddText(_content, "GraphHint", "THE PANEL IS ATTACHED UNDER THE HUD AND HIDES WHEN DISABLED.\n" +
                "GRAPHS SAMPLE AT 10 HZ; SAMPLES SET THE HISTORY LENGTH (50-200).", 13, Palette.TextDim, TextAnchor.MiddleLeft,
                -460f, -190f, 920f, 44f, _settings.Data.Shadow);
        }

        private void BuildPresetsTab()
        {
            AddText(_content, "PresetsTitle", "PRESETS", 14, Palette.Accent, TextAnchor.MiddleLeft,
                -460f, 200f, 920f, 22f, _settings.Data.Shadow);

            string[] presets = { "MINIMAL", "COMP", "FULL", "CUSTOM 1", "CUSTOM 2", "CUSTOM 3" };
            for (int i = 0; i < presets.Length; i++)
            {
                string preset = presets[i];
                int col = i % 2;
                int row = i / 2;
                float x = col == 0 ? -240f : 240f;
                float y = 160f - row * 50f;
                MenuButton button = AddAction(_content, "Preset" + i, preset, x, y, 440f, 42f,
                    () =>
                    {
                        if (!_settings.ApplyPreset(preset))
                        {
                            SetStatus("CUSTOM SLOT EMPTY - SAVE FIRST");
                            return;
                        }
                        _overlay.SetDirty();
                        ApplyChange("PRESET: " + preset);
                        RebuildContent();
                    }, 17);

                if (i >= 3)
                {
                    int slot = i - 3;
                    button.IsOn = () => _settings.HasCustomSlot(slot);
                    button.Refresh();
                }
            }

            AddAction(_content, "SaveC1", "SAVE CUSTOM 1", -300f, -55f, 280f, 36f,
                () => SaveCustomSlot(0, "SAVED CUSTOM 1"), 15);
            AddAction(_content, "SaveC2", "SAVE CUSTOM 2", 0f, -55f, 280f, 36f,
                () => SaveCustomSlot(1, "SAVED CUSTOM 2"), 15);
            AddAction(_content, "SaveC3", "SAVE CUSTOM 3", 300f, -55f, 280f, 36f,
                () => SaveCustomSlot(2, "SAVED CUSTOM 3"), 15);

            AddAction(_content, "ResetAll", "RESET EVERYTHING", 0f, -112f, 420f, 38f,
                () =>
                {
                    _settings.ResetAll();
                    _overlay.SetDirty();
                    _overlay.RefreshAppearance(_camera);
                    _graphs.RefreshAppearance(_camera);
                    ApplyChange("ALL SETTINGS RESET");
                    RebuildContent();
                }, 16);

            AddText(_content, "PresetsHint", "PRESETS APPLY IMMEDIATELY. SETTINGS SAVE AUTOMATICALLY. CUSTOM SLOTS STORE BOTH METRICS AND LAYOUT.", 12, Palette.Muted, TextAnchor.MiddleLeft,
                -460f, -160f, 920f, 20f, _settings.Data.Shadow);
        }

        private void BuildInfoTab()
        {
            AddInfoHeader("CONTROLS", -460f, 205f, 440f);
            AddInfoRow("OPEN / CLOSE", "M  /  DOUBLE-TAP Y", -460f, 178f, 440f);
            AddInfoRow("TOGGLE HUD", "Y + TRIGGER", -460f, 154f, 440f);
            AddInfoRow("POINT / CLICK", "TRIGGER  /  MOUSE", -460f, 130f, 440f);
            AddInfoRow("SWITCH POINTER", "LEFT OR RIGHT TRIGGER", -460f, 106f, 440f, 13);
            AddInfoRow("RESET STATS", "BOTH GRIPS + A/X", -460f, 82f, 440f);
            AddInfoRow("RESET STATS (PC)", "CTRL + R", -460f, 58f, 440f);

            AddInfoHeader("HUD", -460f, 26f, 440f);
            AddInfoText(
                "1-20 STATS PER COLUMN (DEFAULT 10).\n" +
                "ANCHORS: FIXED, SPACE, WRIST.\n" +
                "WRIST: LEFT OR RIGHT. SPACE: PITCH/YAW.",
                -460f, 2f, 440f, 58f, 13);

            AddInfoHeader("FILES", -460f, -64f, 440f);
            AddInfoRow("SETTINGS", "BEPINEX/CONFIG/GVRMETRICS/SETTINGS.JSON", -460f, -88f, 440f, 12);
            AddInfoRow("ASSETS", "BEPINEX/PLUGINS/GVRMETRICS/GVR_ASSETS", -460f, -110f, 440f, 12);

            AddInfoHeader("METRICS", 20f, 205f, 440f);
            AddInfoText(MetricCatalog.All.Length + " STATS TOTAL. TOGGLE EACH ONE IN THE METRICS TAB.",
                20f, 180f, 440f, 20f, 13);
            AddInfoGrid(20f, 150f, 440f, 15f, 5, 11);

            AddInfoHeader("GRAPHS", 20f, -30f, 440f);
            AddInfoText("FPS, FT, PING, GFT, CFT, VEL, GC, CPU %, GPU %. 10 HZ.",
                20f, -52f, 440f, 34f, 13);
            AddInfoHeader("PRESETS", 20f, -104f, 440f);
            AddInfoText("MINIMAL, COMP, FULL + 3 CUSTOM SLOTS.",
                20f, -126f, 440f, 34f, 13);

            AddAction(_content, "ResetStats", "RESET STATS", 0f, -190f, 420f, 36f,
                () =>
                {
                    if (_resetSession != null)
                    {
                        _resetSession();
                    }
                    SetStatus("STATS RESET");
                }, 16);
        }

        private void AddInfoHeader(string title, float x, float y, float width)
        {
            AddText(_content, "InfoHeader_" + title, title, 14, Palette.Accent, TextAnchor.MiddleLeft,
                x, y, width, 22f, _settings.Data.Shadow);
        }

        private void AddInfoRow(string label, string value, float x, float y, float width, int valueSize = 14)
        {
            AddText(_content, "InfoLabel_" + label, label, 14, Palette.Label, TextAnchor.MiddleLeft,
                x, y, 160f, 22f, _settings.Data.Shadow);
            AddText(_content, "InfoValue_" + label, value, valueSize, Palette.Text, TextAnchor.MiddleLeft,
                x + 165f, y, width - 165f, 22f, _settings.Data.Shadow);
        }

        private void AddInfoGrid(float x, float y, float width, float rowHeight, int columns, int rows)
        {
            MetricDef[] all = SortedMetrics();
            const float gap = 4f;
            float columnWidth = (width - gap * (columns - 1)) / columns;
            int count = Mathf.Min(all.Length, columns * rows);
            for (int i = 0; i < count; i++)
            {
                int column = i % columns;
                int row = i / columns;
                AddText(_content, "InfoMetric" + i, all[i].Label, 12, Palette.Text, TextAnchor.MiddleLeft,
                    x + column * (columnWidth + gap), y - row * rowHeight, columnWidth, rowHeight,
                    _settings.Data.Shadow);
            }
        }

        private void AddInfoText(string content, float x, float y, float width, float height, int size)
        {
            Text text = UIFactory.CreateText(_content, "InfoText", content, size, Palette.Text, TextAnchor.UpperLeft,
                x, y, width, height, _settings.Data.Shadow);
            RectTransform rect = text.rectTransform;
            rect.pivot = new Vector2(0f, 1f);
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.lineSpacing = 1.05f;
        }

        private void AddStepper(Transform parent, string name, string label, float x, float y, float width,
            float min, float max, float step, bool whole, Func<float> get, Action<float> set, Func<float, string> format)
        {
            AddText(parent, name + "Label", label, 16, Palette.Text, TextAnchor.MiddleLeft,
                x - width * 0.5f, y, width * 0.55f, 30f, _settings.Data.Shadow);

            Text value = AddText(parent, name + "Value", "", 16, Palette.Accent, TextAnchor.MiddleRight,
                x + width * 0.5f - 82f, y, 120f, 30f, _settings.Data.Shadow);

            AddAction(parent, name + "Minus", "-", x + width * 0.5f - 58f, y, 32f, 30f,
                () =>
                {
                    float v = Mathf.Clamp(get() - step, min, max);
                    if (whole)
                    {
                        v = Mathf.Round(v);
                    }
                    set(v);
                    ApplyChange(label);
                }, 22);

            AddAction(parent, name + "Plus", "+", x + width * 0.5f - 22f, y, 32f, 30f,
                () =>
                {
                    float v = Mathf.Clamp(get() + step, min, max);
                    if (whole)
                    {
                        v = Mathf.Round(v);
                    }
                    set(v);
                    ApplyChange(label);
                }, 22);

            _refreshers.Add(() => value.text = format(get()));
            value.text = format(get());
        }

        private Text AddText(Transform parent, string name, string content, int size, Color color, TextAnchor alignment,
            float x, float y, float width, float height, bool shadow)
        {
            Text text = UIFactory.CreateText(parent, name, content, size, color, alignment, x, y, width, height, shadow);
            UIFactory.ApplyTextEffect(text, 1);
            RectTransform rect = text.rectTransform;
            if (alignment == TextAnchor.MiddleRight || alignment == TextAnchor.UpperRight || alignment == TextAnchor.LowerRight)
            {
                rect.pivot = new Vector2(1f, 0.5f);
            }
            else if (alignment == TextAnchor.MiddleCenter || alignment == TextAnchor.UpperCenter || alignment == TextAnchor.LowerCenter)
            {
                rect.pivot = new Vector2(0.5f, 0.5f);
            }
            rect.anchoredPosition = new Vector2(x, y);
            return text;
        }

        private MenuButton AddAction(Transform parent, string name, string label, float x, float y, float width, float height,
            Action onClick, int fontSize)
        {
            MenuButton button = UIFactory.CreateButton(parent, name, label, x, y, width, height, onClick,
                _settings.Data.Shadow, fontSize);
            UIFactory.ApplyTextEffect(button.Label, 1);
            _buttons.Add(button);
            _refreshers.Add(button.Refresh);
            return button;
        }

        private MenuButton AddToggle(Transform parent, string name, string label, float x, float y, float width, float height,
            Func<bool> isOn, Action onClick, int fontSize)
        {
            MenuButton button = UIFactory.CreateToggle(parent, name, label, x, y, width, height, isOn, onClick,
                _settings.Data.Shadow, fontSize);
            UIFactory.ApplyTextEffect(button.Label, 1);
            _buttons.Add(button);
            _refreshers.Add(button.Refresh);
            return button;
        }

        private void SaveCustomSlot(int slotIndex, string status)
        {
            if (_settings.SaveCustomSlot(slotIndex))
            {
                RebuildContent();
                SetStatus(status);
            }
            else
            {
                SetStatus("SAVE FAILED");
            }
        }

        private static string TextEffectName(int mode)
        {
            return mode == 2 ? "OUTLINE" : (mode == 1 ? "SHADOW" : "SOLID");
        }

        private void CycleTextEffect()
        {
            _settings.TextEffect = (_settings.TextEffect + 1) % 3;
            ApplyChange("TEXT: " + TextEffectName(_settings.TextEffect));
            RefreshMenuTextEffects();
            RebuildContent();
        }

        private void RefreshMenuTextEffects()
        {
            // The menu always renders in shadow mode, regardless of
            // the HUD text effect setting.
            UIFactory.SetOutlineWidth(UIFactory.FontMaterial, 0f);

            for (int i = 0; i < _tabButtons.Length; i++)
            {
                if (_tabButtons[i] != null && _tabButtons[i].Label != null)
                {
                    UIFactory.ApplyTextEffect(_tabButtons[i].Label, 1);
                }
            }

            if (_footerClose != null && _footerClose.Label != null)
            {
                UIFactory.ApplyTextEffect(_footerClose.Label, 1);
            }
        }

        private void ToggleGraphs()
        {
            _settings.Data.Graphs = !_settings.Data.Graphs;
            if (_settings.Data.Graphs && !_settings.Data.GraphFps && !_settings.Data.GraphFrameTime && !_settings.Data.GraphPing)
            {
                _settings.Data.GraphFps = true;
            }
            ApplyChange("GRAPHS " + OnOff(_settings.Data.Graphs));
        }

        private void ApplyChange(string status)
        {
            _settings.Clamp();
            _settings.Save();
            _overlay.SetDirty();
            _overlay.RefreshAppearance(_camera);
            _graphs.RefreshAppearance(_camera);
            SetStatus(status);
            Refresh();
        }

        private void Refresh()
        {
            for (int i = 0; i < _refreshers.Count; i++)
            {
                Action action = _refreshers[i];
                if (action != null)
                {
                    action();
                }
            }
        }

        private void SetStatus(string text)
        {
            _statusText = text;
            _statusUntil = Time.unscaledTime + 2.5f;
            if (_status != null)
            {
                _status.text = string.IsNullOrEmpty(text) ? "SETTINGS SAVE AUTOMATICALLY" : text;
                _status.color = string.IsNullOrEmpty(text) ? Palette.Muted : Palette.Accent;
            }
        }

        private void UpdateStatus()
        {
            if (_status == null)
            {
                return;
            }

            if (Time.unscaledTime > _statusUntil)
            {
                _status.text = "SETTINGS SAVE AUTOMATICALLY";
                _status.color = Palette.Muted;
            }
            else
            {
                _status.text = _statusText;
                _status.color = Palette.Accent;
            }
        }

        private static string OnOff(bool value)
        {
            return value ? "ON" : "OFF";
        }

        private static string SortName(int mode)
        {
            if (mode == 1)
            {
                return "CATEGORY";
            }
            if (mode == 2)
            {
                return "SPEC";
            }
            return "ALPHA";
        }

        public void Dispose()
        {
            if (_open)
            {
                Close();
            }
            if (_rayMaterial != null)
            {
                UnityEngine.Object.Destroy(_rayMaterial);
                _rayMaterial = null;
            }
            if (_ray != null)
            {
                UnityEngine.Object.Destroy(_ray.gameObject);
                _ray = null;
            }
            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root.gameObject);
                _root = null;
            }
        }
    }
}
