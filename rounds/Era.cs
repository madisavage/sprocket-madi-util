extern alias UnityCoreModule;

using System;
using System.Collections.Generic;
using System.Linq;
using MadiLib;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Sprocket.DamageModelling;
using Sprocket.VehicleDesigner;
using Sprocket.Vehicles;
using Sprocket.Vehicles.PlateStructures;
using N = System.Numerics.Vector3;
using SceneManager = UnityCoreModule::UnityEngine.SceneManagement.SceneManager;
using UnityObject = UnityCoreModule::UnityEngine.Object;
using UnityRenderer = UnityCoreModule::UnityEngine.Renderer;
using UnityMesh = UnityCoreModule::UnityEngine.Mesh;
using UnityMeshFilter = UnityCoreModule::UnityEngine.MeshFilter;
using Vector3 = UnityCoreModule::UnityEngine.Vector3;

namespace Rounds
{
    /// <summary>
    /// One explosive reactive armour tile as a penetrator met it: the explosive
    /// layer's part (sim object ID), the areal masses (kg/m²) of the flyer plates
    /// either side and of the explosive, the front plate's thickness (mm, square
    /// to the tile), and the penetrator's angle to the tile's normal (radians).
    /// A plate that isn't there has mass 0.
    /// </summary>
    public readonly record struct EraTile(int Id, float Front, float FrontMm, float Back, float Charge, float Angle);

    /// <summary>
    /// What an ERA tile does to a penetrator, from its design. Pure math, no game types.
    /// </summary>
    /// <remarks>
    /// The explosive throws each flyer plate at a Gurney speed,
    /// <c>√(2E) / √(M/C + 1/3)</c> (symmetric sandwich; M the plate's and C the
    /// explosive's areal mass). How much a moving plate disrupts a penetrator
    /// goes with the momentum it sweeps across the path, times tan θ: a plate
    /// square to the shot moves along it and barely touches it, a sloped one
    /// sweeps across it and is crossed over a longer stretch. The cut is a
    /// saturating <c>1 − e^(−index / scale)</c>.
    /// </remarks>
    public static class EraModel
    {
        /// <summary>√(2E) of RDX/PETN plastic explosive, m/s.</summary>
        public const float Gurney = 2700f;
        /// <summary>Sweep index (kg/(m·s)) at which a jet loses 63% of its penetration; puts a Kontakt-1 tile at 60 degrees near half.</summary>
        public const float JetScale = 200000f;
        /// <summary>Front plate thickness (mm) at which a long rod feels the full cut; thinner plates break on the rod.</summary>
        public const float RodPlateMm = 15f;
        /// <summary>Rod speed (m/s) at which the rod's cut is as the model gives; faster rods spend less time in the sweep.</summary>
        public const float RodSpeed = 1600f;
        /// <summary>
        /// Thickest plate (mm, square to the tile) that flies as a flyer plate. Anything thicker is armour the
        /// tile rests on (the sim merges a flyer plate with armour of the same material touching it), which the
        /// explosive can't throw.
        /// </summary>
        public const float MaxFlyerMm = 25f;
        // Past this angle tan θ runs away; grazing shots count as this
        private const float MaxAngle = 80f * MathF.PI / 180f;

        /// <summary>A flyer plate's speed (m/s) from its areal mass and the explosive's (kg/m²); 0 with no plate or no explosive.</summary>
        public static float PlateSpeed(float plate, float charge)
        {
            if (plate <= 0f)
                return 0f;
            if (charge <= 0f)
                return 0f;
            return Gurney / MathF.Sqrt(plate / charge + 1f / 3f);
        }

        private static float Slope(float angle) => MathF.Tan(Math.Min(Math.Abs(angle), MaxAngle));

        /// <summary>The share (0–1) of a HEAT jet's penetration a tile takes: both flyer plates sweep it.</summary>
        public static float JetCut(EraTile tile)
        {
            float sweep = tile.Front * PlateSpeed(tile.Front, tile.Charge) + tile.Back * PlateSpeed(tile.Back, tile.Charge);
            return 1f - MathF.Exp(-sweep * Slope(tile.Angle) / JetScale);
        }

