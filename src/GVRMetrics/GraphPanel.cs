using System;
using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;
using UnityEngine.UI;

namespace GVRMetrics
{
    public sealed class GraphPanel
    {
        private const int SampleCount = 120;
        private const int GraphWidth = 300;
        private const int GraphHeight = 40;
        private const float Pad = 12f;
        private const float HeaderH = 30f;
        private const float RowH = 68f;

        private readonly Settings _settings;
        private readonly MetricsCollector _collector;
        private readonly OverlayView _overlay;
        private readonly GraphView[] _graphs = new GraphView[3];

        private Canvas _canvas;
        private RectTransform _root;
        private RectTransform _panel;
        private Image _panelImage;
        private Image _accentBar;
        private Text _title;
        private Text _subtitle;
        private Text _empty;
        private int _layoutHash = -1;
        private float _nextSample;
        private bool _visible;

        public GraphPanel(Settings settings, MetricsCollector collector, OverlayView overlay)
        {
            _settings = settings;
            _collector = collector;
            _overlay = overlay;
        }

        public RectTransform Root
        {
            get { return _root; }
        }

        public void Build(Camera camera)
        {
            if (_root != null || camera == null)
            {
                return;
            }

            _canvas = UIFactory.CreateCanvas("GVRMetrics_Graphs", camera.transform, new Vector2(100f, 100f), 1f, 210);
            _root = (RectTransform)_canvas.transform;
            _root.localRotation = Quaternion.identity;

            _panel = UIFactory.CreatePanel(_root, "Panel", new Vector2(100f, 100f), Vector2.zero, Color.black, true);
            _panelImage = _panel.GetComponent<Image>();
            _panelImage.raycastTarget = false;

            _accentBar = UIFactory.CreateImage(_panel, "AccentBar", 0f, 0f, 4f, 100f, Palette.Accent);
            _accentBar.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            _accentBar.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            _accentBar.rectTransform.pivot = new Vector2(0.5f, 0.5f);

            _title = UIFactory.CreateText(_panel, "Title", "PERFORMANCE", 22, Palette.Accent, TextAnchor.MiddleLeft,
                0f, 0f, 220f, HeaderH, true);
            _title.rectTransform.anchorMin = new Vector2(0f, 1f);
            _title.rectTransform.anchorMax = new Vector2(0f, 1f);
            _title.rectTransform.pivot = new Vector2(0f, 0.5f);
            _title.rectTransform.anchoredPosition = new Vector2(Pad, -Pad - HeaderH * 0.5f);

            _subtitle = UIFactory.CreateText(_panel, "Subtitle", "120 SAMPLES", 13, Palette.TextDim, TextAnchor.MiddleRight,
                0f, 0f, 140f, HeaderH, true);
            _subtitle.rectTransform.anchorMin = new Vector2(1f, 1f);
            _subtitle.rectTransform.anchorMax = new Vector2(1f, 1f);
            _subtitle.rectTransform.pivot = new Vector2(1f, 0.5f);
            _subtitle.rectTransform.anchoredPosition = new Vector2(-Pad, -Pad - HeaderH * 0.5f);

            _empty = UIFactory.CreateText(_panel, "Empty", "NO GRAPHS ENABLED\nENABLE ONE IN THE GRAPHS TAB", 15, Palette.TextDim,
                TextAnchor.MiddleCenter, 0f, 0f, GraphWidth, 44f, true);
            _empty.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            _empty.rectTransform.anchoredPosition = new Vector2(0f, -HeaderH * 0.5f);
            _empty.gameObject.SetActive(false);

            _graphs[0] = CreateGraph("FPS", "FPS", 72f);
            _graphs[1] = CreateGraph("FT", "FRAME TIME", 16.7f);
            _graphs[2] = CreateGraph("PING", "PING", 100f);

            _root.gameObject.SetActive(false);
            _visible = false;
            _layoutHash = -1;
            Rebuild(camera);
        }

