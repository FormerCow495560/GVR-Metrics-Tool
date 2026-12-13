using System;
using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;
using UnityEngine.UI;

namespace GVRMetrics
{
    public sealed class GraphPanel
    {
        private const int MaxSampleBuffer = 200;
        private const int GraphWidth = 300;
        private const int GraphHeight = 40;
        private const float Pad = 12f;
        private const float HeaderH = 30f;
        private const float RowH = 68f;

        private float _pad = Pad;
        private float _headerH = HeaderH;
        private float _rowH = RowH;
        private float _graphW = GraphWidth;
        private float _graphH = GraphHeight;
        private float _effectiveScale = 1f;
        private float _rasterScale = 1f;
        private int _titleFont = 22;
        private int _subtitleFont = 13;
        private int _labelFont = 15;
        private int _valueFont = 15;
        private int _emptyFont = 15;

        private readonly Settings _settings;
        private readonly MetricsCollector _collector;
        private readonly OverlayView _overlay;
        private readonly GraphView[] _graphs = new GraphView[9];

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

            // Instanced to the main overlay: the graph canvas is a child
            // of the HUD root, so it inherits the HUD transform, anchor
            // mode and reference scale in every mode and can never drift
            // or overlap independently at low distances.
            Transform graphParent = _overlay != null && _overlay.Root != null
                ? (Transform)_overlay.Root
                : camera.transform;
            _canvas = UIFactory.CreateCanvas("GVRMetrics_Graphs", graphParent, new Vector2(100f, 100f), 1f, 210);
            _canvas.worldCamera = camera;
            _root = (RectTransform)_canvas.transform;
            _root.localRotation = Quaternion.identity;
            ComputeGraphMetrics();

            _panel = UIFactory.CreatePanel(_root, "Panel", new Vector2(100f, 100f), Vector2.zero, Color.black, true);
            _panelImage = _panel.GetComponent<Image>();
            _panelImage.raycastTarget = false;

            _accentBar = UIFactory.CreateImage(_panel, "AccentBar", 0f, 0f, 4f, 100f, Palette.Accent);
            _accentBar.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            _accentBar.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            _accentBar.rectTransform.pivot = new Vector2(0.5f, 0.5f);

            _title = UIFactory.CreateText(_panel, "Title", "PERFORMANCE", _titleFont, Palette.Accent, TextAnchor.MiddleLeft,
                0f, 0f, 220f * _effectiveScale, _headerH, true);
            _title.rectTransform.anchorMin = new Vector2(0f, 1f);
            _title.rectTransform.anchorMax = new Vector2(0f, 1f);
            _title.rectTransform.pivot = new Vector2(0f, 0.5f);
            _title.material = UIFactory.FontMaterialGraph;
            _title.rectTransform.anchoredPosition = new Vector2(_pad, -_pad - _headerH * 0.5f);

            _subtitle = UIFactory.CreateText(_panel, "Subtitle", "120 SAMPLES", _subtitleFont, Palette.TextDim, TextAnchor.MiddleRight,
                0f, 0f, 140f * _effectiveScale, _headerH, true);
            _subtitle.rectTransform.anchorMin = new Vector2(1f, 1f);
            _subtitle.rectTransform.anchorMax = new Vector2(1f, 1f);
            _subtitle.rectTransform.pivot = new Vector2(1f, 0.5f);
            _subtitle.material = UIFactory.FontMaterialGraph;
            _subtitle.rectTransform.anchoredPosition = new Vector2(-_pad, -_pad - _headerH * 0.5f);

            _empty = UIFactory.CreateText(_panel, "Empty", "NO GRAPHS ENABLED\nENABLE ONE IN THE GRAPHS TAB", _emptyFont, Palette.TextDim,
                TextAnchor.MiddleCenter, 0f, 0f, _graphW, 44f * _effectiveScale, true);
            _empty.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            _empty.material = UIFactory.FontMaterialGraph;
            _empty.rectTransform.anchoredPosition = new Vector2(0f, -_headerH * 0.5f);
            _empty.gameObject.SetActive(false);

