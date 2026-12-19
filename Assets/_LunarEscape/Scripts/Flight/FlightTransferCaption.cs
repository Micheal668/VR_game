using TMPro;
using UnityEngine;

namespace LunarEscape
{
    // 往返使用相同的读字时间。位移与淡变由各自的飞行时钟控制。
    internal static class FlightTransferCaption
    {
        public const float HoldSeconds = 5f;

        public static void Show(TMP_Text label, Camera eye, string text, bool orbit)
        {
            // 画布在眼前 1.8 米，1 单位为 1 毫米。窄屏允许换行，避免将俄语缩成小字。
            float width = eye.stereoEnabled ? 2000f : Mathf.Min(2100f,
                .86f * 3600f * Mathf.Tan(eye.fieldOfView * .5f * Mathf.Deg2Rad) * eye.aspect);
            var rect = label.rectTransform;
            rect.anchoredPosition = orbit ? new Vector2(0, 690) : Vector2.zero;
            rect.sizeDelta = new Vector2(width, 300);
            label.enableAutoSizing = true;
            label.fontSizeMin = orbit ? 42 : 64;
            label.fontSizeMax = orbit ? 82 : 104;
            label.textWrappingMode = width < 1780 ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            label.text = text;
            label.alpha = 1;
            label.gameObject.SetActive(true);
        }

        public static TMP_Text CreateReturnLabel(Camera eye, TMP_FontAsset font, out Material material)
        {
            var canvas = new GameObject("Earth transfer captions", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
            canvas.gameObject.layer = LayerMask.NameToLayer("UI");
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = eye;
            canvas.transform.SetParent(eye.transform, false);
            canvas.transform.localPosition = Vector3.forward * 1.8f;
            canvas.transform.localScale = Vector3.one * .001f;

            var label = new GameObject("Earth transfer caption", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
            label.gameObject.layer = canvas.gameObject.layer;
            label.transform.SetParent(canvas.transform, false);
            label.raycastTarget = false;
            label.alignment = TextAlignmentOptions.Center;
            label.font = font;
            // 飞行黑幕球在 Overlay+100；只让这一行字画在它上面，保持仪表和手部被遮挡。
            material = new Material(font.material)
            {
                shader = Shader.Find("TextMeshPro/Mobile/Distance Field Overlay"),
                renderQueue = 4200
            };
            label.fontSharedMaterial = material;
            return label;
        }
    }
}