        private GraphView CreateGraph(string id, string label, float initialMax)
        {
            var graph = new GraphView();
            graph.Id = id;
            graph.LabelText = label;
            graph.ScaleMax = initialMax;

            graph.Root = new GameObject("Graph_" + id, typeof(RectTransform)).GetComponent<RectTransform>();
            graph.Root.SetParent(_panel, false);
            graph.Root.anchorMin = new Vector2(0f, 1f);
            graph.Root.anchorMax = new Vector2(0f, 1f);
            graph.Root.pivot = new Vector2(0f, 1f);
            graph.Root.sizeDelta = new Vector2(GraphWidth, RowH);

            graph.Label = UIFactory.CreateText(graph.Root, "Label", label, 15, Palette.Label, TextAnchor.MiddleLeft,
                0f, 0f, 180f, 20f, true);
            graph.Label.rectTransform.anchorMin = new Vector2(0f, 1f);
            graph.Label.rectTransform.anchorMax = new Vector2(0f, 1f);
            graph.Label.rectTransform.pivot = new Vector2(0f, 0.5f);
            graph.Label.rectTransform.anchoredPosition = new Vector2(0f, -10f);

            graph.Value = UIFactory.CreateText(graph.Root, "Value", "N/A", 15, Palette.Value, TextAnchor.MiddleRight,
                0f, 0f, 120f, 20f, true);
            graph.Value.rectTransform.anchorMin = new Vector2(1f, 1f);
            graph.Value.rectTransform.anchorMax = new Vector2(1f, 1f);
            graph.Value.rectTransform.pivot = new Vector2(1f, 0.5f);
            graph.Value.rectTransform.anchoredPosition = new Vector2(0f, -10f);

            graph.Image = UIFactory.CreateRawImage(graph.Root, "Plot", 0f, 0f, GraphWidth, GraphHeight, Color.white);
            graph.Image.rectTransform.anchorMin = new Vector2(0f, 1f);
            graph.Image.rectTransform.anchorMax = new Vector2(0f, 1f);
            graph.Image.rectTransform.pivot = new Vector2(0f, 1f);
            graph.Image.rectTransform.anchoredPosition = new Vector2(0f, -24f);

            graph.Texture = new Texture2D(GraphWidth, GraphHeight, TextureFormat.RGBA32, false);
            graph.Texture.name = "GVRMetrics_Graph_" + id;
            graph.Texture.filterMode = FilterMode.Bilinear;
            graph.Texture.wrapMode = TextureWrapMode.Clamp;
            graph.Pixels = new Color32[GraphWidth * GraphHeight];
            graph.Values = new float[SampleCount];
            graph.Count = 0;
            graph.Image.texture = graph.Texture;

            ClearTexture(graph);
            graph.Texture.SetPixels32(graph.Pixels);
            graph.Texture.Apply(false);

            return graph;
        }

        public void Tick(Camera camera, bool force)
        {
            if (_root == null)
            {
                return;
            }

            bool shouldShow = _settings.Data.Graphs && _settings.Data.OverlayEnabled;
            if (shouldShow != _visible)
            {
                _visible = shouldShow;
                _root.gameObject.SetActive(shouldShow);
            }

            if (!shouldShow)
            {
                return;
            }

            int hash = LayoutHash();
            if (hash != _layoutHash)
            {
                _layoutHash = hash;
                Rebuild(camera);
            }

            float now = Time.unscaledTime;
            if (force || now >= _nextSample)
            {
                _nextSample = now + 0.1f;
                Sample();
                RedrawAll();
            }

            UpdateTransform(camera);
        }

        private int LayoutHash()
        {
            unchecked
            {
                int hash = 17;
                hash = hash * 31 + (_settings.Data.GraphFps ? 1 : 0);
                hash = hash * 31 + (_settings.Data.GraphFrameTime ? 1 : 0);
                hash = hash * 31 + (_settings.Data.GraphPing ? 1 : 0);
                return hash;
            }
        }