            _graphs[0] = CreateGraph("FPS", "FPS", 72f);
            _graphs[1] = CreateGraph("FT", "FRAME TIME", 16.7f);
            _graphs[2] = CreateGraph("PING", "PING", 100f);
            _graphs[3] = CreateGraph("GFT", "GPU TIME", 16.7f);
            _graphs[4] = CreateGraph("CFT", "CPU TIME", 16.7f);
            _graphs[5] = CreateGraph("VEL", "VELOCITY", 10f);
            _graphs[6] = CreateGraph("GC", "GC ALLOC", 128f);
            _graphs[7] = CreateGraph("CPU", "CPU USE", 100f);
            _graphs[8] = CreateGraph("GPU", "GPU USE", 100f);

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
            graph.Floor = initialMax;

            graph.Root = new GameObject("Graph_" + id, typeof(RectTransform)).GetComponent<RectTransform>();
            graph.Root.SetParent(_panel, false);
            graph.Root.anchorMin = new Vector2(0f, 1f);
            graph.Root.anchorMax = new Vector2(0f, 1f);
            graph.Root.pivot = new Vector2(0f, 1f);
            graph.Root.sizeDelta = new Vector2(_graphW, _rowH);

            graph.Label = UIFactory.CreateText(graph.Root, "Label", label, _labelFont, Palette.Label, TextAnchor.MiddleLeft,
                0f, 0f, 180f * _effectiveScale, 20f * _effectiveScale, true);
            graph.Label.rectTransform.anchorMin = new Vector2(0f, 1f);
            graph.Label.rectTransform.anchorMax = new Vector2(0f, 1f);
            graph.Label.rectTransform.pivot = new Vector2(0f, 0.5f);
            graph.Label.material = UIFactory.FontMaterialGraph;
            graph.Label.rectTransform.anchoredPosition = new Vector2(0f, -10f * _effectiveScale);

            graph.Value = UIFactory.CreateText(graph.Root, "Value", "N/A", _valueFont, Palette.Value, TextAnchor.MiddleRight,
                0f, 0f, 120f * _effectiveScale, 20f * _effectiveScale, true);
            graph.Value.rectTransform.anchorMin = new Vector2(1f, 1f);
            graph.Value.rectTransform.anchorMax = new Vector2(1f, 1f);
            graph.Value.rectTransform.pivot = new Vector2(1f, 0.5f);
            graph.Value.material = UIFactory.FontMaterialGraph;
            graph.Value.rectTransform.anchoredPosition = new Vector2(0f, -10f * _effectiveScale);

            graph.Image = UIFactory.CreateRawImage(graph.Root, "Plot", 0f, 0f, _graphW, _graphH, Color.white);
            graph.Image.rectTransform.anchorMin = new Vector2(0f, 1f);
            graph.Image.rectTransform.anchorMax = new Vector2(0f, 1f);
            graph.Image.rectTransform.pivot = new Vector2(0f, 1f);
            graph.Image.rectTransform.anchoredPosition = new Vector2(0f, -24f * _effectiveScale);

            graph.Texture = new Texture2D(GraphWidth, GraphHeight, TextureFormat.RGBA32, false);
            graph.Texture.name = "GVRMetrics_Graph_" + id;
            graph.Texture.filterMode = FilterMode.Bilinear;
            graph.Texture.wrapMode = TextureWrapMode.Clamp;
            graph.Pixels = new Color32[GraphWidth * GraphHeight];
            graph.Values = new float[MaxSampleBuffer];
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
                if (shouldShow && _settings.TextEffect == 2)
                {
                    ReapplyTextEffects();
                }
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

