extern alias UnityCoreModule;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MadiLib;
using Operations;
using Properties;
using Sprocket.MeshEditing;
using Sprocket.PlateMesh;
using Sprocket.UI;
using Sprocket.VehicleDesigner;
using Sprocket.VehicleDesigner.Access;
using Sprocket.Vehicles;
using Sprocket.Vehicles.Operations;
using Sprocket.Vehicles.PlateStructures;
using UnityAction = UnityCoreModule::UnityEngine.Events.UnityAction;
using UnityQuaternion = UnityCoreModule::UnityEngine.Quaternion;
using UnityVector3 = UnityCoreModule::UnityEngine.Vector3;

namespace MadiUtil
{
    /// <summary>
    /// Where each copy of a repeated selection goes. Pure math, no game types, so tests cover it.
    /// </summary>
    internal static class RepeatGrid
    {
        /// <summary>
        /// The offset of every copy from the originals, in the parent's space,
        /// for a grid of <paramref name="count1"/> by <paramref name="count2"/>
        /// with the originals at (0, 0), which isn't listed.
        /// </summary>
        /// <param name="axis1">Direction of the first axis, unit length.</param>
        /// <param name="spacing1">Centre to centre along the first axis, in metres.</param>
        internal static List<Vector3> Offsets(int count1, float spacing1, Vector3 axis1, int count2, float spacing2, Vector3 axis2)
        {
            var offsets = new List<Vector3>();
            for (int j = 0; j < count2; j++)
            {
                for (int i = 0; i < count1; i++)
                {
                    // The originals
                    if (i == 0 && j == 0)
                        continue;
                    offsets.Add(axis1 * (spacing1 * i) + axis2 * (spacing2 * j));
                }
            }
            return offsets;
        }

        /// <summary>
        /// Where each copy goes when the grid follows <paramref name="surface"/>:
        /// a rigid move of the originals, turning them by <c>Turn</c> about
        /// the parent's origin and then shifting them by <c>Shift</c>. Rows
        /// are walked along the second axis first, then each row along the
        /// first axis, both measured along the surface; the originals keep
        /// their height above it. The originals' own place, (0, 0), isn't listed.
        /// </summary>
        /// <param name="anchor">The point of the originals to put on the surface (their centre).</param>
        /// <param name="axis1">The first axis's direction at the anchor; laid flat on the surface there.</param>
        /// <param name="step">Walking step, in metres.</param>
        /// <param name="missed">Copies that didn't fit because the surface ended.</param>
        /// <exception cref="InvalidOperationException">The anchor or the axes can't be placed on the surface.</exception>
        internal static List<(Quaternion Turn, Vector3 Shift)> OnSurface(Surface surface, Vector3 anchor,
            int count1, float spacing1, Vector3 axis1, int count2, float spacing2, Vector3 axis2, float step, out int missed)
        {
            missed = 0;
            var placements = new List<(Quaternion Turn, Vector3 Shift)>();
            SurfaceFrame? found = surface.Anchor(anchor, axis1);
            if (found == null)
                throw new InvalidOperationException("The first axis points straight out of the surface; pick another.");
            SurfaceFrame origin = found.Value;
            if (Surface.Along(axis2, origin.Normal) == Vector3.Zero)
                throw new InvalidOperationException("The second axis points straight out of the surface; pick another.");
            // The walk up the rows, heading along the second axis
            var firstRow = new SurfaceFrame(origin.Point, origin.Normal, axis2);
            SurfaceFrame row = firstRow;
            for (int j = 0; j < count2; j++)
            {
                if (j > 0)
                {
                    SurfaceFrame? next = surface.Walk(row, spacing2, step);
                    if (next == null)
                    {
                        missed += count1 * (count2 - j);
                        break;
                    }
                    row = next.Value;
                }
                // The first axis turns with the row, as the originals would
                Vector3 heading = Vector3.Transform(origin.Forward, SurfaceFrame.Turn(firstRow, row));
                var at = new SurfaceFrame(row.Point, row.Normal, heading);
                for (int i = 0; i < count1; i++)
                {
                    if (i > 0)
                    {
                        SurfaceFrame? next = surface.Walk(at, spacing1, step);
                        if (next == null)
                        {
                            missed += count1 - i;
                            break;
                        }
                        at = next.Value;
                    }
                    // The originals
                    if (i == 0 && j == 0)
                        continue;
                    Quaternion turn = SurfaceFrame.Turn(origin, at);
                    placements.Add((turn, at.Point - Vector3.Transform(origin.Point, turn)));
                }
            }
            return placements;
        }

        /// <summary>A part's own axis (0 right, 1 up, 2 forward) in its parent's space, given its local rotation.</summary>
        internal static Vector3 PartAxis(int axis, Quaternion localRotation)
        {
            Vector3 local = Vector3.UnitX;
            if (axis == 1)
                local = Vector3.UnitY;
            if (axis == 2)
                local = Vector3.UnitZ;
            return Vector3.Transform(local, localRotation);
        }
    }

