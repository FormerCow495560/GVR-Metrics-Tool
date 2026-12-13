using System;
using System.Collections.Generic;
using GorillaLocomotion;
using UnityEngine;
using UnityEngine.UI;

namespace GVRMetrics
{
    public sealed class OverlayView
    {
        private const int MinMetricsPerColumn = 1;
        private const int MaxMetricsPerColumn = 20;
        private const int HardMaxColumns = 64;
        private const float Pad = 16f;
        private const float HeaderH = 36f;
        private const float FooterH = 24f;
        private const float RowH = 28f;
        private const float ColumnW = 380f;
        private const float ColumnGap = 8f;
        private const float LabelW = 126f;
        private const float ValueFont = 21f;
        private const float LabelFont = 20f;

        // The constants above are authored against a 1:1 canvas, where one
        // canvas unit is one eye-texture pixel. SCALE multiplies the whole
        // layout (panel, rows and font sizes together) instead of the
        // canvas scale, so glyphs are still rasterised at exactly the size
        // they are displayed at, at every scale.
        private float _layoutScale = 1f;
        private float _pad = Pad;
        private float _headerH = HeaderH;
        private float _footerH = FooterH;
        private float _rowH = RowH;
        private float _columnW = ColumnW;
        private float _columnGap = ColumnGap;
        private float _labelW = LabelW;
        private int _valueFont = (int)ValueFont;
        private int _labelFont = (int)LabelFont;
        private int _titleFont = 26;
        private int _summaryFont = 15;
        private int _footerFont = 14;
        private float _effectiveScale = 1f;
        private float _rasterScale = 1f;

        private readonly Settings _settings;
        private readonly MetricsCollector _collector;
        private readonly List<ColumnView> _columns = new List<ColumnView>();
        private readonly List<MetricId> _visible = new List<MetricId>();
        private readonly Dictionary<string, float> _textWidths = new Dictionary<string, float>();

        private Canvas _canvas;
        private RectTransform _root;
        private RectTransform _panel;
        private Image _panelImage;
        private Image _rule;
        private Text _title;
        private Text _summary;
        private Text _footer;
        private RectTransform _content;
        private int _columnsUsed = 1;
        private int _metricsPerColumn = 10;
        private float _nextRefresh;
        private float _toastUntil;
        private string _toast;
        private bool _dirty = true;
        private bool _shown = true;
        private int _lastMetricHash;
        private Vector3 _wristLocal;
        private float _wristScale;
        private bool _wristInitialized;
        private bool _lastWristRight;
        private string _lastAnchor;
        private Transform _cameraTransform;
        private bool _spaceCaptured;
        private float _spaceBearingYaw;
        private float _spaceBearingElevation;
        private float _spaceLastYawOffset;
        private float _spaceLastPitchOffset;

        public OverlayView(Settings settings, MetricsCollector collector)
        {
            _settings = settings;
            _collector = collector;
        }

        public RectTransform Root
        {
            get { return _root; }
        }

        // Canvas units per displayed pixel at the reference depth.
        // Attached children (the graph panel) need it to match scale.
        public float RasterScale
        {
            get { return _rasterScale; }
        }

        public bool IsBuilt
        {
            get { return _root != null; }
        }

        public void Build(Camera camera)
        {
            if (_root != null || camera == null)
            {
                return;
            }

            _cameraTransform = camera.transform;
            _layoutScale = UserScale();

            // A previous canvas may have been destroyed by Dispose(). Never
            // reuse its column/row objects: they are Unity-null now and any
            // access throws and aborts the rebuild.
            _columns.Clear();
            _columnsUsed = 1;
            _metricsPerColumn = 10;
            UpdateLayoutMetrics();

            _canvas = UIFactory.CreateCanvas("GVRMetrics_Overlay", camera.transform, new Vector2(100f, 100f), 1f, 200);
            _root = (RectTransform)_canvas.transform;
            _root.localRotation = Quaternion.identity;
            float initialDistance = Mathf.Clamp(_settings.Data.Distance, 0.10f, 4f);
            _root.localScale = Vector3.one * (UIFactory.PixelPerfectScale(camera, 1f) / _rasterScale);
            _root.localPosition = new Vector3(
                _settings.Data.OffsetX,
                _settings.Data.OffsetY,
                initialDistance);

            _panel = UIFactory.CreatePanel(_root, "Panel", new Vector2(100f, 100f), Vector2.zero, Color.black, true);
            _panelImage = _panel.GetComponent<Image>();
            _panelImage.raycastTarget = false;
            _panelImage.color = new Color(0.015f, 0.022f, 0.032f, Mathf.Clamp(_settings.Data.BgOpacity, 0f, 1f));

            _title = UIFactory.CreateText(_panel, "Title", "GVR METRICS", _titleFont, Palette.Accent, TextAnchor.MiddleLeft,
                0f, 0f, 300f * _layoutScale, _headerH, true);
            _title.rectTransform.anchorMin = new Vector2(0f, 1f);
            _title.rectTransform.anchorMax = new Vector2(0f, 1f);
            _title.rectTransform.pivot = new Vector2(0f, 0.5f);
            _title.fontStyle = FontStyle.Normal;
            _title.material = UIFactory.FontMaterialHud;

            _summary = UIFactory.CreateText(_panel, "Summary", "", _summaryFont, Palette.TextDim, TextAnchor.MiddleRight,
                0f, 0f, 360f * _layoutScale, _headerH, true);
            _summary.rectTransform.anchorMin = new Vector2(1f, 1f);
            _summary.rectTransform.anchorMax = new Vector2(1f, 1f);
            _summary.rectTransform.pivot = new Vector2(1f, 0.5f);
            _summary.material = UIFactory.FontMaterialHud;

            _rule = UIFactory.CreateImage(_panel, "Rule", 0f, 0f, 100f, Mathf.Max(1f, 2f * _layoutScale), Palette.Border);

            _content = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
            _content.SetParent(_panel, false);
            _content.anchorMin = new Vector2(0f, 1f);
            _content.anchorMax = new Vector2(0f, 1f);
            _content.pivot = new Vector2(0f, 1f);

            _footer = UIFactory.CreateText(_panel, "Footer", "", _footerFont, Palette.Muted, TextAnchor.MiddleLeft,
                0f, 0f, 300f * _layoutScale, _footerH, true);
            _footer.rectTransform.anchorMin = new Vector2(0f, 0f);
            _footer.rectTransform.anchorMax = new Vector2(0f, 0f);
            _footer.rectTransform.pivot = new Vector2(0f, 0.5f);
            _footer.material = UIFactory.FontMaterialHud;

            _dirty = true;
            Rebuild(camera);
        }