        /// <summary>
        /// The share (0–1) of a long rod's penetration a tile takes, before the
        /// rod's own share setting: only a thick front plate bites on a rod, and
        /// less on a faster one.
        /// </summary>
        public static float RodCut(EraTile tile, float rodSpeed)
        {
            if (rodSpeed <= 0f)
                return 0f;
            float sweep = tile.Front * PlateSpeed(tile.Front, tile.Charge) * Slope(tile.Angle) * RodSpeed / rodSpeed;
            float plate = Math.Min(tile.FrontMm / RodPlateMm, 1f);
            return plate * (1f - MathF.Exp(-sweep / JetScale));
        }

        /// <summary>
        /// The plate straight behind an explosive layer: the first other part a ray meets, from a little before it leaves
        /// the explosive. Touching faces are at the same distance and can come in either order, so the explosive's own
        /// part has to be given, not taken from whichever comes first.
        /// </summary>
        /// <param name="crossings">Each face the ray crosses, nearest first: how far along (m), and its part.</param>
        /// <param name="explosive">The explosive's part.</param>
        /// <param name="reach">The furthest the plate's front face can be along the ray and still touch (m).</param>
        /// <returns>The plate's part and its thickness along the ray (m), or null if no plate touches.</returns>
        public static (int Part, float Along)? PlateBehind(IReadOnlyList<(float Distance, int Part)> crossings, int explosive, float reach)
        {
            int back = -1;
            float enter = 0f;
            foreach ((float distance, int part) in crossings)
            {
                if (part == explosive)
                    continue;
                if (back < 0)
                {
                    if (distance > reach)
                        return null;
                    back = part;
                    enter = distance;
                    continue;
                }
                // Its far face; two triangles of one face can both be hit along their shared edge
                if (part == back && distance - enter > 0.0001f)
                    return (back, distance - enter);
            }
            return null;
        }
    }

    /// <summary>
    /// Explosive reactive armour: a plate whose material file has <c>"era": mm</c> in its properties is an
    /// explosive layer, set off by a penetrator with more than that much penetration left (a HEAT jet always).
    /// It throws the plates touching it either side across the penetrator's path; each penetrator's plugin
    /// takes <see cref="EraModel"/>'s cut for itself. Each tile works once a battle; the armour view's shots
    /// find every tile live and use none up.
    /// </summary>
    public static class Era
    {
        /// <summary>Materials with <c>"era"</c>, as the penetration sim knows them: name, and the penetration (mm) that sets it off.</summary>
        public static readonly Dictionary<(float Spall, float Rha, float Density), (string Name, float Value)> Materials = TechFiles.Flagged(TechFiles.Folder, "era");

        // Tiles used up this battle: each vehicle's health register, its spent tiles' object IDs
        private static readonly Dictionary<IntPtr, HashSet<int>> spent = new();
        // Keeps each register above alive, so its pointer isn't reused for another vehicle's
        private static readonly List<Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase> registers = new();
        // The scene the spent tiles are from; a new battle starts them all live
        private static int scene = -1;

        /// <summary>
        /// Set by a tandem round's hit: its precursor charge sets off the first live tile the main jet would,
        /// so that tile is spent and the jet goes through it untouched. Used up by that tile; cleared as the hit ends.
        /// </summary>
        public static bool Precursor;

        // This hit: tiles the precursor set off, by object ID; the main jet goes through them untouched
        private static readonly HashSet<int> preceded = new();
        // This hit: the parts (sim object IDs) of every tile set off, explosive and flyer plates, taken off the vehicle as it ends
        private static readonly HashSet<int> removing = new();
        private static PenetrationSimulation? removingFrom;
        // Spent tiles' add-ons taken out of the armour, by their vehicle's damage applier: their sim object IDs
        internal static readonly Dictionary<IntPtr, HashSet<int>> removed = new();
        // Spent tiles' add-ons. The game turns their renderers back on, or makes new ones, when it rebuilds the vehicle's look
        // (changing view, say), so their current renderers are looked up and turned off again each frame
        private static readonly List<(VehicleObject Part, Vehicle Vehicle)> hidden = new();
        // Renderers checked: only the spent part draws with these (hidden), or another part of its vehicle does too (left on)
        private static readonly HashSet<int> ownRenderers = new();
        private static readonly HashSet<int> sharedRenderers = new();
        // Each hidden renderer's mesh when it was hidden. The game pools renderers and may hand one to another part
        // (the hull, say) when it rebuilds the vehicle's look; then its mesh changes, and it's let go, not kept hidden
        private static readonly Dictionary<int, IntPtr> hiddenMesh = new();
        private static readonly HashSet<int> released = new();
        // Renderers that were on when hidden, to turn on again if the tile comes back
        private static readonly HashSet<int> turnedOff = new();
        // Each vehicle that has lost tiles, by its health register, as 'spent' and 'removed' are
        private static readonly Dictionary<IntPtr, Vehicle> owners = new();
        // The game's "Addon Structures" part (Parts/addonPlateStructurePart.json), as composite builds tiles from; only these are ever taken off
        private const string AddonGuid = "8f8a9d20-eb45-482e-b149-014c964c4e2c";

