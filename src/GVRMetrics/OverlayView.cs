using System;
using System.Collections.Generic;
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

        public OverlayView(Settings settings, MetricsCollector collector)
        {
            _settings = settings;
            _collector = collector;
        }

        public RectTransform Root
        {
            get { return _root; }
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

            // A previous canvas may have been destroyed by Dispose(). Never
            // reuse its column/row objects: they are Unity-null now and any
            // access throws and aborts the rebuild.
            _columns.Clear();
            _columnsUsed = 1;
            _metricsPerColumn = 10;

            _canvas = UIFactory.CreateCanvas("GVRMetrics_Overlay", camera.transform, new Vector2(100f, 100f), 1f, 200);
            _root = (RectTransform)_canvas.transform;
            _root.localRotation = Quaternion.identity;
            _root.localScale = Vector3.one * (BaseScale() * UserTextScale());
            _root.localPosition = new Vector3(
                _settings.Data.OffsetX,
                _settings.Data.OffsetY,
                Mathf.Clamp(_settings.Data.Distance, 0.10f, 4f));

            _panel = UIFactory.CreatePanel(_root, "Panel", new Vector2(100f, 100f), Vector2.zero, Color.black, true);
            _panelImage = _panel.GetComponent<Image>();
            _panelImage.raycastTarget = false;
            _panelImage.color = new Color(0.015f, 0.022f, 0.032f, Mathf.Clamp(_settings.Data.BgOpacity, 0f, 1f));

            _title = UIFactory.CreateText(_panel, "Title", "GVR METRICS", 26, Palette.Accent, TextAnchor.MiddleLeft,
                0f, 0f, 300f, HeaderH, true);
            _title.rectTransform.anchorMin = new Vector2(0f, 1f);
            _title.rectTransform.anchorMax = new Vector2(0f, 1f);
            _title.rectTransform.pivot = new Vector2(0f, 0.5f);
            _title.fontStyle = FontStyle.Normal;

            _summary = UIFactory.CreateText(_panel, "Summary", "", 15, Palette.TextDim, TextAnchor.MiddleRight,
                0f, 0f, 360f, HeaderH, true);
            _summary.rectTransform.anchorMin = new Vector2(1f, 1f);
            _summary.rectTransform.anchorMax = new Vector2(1f, 1f);
            _summary.rectTransform.pivot = new Vector2(1f, 0.5f);

            _rule = UIFactory.CreateImage(_panel, "Rule", 0f, 0f, 100f, 2f, Palette.Border);

            _content = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
            _content.SetParent(_panel, false);
            _content.anchorMin = new Vector2(0f, 1f);
            _content.anchorMax = new Vector2(0f, 1f);
            _content.pivot = new Vector2(0f, 1f);

            _footer = UIFactory.CreateText(_panel, "Footer", "", 14, Palette.Muted, TextAnchor.MiddleLeft,
                0f, 0f, 300f, FooterH, true);
            _footer.rectTransform.anchorMin = new Vector2(0f, 0f);
            _footer.rectTransform.anchorMax = new Vector2(0f, 0f);
            _footer.rectTransform.pivot = new Vector2(0f, 0.5f);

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
                column.Root.anchoredPosition = new Vector2(columnIndex * (ColumnW + ColumnGap), 0f);
                column.Root.sizeDelta = new Vector2(ColumnW, RowH);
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
                row.Root.anchoredPosition = new Vector2(0f, -rowIndex * RowH);
                row.Root.sizeDelta = new Vector2(ColumnW, RowH);
                row.Height = RowH;

                row.Label = CreateRowText(row.Root, "Label", 0f, LabelW, LabelFont, Palette.Label, TextAnchor.UpperLeft);
                row.Value = CreateRowText(row.Root, "Value", LabelW, ColumnW - LabelW, ValueFont, Palette.Value, TextAnchor.UpperLeft);
                row.Value.horizontalOverflow = HorizontalWrapMode.Wrap;
                row.Value.verticalOverflow = VerticalWrapMode.Overflow;
                row.Root.gameObject.SetActive(false);

                column.Rows.Add(row);
            }

            return column.Rows[index];
        }

        private static Text CreateRowText(RectTransform parent, string name, float x, float width, float size, Color color, TextAnchor anchor)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0f, 0.5f);
            rect.anchorMax = new Vector2(0f, 0.5f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.anchoredPosition = new Vector2(x, 0f);
            rect.sizeDelta = new Vector2(width, RowH);

            var text = go.GetComponent<Text>();
            text.font = UIFactory.Font;
            text.fontSize = Mathf.RoundToInt(size);
            text.fontStyle = FontStyle.Normal;
            text.text = string.Empty;
            text.color = color;
            text.alignment = anchor;
            text.supportRichText = true;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.material = UIFactory.FontMaterial;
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

            _visible.Clear();
            MetricId[] sorted = _settings.GetSortedIds();
            for (int i = 0; i < sorted.Length; i++)
            {
                _visible.Add(sorted[i]);
            }

            int count = _visible.Count;
            _metricsPerColumn = Mathf.Clamp(_settings.Data.MaxMetricsPerColumn, MinMetricsPerColumn, MaxMetricsPerColumn);
            _columnsUsed = Mathf.Clamp(Mathf.CeilToInt(count / (float)_metricsPerColumn), 1, HardMaxColumns);

            for (int c = 0; c < _columnsUsed; c++)
            {
                ColumnView column = EnsureColumn(c);
                column.Root.gameObject.SetActive(true);
                column.Root.anchoredPosition = new Vector2(c * (ColumnW + ColumnGap), 0f);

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
                    row.Value.text = "-";
                    row.Value.color = Palette.Value;
                    row.Height = RowH;
                    row.LastRaw = null;
                    UIFactory.SetShadow(row.Label, _settings.Data.Shadow);
                    UIFactory.SetShadow(row.Value, _settings.Data.Shadow);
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

            int shown = Mathf.Min(count, _metricsPerColumn * _columnsUsed);
            _summary.text = shown + " STATS  /  " + SortName(_settings.Data.SortMode);
            _footer.text = "M  OR  DOUBLE Y   MENU";
            _footer.color = Palette.Muted;

            ApplyScale();
            LayoutRows();
            UpdateTransform(camera);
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
            float headerH = showHeader ? HeaderH + 4f : 0f;
            float footerH = showHeader ? FooterH : 0f;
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

                column.Root.anchoredPosition = new Vector2(c * (ColumnW + ColumnGap), 0f);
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

                    float rowHeight = Mathf.Max(RowH, row.Height);
                    row.Root.anchoredPosition = new Vector2(0f, -y);
                    row.Root.sizeDelta = new Vector2(ColumnW, rowHeight);
                    row.Label.rectTransform.sizeDelta = new Vector2(LabelW, rowHeight);
                    row.Value.rectTransform.sizeDelta = new Vector2(ColumnW - LabelW, rowHeight);
                    y += rowHeight;
                }

                column.Root.sizeDelta = new Vector2(ColumnW, y);
                if (y > contentHeight)
                {
                    contentHeight = y;
                }
            }

            if (contentHeight < RowH)
            {
                contentHeight = RowH;
            }

            float panelW = Pad * 2f + _columnsUsed * ColumnW + (_columnsUsed - 1) * ColumnGap;
            float panelH = Pad * 2f + headerH + footerH + contentHeight;

            _root.sizeDelta = new Vector2(panelW, panelH);
            _panel.sizeDelta = new Vector2(panelW, panelH);
            _panelImage.color = new Color(0.015f, 0.022f, 0.032f, Mathf.Clamp(_settings.Data.BgOpacity, 0f, 1f));

            _title.gameObject.SetActive(showHeader);
            _summary.gameObject.SetActive(showHeader);
            _rule.gameObject.SetActive(showHeader);
            _footer.gameObject.SetActive(showHeader);
            if (showHeader)
            {
                _title.rectTransform.anchoredPosition = new Vector2(Pad, -Pad - HeaderH * 0.5f);
                _summary.rectTransform.anchoredPosition = new Vector2(-Pad, -Pad - HeaderH * 0.5f);
                _rule.rectTransform.anchoredPosition = new Vector2(0f, panelH * 0.5f - Pad - HeaderH);
                _rule.rectTransform.sizeDelta = new Vector2(panelW - Pad * 2f, 2f);
                _footer.rectTransform.anchoredPosition = new Vector2(Pad, Pad + FooterH * 0.5f);
            }

            _content.anchoredPosition = new Vector2(Pad, -Pad - headerH);
            _content.sizeDelta = new Vector2(panelW - Pad * 2f, contentHeight);
        }

        private int ComputeMetricHash()
        {
            unchecked
            {
                int hash = 17;
                hash = hash * 31 + _settings.Data.SortMode;
                hash = hash * 31 + _settings.Data.MaxMetricsPerColumn;
                hash = hash * 31 + (_settings.Data.Shadow ? 1 : 0);
                hash = hash * 31 + (_settings.Data.DynamicColors ? 1 : 0);
                for (int i = 0; i < _visible.Count; i++)
                {
                    hash = hash * 31 + (int)_visible[i];
                }
                return hash;
            }
        }

        private float BaseScale()
        {
            if (_columnsUsed <= 2)
            {
                return 0.0009f;
            }
            if (_columnsUsed == 3)
            {
                return 0.0008f;
            }
            if (_columnsUsed == 4)
            {
                return 0.00072f;
            }
            return 0.00065f;
        }

        private float UserTextScale()
        {
            return Mathf.Clamp(_settings.Data.TextScale, 0.10f, 4f);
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

        private void ApplyScale()
        {
            if (_root == null)
            {
                return;
            }

            _root.localScale = Vector3.one * (BaseScale() * UserTextScale());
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

            float now = Time.unscaledTime;
            if (force || now >= _nextRefresh)
            {
                _nextRefresh = now + Mathf.Clamp(_settings.Data.PollInterval, 0.1f, 2f);
                RefreshValues();
            }

            UpdateFooter(now);
            if (IsWristAnchor() || IsSpaceAnchor())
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
                        float rowHeight = Mathf.Max(RowH, Mathf.Ceil(preferred / RowH) * RowH);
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
            float width;
            if (_textWidths.TryGetValue(value, out width))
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
            _textWidths[value] = width;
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
            }

            float distance = Mathf.Clamp(_settings.Data.Distance, 0.10f, 4f);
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
                    float targetScale = BaseScale() * UserTextScale() * wristDistance;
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
                ApplyScale();
                float fallbackX = rightWrist ? halfW * 0.56f : -halfW * 0.56f;
                _root.localPosition = new Vector3(
                    fallbackX + _settings.Data.OffsetX,
                    -halfH * 0.46f + _settings.Data.OffsetY,
                    Mathf.Max(distance * 0.72f, 0.45f));
                _root.localRotation = Quaternion.identity;
                return;
            }

            if (IsSpaceAnchor())
            {
                ApplyScale();

                float pitch = Mathf.Clamp(_settings.Data.Pitch, -89f, 89f);
                float yaw = Mathf.Repeat(_settings.Data.Yaw, 360f);
                Quaternion bearing = Quaternion.Euler(-pitch, yaw, 0f);
                Vector3 direction = bearing * Vector3.forward;

                _root.position = camera.transform.position + direction * Mathf.Max(0.10f, distance);
                _root.rotation = bearing;
                _root.localScale = Vector3.one * (BaseScale() * UserTextScale());
                return;
            }

            ApplyScale();
            _root.localPosition = new Vector3(
                _settings.Data.OffsetX,
                _settings.Data.OffsetY,
                distance);
            _root.localRotation = Quaternion.identity;
        }

        public void RefreshAppearance(Camera camera)
        {
            if (_root == null)
            {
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
                    UIFactory.SetShadow(row.Label, _settings.Data.Shadow);
                    UIFactory.SetShadow(row.Value, _settings.Data.Shadow);
                }
            }
            UIFactory.SetShadow(_title, _settings.Data.Shadow);
            UIFactory.SetShadow(_summary, _settings.Data.Shadow);
            UIFactory.SetShadow(_footer, _settings.Data.Shadow);
            ApplyScale();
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