        private ColumnView EnsureColumn(int index)
        {
            while (_columns.Count <= index)
            {
                int columnIndex = _columns.Count;
                var column = new ColumnView();
                column.Root = new GameObject("Column" + columnIndex, typeof(RectTransform)).GetComponent<RectTransform>();
                column.Root.SetParent(_content, false);
                column.Root.anchorMin = new Vector2(0f, 1f);
                column.Root.anchorMax = new Vector2(0f, 1f);
                column.Root.pivot = new Vector2(0f, 1f);
                column.Root.anchoredPosition = new Vector2(columnIndex * (_columnW + _columnGap), 0f);
                column.Root.sizeDelta = new Vector2(_columnW, _rowH);
                column.Rows = new List<RowView>();
                column.Root.gameObject.SetActive(false);
                _columns.Add(column);
            }

            return _columns[index];
        }

        private RowView EnsureRow(ColumnView column, int index)
        {
            while (column.Rows.Count <= index)
            {
                int rowIndex = column.Rows.Count;
                var row = new RowView();
                row.Root = new GameObject("Row" + rowIndex, typeof(RectTransform)).GetComponent<RectTransform>();
                row.Root.SetParent(column.Root, false);
                row.Root.anchorMin = new Vector2(0f, 1f);
                row.Root.anchorMax = new Vector2(0f, 1f);
                row.Root.pivot = new Vector2(0f, 1f);
                row.Root.anchoredPosition = new Vector2(0f, -rowIndex * _rowH);
                row.Root.sizeDelta = new Vector2(_columnW, _rowH);
                row.Height = _rowH;

                row.Label = CreateRowText(row.Root, "Label", 0f, _labelW, _labelFont, _rowH, Palette.Label, TextAnchor.UpperLeft);
                row.Value = CreateRowText(row.Root, "Value", _labelW, _columnW - _labelW, _valueFont, _rowH, Palette.Value, TextAnchor.UpperLeft);
                row.Value.horizontalOverflow = HorizontalWrapMode.Wrap;
                row.Value.verticalOverflow = VerticalWrapMode.Overflow;
                row.Root.gameObject.SetActive(false);

                column.Rows.Add(row);
            }

            return column.Rows[index];
        }

        private static Text CreateRowText(RectTransform parent, string name, float x, float width, int size, float rowHeight, Color color, TextAnchor anchor)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0f, 0.5f);
            rect.anchorMax = new Vector2(0f, 0.5f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.anchoredPosition = new Vector2(x, 0f);
            rect.sizeDelta = new Vector2(width, rowHeight);

            var text = go.GetComponent<Text>();
            text.font = UIFactory.Font;
            text.fontSize = Mathf.Max(1, size);
            text.fontStyle = FontStyle.Normal;
            text.text = string.Empty;
            text.color = color;
            text.alignment = anchor;
            text.supportRichText = true;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.material = UIFactory.FontMaterialHud;
            return text;
        }

