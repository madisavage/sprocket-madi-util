extern alias UnityCoreModule;

using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MadiLib;
using Operations;
using Properties;
using Sprocket.MeshEditing;
using Sprocket.PlateMesh;
using Sprocket.UI;
using Sprocket.VehicleDesigner.Access;
using Sprocket.Vehicles;
using Sprocket.Vehicles.Operations;
using Sprocket.Vehicles.PlateStructures;
using Sprocket.Vehicles.PlateStructures.Design;
using UnityAction = UnityCoreModule::UnityEngine.Events.UnityAction;
using Matrix4x4 = System.Numerics.Matrix4x4;
using Vector3 = System.Numerics.Vector3;

namespace Composite
{
    /// <summary>
    /// BepInEx entry point. Adds a Composite section to the freeform
    /// compartment editor that stacks thin plates behind the selected faces,
    /// in new add-ons.
    /// </summary>
    [BepInPlugin("madi.composite", "composite", ModInfo.Version)]
    [BepInDependency("madi.madilib", ">=" + ModInfo.Version)]
    public sealed class Plugin : BasePlugin
    {
        internal static ManualLogSource Logger = null!;
        // The composite designer's saved layer lists; the designer reads and writes it, not the Settings tab
        internal static ConfigEntry<string> Presets = null!;

        public override void Load()
        {
            Logger = Log;
            Presets = Config.Bind("Designer", "Presets", "{}",
                "Named layer lists saved from the composite designer, as JSON: {\"name\": [{\"kind\": \"plate\", \"material\": \"tech id\", \"mm\": 50}, ...]}.");
            new Harmony("madi.composite").PatchAll();
        }
    }

    /// <summary>
    /// Adds the Composite section to the freeform editor panel: layer count,
    /// layer thickness, gap, add-on count, direction, and a button that stacks
    /// copies of the selected faces in new add-ons as one undoable edit.
    /// </summary>
    [HarmonyPatch(typeof(FreeformPlateStructureEditor), nameof(FreeformPlateStructureEditor.OnEditGUI))]
    internal static class FreeformEditGuiPatch
    {
        // Settings last the session, like the game's own editor toggles.
        private static float layers = 5f;
        private static float thickness = 10f;
        private static float gap = 5f;
        private static float addons = 1f;
        internal static bool inward = true;
        // Index into axisNames; 0 stacks along the face normals.
        internal static int axis = 0;
        internal static readonly string[] axisNames = { "Face normals", "X", "Y", "Z" };

        private static FloatProperty? layersProperty, thicknessProperty, gapProperty, addonsProperty;

        // Keeps the button's native callback alive between redraws.
        private static UnityAction? onStack;
        private static FreeformPlateStructureEditor? editor;