    /// <summary>
    /// Experiment for TODO F32: a window, opened by a keybind in the designer,
    /// that repeats the selected parts in a row or grid with the game's own
    /// Duplicate operation, along the first selected part's own axes, as a
    /// flat grid or following the surface the parts sit on.
    /// </summary>
    internal static class Repeat
    {
        private static Window? window;
        // Floats, as the sliders edit them; rounded where used
        private static float count1 = 3f;
        private static float count2 = 1f;
        // Centre to centre, mm
        private static float spacing1 = 100f;
        private static float spacing2 = 100f;
        // Index into axisNames
        private static int axis1 = 0;
        private static int axis2 = 1;
        private static readonly string[] axisNames = { "Part's right (X)", "Part's up (Y)", "Part's forward (Z)" };
        // 0 Instance, 1 Copy
        private static int mode = 0;
        private static readonly string[] modeNames = { "Instance", "Copy" };
        // Off: a flat grid. On: rows follow the parent's surface
        private static bool follow = false;
        // Walking step along the surface, metres
        private const float Step = 0.005f;
        // Last result or error, shown in the window
        private static string status = "";

        private static FloatProperty? count1Property, spacing1Property, count2Property, spacing2Property;
        private static StringProperty? selectedReadout;
        private static UnityAction? onRepeat, onClose;

        /// <summary>Opens the window, in the designer only.</summary>
        internal static void Toggle()
        {
            if (Editor() == null)
                return;
            window ??= new Window("Repeat", 380f, 470f, Draw);
            if (window.IsOpen)
                window.Close();
            else
                window.Open();
        }

        // The designer's vehicle editor, or null outside the designer
        private static VehicleEditor? Editor()
        {
            VehicleDesignerCore? designer = EraYears.Designer;
            if (designer == null)
                return null;
            return designer.Editor;
        }

        private static UnityAction Callback(Action action) => DelegateSupport.ConvertDelegate<UnityAction>(action)!;

        private static FloatProperty Count(string name, Func<float> get, Action<float> set, string description) =>
            new FloatProperty(name, get, set, description) { Min = 1f, Max = 50f, SoftMin = 1f, SoftMax = 20f, UseSoftLimits = true, Step = 1f };

        private static FloatProperty Spacing(string name, Func<float> get, Action<float> set, string description) =>
            new FloatProperty(name, get, set, description) { Min = 1f, Max = 10000f, SoftMin = 10f, SoftMax = 2000f, UseSoftLimits = true, Step = 1f };

        private static void Draw(IGUIElementDrawer drawer)
        {
            count1Property ??= Count("Count", () => count1, value => count1 = value, "Parts along the first axis, the originals included.");
            spacing1Property ??= Spacing("Spacing (mm)", () => spacing1, value => spacing1 = value, "Centre to centre along the first axis.");
            count2Property ??= Count("Count", () => count2, value => count2 = value, "Rows along the second axis, the originals' row included. 1 makes a single row.");
            spacing2Property ??= Spacing("Spacing (mm)", () => spacing2, value => spacing2 = value, "Centre to centre along the second axis.");
            selectedReadout ??= EditorGui.Readout("Selected", Selected, "Parts selected in the designer; they're repeated together.");

            drawer.Readonly(selectedReadout);
            drawer.Header("First axis");
            EditorGui.Dropdown(drawer, "Along", axisNames, axis1, i => axis1 = i, "Direction of the row, in the first selected part's own axes.");
            drawer.Float(count1Property);
            drawer.Float(spacing1Property);
            drawer.Header("Second axis");
            EditorGui.Dropdown(drawer, "Along", axisNames, axis2, i => axis2 = i, "Direction the rows stack in, in the first selected part's own axes.");
            drawer.Float(count2Property);
            drawer.Float(spacing2Property);
            drawer.Header("Copies");
            EditorGui.Dropdown(drawer, "Kind", modeNames, mode, i => mode = i,
                "Instance: copies linked to the original, as the game's instanced parts are. Copy: independent parts.");
            drawer.ToggleField("Follow surface", follow, (Action<bool>)(value => follow = value),
                "On: rows bend round the surface the parts sit on, spacing measured along it, each copy turned flat to it at the same height. Off: a flat grid.");
            onRepeat ??= Callback(Run);
            var repeatTip = new UITooltip("Repeat", "Copies the selected parts into the grid. One undo removes them all.");
            drawer.Button("Repeat", onRepeat, ref repeatTip);
            if (status.Length > 0)
                drawer.InfoField(status, 2);
            onClose ??= Callback(() => window?.Close());
            var closeTip = new UITooltip("Close", "Closes the window. The settings stay for the session.");
            drawer.Button("Close", onClose, ref closeTip);
        }

