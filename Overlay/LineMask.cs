using System.Collections.Generic;
using UnityEngine;

namespace DvMod.HeadsUpDisplay
{
    /// <summary>
    /// One ink of a <see cref="LineRaster"/> as a white texture with lines in its alpha channel.
    /// Tinting it with GUI.color matches drawing white quads with that colour.
    /// </summary>
    internal sealed class LineMask
    {
        private readonly List<int> lit = new List<int>();
        private Texture2D? texture;

        /// <summary>Unity can destroy textures under a live mod; the owner must then paint again.</summary>
        public bool Lost => lit.Count > 0 && texture == null;

        public void Paint(LineRaster raster, byte ink)
        {
            var any = false;
            foreach (var cell in raster.Lit)
                if (raster.Ink(cell) == ink) { any = true; break; }
            if (!any && lit.Count == 0) return;
            var width = raster.Width;
            var height = raster.Height;
            var fresh = texture == null || texture.width != width || texture.height != height;
            if (fresh)
            {
                Release();
                if (!any) return;
                texture = new Texture2D(width, height, TextureFormat.RGBA32, false, true)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave,
                };
            }
            var clear = new Color32(255, 255, 255, 0);
            var solid = new Color32(255, 255, 255, 255);
            var pixels = texture!.GetRawTextureData<Color32>();
            if (fresh) for (var index = 0; index < pixels.Length; index++) pixels[index] = clear;
            else foreach (var index in lit) pixels[index] = clear;
            lit.Clear();
            foreach (var cell in raster.Lit)
            {
                if (raster.Ink(cell) != ink) continue;
                // Texture rows run upwards; screen rows run downwards.
                var index = (height - 1 - cell / width) * width + cell % width;
                pixels[index] = solid;
                lit.Add(index);
            }
            texture.Apply(false, false);
        }

        /// <summary>Paints at one texel per pixel; the position must be on the pixel grid.</summary>
        public void Draw(Vector2 position, Color color)
        {
            if (lit.Count == 0 || texture == null) return;
            var saved = GUI.color;
            GUI.color = new Color(color.r, color.g, color.b, color.a * saved.a);
            GUI.DrawTexture(new Rect(position.x, position.y, texture.width, texture.height), texture);
            GUI.color = saved;
        }

        public void Release()
        {
            if (texture != null) Object.Destroy(texture);
            texture = null;
            lit.Clear();
        }
    }
}