        public void Rebuild(Camera camera)
        {
            if (_root == null)
            {
                return;
            }

            _shown = _settings.Data.OverlayEnabled;
            _root.gameObject.SetActive(_shown);

            float wantedLayoutScale = UserScale();
            if (Mathf.Abs(wantedLayoutScale - _layoutScale) > 0.0005f)
            {
                _layoutScale = wantedLayoutScale;
                UpdateLayoutMetrics();
                ApplyLayoutFonts();
            }

            _visible.Clear();
            MetricId[] sorted = _settings.GetSortedIds();
            for (int i = 0; i < sorted.Length; i++)
            {
                _visible.Add(sorted[i]);
            }

            int count = _visible.Count;
            _metricsPerColumn = Mathf.Clamp(_settings.Data.MaxMetricsPerColumn, MinMetricsPerColumn, MaxMetricsPerColumn);
            _columnsUsed = Mathf.Clamp(Mathf.CeilToInt(count / (float)_metricsPerColumn), 1, HardMaxColumns);
            Text labelSample = null;

            for (int c = 0; c < _columnsUsed; c++)
            {
                ColumnView column = EnsureColumn(c);
                column.Root.gameObject.SetActive(true);
                column.Root.anchoredPosition = new Vector2(c * (_columnW + _columnGap), 0f);

                int start = c * _metricsPerColumn;
                int rowsInColumn = Mathf.Clamp(count - start, 0, _metricsPerColumn);
                for (int r = 0; r < rowsInColumn; r++)
                {
                    int index = start + r;
                    RowView row = EnsureRow(column, r);
                    row.Root.gameObject.SetActive(true);

                    MetricId id = _visible[index];
                    MetricDef def = MetricCatalog.Get(id);
                    row.Id = id;
                    row.Label.text = def.Label;
                    if (labelSample == null)
                    {
                        labelSample = row.Label;
                    }
                    row.Value.text = "-";
                    row.Value.color = Palette.Value;
                    row.Height = _rowH;
                    row.LastRaw = null;
                    UIFactory.ApplyTextEffect(row.Label, _settings.TextEffect, _rasterScale * Mathf.Clamp(_settings.Data.Distance, 0.10f, 4f));
                    UIFactory.ApplyTextEffect(row.Value, _settings.TextEffect, _rasterScale * Mathf.Clamp(_settings.Data.Distance, 0.10f, 4f));
                }

                for (int r = rowsInColumn; r < column.Rows.Count; r++)
                {
                    column.Rows[r].Root.gameObject.SetActive(false);
                }
            }

            for (int c = _columnsUsed; c < _columns.Count; c++)
            {
                _columns[c].Root.gameObject.SetActive(false);
            }

            // Guarantee the label column fits the widest visible label at
            // the current font size. Authored widths assume glyph advances
            // scale linearly; measured widths do not, which is what caused
            // labels to spill into values at higher scales.
            //
            // This must recompute from the authored base widths on every
            // rebuild: seeding from the current _labelW/_columnW and
            // adding the gap each time made every option change grow the
            // columns by one gap increment, without bound.
            if (labelSample != null && count > 0)
            {
                float baseColumnW = Mathf.Max(24f, Mathf.Round(ColumnW * _effectiveScale));
                float neededLabelW = Mathf.Clamp(Mathf.Round(LabelW * _effectiveScale), 8f, baseColumnW - 8f);
                for (int i = 0; i < _visible.Count; i++)
                {
                    float w = MeasureWidth(labelSample, MetricCatalog.Get(_visible[i]).Label);
                    if (w > neededLabelW)
                    {
                        neededLabelW = w;
                    }
                }

                neededLabelW += Mathf.Max(6f, Mathf.Round(8f * _effectiveScale));
                _labelW = neededLabelW;
                float minValueW = Mathf.Max(24f, Mathf.Round(170f * _effectiveScale));
                _columnW = Mathf.Max(baseColumnW, _labelW + minValueW);
            }

            int shown = Mathf.Min(count, _metricsPerColumn * _columnsUsed);
            _summary.text = shown + " STATS  /  " + SortName(_settings.Data.SortMode);
            _footer.text = "M  OR  DOUBLE Y   MENU";
            _footer.color = Palette.Muted;
            UIFactory.ApplyTextEffect(_title, _settings.TextEffect, _rasterScale * Mathf.Clamp(_settings.Data.Distance, 0.10f, 4f));
            UIFactory.ApplyTextEffect(_summary, _settings.TextEffect, _rasterScale * Mathf.Clamp(_settings.Data.Distance, 0.10f, 4f));
            UIFactory.ApplyTextEffect(_footer, _settings.TextEffect, _rasterScale * Mathf.Clamp(_settings.Data.Distance, 0.10f, 4f));

            ApplyScale(camera);
            LayoutRows();
            UpdateTransform(camera);
            UpdateOutlineWidth();
            _nextRefresh = 0f;
            _lastMetricHash = ComputeMetricHash();
            _dirty = false;
        }

        private void LayoutRows()
        {
            if (_root == null)
            {
                return;
            }

            bool showHeader = _settings.Data.ShowHeader;
            float headerH = showHeader ? _headerH + 4f * _effectiveScale : 0f;
            float footerH = showHeader ? _footerH : 0f;
            float contentHeight = 0f;
            int count = _visible.Count;

            for (int c = 0; c < _columns.Count; c++)
            {
                ColumnView column = _columns[c];
                bool columnActive = c < _columnsUsed;
                column.Root.gameObject.SetActive(columnActive);
                if (!columnActive)
                {
                    continue;
                }

                column.Root.anchoredPosition = new Vector2(c * (_columnW + _columnGap), 0f);
                int start = c * _metricsPerColumn;
                int rowsInColumn = Mathf.Clamp(count - start, 0, _metricsPerColumn);
                float y = 0f;
                for (int r = 0; r < column.Rows.Count; r++)
                {
                    RowView row = column.Rows[r];
                    bool rowActive = r < rowsInColumn;
                    row.Root.gameObject.SetActive(rowActive);
                    if (!rowActive)
                    {
                        continue;
                    }

                    float rowHeight = Mathf.Max(_rowH, row.Height);
                    row.Root.anchoredPosition = new Vector2(0f, -y);
                    row.Root.sizeDelta = new Vector2(_columnW, rowHeight);
                    // Re-anchor on every layout: the value's X was only set
                    // when the row was created, so after a SCALE change
                    // (or label fitting) values stayed at the old label
                    // width and drew underneath the widened labels.
                    row.Label.rectTransform.anchoredPosition = new Vector2(0f, 0f);
                    row.Label.rectTransform.sizeDelta = new Vector2(_labelW, rowHeight);
                    row.Value.rectTransform.anchoredPosition = new Vector2(_labelW, 0f);
                    row.Value.rectTransform.sizeDelta = new Vector2(_columnW - _labelW, rowHeight);
                    y += rowHeight;
                }

                column.Root.sizeDelta = new Vector2(_columnW, y);
                if (y > contentHeight)
                {
                    contentHeight = y;
                }
            }

            if (contentHeight < _rowH && count > 0)
            {
                contentHeight = _rowH;
            }
            // With no metrics selected (NONE) the panel collapses to its
            // header/footer instead of showing a blank row.

            float panelW = _pad * 2f + _columnsUsed * _columnW + (_columnsUsed - 1) * _columnGap;
            float panelH = _pad * 2f + headerH + footerH + contentHeight;

            _root.sizeDelta = new Vector2(panelW, panelH);
            _panel.sizeDelta = new Vector2(panelW, panelH);
            _panelImage.color = new Color(0.015f, 0.022f, 0.032f, Mathf.Clamp(_settings.Data.BgOpacity, 0f, 1f));

            _title.gameObject.SetActive(showHeader);
            _summary.gameObject.SetActive(showHeader);
            _rule.gameObject.SetActive(showHeader);
            _footer.gameObject.SetActive(showHeader);
            if (showHeader)
            {
                // Title and summary each get half the header width. Their
                // authored widths summed to more than a one-column panel,
                // so the two texts could overlap each other.
                float halfHeaderW = Mathf.Max(1f, (panelW - _pad * 2f) * 0.5f);
                _title.rectTransform.sizeDelta = new Vector2(halfHeaderW, _headerH);
                _summary.rectTransform.sizeDelta = new Vector2(halfHeaderW, _headerH);
                _title.rectTransform.anchoredPosition = new Vector2(_pad, -_pad - _headerH * 0.5f);
                _summary.rectTransform.anchoredPosition = new Vector2(-_pad, -_pad - _headerH * 0.5f);
                _rule.rectTransform.anchoredPosition = new Vector2(0f, panelH * 0.5f - _pad - _headerH);
                _rule.rectTransform.sizeDelta = new Vector2(panelW - _pad * 2f, Mathf.Max(1f, 2f * _effectiveScale));
                _footer.rectTransform.anchoredPosition = new Vector2(_pad, _pad + _footerH * 0.5f);
            }

            _content.anchoredPosition = new Vector2(_pad, -_pad - headerH);
            _content.sizeDelta = new Vector2(panelW - _pad * 2f, contentHeight);
        }

