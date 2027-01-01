extern alias UnityCoreModule;

using System;
using System.Text;
using BepInEx.Configuration;
using Sprocket.DamageModelling;
using N = System.Numerics.Vector3;
using Vector3 = UnityCoreModule::UnityEngine.Vector3;

namespace Rounds
{
    /// <summary>
    /// The <b>Log hit parts</b> debug log: each plate a hit goes through, with the
    /// sim object its entry face belongs to (index, entity ID, the object's
    /// material), to check which add-ons an ERA tile is made of.
    /// </summary>
    internal static class HitParts
    {
        internal static ConfigEntry<bool> Log = null!;
        private static bool broken;

        internal static void Load(ConfigFile config)
        {
            Log = config.Bind("Debug", "Log hit parts", false,
                "Logs each plate a shell goes through and the part (sim object) it belongs to, to BepInEx/LogOutput.log.");
            Impacts.HitSimulated += Simulated;
        }

        private static N Num(Vector3 v) => new(v.x, v.y, v.z);

        private static void Simulated(PenetratorInfo penetrator, IPenetrationSimulation? result)
        {
            if (!Log.Value || broken)
                return;
            PenetrationSimulation? simulation = result?.TryCast<PenetrationSimulation>();
            if (simulation == null)
                return;
            try
            {
                (N[] points, int[] triangles, int[] objects, int _) = ArmourMesh.Read(simulation);
                var log = new StringBuilder($"Hit parts: {simulation.FragmentCount} fragments, {simulation.objects?.Length ?? 0} sim objects, {triangles.Length / 3} triangles");
                IntPtr pointer = simulation.Pointer;
                for (int i = 0; i < simulation.FragmentCount; i++)
                {
                    FragmentInfo fragment = Fragments.Get(pointer, i);
                    // Plates only: a fragment in material, entered from its parent's end
                    if ((fragment.Flags & PenetrationFragmentFlag.InMaterial) == 0)
                        continue;
                    if (fragment.Parent < 0)
                        continue;
                    int triangle = Plates.EntryTriangle(simulation, i);
                    string part = "entry face not found";
                    if (triangle >= 0)
                        part = Object(simulation, objects[triangle]);
                    string material = "no material";
                    if (fragment.Material >= 0)
                    {
                        MaterialInfo m = simulation.materials[fragment.Material];
                        material = $"material {fragment.Material} (RHA x{m.rhaFactor:0.##}, {m.density:0} kg/m3)";
                    }
                    string kind = "spall";
                    if (fragment.IsJet)
                        kind = "penetrator";
                    log.Append($"\n  #{i} {kind}, {fragment.Travel * 1000f:0.#} mm through {material}: {part}");
                }
                Plugin.Logger.LogInfo(log.ToString());
            }
            catch (Exception e)
            {
                // Debug only: the hit itself already happened as the game had it
                Plugin.Logger.LogWarning($"Couldn't log the hit's parts, stopping that log: {e.Message}");
                broken = true;
            }
        }

        private static string Object(PenetrationSimulation simulation, int index)
        {
            if (index < 0)
                return "object unknown";
            if (simulation.objects == null || index >= simulation.objects.Length)
                return $"object {index} (out of range)";
            ObjectInfo info = simulation.objects[index];
            return $"object {index}, ID {info.ID}, object material {info.materialIndex}";
        }
    }
}
