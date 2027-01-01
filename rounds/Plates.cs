extern alias UnityCoreModule;

using System;
using System.Collections.Generic;
using Sprocket.DamageModelling;
using N = System.Numerics.Vector3;
using Vector3 = UnityCoreModule::UnityEngine.Vector3;

namespace Rounds
{
    /// <summary>
    /// A hit's plates as NERA and ERA see them: which plates a penetrator went
    /// through touch each other, and the hit's armour mesh to measure them by.
    /// </summary>
    /// <remarks>
    /// The sim links touching plates two ways: straight from one plate
    /// fragment into the next, or through a gap fragment a few mm long. A gap
    /// counts as touching up to <see cref="Contact"/>, measured square to the
    /// plate it ends on, so a steep shot's long path across a thin gap counts
    /// the same as a square one.
    /// </remarks>
    public static class Plates
    {
        /// <summary>A gap up to this, square to the plate it ends on (m), leaves the plates either side touching: composite's air layers go down to 2 mm.</summary>
        public const float Contact = 0.003f;

        // The hit's armour in sim space, read when first needed; cleared as each hit ends
        private static (N[] Points, int[] Triangles, int[] Objects)? armour;

        internal static void Load() => Impacts.HitEnded += () => armour = null;

        internal static N Num(Vector3 v) => new(v.x, v.y, v.z);

        /// <summary>The hit's armour (see <see cref="ArmourMesh.Read"/>), read once per hit.</summary>
        public static (N[] Points, int[] Triangles, int[] Objects) Armour(PenetrationSimulation simulation)
        {
            if (armour == null)
            {
                (N[] points, int[] triangles, int[] objects, int _) = ArmourMesh.Read(simulation);
                armour = (points, triangles, objects);
            }
            return armour.Value;
        }

        /// <summary>
        /// The plate fragments touching each other back from <paramref name="plate"/>, which comes first,
        /// at most <paramref name="most"/> of them. Ends at a real gap or the shell's flight in.
        /// </summary>
        public static List<int> Stack(PenetrationSimulation simulation, int plate, int most)
        {
            IntPtr pointer = simulation.Pointer;
            var stack = new List<int>();
            int at = plate;
            FragmentInfo fragment = Fragments.Get(pointer, at);
            while (stack.Count < most && (fragment.Flags & PenetrationFragmentFlag.InMaterial) != 0 && fragment.Parent >= 0)
            {
                stack.Add(at);
                FragmentInfo entry = Fragments.Get(pointer, fragment.Parent);
                // Straight from one plate into the next: they touch
                if ((entry.Flags & PenetrationFragmentFlag.InMaterial) != 0)
                {
                    at = fragment.Parent;
                    fragment = entry;
                    continue;
                }
                // The shell's flight in
                if (entry.Parent < 0)
                    break;
                // A real gap
                if (Square(simulation, fragment.Parent) >= Contact)
                    break;
                at = entry.Parent;
                fragment = Fragments.Get(pointer, at);
            }
            return stack;
        }

        /// <summary>
        /// Whether fragment <paramref name="leaving"/>, a penetrator's next out of a plate, goes straight into
        /// another plate, or into one within <see cref="Contact"/> behind.
        /// </summary>
        public static bool Touching(PenetrationSimulation simulation, int leaving)
        {
            FragmentInfo next = Fragments.Get(simulation.Pointer, leaving);
            if ((next.Flags & PenetrationFragmentFlag.InMaterial) != 0)
                return true;
            float ahead = Ahead(simulation, leaving);
            if (!float.IsFinite(ahead))
                return false;
            // The ray along the path; square to the plate it meets is shorter
            (N[] points, int[] triangles, int[] _) = Armour(simulation);
            N direction = N.Normalize(Num(next.Direction));
            N? face = ArmourMesh.Face(points, triangles, Num(FragmentArray.Spawn(simulation.Pointer, leaving)), direction, ahead);
            if (face == null)
                return ahead < Contact;
            return ahead * Math.Abs(N.Dot(direction, face.Value)) < Contact;
        }

        /// <summary>
        /// How far fragment <paramref name="index"/>, a gap just starting, will go before it meets armour (m),
        /// from the hit's meshes, before the game has simulated it; infinity if it never does.
        /// </summary>
        public static float Ahead(PenetrationSimulation simulation, int index)
        {
            (N[] points, int[] triangles, int[] _) = Armour(simulation);
            return ArmourMesh.Distance(points, triangles, Num(FragmentArray.Spawn(simulation.Pointer, index)), Num(FragmentArray.Direction(simulation.Pointer, index)));
        }

        /// <summary>
        /// The unit normal of the face plate fragment <paramref name="plate"/> was entered by: where the
        /// fragment before it ended (the game doesn't record it). Null if it can't be found.
        /// </summary>
        public static N? EntryFace(PenetrationSimulation simulation, int plate)
        {
            int triangle = EntryTriangle(simulation, plate);
            if (triangle < 0)
                return null;
            (N[] points, int[] triangles, int[] _) = Armour(simulation);
            N a = points[triangles[3 * triangle]];
            return N.Normalize(N.Cross(points[triangles[3 * triangle + 1]] - a, points[triangles[3 * triangle + 2]] - a));
        }

        /// <summary>As <see cref="EntryFace"/>, the triangle's number in <see cref="Armour"/> (which indexes its objects); -1 if none.</summary>
        public static int EntryTriangle(PenetrationSimulation simulation, int plate)
        {
            IntPtr pointer = simulation.Pointer;
            FragmentInfo fragment = Fragments.Get(pointer, plate);
            if (fragment.Parent < 0)
                return -1;
            FragmentInfo entry = Fragments.Get(pointer, fragment.Parent);
            (N[] points, int[] triangles, int[] objects) = Armour(simulation);
            Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<ObjectInfo>? infos = simulation.objects;
            // Touching plates share the face the ray ends on: the plate entered is the one of this fragment's material
            bool OfThisPlate(int triangle)
            {
                int index = objects[triangle];
                if (infos == null || index < 0 || index >= infos.Length)
                    return false;
                return infos[index].materialIndex == fragment.Material;
            }
            return ArmourMesh.Triangle(points, triangles, Num(FragmentArray.Spawn(pointer, fragment.Parent)), Num(entry.Direction), entry.Travel, OfThisPlate);
        }

        // Gap fragment 'index' measured square to the plate it ends on (m); along its path if that plate's face can't be found
        private static float Square(PenetrationSimulation simulation, int index)
        {
            FragmentInfo gap = Fragments.Get(simulation.Pointer, index);
            (N[] points, int[] triangles, int[] _) = Armour(simulation);
            N direction = N.Normalize(Num(gap.Direction));
            N? face = ArmourMesh.Face(points, triangles, Num(FragmentArray.Spawn(simulation.Pointer, index)), direction, gap.Travel);
            if (face == null)
                return gap.Travel;
            return gap.Travel * Math.Abs(N.Dot(direction, face.Value));
        }
    }
}