        private int ComputeMetricHash()
        {
            unchecked
            {
                int hash = 17;
                hash = hash * 31 + _settings.Data.SortMode;
                hash = hash * 31 + _settings.Data.MaxMetricsPerColumn;
                hash = hash * 31 + _settings.TextEffect;
                hash = hash * 31 + (_settings.Data.DynamicColors ? 1 : 0);
                hash = hash * 31 + (_settings.Data.ShowHeader ? 1 : 0);
                hash = hash * 31 + Mathf.RoundToInt(Mathf.Clamp(_settings.Data.TextScale, 0.1f, 4f) * 100f);
                for (int i = 0; i < _visible.Count; i++)
                {
                    hash = hash * 31 + (int)_visible[i];
                }
                return hash;
            }
        }

        private float UserScale()
        {
            return Mathf.Clamp(_settings.Data.TextScale, 0.10f, 4f);
        }

        private static int SnapFont(float size)
        {
            return Mathf.Max(4, Mathf.RoundToInt(size / 4f) * 4);
        }

        private void UpdateLayoutMetrics()
        {
            // Raster supersampling: UtopiumOldRemake is a pixel font
            // designed around a 16px grid, so rasterising glyphs at
            // 5-11px (low SCALE) produced mush that then sampled 1:1 as
            // blurry pixelation. Instead the atlas raster size is pinned
            // at ~32px for SCALE <= ~1.5 by laying out at
            // SCALE * _rasterScale canvas units and dividing the root
            // scale by _rasterScale, so displayed size is unchanged and
            // the GPU minifies a clean 32px raster with trilinear
            // filtering. Above ~1.5x the factor reaches 1 and glyphs
            // rasterise/display 1:1 as before. Font sizes snap to
            // multiples of 4px and every box snaps to whole canvas
            // units, keeping glyph origins on the texel grid.
            _rasterScale = Mathf.Clamp(32f / Mathf.Max(0.01f, ValueFont * _layoutScale), 1f, 6f);
            _effectiveScale = _layoutScale * _rasterScale;

            _valueFont = SnapFont(ValueFont * _effectiveScale);
            _labelFont = SnapFont(LabelFont * _effectiveScale);
            _titleFont = SnapFont(26f * _effectiveScale);
            _summaryFont = SnapFont(15f * _effectiveScale);
            _footerFont = SnapFont(14f * _effectiveScale);

            float rowFont = Mathf.Max(_valueFont, _labelFont);
            _pad = Mathf.Round(Pad * _effectiveScale);
            _headerH = Mathf.Max(Mathf.Round(HeaderH * _effectiveScale), Mathf.CeilToInt(_titleFont * 1.25f));
            _footerH = Mathf.Max(4f, Mathf.Max(Mathf.Round(FooterH * _effectiveScale), Mathf.CeilToInt(_footerFont * 1.25f)));
            _rowH = Mathf.Max(6f, Mathf.Max(Mathf.Round(RowH * _effectiveScale), Mathf.CeilToInt(rowFont * 1.25f)));
            _columnW = Mathf.Max(24f, Mathf.Round(ColumnW * _effectiveScale));
            _columnGap = Mathf.Max(0f, Mathf.Round(ColumnGap * _effectiveScale));
            _labelW = Mathf.Clamp(Mathf.Round(LabelW * _effectiveScale), 8f, _columnW - 8f);
            _textWidths.Clear();

            UIFactory.EnsureFontCharactersAtSize(_valueFont);
            UIFactory.EnsureFontCharactersAtSize(_labelFont);
            UIFactory.EnsureFontCharactersAtSize(_titleFont);
            UIFactory.EnsureFontCharactersAtSize(_summaryFont);
            UIFactory.EnsureFontCharactersAtSize(_footerFont);
        }

