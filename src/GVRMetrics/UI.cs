using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.XR;

namespace GVRMetrics
{
    public sealed class MenuButton : MonoBehaviour
    {
        public RectTransform Rect;
        public Image Background;
        public Text Label;
        public Action OnClick;
        public Func<bool> IsOn;
        public Func<string> LabelProvider;
        public string BaseLabel = "";
        public bool IsToggle;
        public bool IsTab;
        public bool Selected;
        public bool Hovered;
        public Color BaseColor = Palette.PanelAlt;
        public Color HoverColor = new Color(0.18f, 0.25f, 0.32f, 1f);
        public Color OnColor = Palette.AccentDim;
        public Color TextColor = Palette.Text;

        public void Refresh()
        {
            bool on = IsOn != null && IsOn();
            if (Background != null)
            {
                Color color = IsTab && Selected ? OnColor : (on ? OnColor : (Hovered ? HoverColor : BaseColor));
                Background.color = color;
            }

            if (Label != null)
            {
                string text;
                if (LabelProvider != null)
                {
                    text = LabelProvider();
                }
                else if (IsToggle)
                {
                    text = (on ? "[X] " : "[ ] ") + BaseLabel;
                }
                else
                {
                    text = BaseLabel;
                }
                Label.text = text;
                Label.color = IsTab && Selected ? Palette.Accent : TextColor;
            }
        }

        public void SetHover(bool hover)
        {
            if (Hovered == hover)
            {
                return;
            }
            Hovered = hover;
            Refresh();
        }

        public void Click()
        {
            try
            {
                if (OnClick != null)
                {
                    OnClick();
                }
            }
            finally
            {
                Refresh();
            }
        }

        public bool Contains(Vector3 worldPoint)
        {
            if (Rect == null)
            {
                return false;
            }
            Vector3 local = Rect.InverseTransformPoint(worldPoint);
            return Rect.rect.Contains(new Vector2(local.x, local.y));
        }
    }

    internal static class UIFactory
    {
        public static Font Font;
        public static Material FontMaterial;
        public static Material FontMaterialHud;
        public static Material FontMaterialGraph;
        public static Material ImageMaterial;
        public static Sprite RoundedSprite;
        public static Sprite WhiteSprite;
        public static bool Initialized;

        private const string PrewarmChars =
            "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 .,:;!?%+-/()[]<>=#@&*_'\"";

        private static readonly System.Collections.Generic.HashSet<int> EnsuredFontSizes =
            new System.Collections.Generic.HashSet<int>();



        public static void Initialize(Font font, Shader shader)
        {
            if (Initialized)
            {
                return;
            }

            Font = font;
            if (shader == null)
            {
                shader = Shader.Find("UI/Default");
            }
            if (shader == null)
            {
                shader = Shader.Find("Sprites/Default");
            }

            FontMaterial = CreateMaterial(shader, true);
            FontMaterialHud = CreateMaterial(shader, true);
            FontMaterialGraph = CreateMaterial(shader, true);
            ImageMaterial = CreateMaterial(shader, false);
            RoundedSprite = CreateRoundedSprite(64, 16);
            WhiteSprite = CreateWhiteSprite();

            if (Font != null)
            {
                try
                {
                    Font.textureRebuilt += OnFontTextureRebuilt;

                    for (int size = 12; size <= 34; size++)
                    {
                        EnsureFontCharactersAtSize(size);
                    }
                }
                catch
                {
                    // ignored
                }

                ApplyPointFiltering(Font);
            }

            Initialized = true;
        }

        /// <summary>
        /// Rasterises the glyph set at one exact pixel size. Unity only
        /// guarantees crisp glyphs at sizes that exist in the atlas; the
        /// overlay rebuilds its font sizes whenever SCALE changes (up to
        /// ~104px at 4x), far beyond the 12-34px menu/graph range, so each
        /// size in use is explicitly requested once instead of relying on
        /// on-demand generation mid-frame.
        /// </summary>
        public static void EnsureFontCharactersAtSize(int size)
        {
            // Above 128px, prewarming the full charset can exceed the
            // atlas; glyphs for actually-rendered strings still
            // generate on demand at that size.
            if (Font == null || size < 1 || size > 128 || !EnsuredFontSizes.Add(size))
            {
                return;
            }

            try
            {
                Font.RequestCharactersInTexture(PrewarmChars, size, FontStyle.Normal);
                ApplyPointFiltering(Font);
            }
            catch
            {
                EnsuredFontSizes.Remove(size);
            }
        }