        private void ReapplyTextEffects()
        {
            float units = _rasterScale * Mathf.Clamp(_settings.Data.Distance, 0.10f, 4f);
            int mode = _settings.TextEffect;

            if (_title != null) UIFactory.ApplyTextEffect(_title, mode, units);
            if (_subtitle != null) UIFactory.ApplyTextEffect(_subtitle, mode, units);
            if (_empty != null) UIFactory.ApplyTextEffect(_empty, mode, units);

            for (int i = 0; i < _graphs.Length; i++)
            {
                if (_graphs[i] == null)
                {
                    continue;
                }
                if (_graphs[i].Label != null) UIFactory.ApplyTextEffect(_graphs[i].Label, mode, units);
                if (_graphs[i].Value != null) UIFactory.ApplyTextEffect(_graphs[i].Value, mode, units);
            }
        }

        private int LayoutHash()
        {
            unchecked
            {
                int hash = 17;
                hash = hash * 31 + (_settings.Data.GraphFps ? 1 : 0);
                hash = hash * 31 + (_settings.Data.GraphFrameTime ? 1 : 0);
                hash = hash * 31 + (_settings.Data.GraphPing ? 1 : 0);
                hash = hash * 31 + (_settings.Data.GraphGpuFrameTime ? 1 : 0);
                hash = hash * 31 + (_settings.Data.GraphCpuFrameTime ? 1 : 0);
                hash = hash * 31 + (_settings.Data.GraphVelocity ? 1 : 0);
                hash = hash * 31 + (_settings.Data.GraphGcAllocation ? 1 : 0);
                hash = hash * 31 + (_settings.Data.GraphCpuUsage ? 1 : 0);
                hash = hash * 31 + (_settings.Data.GraphGpuUsage ? 1 : 0);
                hash = hash * 31 + Mathf.RoundToInt(Mathf.Clamp(_settings.Data.TextScale, 0.1f, 4f) * 100f);
                hash = hash * 31 + Mathf.RoundToInt(Mathf.Clamp(_settings.Data.GraphScale, 0.5f, 2f) * 100f);
                hash = hash * 31 + SampleCapacity();
                hash = hash * 31 + Mathf.Clamp(_settings.Data.MaxGraphsPerColumn <= 0 ? 3 : _settings.Data.MaxGraphsPerColumn, 1, 5);
                hash = hash * 31 + (_settings.Data.ShowHeader ? 1 : 0);
                return hash;
            }
        }

        private int SampleCapacity()
        {
            int samples = _settings.Data.GraphSamples;
            if (samples <= 0)
            {
                samples = 120;
            }
            return Mathf.Clamp(samples, 50, 200);
        }

        // Scale relative to the HUD root (the graph canvas is its child):
        // HUD root scale carries PixelPerfect(1m)/HUD-raster, so the
        // graph root carries HUD-raster/graph-raster to land on its own
        // raster-corrected size.
        private float GraphLocalScale()
        {
            float hudRaster = _overlay != null ? _overlay.RasterScale : 1f;
            return hudRaster / Mathf.Max(0.0001f, _rasterScale);
        }

        // SCALE is the total overlay scale, so the graph panel's base
        // size follows it and GRAPH SCALE then zooms the graphs on top.
        // Like the HUD, the effective magnification is SCALE x GRAPH
        // SCALE; the layout is built at that magnification times a
        // raster factor that pins the atlas at ~32px, and the root
        // scale divides it back out. At magnification 1 (SCALE 1,
        // GRAPH SCALE 1) glyphs are minified ~2x from a clean raster
        // instead of magnified from a 15px one.
        private float UserScale()
        {
            return Mathf.Clamp(_settings.Data.TextScale, 0.10f, 4f);
        }

        private static int SnapFont(float size)
        {
            return Mathf.Max(4, Mathf.RoundToInt(size / 4f) * 4);
        }