        /// <summary>Runs after the game draws the freeform panel and appends the section.</summary>
        /// <param name="__instance">The freeform editor being drawn.</param>
        /// <param name="__0">The layout the game is drawing the panel into.</param>
        private static void Postfix(FreeformPlateStructureEditor __instance, IGUILayout __0)
        {
            IGUIElementDrawer? drawer = __0?.TryCast<IGUIElementDrawer>();
            if (drawer == null)
                return;
            editor = __instance;
            if (!EditorGui.Section(drawer, "composite.freeform", "Composite", __instance.Sprocket_Vehicles_PlateStructures_Design_IFreeformEditor_RequestRedraw))
                return;

            layersProperty ??= new FloatProperty(
                "Layers",
                (Func<float>)(() => layers),
                (Action<float>)(value => layers = value),
                "Plates added behind the selected faces.")
            { Min = 1f, Max = 500f, SoftMin = 1f, SoftMax = 50f, UseSoftLimits = true, Step = 1f };
            thicknessProperty ??= new FloatProperty(
                "Layer thickness",
                (Func<float>)(() => thickness),
                (Action<float>)(value => thickness = value),
                "Thickness of every added plate, in mm. The selected faces keep theirs.")
            { Min = 1f, Max = 500f, Step = 1f };
            gapProperty ??= new FloatProperty(
                "Gap",
                (Func<float>)(() => gap),
                (Action<float>)(value => gap = value),
                "Air gap between plates, in mm.")
            { Min = 0f, Max = 5000f, SoftMin = 0f, SoftMax = 500f, UseSoftLimits = true, Step = 1f };
            addonsProperty ??= new FloatProperty(
                "Add-ons",
                (Func<float>)(() => addons),
                (Action<float>)(value => addons = value),
                "Add-ons the plates alternate between, nearest first: with 3, plates 1 and 4 go in the first, 2 and 5 in the second, 3 and 6 in the third, so each can have its own material.")
            { Min = 1f, Max = 100f, SoftMin = 1f, SoftMax = 10f, UseSoftLimits = true, Step = 1f };
            onStack ??= DelegateSupport.ConvertDelegate<UnityAction>(new Action(() => { if (editor != null) Stack(editor); }))!;

            drawer.Float(layersProperty);
            drawer.Float(thicknessProperty);
            drawer.Float(gapProperty);
            drawer.Float(addonsProperty);
            EditorGui.Dropdown(drawer, "Axis", axisNames, axis, i => axis = i,
                "Direction the plates stack in. Along X, Y or Z every plate is the same shape, moved along that world axis; the gap is still measured square to the plates.");
            drawer.ToggleField("Stack inward", inward, (Action<bool>)(value => inward = value),
                "On: new plates go behind the faces. Off: they go out, the side the faces face.");
            var tooltip = new UITooltip("Stack selected faces", "Stacks copies of the selected faces behind them in new add-ons on this compartment, split as Add-ons says, so each can have its own material. The selected faces are left as they are. Undo removes them.");
            drawer.Button("Stack selected faces", onStack, ref tooltip);
            Designer.DrawOpenButton(drawer, __instance);
        }

        /// <summary>Stacks copies of the selected faces of <paramref name="editor"/>'s mesh in a new add-on.</summary>
        private static void Stack(FreeformPlateStructureEditor editor)
        {
            PlateStructureEditOperations operations = editor.operations;
            MeshEditor meshEditor = editor.meshEditor;
            EditMesh mesh = meshEditor.Mesh.EditMesh;
            mesh.ReIndex();

            Il2CppReferenceArray<Face> picked = ElementSelection.GetSelectedFaces(mesh, false);
            if (meshEditor.Symmetry)
                picked = ElementSelection.AppendMirrors(mesh, picked);
            var faces = new Dictionary<int, Vector3>();
            foreach (Face face in picked)
            {
                var normal = new Vector3(face.normal.x, face.normal.y, face.normal.z);
                // Zero-area faces have a NaN or zero normal; there is nothing to stack behind them
                if (Usable(normal))
                    faces[face.index] = normal;
            }
            if (faces.Count == 0)
            {
                operations.NotifyError("Select the faces to stack first.");
                return;
            }

            MeshBlueprint before = new(mesh);
            Vector3? direction = null;
            if (axis > 0)
            {
                var world = new UnityCoreModule::UnityEngine.Vector3(axis == 1 ? 1f : 0f, axis == 2 ? 1f : 0f, axis == 3 ? 1f : 0f);
                UnityCoreModule::UnityEngine.Vector3 local = meshEditor.context.WorldToMesh.MultiplyVector(world);
                var mapped = new Vector3(local.x, local.y, local.z);
                if (!Usable(mapped))
                {
                    operations.NotifyError("That axis doesn't map into this compartment's mesh; pick another.");
                    return;
                }
                direction = Vector3.Normalize(mapped);
            }
            // Inward, the first copy clears the faces' own thickness (they thicken inward); outward, its own.
            ushort own = faces.Keys.Max(f => before.serializedFaces[f].thicknesses.Max());
            float start = (inward ? own : thickness) + gap;
            var plates = new List<MeshBlueprint>();
            try
            {
                MeshBlueprint stack = Stacked(before, faces, (int)layers + 1, thickness, gap, inward, direction, start);
                // Copy k's faces follow the source faces, faces.Count per copy; copy k goes in add-on k % count.
                int count = Math.Min((int)addons, (int)layers), n = before.serializedFaces.Length;
                for (int a = 0; a < count; a++)
                    plates.Add(Pick(stack, Enumerable.Range(0, (int)layers).Where(k => k % count == a)
                        .SelectMany(k => Enumerable.Range(n + k * faces.Count, faces.Count))));
            }
            catch (InvalidOperationException e)
            {
                operations.NotifyError(e.Message);
                return;
            }
            try
            {
                // One group, so one undo removes every add-on.
                int group = editor.Gateway.Editor.VehicleOperations.GetNewGroupID();
                foreach (MeshBlueprint addon in plates)
                    AddAddon(editor, addon, group);
            }
            catch (Exception e)
            {
                Plugin.Logger.LogError($"Couldn't add the stacked plates as an add-on: {e}");
                operations.NotifyError("Couldn't add the stacked plates as an add-on; see the BepInEx log.");
            }
        }