        private static string Selected()
        {
            VehicleEditor? editor = Editor();
            if (editor == null)
                return "0";
            return Parts(editor).Count.ToString(CultureInfo.InvariantCulture);
        }

        // The selected parts, each once (a part can have several selected components)
        private static List<VehicleObject> Parts(VehicleEditor editor)
        {
            var parts = new List<VehicleObject>();
            var seen = new HashSet<IntPtr>();
            Il2CppSystem.Collections.Generic.IReadOnlyList<VehicleComponent> items = editor.SelectionReader.Items;
            int count = editor.SelectionReader.Count;
            for (int i = 0; i < count; i++)
            {
                VehicleObject? part = items[i]?.vehicleObject;
                if (part == null)
                    continue;
                if (seen.Add(part.Pointer))
                    parts.Add(part);
            }
            return parts;
        }

        private static void Run()
        {
            try
            {
                status = Build();
            }
            catch (Exception e)
            {
                // The game's own state stays as it was before the failing copy
                Plugin.Logger.LogError($"Repeat failed: {e}");
                status = "Couldn't repeat: " + e.Message;
            }
            window?.Redraw();
        }

        // Undo steps each copy takes: one Duplicate each, seen in game (95 copies took 95 steps)
        private const int StepsPerCopy = 1;

        /// <summary>
        /// Raises the undo history's limit so a repeat of <paramref name="copies"/>
        /// copies fits whole. The game keeps 32 steps and drops the oldest, so a big
        /// grid would otherwise lose its first copies from undo. The limit stays
        /// raised for the session: lowering it again would trim the grid.
        /// </summary>
        private static void MakeRoom(VehicleEditor editor, int copies)
        {
            OperationHistory? history = editor.OperationHistory?.TryCast<OperationHistory>();
            if (history == null)
            {
                Plugin.Logger.LogWarning("Repeat: couldn't read the undo history; a big grid may not undo in one step.");
                return;
            }
            int needed = history.UndoCount + copies * StepsPerCopy + 16;
            if (needed > ushort.MaxValue)
                needed = ushort.MaxValue;
            Plugin.Logger.LogInfo($"Repeat: undo history {history.UndoCount} of {history.HistoryLimit}, {copies} copies.");
            if (history.HistoryLimit < needed)
                history.HistoryLimit = (ushort)needed;
        }

        /// <summary>
        /// The plate mesh of <paramref name="part"/>'s parent, in the parent's
        /// space, which the part's local position is in. Null if the parent
        /// isn't a plate structure (a compartment or an add-on).
        /// </summary>
        private static Surface? ParentSurface(VehicleObject part)
        {
            VehicleObject? parent = part.VehicleTransform.Parent?.VehicleObject;
            if (parent == null)
                return null;
            MeshBlueprint? mesh = Mesh(parent);
            if (mesh == null)
                return null;
            Surface surface = Surface.FromPolygons(Points(mesh), Faces(mesh));
            Plugin.Logger.LogInfo($"Repeat: following a surface of {mesh.vertexPositions.Length / 3} points, {mesh.serializedFaces.Length} faces.");
            if (surface.IsEmpty)
                return null;
            return surface;
        }

        // The plate mesh of a part, in its own space; null if it has none
        private static MeshBlueprint? Mesh(VehicleObject part)
        {
            foreach (VehicleComponent component in part.behaviours)
            {
                PlateStructure? structure = component?.TryCast<PlateStructure>();
                if (structure?.Mesh == null)
                    continue;
                EditMesh edit = structure.Mesh.EditMesh;
                // As composite does before reading a mesh: makes element indices match the blueprint's
                edit.ReIndex();
                return new MeshBlueprint(edit);
            }
            return null;
        }

        private static List<Vector3> Points(MeshBlueprint mesh)
        {
            var points = new List<Vector3>();
            for (int v = 0; v + 2 < mesh.vertexPositions.Length; v += 3)
                points.Add(new Vector3(mesh.vertexPositions[v], mesh.vertexPositions[v + 1], mesh.vertexPositions[v + 2]));
            return points;
        }

        private static List<int[]> Faces(MeshBlueprint mesh)
        {
            var faces = new List<int[]>();
            foreach (MeshBlueprint.SerializedFace face in mesh.serializedFaces)
                faces.Add(face.vertices.ToArray());
            return faces;
        }