        private void ComputeGraphMetrics()
        {
            float magnification = UserScale() * Mathf.Clamp(_settings.Data.GraphScale, 0.5f, 2f);
            _rasterScale = Mathf.Clamp(32f / Mathf.Max(0.01f, 15f * magnification), 1f, 6f);
            _effectiveScale = magnification * _rasterScale;

            _titleFont = SnapFont(22f * _effectiveScale);
            _subtitleFont = SnapFont(13f * _effectiveScale);
            _labelFont = SnapFont(15f * _effectiveScale);
            _valueFont = SnapFont(15f * _effectiveScale);
            _emptyFont = SnapFont(15f * _effectiveScale);

            _pad = Mathf.Round(Pad * _effectiveScale);
            _headerH = Mathf.Max(Mathf.Round(HeaderH * _effectiveScale), Mathf.CeilToInt(_titleFont * 1.25f));
            _rowH = Mathf.Max(Mathf.Round(RowH * _effectiveScale),
                Mathf.CeilToInt(_valueFont * 1.25f) + Mathf.Max(1f, Mathf.Round(48f * _effectiveScale)));
            _graphW = Mathf.Max(1f, Mathf.Round(GraphWidth * _effectiveScale));
            _graphH = Mathf.Max(1f, Mathf.Round(GraphHeight * _effectiveScale));

            UIFactory.EnsureFontCharactersAtSize(_titleFont);
            UIFactory.EnsureFontCharactersAtSize(_subtitleFont);
            UIFactory.EnsureFontCharactersAtSize(_labelFont);
            UIFactory.EnsureFontCharactersAtSize(_valueFont);
            UIFactory.EnsureFontCharactersAtSize(_emptyFont);
        }

        private bool[] GraphEnabledFlags()
        {
            return new[]
            {
                _settings.Data.GraphFps,
                _settings.Data.GraphFrameTime,
                _settings.Data.GraphPing,
                _settings.Data.GraphGpuFrameTime,
                _settings.Data.GraphCpuFrameTime,
                _settings.Data.GraphVelocity,
                _settings.Data.GraphGcAllocation,
                _settings.Data.GraphCpuUsage,
                _settings.Data.GraphGpuUsage
            };
        }