        // The game's "Addon Structures" part, from Parts/addonPlateStructurePart.json.
        private const string AddonGuid = "8f8a9d20-eb45-482e-b149-014c964c4e2c";

        /// <summary>
        /// Adds an add-on structure shaped as <paramref name="plates"/> on
        /// <paramref name="editor"/>'s compartment, at its origin so the mesh
        /// lines up, in vehicle-op group <paramref name="group"/>.
        /// </summary>
        /// <returns>The new add-on's plate structure.</returns>
        internal static PlateStructure AddAddon(PlateStructureEditor editor, MeshBlueprint plates, int group)
        {
            IVehicleOperationCreator ops = editor.Gateway.Editor.VehicleOperations;
            VehicleObject compartment = editor.Component.vehicleObject;
            InstantiateObject made = ops.Instantiate(AddonGuid, group);
            Plugin.Logger.LogInfo($"Add-on instantiated: state {made.state}, {made.instances?.Length ?? 0} instance(s).");
            if (made.instances == null || made.instances.Length == 0)
                throw new InvalidOperationException($"the game made no add-on (state {made.state})");
            VehicleObject? addon = made.instances[0]?.Object;
            if (addon == null)
                throw new InvalidOperationException($"the game made no add-on (state {made.state})");

            ops.SetParent(compartment.GetReference(), new Il2CppReferenceArray<ISoftVehicleObject>(new[] { addon.GetReference() }), group);
            addon.VehicleTransform.ZeroLocalTransform();

            PlateStructure structure = addon.behaviours.Select(c => c?.TryCast<PlateStructure>()).FirstOrDefault(c => c != null)
                ?? throw new InvalidOperationException("the new add-on has no plate structure");
            int sharing = Each(compartment.Vehicle.ObjectReader.Items)
                .SelectMany(o => o?.behaviours ?? (IEnumerable<VehicleComponent>)Array.Empty<VehicleComponent>())
                .Count(c => c?.TryCast<PlateStructure>()?.Mesh?.Pointer == structure.Mesh.Pointer);
            Plugin.Logger.LogInfo($"Add-on mesh used by {sharing} structure(s).");
            if (sharing > 1)
                throw new InvalidOperationException("the new add-on shares its shape with other parts");
            Load(structure.Mesh.EditMesh, plates);
            return structure;
        }

        private static IEnumerable<T> Each<T>(Il2CppSystem.Collections.Generic.IReadOnlyList<T> list)
        {
            int count = list.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<T>>().Count;
            for (int i = 0; i < count; i++)
                yield return list[i];
        }