        private void Rebuild(Camera camera)
        {
            bool fps = _settings.Data.GraphFps;
            bool frameTime = _settings.Data.GraphFrameTime;
            bool ping = _settings.Data.GraphPing;
            int active = (fps ? 1 : 0) + (frameTime ? 1 : 0) + (ping ? 1 : 0);
            bool hasGraphs = active > 0;

            float contentH = hasGraphs ? active * RowH : 44f;
            float panelW = Pad * 2f + GraphWidth;
            float panelH = Pad * 2f + HeaderH + contentH;
            _root.sizeDelta = new Vector2(panelW, panelH);
            _panel.sizeDelta = new Vector2(panelW, panelH);
            _panelImage.color = new Color(0.015f, 0.022f, 0.032f, Mathf.Clamp(_settings.Data.BgOpacity, 0f, 1f));
            _title.rectTransform.anchoredPosition = new Vector2(Pad, -Pad - HeaderH * 0.5f);
            _subtitle.rectTransform.anchoredPosition = new Vector2(-Pad, -Pad - HeaderH * 0.5f);
            _empty.gameObject.SetActive(!hasGraphs);
            _accentBar.rectTransform.anchoredPosition = new Vector2(2f, 0f);
            _accentBar.rectTransform.sizeDelta = new Vector2(4f, panelH - 8f);

            int index = 0;
            for (int i = 0; i < _graphs.Length; i++)
            {
                GraphView graph = _graphs[i];
                bool on = (i == 0 && fps) || (i == 1 && frameTime) || (i == 2 && ping);
                graph.Root.gameObject.SetActive(on);
                if (!on)
                {
                    continue;
                }

                graph.Root.anchoredPosition = new Vector2(Pad, -Pad - HeaderH - index * RowH);
                index++;
            }

            _root.localScale = Vector3.one * (0.001f * Mathf.Clamp(_settings.Data.GraphScale, 0.5f, 2f));
            _layoutHash = LayoutHash();
            UIFactory.SetShadow(_title, _settings.Data.Shadow);
            UIFactory.SetShadow(_subtitle, _settings.Data.Shadow);
            UIFactory.SetShadow(_empty, _settings.Data.Shadow);
            for (int i = 0; i < _graphs.Length; i++)
            {
                UIFactory.SetShadow(_graphs[i].Label, _settings.Data.Shadow);
                UIFactory.SetShadow(_graphs[i].Value, _settings.Data.Shadow);
            }

            UpdateTransform(camera);
        }

        private void Sample()
        {
            float fps = _collector.CurrentFps;
            float frameTime = _collector.CurrentFrameTime;
            int ping = -1;
            if (_settings.Data.GraphPing)
            {
                try
                {
                    if (NetworkSystem.Instance != null && NetworkSystem.Instance.InRoom)
                    {
                        ping = PhotonNetwork.GetPing();
                    }
                }
                catch
                {
                    ping = -1;
                }
            }

            if (_settings.Data.GraphFps)
            {
                AddSample(_graphs[0], fps > 0f ? fps : 0f);
            }
            if (_settings.Data.GraphFrameTime)
            {
                AddSample(_graphs[1], frameTime > 0f ? frameTime : 0f);
            }
            if (_settings.Data.GraphPing)
            {
                AddSample(_graphs[2], ping >= 0 ? ping : 0f);
            }

            _graphs[0].Value.text = fps > 0f ? Mathf.RoundToInt(fps) + " FPS" : "N/A";
            _graphs[1].Value.text = frameTime > 0f ? frameTime.ToString("0.0") + " MS" : "N/A";
            _graphs[2].Value.text = ping >= 0 ? ping + " MS" : "N/A";

            _graphs[0].Value.color = ColorForFps(fps);
            _graphs[1].Value.color = ColorForFrameTime(frameTime);
            _graphs[2].Value.color = ColorForPing(ping);
        }

        private static void AddSample(GraphView graph, float value)
        {
            if (graph.Count < SampleCount)
            {
                graph.Values[graph.Count] = value;
                graph.Count++;
            }
            else
            {
                Array.Copy(graph.Values, 1, graph.Values, 0, SampleCount - 1);
                graph.Values[SampleCount - 1] = value;
            }

            float floor = graph.Id == "FPS" ? 72f : (graph.Id == "FT" ? 16.7f : 100f);
            graph.ScaleMax = Mathf.Max(floor, Mathf.Max(value * 1.12f, graph.ScaleMax * 0.998f));
        }

        private void RedrawAll()
        {
            for (int i = 0; i < _graphs.Length; i++)
            {
                GraphView graph = _graphs[i];
                if (graph.Root.gameObject.activeSelf)
                {
                    Redraw(graph);
                }
            }
        }

        private static void ClearTexture(GraphView graph)
        {
            for (int i = 0; i < graph.Pixels.Length; i++)
            {
                graph.Pixels[i] = new Color32(0, 0, 0, 0);
            }
        }