        // This hit: the tiles set off (by object ID), their shape, and the register they're on
        private static readonly Dictionary<int, EraTile> fired = new();
        private static Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase? firedOn;

        internal static void Load()
        {
            Impacts.HitEnded += Ended;
            Frames.Add(KeepHidden);
            Impacts.FragmentSimulating += Simulating;
            if (Materials.Count == 0)
                Plugin.Logger.LogInfo("No ERA materials.");
            else
                Plugin.Logger.LogInfo($"ERA materials: {string.Join(", ", Materials.Values.Select(m => $"{m.Name} (set off over {m.Value:0} mm)"))}.");
        }

        /// <summary>
        /// Whether an ERA tile goes off as a penetrator leaves plate fragment <paramref name="plate"/>, and its shape if so.
        /// A tile acts as the penetrator leaves its explosive layer. It goes off if it's live and the penetrator has more than its material's
        /// <c>era</c> mm of <paramref name="penetration"/> left, or is a HEAT jet. Asking again in the same hit gives the same tile.
        /// </summary>
        /// <param name="simulation">The hit's simulation.</param>
        /// <param name="plate">The plate fragment the penetrator is leaving.</param>
        /// <param name="leaving">The fragment leaving it (the penetrator's next), to look for a plate touching behind.</param>
        /// <param name="penetration">The penetrator's penetration left, mm.</param>
        /// <param name="log">Given a line about the tile, if any.</param>
        /// <returns>The tile, or null if there's none or it doesn't go off.</returns>
        public static EraTile? React(PenetrationSimulation simulation, int plate, int leaving, float penetration, Action<string>? log = null)
        {
            if (Materials.Count == 0 || plate < 0)
                return null;
            IntPtr pointer = simulation.Pointer;
            // The tile acts as the penetrator leaves the explosive. Leaving its back flyer would be too late: a flyer laid on
            // the hull merges with it in the sim, and a jet that stops in the hull never leaves
            if (!Explosive(simulation, plate, out float threshold))
                return null;
            (N[] points, int[] triangles, int[] objects) = Plates.Armour(simulation);
            int triangle = Plates.EntryTriangle(simulation, plate);
            if (triangle < 0)
                return null;
            int id = ObjectId(simulation, objects[triangle]);
            if (id == int.MinValue)
                return null;
            if (preceded.Contains(id))
                return null;
            if (fired.TryGetValue(id, out EraTile already))
                return already;
            if (!Live(simulation, id))
            {
                log?.Invoke($"ERA tile (part {id}): spent");
                return null;
            }
            // A HEAT jet always sets it off; anything else needs enough penetration left
            if (!Impacts.LineOfSight && !Precursor && penetration <= threshold)
            {
                log?.Invoke($"ERA tile (part {id}): {penetration:0} mm left, not over {threshold:0} mm, not set off");
                return null;
            }

            FragmentInfo layer = Fragments.Get(pointer, plate);
            FragmentInfo arrival = Fragments.Get(pointer, layer.Parent);
            N a = points[triangles[3 * triangle]];
            N normal = N.Normalize(N.Cross(points[triangles[3 * triangle + 1]] - a, points[triangles[3 * triangle + 2]] - a));
            float cos = Math.Clamp(Math.Abs(N.Dot(N.Normalize(Plates.Num(arrival.Direction)), normal)), 0f, 1f);
            float charge = Areal(simulation, layer, cos);
            float front = 0f;
            float frontMm = 0f;
            int frontPart = int.MinValue;
            // The explosive, then the plate touching it in front
            List<int> stack = Plates.Stack(simulation, plate, 2);
            if (stack.Count > 1)
            {
                FragmentInfo plateInFront = Fragments.Get(pointer, stack[1]);
                float thickness = plateInFront.Travel * cos * 1000f;
                // Thicker than a flyer: armour, which the explosive can't throw, and stays on
                if (thickness <= EraModel.MaxFlyerMm)
                {
                    frontMm = thickness;
                    front = Areal(simulation, plateInFront, cos);
                    frontPart = PartOf(simulation, stack[1]);
                }
            }
            (float back, int backPart) = BackPlate(simulation, objects[triangle], leaving, cos);
            if (Precursor)
            {
                // The precursor got here first
                Precursor = false;
                preceded.Add(id);
                firedOn = simulation.damageApplier;
                Remove(simulation, id, frontPart, backPart);
                log?.Invoke($"ERA tile (part {id}) set off by the tandem precursor; the main jet goes through it untouched");
                return null;
            }
            var tile = new EraTile(id, front, frontMm, back, charge, MathF.Acos(cos));
            fired[id] = tile;
            firedOn = simulation.damageApplier;
            Remove(simulation, id, frontPart, backPart);
            log?.Invoke($"ERA tile (part {id}) set off at {tile.Angle * 180f / MathF.PI:0} deg: front {tile.Front:0} kg/m2 ({tile.FrontMm:0.#} mm), "
                + $"explosive {tile.Charge:0} kg/m2, back {tile.Back:0} kg/m2; flyer speeds {EraModel.PlateSpeed(tile.Front, tile.Charge):0} / {EraModel.PlateSpeed(tile.Back, tile.Charge):0} m/s");
            return tile;
        }

