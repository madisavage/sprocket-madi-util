extern alias UnityCoreModule;

using System;
using UnityEngine.UI;
using Color32 = UnityCoreModule::UnityEngine.Color32;
using FilterMode = UnityCoreModule::UnityEngine.FilterMode;
using GameObject = UnityCoreModule::UnityEngine.GameObject;
using HideFlags = UnityCoreModule::UnityEngine.HideFlags;
using Rect = UnityCoreModule::UnityEngine.Rect;
using RectTransform = UnityCoreModule::UnityEngine.RectTransform;
using Sprite = UnityCoreModule::UnityEngine.Sprite;
using Texture2D = UnityCoreModule::UnityEngine.Texture2D;
using TextureFormat = UnityCoreModule::UnityEngine.TextureFormat;
using Vector2 = UnityCoreModule::UnityEngine.Vector2;

namespace MadiLib
{
    /// <summary>
    /// A picture drawn from pixels, shown beside a <see cref="Window"/>,
    /// such as a diagram of what a tool will build. Changing its pixels
    /// updates it on screen without redrawing the window.
    /// </summary>
    /// <example><code>
    /// var picture = new Picture(400, 200);
    /// picture.Set(pixels);           // Color32[400 * 200], rows from the top
    /// picture.ShowBeside(window);    // in the window's draw function
    /// </code></example>
    public sealed class Picture
    {
        // Gap between the window's right edge and the picture, in pixels
        private const float Gap = 8f;

        private readonly int width;
        private readonly int height;
        private Texture2D? texture;
        private Sprite? sprite;
        // Our own image, not one of the game's pooled widgets, so nothing else is handed our size or sprite
        private Image? image;

        /// <summary>Makes a blank picture.</summary>
        /// <param name="width">Width in pixels, also its size on screen.</param>
        /// <param name="height">Height in pixels, also its size on screen.</param>
        public Picture(int width, int height)
        {
            this.width = width;
            this.height = height;
        }

        /// <summary>Replaces the pixels: <paramref name="pixels"/> holds width × height colours, rows from the top.</summary>
        public void Set(Color32[] pixels)
        {
            if (pixels.Length != width * height)
                throw new ArgumentException($"expected {width * height} pixels, got {pixels.Length}", nameof(pixels));
            // A scene change destroys the texture
            if (texture == null || texture.WasCollected)
            {
                texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point };
                sprite = null;
            }
            // Unity's rows run from the bottom
            var flipped = new Color32[pixels.Length];
            for (int row = 0; row < height; row++)
                Array.Copy(pixels, row * width, flipped, (height - 1 - row) * width, width);
            texture.SetPixels32(flipped);
            texture.Apply();
        }

        /// <summary>
        /// Shows the picture outside <paramref name="window"/>'s right edge,
        /// level with its top. It moves and hides with the window. Call
        /// <see cref="Set"/> first; does nothing while the window is closed.
        /// </summary>
        public void ShowBeside(Window window)
        {
            RectTransform? frame = window.Frame;
            if (frame == null || texture == null)
                return;
            if (sprite == null || sprite.WasCollected)
            {
                sprite = Sprite.Create(texture, new Rect(0f, 0f, width, height), new Vector2(0.5f, 0.5f));
                sprite.hideFlags = HideFlags.HideAndDontSave;
            }
            // Gone with its window after a scene change, or not made yet
            bool missing = image == null || image.WasCollected || image.gameObject == null;
            if (missing)
            {
                var holder = new GameObject("MadiLib picture");
                holder.transform.SetParent(frame, false);
                image = holder.AddComponent<Image>();
                image.raycastTarget = false;
                RectTransform box = image.rectTransform;
                box.anchorMin = new Vector2(1f, 1f);
                box.anchorMax = new Vector2(1f, 1f);
                box.pivot = new Vector2(0f, 1f);
                box.anchoredPosition = new Vector2(Gap, 0f);
                box.sizeDelta = new Vector2(width, height);
            }
            image!.sprite = sprite;
        }
    }
}