        /// <summary>
        /// The middle of the selected parts in their parent's space: the
        /// centre of each part's plates if it has any (add-ons built by
        /// composite sit at the compartment's origin, their plates placed by
        /// the mesh), otherwise the part's position.
        /// </summary>
        private static Vector3 Centre(List<VehicleObject> parts)
        {
            Vector3 sum = Vector3.Zero;
            foreach (VehicleObject part in parts)
            {
                UnityVector3 from = part.VehicleTransform.LocalPosition;
                var position = new Vector3(from.x, from.y, from.z);
                MeshBlueprint? mesh = Mesh(part);
                if (mesh == null || mesh.vertexPositions.Length < 3)
                {
                    sum += position;
                    continue;
                }
                UnityQuaternion turned = part.VehicleTransform.LocalRotation;
                var rotation = new Quaternion(turned.x, turned.y, turned.z, turned.w);
                List<Vector3> points = Points(mesh);
                Vector3 middle = Vector3.Zero;
                foreach (Vector3 point in points)
                    middle += point;
                middle /= points.Count;
                sum += position + Vector3.Transform(middle, rotation);
            }
            return sum / parts.Count;
        }

        private static string Build()
        {
            VehicleEditor? editor = Editor();
            if (editor == null)
                return "Open the designer first.";
            List<VehicleObject> parts = Parts(editor);
            if (parts.Count == 0)
                return "Select the parts to repeat first.";

            UnityQuaternion turn = parts[0].VehicleTransform.LocalRotation;
            var rotation = new Quaternion(turn.x, turn.y, turn.z, turn.w);
            Vector3 direction1 = RepeatGrid.PartAxis(axis1, rotation);
            Vector3 direction2 = RepeatGrid.PartAxis(axis2, rotation);
            int rows1 = (int)MathF.Round(count1);
            int rows2 = (int)MathF.Round(count2);
            var placements = new List<(Quaternion Turn, Vector3 Shift)>();
            int missed = 0;
            if (follow)
            {
                Surface? surface = ParentSurface(parts[0]);
                if (surface == null)
                    return "The selected parts don't sit on a plate structure, so there's no surface to follow.";
                Vector3 anchor = Centre(parts);
                placements = RepeatGrid.OnSurface(surface, anchor, rows1, spacing1 / 1000f, direction1, rows2, spacing2 / 1000f, direction2, Step, out missed);
            }
            else
            {
                foreach (Vector3 offset in RepeatGrid.Offsets(rows1, spacing1 / 1000f, direction1, rows2, spacing2 / 1000f, direction2))
                    placements.Add((Quaternion.Identity, offset));
            }
            if (placements.Count == 0 && missed == 0)
                return "Count is 1 on both axes: nothing to add.";
            if (placements.Count == 0)
                return "The surface ends before the first copy.";

            var sources = new ISoftVehicleObject[parts.Count];
            for (int i = 0; i < parts.Count; i++)
            {
                sources[i] = parts[i].GetReference();
                VehicleTransform t = parts[i].VehicleTransform;
                Plugin.Logger.LogInfo($"Repeat source {i}: mirrored {t.IsMirrored}, has mirror {t.Mirror != null}, parent {t.Parent?.GetHashCode()}");
            }

            DuplicateOptions options = DuplicateOptions.Instance;
            if (mode == 1)
                options = DuplicateOptions.Copy;
            IVehicleOperationCreator ops = editor.VehicleOperations;
            MakeRoom(editor, placements.Count);
            int group = ops.GetNewGroupID();
            int made = 0;
            foreach ((Quaternion move, Vector3 shift) in placements)
            {
                Duplicate duplicate = ops.Duplicate(new Il2CppReferenceArray<ISoftVehicleObject>(sources), options, group);
                for (int i = 0; i < parts.Count; i++)
                {
                    VehicleObject? copy = duplicate.GetDupe(parts[i]);
                    if (copy == null)
                    {
                        Plugin.Logger.LogWarning($"Repeat: the game made no copy of source {i}.");
                        continue;
                    }
                    VehicleTransform original = parts[i].VehicleTransform;
                    VehicleTransform placed = copy.VehicleTransform;
                    UnityVector3 from = original.LocalPosition;
                    UnityQuaternion turned = original.LocalRotation;
                    Vector3 position = Vector3.Transform(new Vector3(from.x, from.y, from.z), move) + shift;
                    // Its own turn first, then the grid's
                    Quaternion facing = Quaternion.Concatenate(new Quaternion(turned.x, turned.y, turned.z, turned.w), move);
                    // shortcut: moves the copy directly, not through a transform op; undo removes it, redo not checked
                    placed.SetLocalPositionAndRotation(new UnityVector3(position.X, position.Y, position.Z), new UnityQuaternion(facing.X, facing.Y, facing.Z, facing.W));
                    made++;
                }
            }
            int steps = editor.OperationHistory?.TryCast<OperationHistory>()?.UndoCount ?? -1;
            Plugin.Logger.LogInfo($"Repeat: {made} copies ({options}) in op group {group}; undo history now {steps}.");
            if (missed > 0)
                return $"Added {made} copies; {missed} didn't fit where the surface ends.";
            return $"Added {made} copies.";
        }
    }
}
