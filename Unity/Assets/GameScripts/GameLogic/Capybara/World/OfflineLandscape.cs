using UnityEngine;

namespace CapybaraRebuild
{
    /// <summary>为离线场景生成地形与远近景纹理。</summary>
    internal static class OfflineLandscape
    {
        /// <summary>生成离线地貌纹理时的水平尺寸。</summary>
        private const int Width = 384;

        /// <summary>获取地形绘制使用的底色。</summary>
        /// <param name="map">玩法当前使用的地图。</param>
        internal static Color TerrainColor(ChapterMap map)
        {
            if (ColorUtility.TryParseHtmlString(map.groundColor, out var tint)) return tint;
            return Color.HSVToRGB(Mathf.Repeat(map.id * .137f, 1), .24f, .55f);
        }

        /// <summary>生成远景层的纹理。</summary>
        /// <param name="mapId">地图配置标识。</param>
        /// <param name="terrain">当前地貌类型。</param>
        internal static Texture2D Distant(int mapId, Color terrain)
        {
            const int height = 160;
            var pixels = new Color32[Width * height];
            var sky = Color.Lerp(new Color(.22f, .36f, .47f), terrain, .22f);
            var horizon = Color.Lerp(new Color(.80f, .82f, .76f), terrain, .18f);
            var ridge = Color.Lerp(sky, horizon, .42f);
            var foothill = Color.Lerp(sky, terrain, .55f);
            float phase = Mathf.Repeat(mapId * .193f, 1);
            for (int x = 0; x < Width; x++)
            {
                float u = x / (float)Width;
                float ridgeTop = .33f + .075f * Wave(u, phase, 2) + .046f * Wave(u, phase, 5);
                float foothillTop = .17f + .055f * Wave(u, phase + .32f, 3) + .023f * Wave(u, phase, 7);
                for (int y = 0; y < height; y++)
                {
                    float v = y / (float)(height - 1);
                    Color color = Color.Lerp(horizon, sky, v);
                    color = Color.Lerp(color, ridge, Mathf.Clamp01((ridgeTop - v) * height + .5f));
                    color = Color.Lerp(color, foothill, Mathf.Clamp01((foothillTop - v) * height + .5f));
                    pixels[y * Width + x] = color;
                }
            }
            return Upload(pixels, height, "Offline distant landscape");
        }

        /// <summary>生成路边景物的纹理。</summary>
        /// <param name="mapId">地图配置标识。</param>
        /// <param name="terrain">当前地貌类型。</param>
        internal static Texture2D Roadside(int mapId, Color terrain)
        {
            const int height = 80;
            var pixels = new Color32[Width * height];
            var shadow = Color.Lerp(terrain, new Color(.11f, .20f, .23f), .42f);
            var highlight = Color.Lerp(terrain, new Color(.79f, .82f, .68f), .40f);
            float phase = Mathf.Repeat(mapId * .217f, 1);
            for (int x = 0; x < Width; x++)
            {
                float u = x / (float)Width;
                float top = .37f + .15f * Wave(u, phase, 4) + .08f * Wave(u, phase, 9);
                float lip = .21f + .059f * Wave(u, phase, 6);
                for (int y = 0; y < height; y++)
                {
                    float v = y / (float)(height - 1);
                    Color color = Color.Lerp(shadow, highlight, Mathf.Clamp01(v * 1.8f));
                    color = Color.Lerp(color, shadow, Mathf.Clamp01((lip - v) * height) * .35f);
                    color.a = Mathf.Clamp01((top - v) * height + .5f);
                    pixels[y * Width + x] = color;
                }
            }
            return Upload(pixels, height, "Offline roadside landscape");
        }

        /// <summary>计算地形纹理生成使用的波形。</summary>
        /// <param name="u">用于插值或采样的进度坐标。</param>
        /// <param name="phase">当前所处的玩法或动作阶段。</param>
        /// <param name="frequency">周期变化的频率。</param>
        private static float Wave(float u, float phase, int frequency) =>
            Mathf.Sin((u * frequency + phase) * (2 * Mathf.PI));

        /// <summary>将生成的像素写入显示纹理。</summary>
        /// <param name="pixels">保存纹理颜色的像素缓冲。</param>
        /// <param name="height">目标区域的高度。</param>
        /// <param name="name">需要查找或展示的名称。</param>
        private static Texture2D Upload(Color32[] pixels, int height, string name)
        {
            var texture = new Texture2D(Width, height, TextureFormat.RGBA32, false)
            {
                name = name,
                wrapModeU = TextureWrapMode.Repeat,
                wrapModeV = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }
    }
}
