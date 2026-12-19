using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace LunarEscape.Tests
{
    internal static class TransferCaptionChecks
    {
        public static void AssertBlackWithText(Camera camera)
        {
            // 读真实相机，防止黑幕把已经激活的标题一并盖住。
            const int width = 1280, height = 720;
            var target = RenderTexture.GetTemporary(width, height, 24);
            var pixels = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var previous = RenderTexture.active;
            try
            {
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = target });
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                var data = pixels.GetPixels32();
                int bright = 0, outside = 0;
                for (int i = 0; i < data.Length; ++i)
                {
                    Color32 c = data[i];
                    int x = i % width, y = i / width;
                    if (Mathf.Abs(y - height / 2) > 60 || x < 36 || x >= width - 36)
                    {
                        if (c.r > 4 || c.g > 4 || c.b > 4) outside++;
                    }
                    else if (c.r > 175 && c.g > 175 && c.b > 175) bright++;
                }
                Assert.That(outside, Is.Zero, "黑幕四周不应露出天体、仪表或控制器。");
                Assert.That(bright, Is.GreaterThan(500), "画面中央应显示清晰的白色大字。");
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(pixels);
            }
        }
    }
}