        // Marks a tile's explosive layer and its flyer plates (int.MinValue where there's none) to come off the vehicle as the hit ends
        private static void Remove(PenetrationSimulation simulation, int id, int frontPart, int backPart)
        {
            removingFrom = simulation;
            removing.Add(id);
            if (frontPart != int.MinValue)
                removing.Add(frontPart);
            if (backPart != int.MinValue)
                removing.Add(backPart);
        }

        // The part (sim object ID) plate fragment 'plate' belongs to, or int.MinValue if unknown
        private static int PartOf(PenetrationSimulation simulation, int plate)
        {
            int triangle = Plates.EntryTriangle(simulation, plate);
            if (triangle < 0)
                return int.MinValue;
            (N[] _, int[] _, int[] objects) = Plates.Armour(simulation);
            return ObjectId(simulation, objects[triangle]);
        }

        /// <summary>
        /// The back flyer plate of a tile whose explosive (sim object <paramref name="explosive"/>) fragment <paramref name="leaving"/> is leaving: the plate it goes
        /// straight into, or one within <see cref="Plates.Contact"/> behind. Measured from the meshes, not the sim, which merges
        /// a flyer with same-material armour it rests on: its mass per m² of tile (0 if none, or thicker than a flyer), and its part.
        /// </summary>
        private static (float Areal, int Part) BackPlate(PenetrationSimulation simulation, int explosive, int leaving, float cos)
        {
            if (!Plates.Touching(simulation, leaving))
                return (0f, int.MinValue);
            IntPtr pointer = simulation.Pointer;
            (N[] points, int[] triangles, int[] objects) = Plates.Armour(simulation);
            N from = Plates.Num(FragmentArray.Spawn(pointer, leaving));
            N direction = N.Normalize(Plates.Num(FragmentArray.Direction(pointer, leaving)));
            // Back a little, so a plate touching the explosive is ahead of the ray's start
            var faces = new List<(float Distance, int Part)>();
            foreach ((float distance, int triangle) in ArmourMesh.Crossings(points, triangles, from - direction * 0.001f, direction))
                faces.Add((distance, objects[triangle]));
            // Touching means within a few mm of the explosive
            (int Part, float Along)? behind = EraModel.PlateBehind(faces, explosive, 0.001f + Plates.Contact / Math.Max(cos, 0.1f));
            if (behind == null)
                return (0f, int.MinValue);
            int back = behind.Value.Part;
            int part = ObjectId(simulation, back);
            float density = 0f;
            if (simulation.objects != null && back < simulation.objects.Length)
            {
                short material = simulation.objects[back].materialIndex;
                if (material >= 0 && material < simulation.materials.Length)
                    density = simulation.materials[material].density;
            }
            float square = behind.Value.Along * cos;
            // Thicker than a flyer: armour, which the explosive can't throw, and stays on
            if (square * 1000f > EraModel.MaxFlyerMm)
                return (0f, int.MinValue);
            return (square * density, part);
        }