        private static void Redraw(GraphView graph)
        {
            ClearTexture(graph);

            Color32 grid = new Color32(44, 58, 70, 90);
            for (int gx = 0; gx <= 6; gx++)
            {
                int x = Mathf.Clamp(Mathf.RoundToInt((GraphWidth - 1) * (gx / 6f)), 0, GraphWidth - 1);
                for (int y = 0; y < GraphHeight; y++)
                {
                    graph.Pixels[y * GraphWidth + x] = grid;
                }
            }
            for (int gy = 0; gy <= 4; gy++)
            {
                int y = Mathf.Clamp(Mathf.RoundToInt((GraphHeight - 1) * (gy / 4f)), 0, GraphHeight - 1);
                for (int x = 0; x < GraphWidth; x++)
                {
                    graph.Pixels[y * GraphWidth + x] = grid;
                }
            }

            if (graph.Count < 1)
            {
                graph.Texture.SetPixels32(graph.Pixels);
                graph.Texture.Apply(false);
                return;
            }

            float latest = graph.Values[graph.Count - 1];
            Color32 line = ToColor32(ColorForGraph(graph, latest));
            Color32 fill = new Color32(line.r, line.g, line.b, 38);
            float scale = Mathf.Max(0.0001f, graph.ScaleMax);
            float step = (GraphWidth - 1) / (float)(SampleCount - 1);
            int startIndex = SampleCount - graph.Count;

            int prevX = -1;
            int prevY = -1;
            for (int i = 0; i < graph.Count; i++)
            {
                float value = graph.Values[i];
                float norm = Mathf.Clamp01(value / scale);
                int x = Mathf.Clamp(Mathf.RoundToInt((startIndex + i) * step), 0, GraphWidth - 1);
                int y = Mathf.Clamp(Mathf.RoundToInt(norm * (GraphHeight - 3)) + 1, 1, GraphHeight - 2);

                for (int fy = 0; fy < y; fy++)
                {
                    graph.Pixels[fy * GraphWidth + x] = fill;
                }

                if (prevX >= 0)
                {
                    DrawLine(graph.Pixels, prevX, prevY, x, y, line);
                }
                else
                {
                    graph.Pixels[y * GraphWidth + x] = line;
                }

                prevX = x;
                prevY = y;
            }

            graph.Texture.SetPixels32(graph.Pixels);
            graph.Texture.Apply(false);
        }

        private static void DrawLine(Color32[] pixels, int x0, int y0, int x1, int y1, Color32 color)
        {
            int dx = Mathf.Abs(x1 - x0);
            int dy = Mathf.Abs(y1 - y0);
            int sx = x0 < x1 ? 1 : -1;
            int sy = y0 < y1 ? 1 : -1;
            int err = dx - dy;

            while (true)
            {
                if (x0 >= 0 && x0 < GraphWidth && y0 >= 0 && y0 < GraphHeight)
                {
                    pixels[y0 * GraphWidth + x0] = color;
                }

                if (x0 == x1 && y0 == y1)
                {
                    break;
                }

                int e2 = err * 2;
                if (e2 > -dy)
                {
                    err -= dy;
                    x0 += sx;
                }
                if (e2 < dx)
                {
                    err += dx;
                    y0 += sy;
                }
            }
        }

        private static Color ColorForGraph(GraphView graph, float value)
        {
            if (graph.Id == "FPS")
            {
                return ColorForFps(value);
            }
            if (graph.Id == "FT")
            {
                return ColorForFrameTime(value);
            }
            return ColorForPing(Mathf.RoundToInt(value));
        }

        private static Color ColorForFps(float fps)
        {
            if (fps <= 0f)
            {
                return Palette.Muted;
            }
            return fps >= 72f ? Palette.Green : (fps >= 45f ? Palette.Yellow : Palette.Red);
        }

        private static Color ColorForFrameTime(float ms)
        {
            if (ms <= 0f)
            {
                return Palette.Muted;
            }

            float hz = HardwareInfo.GetRefreshRate();
            float target = hz > 0f ? 1000f / hz : 13.9f;
            return ms <= target * 1.15f ? Palette.Green : (ms <= target * 1.6f ? Palette.Yellow : Palette.Red);
        }

        private static Color ColorForPing(int ping)
        {
            if (ping < 0)
            {
                return Palette.Muted;
            }
            return ping <= 60 ? Palette.Green : (ping <= 120 ? Palette.Yellow : Palette.Red);
        }

