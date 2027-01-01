extern alias UnityCoreModule;

using System;
using System.Collections.Generic;
using System.Linq;
using MadiLib;
using Sprocket.DamageModelling;
using N = System.Numerics.Vector3;
using Vector3 = UnityCoreModule::UnityEngine.Vector3;

namespace Rounds
{
    /// <summary>
    /// Non-explosive reactive armour: a plate whose material file has <c>"nera": mm</c> in its properties
    /// is an interlayer that swells as a penetrator goes through, pushing its flyer plates across the
    /// penetrator's path. Each penetrator's plugin scales <see cref="Loss"/> for itself (a HEAT jet loses
    /// it all; a long rod a little).
    /// </summary>
    public static class Nera
    {
        // Interlayer thickness (m, normal to the plate) and room behind (m) at which NERA has its full effect; thinner or closer takes less, in proportion
        private const float Interlayer = 0.010f, Room = 0.030f;

        /// <summary>Materials with <c>"nera"</c>, as the penetration sim knows them: name, and the most it takes off a HEAT jet (mm).</summary>
        public static readonly Dictionary<(float Spall, float Rha, float Density), (string Name, float Value)> Materials = TechFiles.Flagged(TechFiles.Folder, "nera");

        internal static void Load()
        {
            Plugin.Logger.LogInfo(Materials.Count == 0 ? "No NERA materials." : $"NERA materials: {string.Join(", ", Materials.Values.Select(n => $"{n.Name} ({n.Value:0} mm)"))}.");
        }

        /// <summary>
        /// What NERA takes (mm, as against a HEAT jet) off a penetrator leaving plate fragment
        /// <paramref name="plate"/> into a gap of <paramref name="room"/> m: for each NERA interlayer that is that plate,
        /// or the one touching it in front (the back flyer plate between), its <c>nera</c> × sin²θ (θ the penetrator's
        /// angle to the interlayer's normal; the plates bulge across it only at an angle) × its normal thickness over
        /// 10 mm × the room over 30 mm (no room, no bulge), each capped at 1. The plates either side are ordinary plates.
        /// Touching plates are found as for ERA (<see cref="Plates.Stack"/>).
        /// </summary>
        /// <param name="simulation">The hit's simulation.</param>
        /// <param name="plate">The plate fragment the penetrator is leaving.</param>
        /// <param name="room">The gap behind it, in m.</param>
        /// <param name="log">Given each element's line, if any.</param>
        public static float Loss(PenetrationSimulation simulation, int plate, float room, Action<string>? log = null)
        {
            if (Materials.Count == 0 || plate < 0)
                return 0f;
            IntPtr pointer = simulation.Pointer;
            float roomFactor = Math.Min(room / Room, 1f);
            float loss = 0f;
            // The plate being left and the one touching it in front: an element pressed against thick armour has no room to bulge, whatever gap is behind the armour
            foreach (int at in Plates.Stack(simulation, plate, 2))
            {
                FragmentInfo fragment = Fragments.Get(pointer, at);
                if (fragment.Material < 0)
                    continue;
                MaterialInfo m = simulation.materials[fragment.Material];
                if (!Materials.TryGetValue((m.spallFactor, m.rhaFactor, m.density), out (string Name, float Value) material))
                    continue;
                N? face = Plates.EntryFace(simulation, at);
                if (face == null)
                    break;
                FragmentInfo entry = Fragments.Get(pointer, fragment.Parent);
                float cos = Math.Clamp(Math.Abs(N.Dot(N.Normalize(Plates.Num(entry.Direction)), face.Value)), 0f, 1f);
                float taken = material.Value * (1f - cos * cos) * Math.Min(fragment.Travel * cos / Interlayer, 1f) * roomFactor;
                loss += taken;
                log?.Invoke($"NERA plate #{at} ({material.Name}): interlayer {fragment.Travel * cos * 1000f:0.#} mm at {MathF.Acos(cos) * 180f / MathF.PI:0} deg, "
                    + $"{room * 1000f:0} mm room behind -> {taken:0} mm");
            }
            return loss;
        }
    }
}
