using System;
using System.Collections.Generic;
using UnityEngine;

namespace PlanBuild.Client
{
    // The Blueprints tab's index (BlueprintIndex) plus what needs the running game: footprint textures,
    // made only for rows on screen and kept in a capped cache that destroys what it evicts, and the
    // game's piece lookup for the unavailable count.
    internal sealed class BlueprintBrowser : BlueprintIndex
    {
        public const int TextureCacheSize = 96;
        private const int TexturesPerFrame = 8;

        private readonly LruCache<string, Texture2D> textures;
        private int texturesMade;

        public BlueprintBrowser() : base(Known)
        {
            textures = new LruCache<string, Texture2D>(TextureCacheSize, (_, texture) => { if (texture) UnityEngine.Object.Destroy(texture); });
        }

        // The game's piece lookup, or null while there is no ZNetScene (the main menu).
        private static Func<string, bool> Known()
        {
            var scene = ZNetScene.instance;
            if (!scene) return null;
            return name => scene.GetPrefab(name);
        }

        public override void Work(IEnumerable<string> visible)
        {
            texturesMade = 0;
            base.Work(visible);
        }

        // The cached texture for a row on screen, made now if the per-frame allowance permits.
        public Texture2D Texture(Entry entry)
        {
            if (entry?.Thumbnail == null) return null;
            string key = entry.TextureKey;
            if (textures.TryGet(key, out var cached) && cached) return cached;
            if (texturesMade >= TexturesPerFrame) return null;
            texturesMade++;
            var texture = MakeTexture(entry.Thumbnail);
            textures.Add(key, texture);
            return texture;
        }

        private static readonly Color32 Empty = new Color32(0, 0, 0, 0);
        private static readonly Color32 Low = new Color32(110, 80, 45, 255);
        private static readonly Color32 High = new Color32(255, 214, 120, 255);

        private static Texture2D MakeTexture(BlueprintThumbnail thumbnail)
        {
            int size = thumbnail.Size;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Schemheim blueprint thumbnail",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            var pixels = new Color32[size * size];
            for (int i = 0; i < pixels.Length; i++)
            {
                byte value = thumbnail.Cells[i];
                pixels[i] = value == 0 ? Empty : Color32.Lerp(Low, High, (value - BlueprintThumbnail.Lowest) / (255f - BlueprintThumbnail.Lowest));
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        public override void Dispose()
        {
            base.Dispose();
            textures.Clear();
        }
    }
}