        /// <summary>
        /// Takes the spent tiles' add-ons off the vehicle the hit was on: hides them, and takes their plates out
        /// of its armour so later shells go through where they were. Parts other than add-ons stay.
        /// </summary>
        private static void TakeOff(PenetrationSimulation simulation, HashSet<int> ids)
        {
            Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase? register = simulation.damageApplier;
            if (register == null)
                return;
            Vehicle? vehicle = null;
            foreach (Vehicle candidate in UnityObject.FindObjectsOfType<Vehicle>())
            {
                IDamageApplier? applier = candidate?.damageModel?.TryCast<CompoundStructure>()?.damageApplier;
                if (applier == null)
                    continue;
                if (applier.Pointer == register.Pointer)
                {
                    vehicle = candidate;
                    break;
                }
            }
            if (vehicle?.objects == null)
            {
                Plugin.Logger.LogWarning("Couldn't find the vehicle a spent ERA tile is on; it stays on, its plates still stop shells.");
                return;
            }
            owners[register.Pointer] = vehicle;
            // Any of the vehicle's components can look the others up by VUID, which is what the sim calls an object's ID
            VehicleComponent? asker = null;
            Il2CppSystem.Collections.Generic.List<VehicleObject> parts = vehicle.objects.register;
            for (int i = 0; i < parts.Count && asker == null; i++)
            {
                VehicleObject? part = parts[i];
                if (part == null)
                    continue;
                foreach (VehicleComponent component in part.behaviours)
                {
                    if (component != null)
                    {
                        asker = component;
                        break;
                    }
                }
            }
            if (asker == null)
                return;
            var off = new HashSet<int>();
            var found = new List<string>();
            foreach (int id in ids)
            {
                if (!asker.TryGetComponentInVehicle<VehicleComponent>(new VUID(id), out VehicleComponent component) || component == null)
                {
                    found.Add($"{id}: no component");
                    continue;
                }
                VehicleObject? part = component.vehicleObject;
                if (part == null || part.GUID != AddonGuid)
                {
                    found.Add($"{id}: {component.GetIl2CppType().Name} on {part?.GUID ?? "nothing"}, not an add-on, stays");
                    continue;
                }
                off.Add(id);
                found.Add($"{id}: add-on {part.Index}, {Hide(part, vehicle)}");
            }
            // Later shells go through where they were: their crossings are dropped (see CrossingsPatch)
            if (!removed.TryGetValue(register.Pointer, out HashSet<int>? gone))
            {
                gone = new HashSet<int>();
                removed[register.Pointer] = gone;
            }
            foreach (int id in off)
                gone.Add(id);
            Plugin.Logger.LogInfo($"ERA: spent tile parts {string.Join("; ", found)}.");
        }

        // Hides an add-on now and from now on. Says which renderers it turned off, for the log
        private static string Hide(VehicleObject part, Vehicle vehicle)
        {
            hidden.Add((part, vehicle));
            var names = new List<string>();
            int count = TurnOff(part, vehicle, names);
            return $"{count} renderers hidden ({string.Join(", ", names)})";
        }

        // Every renderer a part draws with: its plate structure's, and each renderer group's levels of detail and shadow
        private static List<UnityRenderer> Renderers(VehicleObject part)
        {
            var renderers = new List<UnityRenderer>();
            foreach (VehicleComponent behaviour in part.behaviours)
            {
                if (behaviour == null)
                    continue;
                if (behaviour.models != null)
                {
                    foreach (VehicleRendererGroup group in behaviour.models)
                    {
                        if (group == null)
                            continue;
                        if (group.lods != null)
                        {
                            foreach (VehicleRenderer level in group.lods)
                                Add(renderers, level?.Renderer);
                        }
                        Add(renderers, group.shadow?.Renderer);
                    }
                }
                PlateStructure? plates = behaviour.TryCast<PlateStructure>();
                if (plates == null)
                    continue;
                Add(renderers, plates.highDetailRenderer?.renderer);
                Add(renderers, plates.lowDetailRenderer?.renderer);
                Add(renderers, plates.shadowProxyRenderer?.renderer);
            }
            return renderers;
        }

        private static void Add(List<UnityRenderer> renderers, UnityRenderer? renderer)
        {
            if (renderer != null)
                renderers.Add(renderer);
        }