        private static void OnFontTextureRebuilt(Font font)
        {
            if (font != null && font == Font)
            {
                ApplyPointFiltering(font);
            }
        }

        /// <summary>
        /// Anti-aliasing is disabled on the font atlas: nearest-neighbour
        /// (point) sampling with no anisotropy, so every atlas texel is
        /// drawn as a hard pixel instead of being blended. That is the
        /// sharpest possible rendering for this pixel font. Called
        /// every frame from OverlayView.Tick to counteract atlas
        /// rebuilds resetting the filter mode.
        /// </summary>
        public static void ApplyPointFiltering(Font font)
        {
            if (font == null)
            {
                return;
            }

            try
            {
                // Apply to every material the text can sample through:
                // the font's own atlas material and our shared
                // FontMaterial (Text clones it and swaps mainTexture to
                // the same atlas texture object).
                Material[] materials = { font.material, FontMaterial };
                for (int i = 0; i < materials.Length; i++)
                {
                    Material material = materials[i];
                    if (material != null && material.mainTexture != null)
                    {
                        material.mainTexture.filterMode = FilterMode.Point;
                        material.mainTexture.anisoLevel = 1;
                    }
                }
            }
            catch
            {
                // A font atlas can be unavailable until the first glyph request.
                // We'll retry next frame via ForcePointFilteringNow.
            }
        }

        /// <summary>
        /// Per-eye render target height in pixels. Falls back to the desktop
        /// backbuffer height when no XR device is active.
        /// </summary>
        public static float EyeTextureHeight()
        {
            float height = 0f;
            try
            {
                height = XRSettings.eyeTextureHeight;
            }
            catch
            {
                // ignored
            }

            if (height <= 0f)
            {
                height = Screen.height;
            }
            return Mathf.Max(1f, height);
        }

        /// <summary>
        /// Screen pixels covered by one world-space metre at the supplied
        /// distance. Uses the camera's projection matrix rather than its
        /// fieldOfView because XR runtimes replace that matrix with the
        /// headset's real (often asymmetric) projection.
        /// </summary>
        public static float PixelsPerMeter(Camera camera, float distance)
        {
            if (camera == null)
            {
                return 1000f;
            }

            float m11 = 0f;
            try
            {
                // In XR the camera's plain projectionMatrix is a symmetric
                // FOV matrix, not the headset's real per-eye projection.
                // The stereo matrix carries the true vertical focal length
                // the eye texture was rendered with; using the FOV matrix
                // mis-scales every canvas unit by a fractional factor,
                // which is exactly what makes point-filtered glyphs look
                // uneven and pixelated.
                if (camera.stereoEnabled)
                {
                    m11 = Mathf.Abs(camera.GetStereoProjectionMatrix(Camera.StereoscopicEye.Left).m11);
                }
            }
            catch
            {
                m11 = 0f;
            }

            if (m11 <= 0.001f || float.IsNaN(m11) || float.IsInfinity(m11))
            {
                try
                {
                    m11 = Mathf.Abs(camera.projectionMatrix.m11);
                }
                catch
                {
                    // ignored
                }
            }

            if (m11 <= 0.001f || float.IsNaN(m11) || float.IsInfinity(m11))
            {
                m11 = 1f / Mathf.Tan(Mathf.Clamp(camera.fieldOfView, 1f, 179f) * 0.5f * Mathf.Deg2Rad);
            }

            return m11 * EyeTextureHeight() * 0.5f / Mathf.Max(0.05f, distance);
        }