        /// <summary>
        /// The faces of <paramref name="mesh"/> at <paramref name="indices"/>,
        /// as a mesh of their own: only their vertices and edges, renumbered.
        /// </summary>
        internal static MeshBlueprint Pick(MeshBlueprint mesh, IEnumerable<int> indices)
        {
            List<MeshBlueprint.SerializedFace> faces = indices.Select(f => mesh.serializedFaces[f]).ToList();
            var vertices = new Dictionary<int, int>();
            var positions = new List<float>();
            foreach (MeshBlueprint.SerializedFace face in faces)
                foreach (int v in face.vertices)
                    if (!vertices.ContainsKey(v))
                    {
                        vertices[v] = positions.Count / 3;
                        positions.AddRange(new[] { mesh.vertexPositions[3 * v], mesh.vertexPositions[3 * v + 1], mesh.vertexPositions[3 * v + 2] });
                    }
            // Edge 0 reads as "no thicken edge", so edges no corner thickens along go first.
            HashSet<int> thickening = new HashSet<int>();
            foreach (MeshBlueprint.SerializedFace face in faces)
            {
                foreach (ushort e in face.thickenEdgeIndicies)
                {
                    if (e != NoEdge)
                        thickening.Add(e);
                }
            }
            List<int> kept = Enumerable.Range(0, mesh.serializedEdges.Length / 2)
                .Where(e => vertices.ContainsKey(mesh.serializedEdges[2 * e]) && vertices.ContainsKey(mesh.serializedEdges[2 * e + 1]))
                .OrderBy(e => thickening.Contains(e))
                .ToList();
            if (kept.Count > ushort.MaxValue + 1)
                throw new InvalidOperationException(TooManyPlates);
            var edgeMap = new Dictionary<int, ushort>();
            var edges = new List<int>();
            var edgeFlags = new List<MeshBlueprint.SerializedEdgeFlags>();
            foreach (int e in kept)
            {
                edgeMap[e] = (ushort)(edges.Count / 2);
                edges.Add(vertices[mesh.serializedEdges[2 * e]]);
                edges.Add(vertices[mesh.serializedEdges[2 * e + 1]]);
                edgeFlags.Add(mesh.serializedEdgeFlags[e]);
            }
            var faceArray = new Il2CppReferenceArray<MeshBlueprint.SerializedFace>(faces.Count);
            for (int i = 0; i < faces.Count; i++)
            {
                MeshBlueprint.SerializedFace copy = Copy(faces[i], v => vertices[v], e => e == NoEdge ? NoEdge : edgeMap[e], faces[i].thicknesses[0], keepEdges: false);
                copy.thicknesses = faces[i].thicknesses.ToArray();
                faceArray[i] = copy;
            }
            return new MeshBlueprint(positions.ToArray(), edges.ToArray(), edgeFlags.ToArray(), faceArray);
        }

        private static void Load(EditMesh mesh, MeshBlueprint blueprint)
        {
            mesh.Clear();
            blueprint.ToMesh(mesh);
            mesh.MarkDirty(MeshDirtyFlags.All);
        }

        // A corner's thicken edge is an edge leaving the corner along a
        // neighbouring face; saved vehicles use 0 where there is none.
        internal const ushort NoEdge = 0;

        /// <summary>
        /// <paramref name="source"/> with the faces in <paramref name="faces"/>
        /// (index to normal) set to <paramref name="thickness"/> mm and
        /// <paramref name="layers"/> - 1 copies of them stacked along their
        /// normals, <paramref name="gap"/> mm apart, the first <paramref name="start"/> mm
        /// from the faces (one thickness plus the gap if left out).
        /// </summary>
        /// <remarks>
        /// Each copy keeps the faces' winding, so it thickens the same way as
        /// the original; spacing copies one thickness plus the gap apart then
        /// leaves the gap between plates whichever side they thicken to.
        /// Without <paramref name="axis"/>, vertices move along their selected
        /// faces' normals so that every face keeps its spacing at shared
        /// corners (see <see cref="Corner"/>). With it, every vertex moves along the axis, toward
        /// the side its faces face (so mirrored halves move apart), lengthened
        /// so the mean face keeps its spacing.
        /// </remarks>
        /// <exception cref="InvalidOperationException">The axis lies along the faces.</exception>
        /// <summary>
        /// A vertex's offset per metre of plate spacing, from the normals of
        /// its selected faces; with <paramref name="axis"/>, along it toward
        /// the side the faces face, divided by <paramref name="along"/> (the
        /// faces' mean |axis · normal|). Normals that aren't finite or are
        /// near zero length are skipped.
        /// </summary>
        /// <exception cref="InvalidOperationException">The normals cancel out (or none are usable).</exception>
        internal static Vector3 Direction(IReadOnlyList<Vector3> normals, Vector3? axis, float along = 1f)
        {
            List<Vector3> usable = normals.Where(Usable).ToList();
            Vector3 sum = usable.Aggregate(Vector3.Zero, (a, b) => a + b);
            if (!(sum.Length() >= 1e-4f))
                throw new InvalidOperationException("Selected faces point opposite ways at a shared corner; select one side.");
            Vector3 mean = Vector3.Normalize(sum);
            if (axis != null)
            {
                Vector3 a = axis.Value;
                return a * MathF.Sign(Vector3.Dot(a, mean)) / along;
            }
            return Corner(usable, mean);
        }