        // Turns off the part's renderers that no other part of its vehicle draws with: a shared one would hide them all
        private static int TurnOff(VehicleObject part, Vehicle vehicle, List<string>? names = null)
        {
            int count = 0;
            foreach (UnityRenderer renderer in Renderers(part))
            {
                int key = renderer.GetInstanceID();
                if (!ownRenderers.Contains(key) && !sharedRenderers.Contains(key))
                {
                    if (UsedElsewhere(renderer, part, vehicle))
                        sharedRenderers.Add(key);
                    else
                        ownRenderers.Add(key);
                }
                if (sharedRenderers.Contains(key))
                {
                    names?.Add($"skipped {renderer.name}, other parts use it");
                    continue;
                }
                if (released.Contains(key))
                    continue;
                IntPtr mesh = MeshOf(renderer);
                if (!hiddenMesh.TryGetValue(key, out IntPtr was))
                {
                    hiddenMesh[key] = mesh;
                }
                else if (was != mesh)
                {
                    // Handed to another part: show it again and leave it be
                    released.Add(key);
                    renderer.enabled = true;
                    Plugin.Logger.LogInfo($"ERA: renderer {renderer.name} of a spent add-on now draws another mesh; showing it again and leaving it be.");
                    continue;
                }
                if (renderer.enabled)
                {
                    renderer.enabled = false;
                    turnedOff.Add(key);
                }
                names?.Add(renderer.name);
                count++;
            }
            return count;
        }

        // The mesh a renderer draws, or zero if it has no mesh filter
        private static IntPtr MeshOf(UnityRenderer renderer)
        {
            UnityMeshFilter? filter = renderer.GetComponent<UnityMeshFilter>();
            if (filter == null)
                return IntPtr.Zero;
            UnityMesh? mesh = filter.sharedMesh;
            if (mesh == null)
                return IntPtr.Zero;
            return mesh.Pointer;
        }

        // Whether any part of the vehicle besides 'part' draws with 'renderer'
        private static bool UsedElsewhere(UnityRenderer renderer, VehicleObject part, Vehicle vehicle)
        {
            Il2CppSystem.Collections.Generic.List<VehicleObject> parts = vehicle.objects.register;
            for (int i = 0; i < parts.Count; i++)
            {
                VehicleObject? other = parts[i];
                if (other == null || other.Pointer == part.Pointer)
                    continue;
                foreach (UnityRenderer used in Renderers(other))
                {
                    if (used.Pointer == renderer.Pointer)
                        return true;
                }
            }
            return false;
        }

        // Whether plate fragment 'index' is an explosive layer, and the penetration that sets it off
        private static bool Explosive(PenetrationSimulation simulation, int index, out float threshold)
        {
            threshold = 0f;
            FragmentInfo fragment = Fragments.Get(simulation.Pointer, index);
            if (fragment.Material < 0)
                return false;
            MaterialInfo m = simulation.materials[fragment.Material];
            if (!Materials.TryGetValue((m.spallFactor, m.rhaFactor, m.density), out (string Name, float Value) material))
                return false;
            threshold = material.Value;
            return true;
        }

        // A plate's mass per square metre of tile: its thickness square to the tile times its density
        private static float Areal(PenetrationSimulation simulation, FragmentInfo plate, float cos)
        {
            if (plate.Material < 0)
                return 0f;
            return plate.Travel * cos * simulation.materials[plate.Material].density;
        }

        // The entity ID of sim object 'index', or int.MinValue if unknown
        private static int ObjectId(PenetrationSimulation simulation, int index)
        {
            if (index < 0)
                return int.MinValue;
            if (simulation.objects == null || index >= simulation.objects.Length)
                return int.MinValue;
            return simulation.objects[index].ID;
        }

        private static bool Live(PenetrationSimulation simulation, int id)
        {
            // The armour view finds every tile live
            if (Impacts.ViewHit)
                return true;
            ClearOnNewScene();
            Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase? register = simulation.damageApplier;
            if (register == null)
                return true;
            if (!spent.TryGetValue(register.Pointer, out HashSet<int>? used))
                return true;
            return !used.Contains(id);
        }

        private static void ClearOnNewScene()
        {
            int now = SceneManager.GetActiveScene().handle;
            if (now == scene)
                return;
            scene = now;
            spent.Clear();
            registers.Clear();
            hidden.Clear();
            removed.Clear();
            ownRenderers.Clear();
            sharedRenderers.Clear();
            hiddenMesh.Clear();
            released.Clear();
            turnedOff.Clear();
            owners.Clear();
        }