        /// <summary>
        /// Root scale that maps one canvas unit to exactly one eye-texture
        /// pixel at the supplied distance. With a point-filtered font this
        /// keeps every atlas texel on a single screen pixel instead of
        /// scaling glyphs by a fractional factor.
        /// </summary>
        public static float PixelPerfectScale(Camera camera, float distance)
        {
            float pixelsPerMeter = PixelsPerMeter(camera, distance);
            return 1f / Mathf.Max(0.0001f, pixelsPerMeter);
        }

        /// <summary>
        /// Re-apply point filtering on the currently active font.
        /// Called from OverlayView.Tick every frame the overlay is active,
        /// so AA stays disabled even if Unity rebuilds the font texture.
        /// </summary>
        internal static void ForcePointFilteringNow()
        {
            try
            {
                if (Font != null)
                {
                    ApplyPointFiltering(Font);
                }
            }
            catch { }
        }

        private static Material CreateMaterial(Shader shader, bool font)
        {
            var material = new Material(shader);
            material.name = font ? "GVRMetrics_Font" : "GVRMetrics_Image";
            if (material.HasProperty("_Color"))
            {
                material.SetColor("_Color", Color.white);
            }
            if (material.HasProperty("_TextureSampleAdd"))
            {
                material.SetVector("_TextureSampleAdd", font ? new Vector4(1f, 1f, 1f, 0f) : Vector4.zero);
            }
            if (material.HasProperty("unity_GUIZTestMode"))
            {
                material.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);
            }
            material.renderQueue = 4500;
            return material;
        }

