using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace DressmakerAutoSew
{
    // The button pictures (Icon illustrations by 老舗のきんたま屋さん), built into the DLL as embedded resources.
    public static class Icons
    {
        public const string CutAll = "CutAll";
        public const string PlaceAll = "PlaceAll";
        public const string RemoveAll = "RemoveAll";
        public const string RecycleAll = "RecycleAll";

        static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        // The icon as a sprite, trimmed to its visible part; null if it can't be loaded.
        public static Sprite Get(string name)
        {
            if (Cache.TryGetValue(name, out Sprite cached) && cached != null)
                return cached;
            Sprite sprite = Load(name);
            Cache[name] = sprite;
            return sprite;
        }

        static Sprite Load(string name)
        {
            string resource = "DressmakerAutoSew.Icons." + name + ".png";
            using (Stream stream = typeof(Icons).Assembly.GetManifestResourceStream(resource))
            {
                if (stream == null)
                {
                    Plugin.Log.LogWarning("Icon " + resource + " is missing from the DLL.");
                    return null;
                }
                var bytes = new byte[stream.Length];
                int read = 0;
                while (read < bytes.Length)
                {
                    int got = stream.Read(bytes, read, bytes.Length - read);
                    if (got <= 0)
                        break;
                    read += got;
                }

                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(texture, bytes))
                {
                    Plugin.Log.LogWarning("Icon " + name + " could not be read.");
                    return null;
                }
                texture.name = "AutoSew" + name;
                texture.wrapMode = TextureWrapMode.Clamp;
                texture.hideFlags = HideFlags.DontUnloadUnusedAsset;

                Sprite sprite = Sprite.Create(texture, VisibleRect(texture), new Vector2(0.5f, 0.5f), 100f);
                sprite.name = texture.name;
                sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
                return sprite;
            }
        }

        // The smallest rectangle around every pixel that isn't (almost) fully transparent.
        static Rect VisibleRect(Texture2D texture)
        {
            Color32[] pixels = texture.GetPixels32();
            int width = texture.width;
            int height = texture.height;
            int minX = width, minY = height, maxX = -1, maxY = -1;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    if (pixels[y * width + x].a <= 8)
                        continue;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
            if (maxX < 0)
                return new Rect(0, 0, width, height);
            return new Rect(minX, minY, maxX - minX + 1, maxY - minY + 1);
        }
    }
}