        private void Rebuild(Camera camera)
        {
            ComputeGraphMetrics();

            bool[] enabled = GraphEnabledFlags();
            int active = 0;
            for (int i = 0; i < enabled.Length; i++)
            {
                if (enabled[i])
                {
                    active++;
                }
            }
            bool hasGraphs = active > 0;

            int maxPerColumn = Mathf.Clamp(
                _settings.Data.MaxGraphsPerColumn <= 0 ? 3 : _settings.Data.MaxGraphsPerColumn, 1, 5);
            int columns = hasGraphs ? Mathf.CeilToInt(active / (float)maxPerColumn) : 1;
            int rowsFirstColumn = hasGraphs ? Mathf.Min(active, maxPerColumn) : 0;
            float columnGap = Mathf.Round(10f * _effectiveScale);
            float headerEff = _settings.Data.ShowHeader ? _headerH : 0f;

            float contentH = hasGraphs ? rowsFirstColumn * _rowH : Mathf.Round(44f * _effectiveScale);
            float panelW = _pad * 2f + columns * _graphW + (columns > 1 ? (columns - 1) * columnGap : 0f);
            float panelH = _pad * 2f + headerEff + contentH;
            _root.sizeDelta = new Vector2(panelW, panelH);
            _panel.sizeDelta = new Vector2(panelW, panelH);
            _panelImage.color = new Color(0.015f, 0.022f, 0.032f, Mathf.Clamp(_settings.Data.BgOpacity, 0f, 1f));

            // HEADER off also hides the graph title, the samples
            // subtitle and the accent bar, and collapses the header gap.
            _title.gameObject.SetActive(_settings.Data.ShowHeader);
            _subtitle.gameObject.SetActive(_settings.Data.ShowHeader);
            _accentBar.gameObject.SetActive(_settings.Data.ShowHeader);

            _title.fontSize = _titleFont;
            _title.rectTransform.sizeDelta = new Vector2(220f * _effectiveScale, _headerH);
            _title.rectTransform.anchoredPosition = new Vector2(_pad, -_pad - headerEff * 0.5f);
            _subtitle.fontSize = _subtitleFont;
            _subtitle.text = SampleCapacity() + " SAMPLES";
            _subtitle.rectTransform.sizeDelta = new Vector2(140f * _effectiveScale, _headerH);
            _subtitle.rectTransform.anchoredPosition = new Vector2(-_pad, -_pad - headerEff * 0.5f);

            _empty.fontSize = _emptyFont;
            _empty.rectTransform.sizeDelta = new Vector2(_graphW, Mathf.Round(44f * _effectiveScale));
            _empty.rectTransform.anchoredPosition = new Vector2(0f, -headerEff * 0.5f);
            _empty.gameObject.SetActive(!hasGraphs);

            _accentBar.rectTransform.anchoredPosition = new Vector2(Mathf.Round(2f * _effectiveScale), 0f);
            _accentBar.rectTransform.sizeDelta = new Vector2(Mathf.Max(1f, Mathf.Round(4f * _effectiveScale)), panelH - Mathf.Round(8f * _effectiveScale));

            int index = 0;
            for (int i = 0; i < _graphs.Length; i++)
            {
                GraphView graph = _graphs[i];
                bool on = i < enabled.Length && enabled[i];
                graph.Root.gameObject.SetActive(on);

                graph.Root.sizeDelta = new Vector2(_graphW, _rowH);
                graph.Label.fontSize = _labelFont;
                graph.Label.rectTransform.sizeDelta = new Vector2(180f * _effectiveScale, 20f * _effectiveScale);
                graph.Label.rectTransform.anchoredPosition = new Vector2(0f, -10f * _effectiveScale);
                graph.Value.fontSize = _valueFont;
                graph.Value.rectTransform.sizeDelta = new Vector2(120f * _effectiveScale, 20f * _effectiveScale);
                graph.Value.rectTransform.anchoredPosition = new Vector2(0f, -10f * _effectiveScale);
                graph.Image.rectTransform.sizeDelta = new Vector2(_graphW, _graphH);
                graph.Image.rectTransform.anchoredPosition = new Vector2(0f, -24f * _effectiveScale);

                if (!on)
                {
                    continue;
                }

                int col = index / maxPerColumn;
                int row = index % maxPerColumn;
                graph.Root.anchoredPosition = new Vector2(
                    _pad + col * (_graphW + columnGap),
                    -_pad - headerEff - row * _rowH);
                index++;
            }

            // Child of the HUD root: local scale only reconciles the two
            // raster factors. See GraphLocalScale.
            _root.localScale = Vector3.one * GraphLocalScale();
            UIFactory.SetOutlineWidth(UIFactory.FontMaterialGraph,
                _settings.TextEffect == 2
                    ? UIFactory.OutlineWidthFor(_rasterScale * Mathf.Clamp(_settings.Data.Distance, 0.10f, 4f), _valueFont)
                    : 0f);
            _layoutHash = LayoutHash();
            UIFactory.ApplyTextEffect(_title, _settings.TextEffect, _rasterScale * Mathf.Clamp(_settings.Data.Distance, 0.10f, 4f));
            UIFactory.ApplyTextEffect(_subtitle, _settings.TextEffect, _rasterScale * Mathf.Clamp(_settings.Data.Distance, 0.10f, 4f));
            UIFactory.ApplyTextEffect(_empty, _settings.TextEffect, _rasterScale * Mathf.Clamp(_settings.Data.Distance, 0.10f, 4f));
            for (int i = 0; i < _graphs.Length; i++)
            {
                UIFactory.ApplyTextEffect(_graphs[i].Label, _settings.TextEffect, _rasterScale * Mathf.Clamp(_settings.Data.Distance, 0.10f, 4f));
                UIFactory.ApplyTextEffect(_graphs[i].Value, _settings.TextEffect, _rasterScale * Mathf.Clamp(_settings.Data.Distance, 0.10f, 4f));
            }

            UpdateTransform(camera);
        }