        // Longest a corner moves per metre of depth; two faces folded almost flat onto each other would send it off to nowhere
        private const float MaxReach = 4f;

        /// <summary>
        /// The move that takes a corner 1 m square to every face meeting there (direction · normal = 1 for each), so
        /// their plates all sit at the same depth. It starts from the faces' mean normal and corrects it by least squares:
        /// a mean alone leans toward a side split into several faces, as each counts again. Up to three different
        /// planes are met exactly, more as nearly as one point can.
        /// </summary>
        private static Vector3 Corner(List<Vector3> normals, Vector3 mean)
        {
            // Holds the correction still in directions the faces say nothing about, such as along a fold
            const float Hold = 1e-4f;
            var sums = new Matrix4x4(Hold, 0f, 0f, 0f, 0f, Hold, 0f, 0f, 0f, 0f, Hold, 0f, 0f, 0f, 0f, 1f);
            Vector3 missing = Vector3.Zero;
            foreach (Vector3 normal in normals)
            {
                Vector3 n = Vector3.Normalize(normal);
                sums.M11 += n.X * n.X;
                sums.M12 += n.X * n.Y;
                sums.M13 += n.X * n.Z;
                sums.M21 += n.Y * n.X;
                sums.M22 += n.Y * n.Y;
                sums.M23 += n.Y * n.Z;
                sums.M31 += n.Z * n.X;
                sums.M32 += n.Z * n.Y;
                sums.M33 += n.Z * n.Z;
                missing += n * (1f - Vector3.Dot(n, mean));
            }
            if (!Matrix4x4.Invert(sums, out Matrix4x4 solve))
                return mean;
            Vector3 direction = mean + Vector3.Transform(missing, solve);
            if (direction.Length() > MaxReach)
                direction = Vector3.Normalize(direction) * MaxReach;
            return direction;
        }

        internal static bool Usable(Vector3 v) =>
            float.IsFinite(v.X)
            && float.IsFinite(v.Y)
            && float.IsFinite(v.Z)
            && v.LengthSquared() > 1e-12f;