        /// <summary>
        /// Applies the current layout scale to text objects that already
        /// exist. Font sizes are rebuilt as integers, which keeps every
        /// glyph rasterised at the exact pixel size it is displayed at.
        /// </summary>
        private void ApplyLayoutFonts()
        {
            UIFactory.EnsureFontCharactersAtSize(_titleFont);
            UIFactory.EnsureFontCharactersAtSize(_summaryFont);
            UIFactory.EnsureFontCharactersAtSize(_footerFont);
            UIFactory.EnsureFontCharactersAtSize(_labelFont);
            UIFactory.EnsureFontCharactersAtSize(_valueFont);

            if (_title != null)
            {
                _title.fontSize = _titleFont;
                _title.rectTransform.sizeDelta = new Vector2(300f * _effectiveScale, _headerH);
            }
            if (_summary != null)
            {
                _summary.fontSize = _summaryFont;
                _summary.rectTransform.sizeDelta = new Vector2(360f * _effectiveScale, _headerH);
            }
            if (_footer != null)
            {
                _footer.fontSize = _footerFont;
                _footer.rectTransform.sizeDelta = new Vector2(300f * _effectiveScale, _footerH);
            }

            for (int c = 0; c < _columns.Count; c++)
            {
                ColumnView column = _columns[c];
                for (int r = 0; r < column.Rows.Count; r++)
                {
                    RowView row = column.Rows[r];
                    if (row.Label != null)
                    {
                        row.Label.fontSize = _labelFont;
                    }
                    if (row.Value != null)
                    {
                        row.Value.fontSize = _valueFont;
                    }
                    row.LastRaw = null;
                    row.Height = _rowH;
                }
            }
        }

        private bool IsWristAnchor()
        {
            return string.Equals(_settings.Data.Anchor, "WRIST", StringComparison.OrdinalIgnoreCase);
        }

        private bool IsSpaceAnchor()
        {
            return string.Equals(_settings.Data.Anchor, "SPACE", StringComparison.OrdinalIgnoreCase);
        }

        private bool IsRightWrist()
        {
            return string.Equals(_settings.Data.WristHand, "RIGHT", StringComparison.OrdinalIgnoreCase);
        }

        private void ReapplyTextEffects()
        {
            float units = _rasterScale * Mathf.Clamp(_settings.Data.Distance, 0.10f, 4f);
            int mode = _settings.TextEffect;

            if (_title != null) UIFactory.ApplyTextEffect(_title, mode, units);
            if (_summary != null) UIFactory.ApplyTextEffect(_summary, mode, units);
            if (_footer != null) UIFactory.ApplyTextEffect(_footer, mode, units);

            for (int c = 0; c < _columns.Count; c++)
            {
                ColumnView column = _columns[c];
                for (int r = 0; r < column.Rows.Count; r++)
                {
                    RowView row = column.Rows[r];
                    if (row.Label != null) UIFactory.ApplyTextEffect(row.Label, mode, units);
                    if (row.Value != null) UIFactory.ApplyTextEffect(row.Value, mode, units);
                }
            }
        }

        private void UpdateOutlineWidth()
        {
            float width = _settings.TextEffect == 2
                ? UIFactory.OutlineWidthFor(_rasterScale * Mathf.Clamp(_settings.Data.Distance, 0.10f, 4f), _valueFont)
                : 0f;
            UIFactory.SetOutlineWidth(UIFactory.FontMaterialHud, width);
        }

        private void ApplyScale(Camera camera)
        {
            if (_root == null)
            {
                return;
            }

            // The root scale is deliberately independent of the Distance
            // setting: Distance only moves the panel nearer/farther, so
            // the panel's physical size and column spacing never change
            // with it. 1m is the reference depth at which one canvas
            // unit maps to one eye-texture pixel (before raster factor).
            _root.localScale = Vector3.one * (UIFactory.PixelPerfectScale(camera, 1f) / _rasterScale);
        }

        public void Tick(Camera camera, bool force)
        {
            if (_root == null)
            {
                return;
            }

            if (_settings.Data.OverlayEnabled != _shown)
            {
                _shown = _settings.Data.OverlayEnabled;
                _root.gameObject.SetActive(_shown);
                if (_shown && _settings.TextEffect == 2)
                {
                    // Outline effects can lose registration across a
                    // deactivate/reactivate cycle; recreate them now
                    // that the hierarchy is active again.
                    ReapplyTextEffects();
                }
            }

            if (!_shown)
            {
                return;
            }

            int hash = ComputeMetricHash();
            if (_dirty || hash != _lastMetricHash)
            {
                _dirty = false;
                Rebuild(camera);
            }

            UIFactory.ForcePointFilteringNow();

            float now = Time.unscaledTime;
            if (force || now >= _nextRefresh)
            {
                _nextRefresh = now + Mathf.Clamp(_settings.Data.PollInterval, 0.1f, 2f);
                RefreshValues();
            }

            UpdateFooter(now);
            if (IsWristAnchor() || IsSpaceAnchor() || _settings.Data.FixedRollLock)
            {
                UpdateTransform(camera);
            }
        }

