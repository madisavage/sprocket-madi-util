using System;
using System.Collections.Generic;

namespace MadiLib
{
    /// <summary>
    /// Work to do every frame, in or out of battle, for plugins without a
    /// game method of their own to patch. Keep it cheap: it runs on every frame.
    /// </summary>
    /// <example><code>
    /// Frames.Add(() =>
    /// {
    ///     using var _ = Profile.Measure("myPlugin: keep things hidden");
    ///     KeepHidden();
    /// });
    /// </code></example>
    public static class Frames
    {
        private static readonly List<Action> handlers = new();
        // One-off calls, each with the frames left before it runs
        private static readonly List<(int Frames, Action Action)> later = new();

        /// <summary>Calls <paramref name="onFrame"/> once a frame from now on. If it throws, it's removed and the error logged.</summary>
        public static void Add(Action onFrame) => handlers.Add(onFrame);

        /// <summary>
        /// Calls <paramref name="action"/> once, <paramref name="frames"/> frames from now: for work that has to wait
        /// until the game has caught up, such as copying a part whose mesh was just changed. If it throws, the error is logged.
        /// </summary>
        public static void Later(int frames, Action action) => later.Add((frames, action));

        internal static void Run()
        {
            for (int i = later.Count - 1; i >= 0; i--)
            {
                (int frames, Action action) = later[i];
                if (frames > 0)
                {
                    later[i] = (frames - 1, action);
                    continue;
                }
                later.RemoveAt(i);
                try
                {
                    action();
                }
                catch (Exception e)
                {
                    Plugin.Logger.LogError($"Delayed call threw: {e}");
                }
            }
            for (int i = handlers.Count - 1; i >= 0; i--)
            {
                try
                {
                    handlers[i]();
                }
                catch (Exception e)
                {
                    Plugin.Logger.LogError($"Per-frame handler removed after it threw: {e}");
                    handlers.RemoveAt(i);
                }
            }
        }
    }
}