        internal static MeshBlueprint Stacked(MeshBlueprint source, IReadOnlyDictionary<int, Vector3> faces, int layers, float thickness, float gap, bool inward, Vector3? axis, float? start = null)
        {
            List<float> positions = source.vertexPositions.ToList();
            List<int> edges = source.serializedEdges.ToList();
            List<MeshBlueprint.SerializedEdgeFlags> edgeFlags = source.serializedEdgeFlags.ToList();
            List<MeshBlueprint.SerializedFace> serialized = source.serializedFaces.ToList();
            ushort mm = (ushort)MathF.Round(thickness);

            var edgeIndex = new Dictionary<(int, int), int>();
            for (int e = 0; e < edges.Count / 2; e++)
                edgeIndex[Key(edges[2 * e], edges[2 * e + 1])] = e;

            // Vertex, offset direction per metre of plate spacing
            var normals = new Dictionary<int, List<Vector3>>();
            foreach ((int f, Vector3 normal) in faces)
                foreach (int v in serialized[f].vertices)
                {
                    if (!normals.TryGetValue(v, out List<Vector3>? list))
                    {
                        list = new List<Vector3>();
                        normals[v] = list;
                    }
                    list.Add(normal);
                }
            // With an axis, the faces' mean |axis · normal|
            float along = 1f;
            if (axis != null)
            {
                Vector3 a0 = axis.Value;
                along = faces.Values.Average(n => MathF.Abs(Vector3.Dot(a0, n)));
            }
            if (along < 0.05f)
                throw new InvalidOperationException("That axis runs along the selected faces; pick another.");
            Dictionary<int, Vector3> directions = normals.ToDictionary(p => p.Key, p => Direction(p.Value, axis, along));

            // The selected faces take the new thickness; the rest stay as they are
            List<MeshBlueprint.SerializedFace> result = new List<MeshBlueprint.SerializedFace>();
            for (int f = 0; f < serialized.Count; f++)
            {
                if (faces.ContainsKey(f))
                    result.Add(Copy(serialized[f], v => v, _ => NoEdge, mm, keepEdges: true));
                else
                    result.Add(serialized[f]);
            }
            float sign = inward ? -1f : 1f;
            float pitch = thickness + gap, first = start ?? pitch;
            for (int layer = 1; layer < layers; layer++)
            {
                var vertexMap = new Dictionary<int, int>();
                foreach ((int v, Vector3 direction) in directions)
                {
                    vertexMap[v] = positions.Count / 3;
                    Vector3 p = new Vector3(positions[3 * v], positions[3 * v + 1], positions[3 * v + 2]) + direction * sign * (first + pitch * (layer - 1)) / 1000f;
                    positions.AddRange(new[] { p.X, p.Y, p.Z });
                }
                var edgeMap = new Dictionary<int, int>();
                foreach (int f in faces.Keys)
                {
                    int[] vs = serialized[f].vertices;
                    for (int i = 0; i < vs.Length; i++)
                    {
                        if (!edgeIndex.TryGetValue(Key(vs[i], vs[(i + 1) % vs.Length]), out int e) || edgeMap.ContainsKey(e))
                            continue;
                        edgeMap[e] = edges.Count / 2;
                        edges.Add(vertexMap[edges[2 * e]]);
                        edges.Add(vertexMap[edges[2 * e + 1]]);
                        edgeFlags.Add(source.serializedEdgeFlags[e]);
                    }
                    result.Add(Copy(serialized[f], v => vertexMap[v], e => edgeMap.TryGetValue(e, out int n) ? (ushort)n : NoEdge, mm, keepEdges: false));
                }
            }
            if (positions.Any(x => !float.IsFinite(x)))
                throw new InvalidOperationException("Stacking made a broken vertex; nothing was added. Try fewer or different faces.");
            // Past this the ushort thicken-edge indices above have wrapped
            if (edges.Count / 2 > ushort.MaxValue + 1)
                throw new InvalidOperationException(TooManyPlates);

            var faceArray = new Il2CppReferenceArray<MeshBlueprint.SerializedFace>(result.Count);
            for (int i = 0; i < result.Count; i++)
                faceArray[i] = result[i];
            return new MeshBlueprint(positions.ToArray(), edges.ToArray(), edgeFlags.ToArray(), faceArray);
        }

        // Faces name their thicken edges by a ushort index, so a mesh holds at most this many edges
        internal const string TooManyPlates = "Too many plates for one mesh; use fewer layers or faces.";

        internal static (int, int) Key(int a, int b) => a < b ? (a, b) : (b, a);

        /// <summary>
        /// A copy of <paramref name="face"/> at <paramref name="thickness"/> mm,
        /// its vertices and thicken edges renumbered (unless <paramref name="keepEdges"/>).
        /// </summary>
        private static MeshBlueprint.SerializedFace Copy(MeshBlueprint.SerializedFace face, Func<int, int> vertex, Func<int, ushort> edge, ushort thickness, bool keepEdges)
        {
            int n = face.vertices.Length;
            var copy = new MeshBlueprint.SerializedFace(n);
            copy.vertices = face.vertices.Select(vertex).ToArray();
            copy.thicknesses = Enumerable.Repeat(thickness, n).ToArray();
            copy.thickenModes = face.thickenModes.ToArray();
            copy.thickenEdgeIndicies = keepEdges
                ? face.thickenEdgeIndicies.ToArray()
                : face.thickenEdgeIndicies.Select(e => edge(e)).ToArray();
            return copy;
        }
    }
}