        private void RefreshValues()
        {
            bool dynamicColors = _settings.Data.DynamicColors;
            bool layoutChanged = false;
            int columns = Mathf.Min(_columnsUsed, _columns.Count);
            for (int c = 0; c < columns; c++)
            {
                ColumnView column = _columns[c];
                for (int r = 0; r < column.Rows.Count; r++)
                {
                    RowView row = column.Rows[r];
                    if (!row.Root.gameObject.activeSelf)
                    {
                        continue;
                    }

                    MetricValue value = _collector.Evaluate(row.Id, dynamicColors);
                    string raw = value.Text ?? string.Empty;
                    if (!string.Equals(row.LastRaw, raw, StringComparison.Ordinal))
                    {
                        row.LastRaw = raw;
                        row.Value.text = WrapValue(row.Value, raw);

                        float preferred = row.Value.preferredHeight;
                        float rowHeight = Mathf.Max(_rowH, Mathf.Ceil(preferred / _rowH) * _rowH);
                        if (Mathf.Abs(rowHeight - row.Height) > 0.01f)
                        {
                            row.Height = rowHeight;
                            layoutChanged = true;
                        }
                    }

                    if (row.Value.color != value.Color)
                    {
                        row.Value.color = value.Color;
                    }

                    // Force N/A text to always render grey (Palette.Muted)
                    if (row.Value.text == "N/A" || row.Value.text == "—" || row.Value.text == "")
                    {
                        row.Value.color = Palette.Muted;
                    }
                }
            }

            if (layoutChanged)
            {
                LayoutRows();
            }
        }

        private string WrapValue(Text text, string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return "N/A";
            }

            value = value.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ').Trim();
            if (value.Length == 0)
            {
                return "N/A";
            }

            float maxWidth = Mathf.Max(1f, text.rectTransform.rect.width - 2f);
            if (MeasureWidth(text, value) <= maxWidth)
            {
                return value;
            }