        /// <summary>
        /// Gives <paramref name="vehicle"/> all its tiles back, live and on show: it's in the designer, and the sandbox
        /// uses the same vehicle and scene for the next drive, so nothing else would clear them.
        /// </summary>
        internal static void Restore(Vehicle vehicle)
        {
            var registersOf = new List<IntPtr>();
            foreach ((IntPtr register, Vehicle owner) in owners)
            {
                if (owner.Pointer == vehicle.Pointer)
                    registersOf.Add(register);
            }
            if (registersOf.Count == 0)
                return;
            // Forgotten first, so a part that can't be shown again isn't tried every frame
            foreach (IntPtr register in registersOf)
            {
                owners.Remove(register);
                spent.Remove(register);
                removed.Remove(register);
            }
            var parts = new List<VehicleObject>();
            for (int i = hidden.Count - 1; i >= 0; i--)
            {
                if (hidden[i].Vehicle.Pointer != vehicle.Pointer)
                    continue;
                parts.Add(hidden[i].Part);
                hidden.RemoveAt(i);
            }
            foreach (VehicleObject part in parts)
            {
                // Gone since, such as a part deleted in the designer
                if (part == null || part.WasCollected)
                    continue;
                foreach (UnityRenderer renderer in Renderers(part))
                    Show(renderer);
            }
            Plugin.Logger.LogInfo($"ERA: {parts.Count} spent tile parts back on the vehicle in the designer.");
        }

        // Turns a hidden renderer on again and forgets it, unless the game has handed it to another part since
        private static void Show(UnityRenderer renderer)
        {
            int key = renderer.GetInstanceID();
            bool same = hiddenMesh.TryGetValue(key, out IntPtr was) && was == MeshOf(renderer);
            if (same && turnedOff.Contains(key))
                renderer.enabled = true;
            hiddenMesh.Remove(key);
            turnedOff.Remove(key);
            released.Remove(key);
            // Editing can change which parts share it
            ownRenderers.Remove(key);
            sharedRenderers.Remove(key);
        }

        /// <summary>Whether any vehicle has lost tiles.</summary>
        internal static bool AnySpent => owners.Count > 0;

        // Turns spent tiles' renderers off again where the game turned them on; drops ones that are gone
        private static void KeepHidden()
        {
            if (hidden.Count == 0)
                return;
            using var _ = Profile.Measure("rounds: keep spent ERA hidden");
            for (int i = hidden.Count - 1; i >= 0; i--)
            {
                (VehicleObject part, Vehicle vehicle) = hidden[i];
                // Gone with its vehicle
                if (part == null || part.WasCollected || vehicle == null)
                {
                    hidden.RemoveAt(i);
                    continue;
                }
                try
                {
                    TurnOff(part, vehicle);
                }
                catch (Exception e)
                {
                    // Its vehicle is being taken down; nothing left to hide
                    Plugin.Logger.LogInfo($"Stopped hiding a spent ERA add-on: {e.Message}");
                    hidden.RemoveAt(i);
                }
            }
        }

        /// <summary>
        /// Sets tiles off for penetrators no other plugin handles (full-bore AP, APHE): they pass unaffected,
        /// and the tile is spent for the next shell.
        /// </summary>
        private static void Simulating(PenetrationSimulation simulation, short index)
        {
            if (Materials.Count == 0 || simulation == null)
                return;
            using var _ = Profile.Measure("rounds: ERA trigger");
            try
            {
                IntPtr pointer = simulation.Pointer;
                // The penetrator's next fragment out of a plate: a gap, or straight into the next plate
                FragmentInfo gap = Fragments.Get(pointer, index);
                if (!gap.IsJet || gap.Parent < 0)
                    return;
                FragmentInfo plate = Fragments.Get(pointer, gap.Parent);
                if ((plate.Flags & PenetrationFragmentFlag.InMaterial) == 0)
                    return;
                float penetration = gap.Penetration(Impacts.Penetrating.PenetratorConstant);
                React(simulation, gap.Parent, index, penetration, HitParts.Log.Value ? line => Plugin.Logger.LogInfo(line) : null);
            }
            catch (Exception e)
            {
                // The tile stays live and the shell goes on as the game has it
                Plugin.Logger.LogWarning($"Couldn't check an ERA tile, the game's hit stands: {e.Message}");
            }
        }