        private void Sample()
        {
            bool[] enabled = GraphEnabledFlags();

            float fps = _collector.CurrentFps;
            float frameTime = _collector.CurrentFrameTime;
            float gpuTime = _collector.CurrentGpuFrameTime;
            float cpuTime = _collector.CurrentCpuFrameTime;
            float velocity = _collector.CurrentVelocity;
            float gcKb = _collector.CurrentGcKbPerFrame;
            bool gcValid = _collector.CurrentGcAllocationValid;
            float cpuUsage = enabled[7] ? HardwareStats.GetCpuUsage() : -1f;
            float gpuUsage = enabled[8] ? HardwareStats.GetGpuUsage() : -1f;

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

            if (enabled[0]) AddSample(_graphs[0], fps > 0f ? fps : 0f);
            if (enabled[1]) AddSample(_graphs[1], frameTime > 0f ? frameTime : 0f);
            if (enabled[2]) AddSample(_graphs[2], ping >= 0 ? ping : 0f);
            if (enabled[3]) AddSample(_graphs[3], gpuTime > 0f ? gpuTime : 0f);
            if (enabled[4]) AddSample(_graphs[4], cpuTime > 0f ? cpuTime : 0f);
            if (enabled[5]) AddSample(_graphs[5], velocity > 0f ? velocity : 0f);
            if (enabled[6]) AddSample(_graphs[6], gcValid ? gcKb : 0f);
            if (enabled[7]) AddSample(_graphs[7], cpuUsage >= 0f ? cpuUsage : 0f);
            if (enabled[8]) AddSample(_graphs[8], gpuUsage >= 0f ? gpuUsage : 0f);

            _graphs[0].Value.text = fps > 0f ? Mathf.RoundToInt(fps) + " FPS" : "N/A";
            _graphs[1].Value.text = frameTime > 0f ? frameTime.ToString("0.0") + " MS" : "N/A";
            _graphs[2].Value.text = ping >= 0 ? ping + " MS" : "N/A";
            _graphs[3].Value.text = gpuTime > 0f ? gpuTime.ToString("0.0") + " MS" : "N/A";
            _graphs[4].Value.text = cpuTime > 0f ? cpuTime.ToString("0.0") + " MS" : "N/A";
            _graphs[5].Value.text = velocity.ToString("0.0") + " M/S";
            _graphs[6].Value.text = gcValid ? gcKb.ToString("0.0") + " KB" : "N/A";
            _graphs[7].Value.text = cpuUsage >= 0f ? Mathf.RoundToInt(cpuUsage) + "%" : "N/A";
            _graphs[8].Value.text = gpuUsage >= 0f ? Mathf.RoundToInt(gpuUsage) + "%" : "N/A";

            _graphs[0].Value.color = ColorForFps(fps);
            _graphs[1].Value.color = ColorForFrameTime(frameTime);
            _graphs[2].Value.color = ColorForPing(ping);
            _graphs[3].Value.color = ColorForFrameTime(gpuTime);
            _graphs[4].Value.color = ColorForFrameTime(cpuTime);
            _graphs[5].Value.color = ColorForVelocity(velocity);
            _graphs[6].Value.color = ColorForGc(gcValid ? gcKb : -1f);
            _graphs[7].Value.color = ColorForPercent(cpuUsage);
            _graphs[8].Value.color = ColorForPercent(gpuUsage);
        }