            string[] words = value.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0)
            {
                return "N/A";
            }

            var lines = new List<string>(4);
            float spaceWidth = MeasureWidth(text, " ");
            string line = string.Empty;
            float lineWidth = 0f;

            for (int i = 0; i < words.Length; i++)
            {
                string word = words[i];
                float wordWidth = MeasureWidth(text, word);

                if (line.Length == 0)
                {
                    if (wordWidth <= maxWidth)
                    {
                        line = word;
                        lineWidth = wordWidth;
                    }
                    else
                    {
                        line = HyphenateWord(text, word, maxWidth, lines);
                        lineWidth = line.Length == 0 ? 0f : MeasureWidth(text, line);
                    }
                    continue;
                }

                if (lineWidth + spaceWidth + wordWidth <= maxWidth)
                {
                    line += " " + word;
                    lineWidth += spaceWidth + wordWidth;
                    continue;
                }

                lines.Add(line);
                line = string.Empty;
                lineWidth = 0f;

                if (wordWidth <= maxWidth)
                {
                    line = word;
                    lineWidth = wordWidth;
                }
                else
                {
                    line = HyphenateWord(text, word, maxWidth, lines);
                    lineWidth = line.Length == 0 ? 0f : MeasureWidth(text, line);
                }
            }

            if (line.Length > 0)
            {
                lines.Add(line);
            }

            return string.Join("\n", lines);
        }

        private string HyphenateWord(Text text, string word, float maxWidth, List<string> lines)
        {
            if (word.Length <= 1)
            {
                return word;
            }

            string remaining = word;
            float hyphenWidth = MeasureWidth(text, "-");
            while (remaining.Length > 1 && MeasureWidth(text, remaining) > maxWidth)
            {
                int cut = FindCut(text, remaining, Mathf.Max(1f, maxWidth - hyphenWidth));
                if (cut >= remaining.Length)
                {
                    break;
                }

                string part = remaining.Substring(0, cut);
                if (part[part.Length - 1] != '-')
                {
                    part += "-";
                }
                lines.Add(part);
                remaining = remaining.Substring(cut);
                while (remaining.Length > 0 && remaining[0] == '-')
                {
                    remaining = remaining.Substring(1);
                }
            }

            return remaining;
        }

        private int FindCut(Text text, string word, float maxWidth)
        {
            int low = 1;
            int high = word.Length - 1;
            int best = 1;
            while (low <= high)
            {
                int mid = (low + high) / 2;
                float width = MeasureWidth(text, word.Substring(0, mid));
                if (width <= maxWidth)
                {
                    best = mid;
                    low = mid + 1;
                }
                else
                {
                    high = mid - 1;
                }
            }
            return best;
        }

        private float MeasureWidth(Text text, string value)
        {
            // Keyed by font size too: labels (20px) and values (21px)
            // share this cache, and reusing one size's width for the
            // other mis-measures wrapping and label fitting.
            string key = text.fontSize + "\n" + value;
            float width;
            if (_textWidths.TryGetValue(key, out width))
            {
                return width;
            }

            TextGenerationSettings settings = text.GetGenerationSettings(Vector2.zero);
            settings.generationExtents = Vector2.zero;
            settings.horizontalOverflow = HorizontalWrapMode.Overflow;
            settings.verticalOverflow = VerticalWrapMode.Overflow;
            settings.generateOutOfBounds = true;
            width = text.cachedTextGeneratorForLayout.GetPreferredWidth(value, settings) / text.pixelsPerUnit;
            if (width < 0f)
            {
                width = 0f;
            }

            if (_textWidths.Count > 1024)
            {
                _textWidths.Clear();
            }
            _textWidths[key] = width;
            return width;
        }

        private void UpdateFooter(float now)
        {
            if (_footer == null)
            {
                return;
            }

            if (now < _toastUntil && !string.IsNullOrEmpty(_toast))
            {
                _footer.text = _toast;
                _footer.color = Palette.Accent;
            }
            else
            {
                _footer.text = "M  OR  DOUBLE Y   MENU";
                _footer.color = Palette.Muted;
            }

        }

        public void UpdateTransform(Camera camera)
        {
            if (_root == null || camera == null)
            {
                return;
            }

            string anchor = _settings.Data.Anchor;
            if (!string.Equals(anchor, _lastAnchor, StringComparison.Ordinal))
            {
                _lastAnchor = anchor;
                _wristInitialized = false;
                _spaceCaptured = false;
            }

            float distance = Mathf.Clamp(_settings.Data.Distance, 0.10f, 4f);

            if (IsSpaceAnchor())
            {
                UpdateSpaceAnchor(camera, distance);
                return;
            }

            EnsureCameraParent();

            float halfH = Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * distance;
            float halfW = halfH * camera.aspect;

            if (IsWristAnchor())
            {
                bool rightWrist = IsRightWrist();
                if (rightWrist != _lastWristRight)
                {
                    _lastWristRight = rightWrist;
                    _wristInitialized = false;
                }

                float side = rightWrist ? -1f : 1f;
                Vector3 wrist = InputCompat.GetHandPosition(rightWrist);
                Vector3 local = camera.transform.InverseTransformPoint(wrist);
                if (wrist.sqrMagnitude > 0.0001f && local.z > 0.15f && local.z < 1.5f)
                {
                    float wristDistance = Mathf.Clamp(local.z, 0.25f, 1f);
                    Vector3 targetPosition = new Vector3(
                        local.x + side * 0.06f + _settings.Data.OffsetX,
                        local.y + 0.08f + _settings.Data.OffsetY,
                        Mathf.Max(0.25f, local.z - 0.05f));
                    float targetScale = UIFactory.PixelPerfectScale(camera, wristDistance) / _rasterScale;
                    if (!_wristInitialized || (targetPosition - _wristLocal).sqrMagnitude > 0.25f)
                    {
                        _wristLocal = targetPosition;
                        _wristScale = targetScale;
                        _wristInitialized = true;
                    }
                    else
                    {
                        float blend = 1f - Mathf.Exp(-Time.unscaledDeltaTime / 0.05f);
                        _wristLocal = Vector3.Lerp(_wristLocal, targetPosition, blend);
                        _wristScale = Mathf.Lerp(_wristScale, targetScale, blend);
                    }

                    _root.localPosition = _wristLocal;
                    _root.localScale = Vector3.one * _wristScale;
                    _root.localRotation = Quaternion.identity;
                    return;
                }

                _wristInitialized = false;
                ApplyScale(camera);
                float fallbackX = rightWrist ? halfW * 0.56f : -halfW * 0.56f;
                _root.localPosition = new Vector3(
                    fallbackX + _settings.Data.OffsetX,
                    -halfH * 0.46f + _settings.Data.OffsetY,
                    Mathf.Max(distance * 0.72f, 0.45f));
                _root.localRotation = Quaternion.identity;
                return;
            }

            // FIXED is camera-relative and is only written on layout
            // changes, so the panel stays bolted to one camera-local
            // position. With roll lock on, orientation is recomputed
            // every frame (see Tick) from the camera forward's
            // yaw/pitch only: position/heading follow the view as
            // normal, but the panel never twists around the view axis.
            ApplyScale(camera);
            _root.localPosition = new Vector3(
                _settings.Data.OffsetX,
                _settings.Data.OffsetY,
                distance);
            if (_settings.Data.FixedRollLock)
            {
                Vector3 cameraForward = camera.transform.forward;
                Vector2 flat = new Vector2(cameraForward.x, cameraForward.z);
                if (flat.sqrMagnitude > 0.0001f)
                {
                    float yaw = Mathf.Atan2(cameraForward.x, cameraForward.z) * Mathf.Rad2Deg;
                    float pitch = Mathf.Asin(Mathf.Clamp(cameraForward.y, -1f, 1f)) * Mathf.Rad2Deg;
                    Quaternion uprightWorld = Quaternion.Euler(-pitch, yaw, 0f);
                    _root.localRotation = Quaternion.Inverse(camera.transform.rotation) * uprightWorld;
                }
                else
                {
                    _root.localRotation = Quaternion.identity;
                }
            }
            else
            {
                _root.localRotation = Quaternion.identity;
            }
        }

        private void EnsureCameraParent()
        {
            if (_cameraTransform == null)
            {
                return;
            }

            if (_root.parent != _cameraTransform)
            {
                _root.SetParent(_cameraTransform, false);
                _root.localRotation = Quaternion.identity;
            }
        }

        /// <summary>
        /// SPACE is a world-locked bearing that follows the player's
        /// position — not a view-locked panel like FIXED. When SPACE is
        /// entered, the bearing is captured once from the player's
        /// head rotation (the same euler angles the ROT metric reads:
        /// azimuth = ROT yaw + Yaw offset, elevation = -ROT pitch +
        /// Pitch offset) and then frozen: turning your head afterwards
        /// does not move or rotate the panel. Changing the Pitch/Yaw
        /// settings adjusts the frozen bearing by the same delta.
        /// Position follows locomotion (rig XZ + camera height) every
        /// frame with no smoothing of our own. Roll is ignored.
        /// </summary>
        private Transform GetSpaceReferenceTransform(Camera camera)
        {
            try
            {
                GorillaTagger tagger = GorillaTagger.Instance;
                if (tagger != null && tagger.headCollider != null)
                {
                    return tagger.headCollider.transform;
                }
            }
            catch
            {
                // ignored
            }

            return camera != null ? camera.transform : null;
        }

        private Vector3 GetSpaceFollowPosition(Camera camera)
        {
            // Rig XZ (locomotion) with camera height: follows walking
            // without the neck-pivot bob raw headset XZ would add.
            try
            {
                GTPlayer player = GTPlayer.Instance;
                if (player != null)
                {
                    Vector3 rig = player.transform.position;
                    return new Vector3(rig.x, camera.transform.position.y, rig.z);
                }
            }
            catch
            {
                // ignored
            }

            return camera.transform.position;
        }

        private void UpdateSpaceAnchor(Camera camera, float distance)
        {
            float pitchOffset = Mathf.Clamp(_settings.Data.Pitch, -89f, 89f);
            float yawOffset = Mathf.Repeat(_settings.Data.Yaw, 360f);
            float safeDistance = Mathf.Max(0.10f, distance);

            if (!_spaceCaptured)
            {
                Transform reference = GetSpaceReferenceTransform(camera);
                if (reference == null)
                {
                    reference = camera.transform;
                }

                // Same signed euler decomposition ROT displays.
                Vector3 euler = reference.eulerAngles;
                _spaceBearingYaw = Mathf.DeltaAngle(0f, euler.y) + yawOffset;
                _spaceBearingElevation = -Mathf.DeltaAngle(0f, euler.x) + pitchOffset;
                _spaceLastYawOffset = yawOffset;
                _spaceLastPitchOffset = pitchOffset;
                _spaceCaptured = true;
            }
            else
            {
                // Settings deltas rotate the frozen bearing; head
                // movement afterwards does not.
                _spaceBearingYaw += Mathf.DeltaAngle(_spaceLastYawOffset, yawOffset);
                _spaceBearingElevation += pitchOffset - _spaceLastPitchOffset;
                _spaceLastYawOffset = yawOffset;
                _spaceLastPitchOffset = pitchOffset;
            }

            Quaternion bearing = Quaternion.Euler(-_spaceBearingElevation, _spaceBearingYaw, 0f);
            Vector3 direction = bearing * Vector3.forward;
            Vector3 position = GetSpaceFollowPosition(camera) + direction * safeDistance;

            if (_root.parent != null)
            {
                _root.SetParent(null, false);
            }

            _root.position = position;
            _root.rotation = bearing;

            float scale = UIFactory.PixelPerfectScale(camera, 1f) / _rasterScale;
            Vector3 wantedScale = Vector3.one * scale;
            if ((_root.localScale - wantedScale).sqrMagnitude > 0.000000000001f)
            {
                _root.localScale = wantedScale;
            }
        }


        public void RefreshAppearance(Camera camera)
        {
            if (_root == null)
            {
                return;
            }

            if (Mathf.Abs(UserScale() - _layoutScale) > 0.0005f)
            {
                Rebuild(camera);
                return;
            }

            _panelImage.color = new Color(0.015f, 0.022f, 0.032f, Mathf.Clamp(_settings.Data.BgOpacity, 0f, 1f));
            int columns = Mathf.Min(_columnsUsed, _columns.Count);
            for (int c = 0; c < columns; c++)
            {
                ColumnView column = _columns[c];
                for (int r = 0; r < column.Rows.Count; r++)
                {
                    RowView row = column.Rows[r];
                    if (!row.Root.gameObject.activeSelf)
                    {
                        continue;
                    }
                    UIFactory.ApplyTextEffect(row.Label, _settings.TextEffect, _rasterScale * Mathf.Clamp(_settings.Data.Distance, 0.10f, 4f));
                    UIFactory.ApplyTextEffect(row.Value, _settings.TextEffect, _rasterScale * Mathf.Clamp(_settings.Data.Distance, 0.10f, 4f));
                }
            }
            UIFactory.ApplyTextEffect(_title, _settings.TextEffect, _rasterScale * Mathf.Clamp(_settings.Data.Distance, 0.10f, 4f));
            UIFactory.ApplyTextEffect(_summary, _settings.TextEffect, _rasterScale * Mathf.Clamp(_settings.Data.Distance, 0.10f, 4f));
            UIFactory.ApplyTextEffect(_footer, _settings.TextEffect, _rasterScale * Mathf.Clamp(_settings.Data.Distance, 0.10f, 4f));
            UpdateOutlineWidth();
            ApplyScale(camera);
            UpdateTransform(camera);
            _nextRefresh = 0f;
        }

        public void ShowToast(string message, float duration = 2.5f)
        {
            _toast = message;
            _toastUntil = Time.unscaledTime + duration;
        }

        public void SetDirty()
        {
            _dirty = true;
        }

        public void Dispose()
        {
            if (_root != null)
            {
                // Hide immediately; Destroy is deferred to the end of frame.
                _root.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(_root.gameObject);
            }

            _canvas = null;
            _root = null;
            _panel = null;
            _panelImage = null;
            _rule = null;
            _title = null;
            _summary = null;
            _footer = null;
            _content = null;
            _columns.Clear();
            _columnsUsed = 1;
            _metricsPerColumn = 10;
            _nextRefresh = 0f;
            _toast = null;
            _toastUntil = 0f;
            _dirty = true;
            _shown = true;
            _lastMetricHash = 0;
            _wristInitialized = false;
            _spaceCaptured = false;
            _lastWristRight = false;
            _lastAnchor = null;
            _textWidths.Clear();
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

        private sealed class ColumnView
        {
            public RectTransform Root;
            public List<RowView> Rows;
        }

        private sealed class RowView
        {
            public RectTransform Root;
            public Text Label;
            public Text Value;
            public MetricId Id;
            public float Height;
            public string LastRaw;
        }
    }
}