        public static Canvas CreateCanvas(string name, Transform parent, Vector2 size, float scale, int sortingOrder)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas));
            go.transform.SetParent(parent, false);

            var rect = (RectTransform)go.transform;
            rect.sizeDelta = size;
            rect.localPosition = Vector3.zero;
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one * scale;

            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = sortingOrder;
            canvas.pixelPerfect = false;
            canvas.overrideSorting = false;
            if (parent != null)
            {
                Camera camera = parent.GetComponent<Camera>();
                if (camera != null)
                {
                    canvas.worldCamera = camera;
                }
            }
            return canvas;
        }

        public static RectTransform CreatePanel(Transform parent, string name, Vector2 size, Vector2 position, Color color, bool rounded)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;

            var image = go.GetComponent<Image>();
            image.sprite = rounded ? RoundedSprite : WhiteSprite;
            image.type = rounded ? Image.Type.Sliced : Image.Type.Simple;
            image.color = color;
            image.material = ImageMaterial;
            image.raycastTarget = false;
            return rect;
        }

        public static RectTransform CreatePanel(Transform parent, string name, float x, float y, float width, float height, Color color, bool rounded)
        {
            return CreatePanel(parent, name, new Vector2(width, height), new Vector2(x, y), color, rounded);
        }

        public static Text CreateText(Transform parent, string name, string content, int size, Color color, TextAnchor alignment,
            float x, float y, float width, float height, bool shadow)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);

            var text = go.GetComponent<Text>();
            text.font = Font;
            text.fontSize = size;
            text.text = content;
            text.color = color;
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.supportRichText = true;
            text.raycastTarget = false;
            text.fontStyle = FontStyle.Normal;
            text.material = FontMaterial;

            if (shadow)
            {
                AddShadow(text);
            }
            return text;
        }

        public static Text CreateTextCentered(Transform parent, string name, string content, int size, Color color, TextAnchor alignment,
            float x, float y, float width, float height, bool shadow)
        {
            Text text = CreateText(parent, name, content, size, color, alignment, x, y, width, height, shadow);
            var rect = (RectTransform)text.transform;
            rect.pivot = new Vector2(0.5f, 0.5f);
            return text;
        }

        public static MenuButton CreateButton(Transform parent, string name, string label, float x, float y, float width, float height,
            Action onClick, bool shadow, int fontSize = 20)
        {
            RectTransform rect = CreatePanel(parent, name, new Vector2(width, height), new Vector2(x, y), Palette.PanelAlt, true);
            var button = rect.gameObject.AddComponent<MenuButton>();
            button.Rect = rect;
            button.Background = rect.GetComponent<Image>();
            button.OnClick = onClick;
            button.BaseLabel = label;
            button.Label = CreateText(rect, "Label", label, fontSize, Palette.Text, TextAnchor.MiddleCenter, 0f, 0f, width - 16f, height, shadow);
            var labelRect = (RectTransform)button.Label.transform;
            labelRect.pivot = new Vector2(0.5f, 0.5f);
            labelRect.anchoredPosition = Vector2.zero;
            button.Refresh();
            return button;
        }

        public static MenuButton CreateToggle(Transform parent, string name, string label, float x, float y, float width, float height,
            Func<bool> isOn, Action onClick, bool shadow, int fontSize = 20)
        {
            MenuButton button = CreateButton(parent, name, label, x, y, width, height, onClick, shadow, fontSize);
            button.IsToggle = true;
            button.IsOn = isOn;
            button.Refresh();
            return button;
        }

        public static Text CreateSectionLabel(Transform parent, string text, float x, float y, float width, bool shadow)
        {
            Text label = CreateText(parent, "Section", text, 16, Palette.Accent, TextAnchor.MiddleLeft, x, y, width, 24f, shadow);
            label.fontStyle = FontStyle.Normal;
            return label;
        }

        public static void AddShadow(Graphic graphic)
        {
            if (graphic == null)
            {
                return;
            }

            // One text-local unit straight down, no horizontal offset.
            // The distance is derived from this graphic's own font
            // size (1 unit at the authored 21px value size), so the
            // shadow sticks to the text at every scale and in every
            // canvas (menu, HUD, graphs) instead of being coupled to
            // whichever system's raster factor was computed last.
            float distance = 1f;
            Text text = graphic as Text;
            if (text != null)
            {
                distance = Mathf.Max(0.5f, text.fontSize / 21f);
            }

            Shadow shadow = null;
            Shadow[] existingShadows = graphic.GetComponents<Shadow>();
            for (int i = 0; i < existingShadows.Length; i++)
            {
                if (!(existingShadows[i] is Outline))
                {
                    shadow = existingShadows[i];
                    break;
                }
            }
            if (shadow == null)
            {
                shadow = graphic.gameObject.AddComponent<Shadow>();
            }
            shadow.effectColor = new Color(0f, 0f, 0f, 0.9f);
            shadow.effectDistance = new Vector2(0f, -distance);
            shadow.useGraphicAlpha = true;
        }

        public static void RemoveShadow(Graphic graphic)
        {
            if (graphic == null)
            {
                return;
            }
            Shadow shadow = graphic.GetComponent<Shadow>();
            if (shadow != null)
            {
                UnityEngine.Object.Destroy(shadow);
            }
        }

        public static void SetShadow(Graphic graphic, bool enabled)
        {
            ApplyTextEffect(graphic, enabled ? 1 : 0);
        }

        public static void SetOutlineWidth(Material material, float width)
        {
            if (material != null && material.HasProperty("_OutlineWidth"))
            {
                material.SetFloat("_OutlineWidth", width);
            }
        }

        // Outline thickness in atlas texels (= canvas units) for a
        // text size: at least ~1.5 display pixels at the panel depth
        // (pixelUnits = canvas units per display pixel there), at
        // least the font-proportional amount, never more than a
        // quarter of the glyph size.
        public static float OutlineWidthFor(float pixelUnits, int fontSize)
        {
            float proportional = Mathf.Max(0.5f, fontSize / 21f);
            float desired = Mathf.Max(proportional, pixelUnits * 1.5f);
            float cap = Mathf.Max(0.5f, fontSize * 0.25f);
            return Mathf.Min(desired, cap);
        }

        // mode: 0 = SOLID (no shadow), 1 = SHADOW (drop shadow one
        // text-local unit down), 2 = OUTLINE (outline around every
        // letter). Single uGUI effect components per graphic: copies
        // are generated inside the one mesh pass, and all texts in a
        // canvas share one material, so the canvas batches them into
        // a single draw (plus the shader's stereo-instancing variants
        // in VR) - much cheaper than cloned Text objects, each paying
        // a full mesh generation on every value change.
        //
        // Caution: Outline derives from Shadow, so GetComponents<
        // Shadow> also returns outlines. Destroying "all shadows"
        // would kill the keeper outline (deferred destroy makes it
        // vanish at end of frame), so shadow cleanup must skip
        // Outline instances, and exactly one outline/shadow is kept
        // per graphic (extras destroyed): effects apply sequentially
        // and stacked outlines multiply.
        public static void ApplyTextEffect(Graphic graphic, int mode)
        {
            ApplyTextEffect(graphic, mode, 1f);
        }

        public static void ApplyTextEffect(Graphic graphic, int mode, float pixelUnits)
        {
            if (graphic == null)
            {
                return;
            }

            Shadow[] shadows = graphic.GetComponents<Shadow>();
            Outline[] outlines = graphic.GetComponents<Outline>();

            if (mode == 2)
            {
                for (int i = 0; i < shadows.Length; i++)
                {
                    if (!(shadows[i] is Outline))
                    {
                        UnityEngine.Object.Destroy(shadows[i]);
                    }
                }

                Outline outline = null;
                for (int i = 0; i < outlines.Length; i++)
                {
                    if (outline == null)
                    {
                        outline = outlines[i];
                    }
                    else
                    {
                        UnityEngine.Object.Destroy(outlines[i]);
                    }
                }
                if (outline == null)
                {
                    outline = graphic.gameObject.AddComponent<Outline>();
                }

                int fontSize = 21;
                Text text = graphic as Text;
                if (text != null)
                {
                    fontSize = text.fontSize;
                }
                float distance = OutlineWidthFor(pixelUnits, fontSize);
                outline.effectColor = new Color(0f, 0f, 0f, 1f);
                outline.effectDistance = new Vector2(distance, distance);
                outline.useGraphicAlpha = true;
            }
            else if (mode == 1)
            {
                for (int i = 0; i < outlines.Length; i++)
                {
                    UnityEngine.Object.Destroy(outlines[i]);
                }
                bool keptShadow = false;
                for (int i = 0; i < shadows.Length; i++)
                {
                    if (shadows[i] is Outline)
                    {
                        continue;
                    }
                    if (keptShadow)
                    {
                        UnityEngine.Object.Destroy(shadows[i]);
                    }
                    keptShadow = true;
                }
                AddShadow(graphic);
            }
            else
            {
                for (int i = 0; i < shadows.Length; i++)
                {
                    UnityEngine.Object.Destroy(shadows[i]);
                }
                for (int i = 0; i < outlines.Length; i++)
                {
                    UnityEngine.Object.Destroy(outlines[i]);
                }
            }

            // Force regeneration so a reactivated graphic re-applies
            // its (single) effect immediately.
            graphic.SetVerticesDirty();
        }

        public static RawImage CreateRawImage(Transform parent, string name, float x, float y, float width, float height, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);

            var image = go.GetComponent<RawImage>();
            image.color = color;
            image.material = ImageMaterial;
            image.raycastTarget = false;
            return image;
        }

        public static Image CreateImage(Transform parent, string name, float x, float y, float width, float height, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);

            var image = go.GetComponent<Image>();
            image.sprite = WhiteSprite;
            image.type = Image.Type.Simple;
            image.color = color;
            image.material = ImageMaterial;
            image.raycastTarget = false;
            return image;
        }

        private static Sprite CreateRoundedSprite(int size, int radius)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.name = "GVRMetrics_Rounded";
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float cx = Mathf.Clamp(x, radius, size - 1 - radius);
                    float cy = Mathf.Clamp(y, radius, size - 1 - radius);
                    float distance = Vector2.Distance(new Vector2(x, y), new Vector2(cx, cy));
                    float alpha = Mathf.Clamp01(radius + 0.5f - distance);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
        }

        private static Sprite CreateWhiteSprite()
        {
            var texture = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            texture.name = "GVRMetrics_White";
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            var pixels = new Color32[16];
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = new Color32(255, 255, 255, 255);
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}
