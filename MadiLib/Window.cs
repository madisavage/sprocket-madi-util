extern alias UnityCoreModule;

using System;
using System.Collections.Generic;
using DynamicGUI;
using Sprocket.UI;
using RectTransform = UnityCoreModule::UnityEngine.RectTransform;
using UnityObject = UnityCoreModule::UnityEngine.Object;
using Vector2 = UnityCoreModule::UnityEngine.Vector2;

namespace MadiLib
{
    /// <summary>
    /// A floating window in the game's own panel style, for tools too big
    /// for an editor panel section. It has a title bar to drag it by and
    /// draws its contents with the same <c>IGUIElementDrawer</c> calls as an
    /// editor panel. It isn't saved anywhere: it closes when the game
    /// changes scene and starts closed each session.
    /// </summary>
    /// <example><code>
    /// var window = new Window("Composite designer", 440f, 680f, DrawDesigner);
    /// window.Open();
    /// // after a change that adds or removes rows:
    /// window.Redraw();
    /// </code></example>
    public sealed class Window
    {
        // Open windows, rebuilt on the frame after Redraw asks
        private static readonly List<Window> open = new();

        private readonly string title;
        private readonly float width;
        private readonly float height;
        private readonly Action<IGUIElementDrawer> draw;
        private Panel? panel;
        private bool dirty;
        // Logged once: a broken draw would otherwise log every rebuild
        private bool broken;

        /// <summary>Makes a closed window; <see cref="Open"/> shows it.</summary>
        /// <param name="title">Shown in the title bar.</param>
        /// <param name="width">Width in screen pixels at the game's UI scale.</param>
        /// <param name="height">Height in screen pixels at the game's UI scale.</param>
        /// <param name="draw">
        /// Draws the contents, below the title bar. Called on opening and on
        /// each <see cref="Redraw"/>. Cache any properties and callbacks it
        /// draws (see <see cref="ObjectCache{T}"/>), or they get collected.
        /// </param>
        public Window(string title, float width, float height, Action<IGUIElementDrawer> draw)
        {
            this.title = title;
            this.width = width;
            this.height = height;
            this.draw = draw;
        }

        /// <summary>Whether the window is on screen.</summary>
        public bool IsOpen
        {
            get
            {
                if (!Alive)
                    return false;
                // Hidden by its title bar's close button
                return panel!.gameObject.activeSelf;
            }
        }

        /// <summary>The window's frame while it's open, for things shown beside it; null while closed.</summary>
        internal RectTransform? Frame
        {
            get
            {
                if (!IsOpen)
                    return null;
                return panel!.panel;
            }
        }

        // False once a scene change has destroyed the panel, or before the first Open
        private bool Alive
        {
            get
            {
                if (panel == null || panel.WasCollected)
                    return false;
                return panel.gameObject != null;
            }
        }

        /// <summary>Shows the window in the middle of the screen, or redraws it if it's already open.</summary>
        public void Open()
        {
            if (Alive)
            {
                panel!.gameObject.SetActive(true);
            }
            else
            {
                Vector2 middle = new Vector2(0.5f, 0.5f);
                panel = Panel.New(title, middle, middle, new Vector2(width, height));
                if (!open.Contains(this))
                    open.Add(this);
            }
            Build();
        }

        /// <summary>Closes the window. Its contents are drawn again on the next <see cref="Open"/>.</summary>
        public void Close()
        {
            open.Remove(this);
            if (Alive)
                UnityObject.Destroy(panel!.gameObject);
            panel = null;
        }

        /// <summary>
        /// Draws the contents again on the next frame. Safe to call from a
        /// control's own callback, which a rebuild straight away would destroy
        /// while it runs.
        /// </summary>
        public void Redraw() => dirty = true;

        private void Build()
        {
            dirty = false;
            DynamicGUILayout layout = panel!.Layout;
            // The panel has its own title bar, with the close button
            layout.Clear();
            IGUIElementDrawer? drawer = layout.TryCast<IGUIElementDrawer>();
            if (drawer == null)
                return;
            try
            {
                draw(drawer);
            }
            catch (Exception e)
            {
                if (!broken)
                    Plugin.Logger.LogError($"Couldn't draw the \"{title}\" window, it shows what was drawn before the error: {e}");
                broken = true;
            }
            layout.Apply();
        }

        /// <summary>Rebuilds windows that asked to, and forgets ones a scene change destroyed. Called every frame.</summary>
        internal static void Update()
        {
            if (open.Count == 0)
                return;
            using Profile.Section _ = Profile.Measure("MadiLib.Window");
            foreach (Window window in open.ToArray())
            {
                if (!window.Alive)
                {
                    open.Remove(window);
                    window.panel = null;
                    continue;
                }
                // Hidden by the close button: rebuilt when opened again
                if (!window.IsOpen)
                    continue;
                if (window.dirty)
                    window.Build();
            }
        }
    }
}