        private static Color32 ToColor32(Color color)
        {
            return new Color32(
                (byte)Mathf.Clamp(Mathf.RoundToInt(color.r * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(color.g * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(color.b * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(color.a * 255f), 0, 255));
        }

        public void UpdateTransform(Camera camera)
        {
            if (_root == null || camera == null)
            {
                return;
            }

            Vector3 desired;
            RectTransform hud = _overlay != null ? _overlay.Root : null;
            if (hud != null)
            {
                // SPACE keeps the HUD on a world bearing, so the graph must follow
                // it in world space instead of the camera-local layout below.
                if (string.Equals(_settings.Data.Anchor, "SPACE", StringComparison.OrdinalIgnoreCase))
                {
                    float worldHudHeight = hud.sizeDelta.y * hud.lossyScale.y;
                    float worldGraphHeight = _root.sizeDelta.y * _root.localScale.y;
                    const float worldGap = 0.035f;
                    Vector3 world = hud.position -
                                    hud.up * (worldHudHeight * 0.5f + worldGap + worldGraphHeight * 0.5f);
                    if ((_root.position - world).sqrMagnitude < 0.00000004f)
                    {
                        return;
                    }

                    _root.position = world;
                    _root.rotation = hud.rotation;
                    return;
                }

                Vector3 hudPosition = hud.localPosition;
                float hudHeight = hud.sizeDelta.y * hud.localScale.y;
                float graphHeight = _root.sizeDelta.y * _root.localScale.y;
                float graphWidth = _root.sizeDelta.x * _root.localScale.x;
                const float gap = 0.035f;
                const float margin = 0.04f;

                float depth = Mathf.Max(0.5f, hudPosition.z);
                float halfH = Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * depth;
                float halfW = halfH * camera.aspect;
                float minY = -halfH + margin + graphHeight * 0.5f;
                float maxY = halfH - margin - graphHeight * 0.5f;

                float belowY = hudPosition.y - hudHeight * 0.5f - gap - graphHeight * 0.5f;
                float aboveY = hudPosition.y + hudHeight * 0.5f + gap + graphHeight * 0.5f;
                float y;
                if (belowY >= minY)
                {
                    y = belowY;
                }
                else if (aboveY <= maxY)
                {
                    y = aboveY;
                }
                else
                {
                    y = Mathf.Clamp(belowY, minY, maxY);
                }

                float x = Mathf.Clamp(hudPosition.x,
                    -halfW + margin + graphWidth * 0.5f,
                    halfW - margin - graphWidth * 0.5f);
                desired = new Vector3(x, y, depth);
            }
            else
            {
                float distance = Mathf.Clamp(_settings.Data.Distance, 0.10f, 4f);
                float halfH = Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * distance;
                float halfW = halfH * camera.aspect;
                float panelW = _root.sizeDelta.x * _root.localScale.x;
                float panelH = _root.sizeDelta.y * _root.localScale.y;
                const float margin = 0.04f;
                desired = new Vector3(
                    halfW - margin - panelW * 0.5f,
                    -halfH + margin + panelH * 0.5f,
                    distance);
            }

            if ((_root.localPosition - desired).sqrMagnitude < 0.00000004f)
            {
                return;
            }

            _root.localPosition = desired;
            _root.localRotation = Quaternion.identity;
        }

        public void Clear()
        {
            for (int i = 0; i < _graphs.Length; i++)
            {
                GraphView graph = _graphs[i];
                if (graph == null)
                {
                    continue;
                }
                graph.Count = 0;
                graph.ScaleMax = graph.Id == "FPS" ? 72f : (graph.Id == "FT" ? 16.7f : 100f);
                if (graph.Texture != null)
                {
                    ClearTexture(graph);
                    graph.Texture.SetPixels32(graph.Pixels);
                    graph.Texture.Apply(false);
                }
            }
        }

        public void RefreshAppearance(Camera camera)
        {
            if (_root == null)
            {
                return;
            }
            _panelImage.color = new Color(0.015f, 0.022f, 0.032f, Mathf.Clamp(_settings.Data.BgOpacity, 0f, 1f));
            _root.localScale = Vector3.one * (0.001f * Mathf.Clamp(_settings.Data.GraphScale, 0.5f, 2f));
            UIFactory.SetShadow(_title, _settings.Data.Shadow);
            UIFactory.SetShadow(_subtitle, _settings.Data.Shadow);
            UIFactory.SetShadow(_empty, _settings.Data.Shadow);
            for (int i = 0; i < _graphs.Length; i++)
            {
                if (_graphs[i] != null)
                {
                    UIFactory.SetShadow(_graphs[i].Label, _settings.Data.Shadow);
                    UIFactory.SetShadow(_graphs[i].Value, _settings.Data.Shadow);
                }
            }
            UpdateTransform(camera);
        }

        public void Dispose()
        {
            for (int i = 0; i < _graphs.Length; i++)
            {
                if (_graphs[i] != null && _graphs[i].Texture != null)
                {
                    UnityEngine.Object.Destroy(_graphs[i].Texture);
                    _graphs[i].Texture = null;
                }
            }

            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root.gameObject);
                _root = null;
            }
        }

        private sealed class GraphView
        {
            public string Id;
            public string LabelText;
            public RectTransform Root;
            public Text Label;
            public Text Value;
            public RawImage Image;
            public Texture2D Texture;
            public Color32[] Pixels;
            public float[] Values;
            public int Count;
            public float ScaleMax;
        }
    }
}
