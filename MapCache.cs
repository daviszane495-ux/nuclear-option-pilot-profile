using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PilotProfile
{
    /// <summary>
    /// Saves the game's map picture (MapSettings.MapImage) the first time you fly on each map, so the
    /// flight map in the profile (main menu, where no map is loaded) can draw it behind your path.
    /// One PNG per map, at most 1024 px. The picture covers MapSize metres centred on world origin.
    /// </summary>
    internal static class MapCache
    {
        const int MaxSize = 1024;
        static readonly Dictionary<string, Texture2D> _loaded = new Dictionary<string, Texture2D>();

        static string Dir => Path.Combine(BepInEx.Paths.ConfigPath, "PilotProfile", "maps");

        public static string Key(string mapName)
        {
            var k = (mapName ?? "").Replace("(Clone)", "").Trim();
            foreach (var c in Path.GetInvalidFileNameChars()) k = k.Replace(c, '_');
            return k;
        }

        /// <summary>The map you're flying on now, or null. Saves its picture if it isn't saved yet.</summary>
        public static MapEntry Current(Stats s)
        {
            MapSettings ms;
            try { ms = NetworkSceneSingleton<LevelInfo>.i?.LoadedMapSettings; }
            catch { return null; }
            if (ms == null) return null;
            string key = Key(ms.name);
            if (key == "") return null;
            var e = s.maps.Find(m => m.key == key);
            if (e == null) s.maps.Add(e = new MapEntry { key = key, sizeX = ms.MapSize.x, sizeY = ms.MapSize.y });
            var file = Path.Combine(Dir, key + ".png");
            if (!File.Exists(file) && !_failed.Contains(key))
            {
                try { Capture(ms.MapImage, file); }
                catch (Exception ex) { _failed.Add(key); Plugin.Log($"Map picture for {key} not saved: {ex.Message}"); }
            }
            return e;
        }

        static readonly HashSet<string> _failed = new HashSet<string>();

        static void Capture(Sprite spr, string file)
        {
            if (spr == null || spr.texture == null) throw new Exception("map has no picture");
            var tex = spr.texture;
            var r = spr.textureRect;
            float aspect = r.width / Math.Max(1f, r.height);
            int w = aspect >= 1f ? MaxSize : Mathf.RoundToInt(MaxSize * aspect), h = aspect >= 1f ? Mathf.RoundToInt(MaxSize / aspect) : MaxSize;
            w = Math.Min(w, (int)r.width); h = Math.Min(h, (int)r.height);
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            var prev = RenderTexture.active;
            try
            {
                // Copy just the sprite's part of its (possibly shared) texture, scaled down.
                Graphics.Blit(tex, rt, new Vector2(r.width / tex.width, r.height / tex.height), new Vector2(r.x / tex.width, r.y / tex.height));
                RenderTexture.active = rt;
                var outTex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                outTex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                outTex.Apply();
                Directory.CreateDirectory(Dir);
                File.WriteAllBytes(file, outTex.EncodeToPNG());
                UnityEngine.Object.Destroy(outTex);
                Plugin.Log($"Saved map picture {file}");
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        /// <summary>The saved picture for a map, or null.</summary>
        public static Texture2D Get(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (_loaded.TryGetValue(key, out var t) && t != null) return t;
            var file = Path.Combine(Dir, key + ".png");
            if (!File.Exists(file)) return null;
            try
            {
                t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!t.LoadImage(File.ReadAllBytes(file))) return null;
                t.wrapMode = TextureWrapMode.Clamp;
                _loaded[key] = t;
                return t;
            }
            catch { return null; }
        }

        /// <summary>True when the picture is a transparent land mask (the game tints it) rather than a full image.</summary>
        public static bool IsMask(Texture2D t)
        {
            try
            {
                int clear = 0, n = 0;
                for (int y = 8; y < t.height; y += t.height / 16)
                    for (int x = 8; x < t.width; x += t.width / 16) { n++; if (t.GetPixel(x, y).a < 0.5f) clear++; }
                return n > 0 && clear > n / 20;
            }
            catch { return false; }
        }
    }

    [Serializable]
    public class MapEntry
    {
        public string key;
        public float sizeX, sizeY; // metres
    }
}
