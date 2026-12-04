using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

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
                // Update the button state immediately instead of waiting for
                // the pointer to leave and trigger SetHover.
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
        public static Material ImageMaterial;
        public static Sprite RoundedSprite;
        public static Sprite WhiteSprite;
        public static bool Initialized;

        private const string PrewarmChars =
            "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 .,:;!?%+-/()[]<>=#@&*_'\"";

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
            ImageMaterial = CreateMaterial(shader, false);
            RoundedSprite = CreateRoundedSprite(64, 16);
            WhiteSprite = CreateWhiteSprite();

            if (Font != null)
            {
                try
                {
                    for (int size = 12; size <= 34; size++)
                    {
                        Font.RequestCharactersInTexture(PrewarmChars, size, FontStyle.Normal);
                    }
                }
                catch
                {
                    // ignored
                }
            }

            Initialized = true;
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
            if (graphic == null || graphic.GetComponent<Shadow>() != null)
            {
                return;
            }
            var shadow = graphic.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
            shadow.effectDistance = new Vector2(1.2f, -1.2f);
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
            if (enabled)
            {
                AddShadow(graphic);
            }
            else
            {
                RemoveShadow(graphic);
            }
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