        private static void Ended()
        {
            foreach (int id in preceded)
                fired.TryAdd(id, default);
            preceded.Clear();
            Precursor = false;
            if (fired.Count > 0 && !Impacts.ViewHit && firedOn != null)
            {
                ClearOnNewScene();
                if (!spent.TryGetValue(firedOn.Pointer, out HashSet<int>? used))
                {
                    used = new HashSet<int>();
                    spent[firedOn.Pointer] = used;
                    registers.Add(firedOn);
                }
                foreach (int id in fired.Keys)
                    used.Add(id);
            }
            if (removing.Count > 0 && removingFrom != null && !Impacts.ViewHit)
            {
                try
                {
                    TakeOff(removingFrom, removing);
                }
                catch (Exception e)
                {
                    // The tile is spent all the same; it just stays on show and in the armour
                    Plugin.Logger.LogWarning($"Couldn't take a spent ERA tile off the vehicle, it stays on: {e.Message}");
                }
            }
            removing.Clear();
            removingFrom = null;
            fired.Clear();
            firedOn = null;
        }
    }

    /// <summary>Puts spent ERA tiles back on the vehicle open in the designer. EditorUpdate only runs while the designer is open.</summary>
    [HarmonyPatch(typeof(VehicleDesignerCore), nameof(VehicleDesignerCore.EditorUpdate))]
    internal static class DesignerPatch
    {
        private static bool broken;

        private static void Postfix(VehicleDesignerCore __instance)
        {
            if (broken || !Era.AnySpent)
                return;
            using var _ = Profile.Measure("rounds: restore spent ERA");
            try
            {
                Vehicle? vehicle = __instance.Target?.TryCast<Vehicle>();
                if (vehicle != null)
                    Era.Restore(vehicle);
            }
            catch (Exception e)
            {
                broken = true;
                Plugin.Logger.LogWarning($"Couldn't put spent ERA tiles back in the designer, they stay off until the scene changes: {e.Message}");
            }
        }
    }

    /// <summary>
    /// Takes spent ERA tiles' add-ons out of the armour: drops the crossings that belong to them from the game's list of
    /// what a ray meets, so later shells go through where they were. The meshes stay as they are: collapsing a spent
    /// tile's triangles to points gave the game's ray test a zero-area triangle, and a NaN hit that made the vehicle vanish.
    /// </summary>
    [HarmonyPatch(typeof(CompoundStructure), nameof(CompoundStructure.GetAllIntersections))]
    internal static class CrossingsPatch
    {
        // Logged the first time crossings are dropped, to show the sim goes through here
        private static bool told;
        private static bool broken;

        private static bool Spent(short index, Il2CppStructArray<ObjectInfo> objects, HashSet<int> gone)
        {
            if (index < 0)
                return false;
            if (index >= objects.Length)
                return false;
            return gone.Contains(objects[index].ID);
        }

        private static void Postfix(CompoundStructure __instance, Il2CppStructArray<StructureIntersection> __3, ref int __result)
        {
            if (Era.removed.Count == 0 || broken || __result <= 0)
                return;
            using var _ = Profile.Measure("rounds: drop spent ERA crossings");
            try
            {
                Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase? applier = __instance.damageApplier;
                if (applier == null)
                    return;
                if (!Era.removed.TryGetValue(applier.Pointer, out HashSet<int>? gone))
                    return;
                Il2CppStructArray<ObjectInfo>? objects = __instance.objects;
                if (objects == null)
                    return;
                int kept = 0;
                for (int i = 0; i < __result; i++)
                {
                    StructureIntersection hit = __3[i];
                    if (Spent(hit.objectIndex, objects, gone))
                        continue;
                    __3[kept] = hit;
                    kept++;
                }
                if (kept < __result && !told)
                {
                    told = true;
                    Plugin.Logger.LogInfo($"ERA: dropped {__result - kept} crossings with spent tiles from a ray.");
                }
                __result = kept;
            }
            catch (Exception e)
            {
                // Spent tiles stay in the armour; the hit goes on as the game has it
                broken = true;
                Plugin.Logger.LogWarning($"Couldn't take spent ERA tiles out of the armour, they still stop shells: {e.Message}");
            }
        }
    }
}