        private void AddSample(GraphView graph, float value)
        {
            int capacity = SampleCapacity();
            if (graph.Count < capacity)
            {
                graph.Values[graph.Count] = value;
                graph.Count++;
            }
            else
            {
                int src = graph.Count - capacity + 1;
                Array.Copy(graph.Values, src, graph.Values, 0, capacity - 1);
                graph.Values[capacity - 1] = value;
                if (graph.Count > capacity)
                {
                    graph.Count = capacity;
                }
            }

            graph.ScaleMax = Mathf.Max(graph.Floor, Mathf.Max(value * 1.12f, graph.ScaleMax * 0.998f));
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

        private void Redraw(GraphView graph)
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
            int capacity = SampleCapacity();
            float step = (GraphWidth - 1) / (float)Mathf.Max(1, capacity - 1);
            int startIndex = capacity - graph.Count;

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
            switch (graph.Id)
            {
                case "FPS":
                    return ColorForFps(value);
                case "FT":
                case "GFT":
                case "CFT":
                    return ColorForFrameTime(value);
                case "VEL":
                    return ColorForVelocity(value);
                case "GC":
                    return ColorForGc(value);
                case "CPU":
                case "GPU":
                    return ColorForPercent(value);
                default:
                    return ColorForPing(Mathf.RoundToInt(value));
            }
        }

        private static Color ColorForVelocity(float velocity)
        {
            return velocity > 0.05f ? Palette.Cyan : Palette.Muted;
        }

        private static Color ColorForGc(float kbPerFrame)
        {
            if (kbPerFrame < 0f)
            {
                return Palette.Muted;
            }
            return kbPerFrame <= 64f ? Palette.Green : (kbPerFrame <= 256f ? Palette.Yellow : Palette.Red);
        }

        private static Color ColorForPercent(float percent)
        {
            if (percent < 0f)
            {
                return Palette.Muted;
            }
            float clamped = Mathf.Clamp(percent, 0f, 100f);
            return clamped < 50f ? Palette.Green : (clamped < 80f ? Palette.Yellow : Palette.Red);
        }

        private static Color ColorForFps(float fps)
        {
            if (fps <= 0f)
            {
                return Palette.Muted;
            }
            // Same absolute bands as the FPS/Hz metrics.
            int rounded = Mathf.RoundToInt(fps);
            return rounded <= 59 ? Palette.Red : (rounded <= 71 ? Palette.Yellow : Palette.Green);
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
            if (_root == null || camera == null || _overlay == null)
            {
                return;
            }

            RectTransform hud = _overlay.Root;
            if (hud == null)
            {
                return;
            }

            // Instanced to the HUD: the graph root is a child of the HUD
            // root, anchored directly below the HUD panel in HUD canvas
            // units. It inherits anchor mode, distance and scale from
            // the HUD, so it can never overlap it at low distances (the
            // old independent FOV-clamped placement could).
            if (_root.parent != hud)
            {
                _root.SetParent(hud, false);
            }

            float localScale = GraphLocalScale();
            Vector3 wantedScale = Vector3.one * localScale;
            if ((_root.localScale - wantedScale).sqrMagnitude > 0.0000000001f)
            {
                _root.localScale = wantedScale;
            }

            float hudH = hud.sizeDelta.y;
            float graphH = _root.sizeDelta.y * localScale;
            float gapHud = Mathf.Max(1f, Mathf.Round(14f * _effectiveScale)) * localScale;
            Vector2 anchored = new Vector2(0f, -(hudH * 0.5f + gapHud + graphH * 0.5f));
            if ((_root.anchoredPosition - anchored).sqrMagnitude > 0.0000001f)
            {
                _root.anchoredPosition = anchored;
            }

            if (_root.localRotation != Quaternion.identity)
            {
                _root.localRotation = Quaternion.identity;
            }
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
                graph.ScaleMax = graph.Floor;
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

            // Full rebuild: appearance changes (header visibility,
            // sample count, column limit, graph toggles) all flow
            // through the same layout path as Tick's hash rebuild.
            Rebuild(camera);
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
            public float Floor;
        }
    }
}
