extern alias UnityCoreModule;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MadiLib;
using Properties;
using Sprocket.MeshEditing;
using Sprocket.PlateMesh;
using Sprocket.UI;
using Sprocket.VehicleDesigner;
using Sprocket.Vehicles;
using Sprocket.Vehicles.PlateStructures;
using Sprocket.Vehicles.PlateStructures.Design;
using Color = UnityCoreModule::UnityEngine.Color;
using Color32 = UnityCoreModule::UnityEngine.Color32;
using UnityAction = UnityCoreModule::UnityEngine.Events.UnityAction;
using Quaternion = System.Numerics.Quaternion;
using Vector3 = System.Numerics.Vector3;

namespace Composite
{
    /// <summary>
    /// The composite designer: a window listing the stack layer by layer
    /// (plates, air, chevrons, blinds), each with its own material,
    /// that builds the whole stack behind the selected faces in one click.
    /// Opened from the Composite section of the freeform editor.
    /// </summary>
    internal static class Designer
    {
        /// <summary>One row of the list, with the controls drawn for it, kept so their callbacks live between redraws.</summary>
        private sealed class Row
        {
            public Layer Layer;
            public bool Open = true;
            public StringProperty Header = null!;
            public FloatProperty Depth = null!;
            public FloatProperty PlateThickness = null!;
            public FloatProperty Angle = null!;
            public FloatProperty Spacing = null!;
            public StringProperty Gap = null!;
            public UnityAction Up = null!;
            public UnityAction Down = null!;
            public UnityAction Remove = null!;

            public Row(Layer layer) => Layer = layer;
        }

        // The list lasts the session, like the Composite section's settings. Nearest the face first.
        private static readonly List<Row> rows = new();
        // The freeform editor last drawn; the designer builds on its compartment
        private static FreeformPlateStructureEditor? editor;
        private static Window? window;

        private static readonly string[] kindNames = { "Plate", "Air", "Chevron", "Blinds" };
        // Index into foldNames: the world axis chevron ridges and blinds' tilt run along
        private static int fold = 0;
        private static readonly string[] foldNames = { "Side to side (X)", "Up and down (Y)", "Front to back (Z)" };

        private static UnityAction? onOpen, onAdd, onAddEra, onBuild, onBuildTiles, onSave, onDelete, onClose;
        // The tile builder's tile, mm
        private static float tileWidth = 250f;
        private static float tileHeight = 130f;
        // Between neighbouring tiles, mm
        private static float tileGap = 10f;
        // Rows at one height with level tops, rather than along the straightest line over the surface
        private static bool tileLevel = true;
        // Tiles in pairs meeting at a ridge, and how far each leans back from the surface, degrees
        private static bool tileChevrons = false;
        private static float tileUpper = 60f;
        private static float tileLower = 60f;
        private static FloatProperty? tileUpperProperty, tileLowerProperty;
        private static FloatProperty? tileWidthProperty, tileHeightProperty, tileGapProperty;
        // What the last Build tiles did, shown under its button
        private static string tileStatus = "";
        // ERA explosives, as the rounds plugin knows them: a material file with "era" in its properties
        private static readonly Dictionary<(float Spall, float Rha, float Density), (string Name, float Value)> explosives = TechFiles.Flagged(TechFiles.Folder, "era");
        // The game's rolled homogeneous armour, for the flyer plates
        private const string Steel = "rha";
        private static StringProperty? presetName;
        private static string presetText = "";
        private static string? preset;
        private static StringProperty[]? summary;

        // The cross-section, in window pixels
        private const int PreviewWidth = 400;
        private const int PreviewHeight = 180;
        private static readonly Picture preview = new Picture(PreviewWidth, PreviewHeight);
        // Material colours, in order of first use in the list
        private static readonly Color32[] palette =
        {
            new Color32(150, 160, 175, 255),
            new Color32(214, 140, 60, 255),
            new Color32(90, 170, 110, 255),
            new Color32(200, 90, 90, 255),
            new Color32(110, 140, 215, 255),
            new Color32(210, 190, 80, 255),
            new Color32(170, 110, 200, 255),
            new Color32(80, 185, 190, 255),
        };
        private static readonly Color32 previewBackground = new Color32(28, 30, 34, 255);
        private static readonly Color32 previewFace = new Color32(235, 235, 235, 255);
        private static readonly Color32 noMaterial = new Color32(90, 90, 90, 255);

        /// <summary>Draws the button that opens the designer, at the end of the Composite section.</summary>
        internal static void DrawOpenButton(IGUIElementDrawer drawer, FreeformPlateStructureEditor current)
        {
            editor = current;
            onOpen ??= Callback(() =>
            {
                window ??= new Window("Composite designer", 440f, 720f, Draw);
                if (rows.Count == 0)
                    AddRow(new Layer());
                window.Open();
            });
            var tooltip = new UITooltip("Composite designer", "Opens a window to plan a stack layer by layer: plates, air gaps, chevrons and blinds, each with its own thickness and material. One click builds it behind the selected faces.");
            drawer.Button("Composite designer", onOpen, ref tooltip);
            // The vehicle's era may have changed the materials on offer
            window?.Redraw();
        }

        private static UnityAction Callback(Action action) => DelegateSupport.ConvertDelegate<UnityAction>(action)!;

        private static void Draw(IGUIElementDrawer drawer)
        {
            if (editor == null)
            {
                drawer.InfoField("Open a compartment in the freeform editor to use the designer.", 2);
                return;
            }
            List<Material> available = Available(editor);
            drawer.Header("Direction");
            EditorGui.Dropdown(drawer, "Axis", FreeformEditGuiPatch.axisNames, FreeformEditGuiPatch.axis, i => FreeformEditGuiPatch.axis = i,
                "Direction the stack builds in, shared with the Composite section. Chevrons and blinds always sit square to each face.");
            drawer.ToggleField("Stack inward", FreeformEditGuiPatch.inward, (Action<bool>)(value =>
            {
                FreeformEditGuiPatch.inward = value;
                // The preview flips sides
                window?.Redraw();
            }), "On: the first layer goes behind the faces. Off: in front of them, and the list runs outward.");
            EditorGui.Dropdown(drawer, "Fold line", foldNames, fold, i => fold = i,
                "World axis the chevron ridges run along, and the line blinds tilt about. Side to side on a front plate tilts plates up and down.");

            drawer.Header("Layers, nearest the face first");
            for (int i = 0; i < rows.Count; i++)
                DrawRow(drawer, rows[i], available);
            onAdd ??= Callback(() =>
            {
                // A new row copies the last one, so a stack of one material is quick to type
                Layer next = new Layer();
                if (rows.Count > 0)
                    next = rows[rows.Count - 1].Layer.Clone();
                AddRow(next);
                window?.Redraw();
            });
            var addTip = new UITooltip("Add layer", "Adds a layer at the back of the list, a copy of the last one.");
            drawer.Button("Add layer", onAdd, ref addTip);
            onAddEra ??= Callback(() =>
            {
                if (editor != null)
                    AddEraTile(editor);
            });
            var eraTip = new UITooltip("Add ERA tile", "Adds an explosive reactive armour tile at the back of the list: a 2 mm air gap (a plate laid straight on hull of its own material merges with it, and can't fly), 4 mm steel, 15 mm of the newest ERA explosive the vehicle's year has, and 4 mm steel. Thicker plates and more explosive make a stronger tile; a 15 mm front plate bites on long rods. Each is an ordinary layer to change after.");
            drawer.Button("Add ERA tile", onAddEra, ref eraTip);

            drawer.Header("Stack");
            summary ??= new[]
            {
                EditorGui.Readout("Depth", () => Mm(Layers.TotalDepth(Current())), "Total depth of the list, plates and air."),
                EditorGui.Readout("Add-ons", () => Layers.Plan(Current()).Count.ToString(CultureInfo.InvariantCulture), "Add-ons the build makes: one per plate layer, after touching plates of the same material merge, and one per chevron or blinds layer."),
                EditorGui.Readout("Along the normal", AlongNormal, "Material a shot square to the face meets, its RHA equivalent and the mass per square metre of face. Chevrons aren't counted: their angle depends on each face's size."),
            };
            foreach (StringProperty readout in summary)
                drawer.Readonly(readout);
            RenderPreview();
            // Beside the window: cross-section, threat on the left, the white line the face, up and down across the fold line
            if (window != null)
                preview.ShowBeside(window);
            List<string> used = UsedMaterials();
            for (int i = 0; i < used.Count; i++)
                drawer.InfoField("■ " + MaterialName(used[i]), 1, (Color)Colour(i));
            onBuild ??= Callback(() =>
            {
                if (editor != null)
                    Build(editor, false);
            });
            var buildTip = new UITooltip("Build stack", "Builds the list behind the selected faces of this compartment, each plate layer in its own add-on with its material set. The selected faces are left as they are. One undo removes it all.");
            drawer.Button("Build stack", onBuild, ref buildTip);

            DrawTiles(drawer);

            DrawPresets(drawer);
            onClose ??= Callback(() => window?.Close());
            var closeTip = new UITooltip("Close", "Closes the designer. The list stays for the session.");
            drawer.Button("Close", onClose, ref closeTip);
        }

        private static void DrawRow(IGUIElementDrawer drawer, Row row, List<Material> available)
        {
            drawer.HeaderBar(row.Header, row.Open, (Action<bool>)(value =>
            {
                row.Open = value;
                window?.Redraw();
            }));
            if (!row.Open)
                return;
            Layer layer = row.Layer;
            EditorGui.Dropdown(drawer, "Kind", kindNames, (int)layer.Kind, i =>
            {
                layer.Kind = (LayerKind)i;
                window?.Redraw();
            }, "Plate: a copy of the faces. Air: a gap. Chevron: two plates meeting in a ridge on the threat side. Blinds: a row of steeply tilted plates.");
            if (layer.Kind != LayerKind.Air)
            {
                EditorGui.Dropdown(drawer, "Material", available.Select(m => m.Name).ToList(), available.FindIndex(m => m.Id == layer.Material), i =>
                {
                    layer.Material = available[i].Id;
                    // The legend lists materials, so it needs drawing again
                    window?.Redraw();
                }, "Armour material of this layer's plates, from the game's Technology folder, invented by the vehicle's era.");
            }
            drawer.Float(row.Depth);
            if (layer.Kind == LayerKind.Chevron || layer.Kind == LayerKind.Blinds)
                drawer.Float(row.PlateThickness);
            if (layer.Kind == LayerKind.Blinds)
            {
                drawer.Float(row.Angle);
                drawer.Float(row.Spacing);
            }
            string? problem = Layers.Problem(layer);
            if (problem != null)
                drawer.InfoField($"Can't build: {problem}.", 1);
            if (layer.Kind == LayerKind.Blinds && problem == null)
                drawer.Readonly(row.Gap);
            var upTip = new UITooltip("Move up", "Moves this layer one place nearer the face.");
            drawer.Button("Move up", row.Up, ref upTip);
            var downTip = new UITooltip("Move down", "Moves this layer one place further from the face.");
            drawer.Button("Move down", row.Down, ref downTip);
            var removeTip = new UITooltip("Remove", "Removes this layer from the list.");
            drawer.Button("Remove", row.Remove, ref removeTip);
        }

        private static void AddRow(Layer layer)
        {
            var row = new Row(layer);
            row.Header = EditorGui.Readout("", () => Describe(row));
            row.Depth = new FloatProperty(
                "Depth",
                (Func<float>)(() => row.Layer.Depth),
                (Action<float>)(value => { row.Layer.Depth = value; Changed(row); }),
                "How much of the stack this layer takes, in mm. For a plate, its thickness; for air, the gap.")
            { Min = 1f, Max = 2000f, Step = 1f };
            row.PlateThickness = new FloatProperty(
                "Plate thickness",
                (Func<float>)(() => row.Layer.PlateThickness),
                (Action<float>)(value => { row.Layer.PlateThickness = value; Changed(row); }),
                "Thickness of each plate in the layer, in mm. Must be less than the depth.")
            { Min = 1f, Max = 500f, Step = 1f };
            row.Angle = new FloatProperty(
                "Angle",
                (Func<float>)(() => row.Layer.Angle),
                (Action<float>)(value => { row.Layer.Angle = value; Changed(row); }),
                "Tilt of each plate from the face, in degrees, about the fold line. Higher is steeper: more plates in the way of a shot, each met at a higher angle.")
            { Min = Layers.MinTilt, Max = Layers.MaxTilt, Step = 1f };
            row.Spacing = new FloatProperty(
                "Spacing",
                (Func<float>)(() => row.Layer.Spacing),
                (Action<float>)(value => { row.Layer.Spacing = value; Changed(row); }),
                "Distance between neighbouring plates, measured along the face, in mm.")
            { Min = 1f, Max = 2000f, Step = 1f };
            row.Gap = EditorGui.Readout("Gap", () =>
            {
                float gap = Layers.BlindsGap(row.Layer);
                if (gap < 0f)
                    return $"overlap by {Mm(-gap)}";
                return Mm(gap);
            }, "Clear space between neighbouring blinds, square to them: Spacing × sin(Angle) − Plate thickness. Raise Spacing or lower the angle or thickness to open it.");
            row.Up = Callback(() => Move(row, -1));
            row.Down = Callback(() => Move(row, 1));
            row.Remove = Callback(() =>
            {
                rows.Remove(row);
                window?.Redraw();
            });
            rows.Add(row);
        }

        private static void Move(Row row, int by)
        {
            int from = rows.IndexOf(row);
            int to = from + by;
            if (from < 0 || to < 0 || to >= rows.Count)
                return;
            rows.RemoveAt(from);
            rows.Insert(to, row);
            window?.Redraw();
        }

        // A value changed: the header and totals show it without rebuilding the window, which would end a slider drag
        private static void Changed(Row row)
        {
            var changed = new List<Property> { row.Header, row.Gap };
            if (summary != null)
                changed.AddRange(summary);
            EditorGui.Refresh(changed);
            RenderPreview();
        }

        // Materials of the plate-making layers, in order of first use; the legend and preview colours follow it
        private static List<string> UsedMaterials()
        {
            var used = new List<string>();
            foreach (Row row in rows)
            {
                if (row.Layer.Kind == LayerKind.Air)
                    continue;
                // Unset materials draw grey and aren't in the legend
                if (row.Layer.Material == null)
                    continue;
                if (!used.Contains(row.Layer.Material))
                    used.Add(row.Layer.Material);
            }
            return used;
        }

        private static Color32 Colour(int index)
        {
            if (index < 0)
                return noMaterial;
            return palette[index % palette.Length];
        }

        private static void RenderPreview()
        {
            List<string> used = UsedMaterials();
            List<Layer> layers = Current();
            int[] indices = Preview.Render(Layers.Plan(layers), Layers.TotalDepth(layers), FreeformEditGuiPatch.inward, PreviewWidth, PreviewHeight, material =>
            {
                if (material == null)
                    return -3;
                return used.IndexOf(material);
            });
            var pixels = new Color32[indices.Length];
            for (int i = 0; i < indices.Length; i++)
            {
                int index = indices[i];
                if (index == Preview.Background)
                    pixels[i] = previewBackground;
                else if (index == Preview.Face)
                    pixels[i] = previewFace;
                else if (index < 0)
                    pixels[i] = noMaterial;
                else
                    pixels[i] = Colour(index);
            }
            try
            {
                preview.Set(pixels);
            }
            catch (Exception e)
            {
                if (!previewBroken)
                    Plugin.Logger.LogError($"Couldn't draw the composite designer's preview, it stays as it was: {e}");
                previewBroken = true;
            }
        }

        // Logged once: the preview redraws on every change
        private static bool previewBroken;

        private static List<Layer> Current() => rows.Select(r => r.Layer).ToList();

        private static string Mm(float value) => value.ToString("0.#", CultureInfo.InvariantCulture) + " mm";

        private static string MaterialName(string? id)
        {
            if (id == null)
                return "no material";
            Material? material = Materials.All.FirstOrDefault(m => m.Id == id);
            if (material == null)
                return id;
            return material.Name;
        }

        // "2. 50 mm Steel", "3. 100 mm blinds: 5 mm Steel at 60°, 40 mm apart"
        private static string Describe(Row row)
        {
            Layer layer = row.Layer;
            string number = (rows.IndexOf(row) + 1).ToString(CultureInfo.InvariantCulture) + ". ";
            string text;
            if (layer.Kind == LayerKind.Air)
                text = $"{Mm(layer.Depth)} air";
            else if (layer.Kind == LayerKind.Plate)
                text = $"{Mm(layer.Depth)} {MaterialName(layer.Material)}";
            else if (layer.Kind == LayerKind.Chevron)
                text = $"{Mm(layer.Depth)} chevron: {Mm(layer.PlateThickness)} {MaterialName(layer.Material)}";
            else
                text = $"{Mm(layer.Depth)} blinds: {Mm(layer.PlateThickness)} {MaterialName(layer.Material)} at {layer.Angle.ToString("0", CultureInfo.InvariantCulture)}°, {Mm(layer.Spacing)} apart";
            if (Layers.Problem(layer) != null)
                text += " (!)";
            return number + text;
        }

        private static string AlongNormal()
        {
            float thickness = 0f;
            float rha = 0f;
            float mass = 0f;
            foreach (PlacedLayer placed in Layers.Plan(Current()))
            {
                Layer layer = placed.Layer;
                float through;
                if (layer.Kind == LayerKind.Plate)
                    through = layer.Depth;
                else if (layer.Kind == LayerKind.Blinds && Layers.Problem(layer) == null)
                    through = Layers.BlindsLineOfSight(layer);
                else
                    continue;
                Material? material = Materials.All.FirstOrDefault(m => m.Id == layer.Material);
                thickness += through;
                if (material == null)
                    continue;
                rha += through * material.Rha;
                // mm times kg/m³ gives g/m²
                mass += through * material.Density / 1000f;
            }
            return $"{Mm(thickness)}, {Mm(rha)} RHA, {mass.ToString("0", CultureInfo.InvariantCulture)} kg/m²";
        }

        /// <summary>Adds an ERA tile's layers to the end of the list: air, steel, the newest explosive available, steel.</summary>
        private static void AddEraTile(PlateStructureEditor current)
        {
            List<Material> available = Available(current);
            Material? explosive = null;
            foreach (Material material in available)
            {
                if (!explosives.ContainsKey((material.Spall, material.Rha, material.Density)))
                    continue;
                // Dates are yyyy.MM.dd, so text order is date order
                if (explosive == null || string.CompareOrdinal(material.Date, explosive.Date) > 0)
                    explosive = material;
            }
            if (explosive == null)
            {
                current.operations.NotifyError("No ERA explosive in this vehicle's year (the era expansion has them from 1982).");
                return;
            }
            string? steel = null;
            if (available.Any(m => m.Id == Steel))
                steel = Steel;
            AddRow(new Layer { Kind = LayerKind.Air, Depth = 2f });
            AddRow(new Layer { Kind = LayerKind.Plate, Material = steel, Depth = 4f });
            AddRow(new Layer { Kind = LayerKind.Plate, Material = explosive.Id, Depth = 15f });
            AddRow(new Layer { Kind = LayerKind.Plate, Material = steel, Depth = 4f });
            window?.Redraw();
        }

        /// <summary>The armour materials <paramref name="current"/>'s vehicle era has invented, by name.</summary>
        private static List<Material> Available(PlateStructureEditor current)
        {
            var available = new List<Material>();
            foreach (Material material in Materials.All)
            {
                // The editor's tech is the vehicle's era; materials invented later aren't in it
                if (current.GetTech(material.Id)?.GetFloat("rhaFactor", -1f) >= 0f)
                    available.Add(material);
            }
            return available.OrderBy(m => m.Name).ToList();
        }

        // Walking step for laying tiles out on the faces, metres
        private const float TileStep = 0.005f;
        // Frames to wait for the game to apply the first tile's mesh before copying it
        private const int TileWait = 5;

        private static void DrawTiles(IGUIElementDrawer drawer)
        {
            drawer.Header("Tiles");
            tileWidthProperty ??= new FloatProperty("Tile width", (Func<float>)(() => tileWidth), (Action<float>)(value => tileWidth = value),
                "Width of one tile in mm, along the fold line laid on the faces.")
            { Min = 10f, Max = 5000f, SoftMin = 10f, SoftMax = 1000f, UseSoftLimits = true, Step = 1f };
            tileHeightProperty ??= new FloatProperty("Tile height", (Func<float>)(() => tileHeight), (Action<float>)(value => tileHeight = value),
                "Height of one tile in mm, across the fold line.")
            { Min = 10f, Max = 5000f, SoftMin = 10f, SoftMax = 1000f, UseSoftLimits = true, Step = 1f };
            tileGapProperty ??= new FloatProperty("Gap", (Func<float>)(() => tileGap), (Action<float>)(value => tileGap = value),
                "Space between neighbouring tiles in mm, measured along the surface.")
            { Min = 0f, Max = 1000f, SoftMin = 0f, SoftMax = 100f, UseSoftLimits = true, Step = 1f };
            drawer.Float(tileWidthProperty);
            drawer.Float(tileHeightProperty);
            drawer.Float(tileGapProperty);
            drawer.ToggleField("Level rows", tileLevel, (Action<bool>)(value => tileLevel = value),
                "On: each row stays at one height and tile tops stay level as the plate curves; the space between neighbours widens toward one end, the gap at its narrowest. Width runs level, whatever the fold line. Off: rows take the straightest line over the surface, with even gaps, and dip on a tapered turret. No effect on faces lying nearly flat.");
            drawer.ToggleField("Chevrons", tileChevrons, (Action<bool>)(value =>
            {
                tileChevrons = value;
                window?.Redraw();
            }), "On: tiles go in pairs that meet at a ridge pointing away from the plate, one leaning up and one down, as on Soviet turret cheeks. Always built outward, whatever Stack inward says.");
            if (tileChevrons)
            {
                tileUpperProperty ??= new FloatProperty("Upper angle", (Func<float>)(() => tileUpper), (Action<float>)(value => tileUpper = value),
                    "How far the upper tile leans back from the plate, in degrees. Higher makes a sharper wedge that stands out further.")
                { Min = 0f, Max = 80f, SoftMin = 0f, SoftMax = 80f, UseSoftLimits = true, Step = 1f };
                tileLowerProperty ??= new FloatProperty("Lower angle", (Func<float>)(() => tileLower), (Action<float>)(value => tileLower = value),
                    "How far the lower tile leans back from the plate, in degrees. On a sloped plate, make it larger than the upper angle to keep the wedge pointing forward.")
                { Min = 0f, Max = 80f, SoftMin = 0f, SoftMax = 80f, UseSoftLimits = true, Step = 1f };
                drawer.Float(tileUpperProperty);
                drawer.Float(tileLowerProperty);
            }
            onBuildTiles ??= Callback(() =>
            {
                if (editor != null)
                    Build(editor, true);
            });
            var tilesTip = new UITooltip("Build tiles", "Covers the selected faces with as many whole tiles of this size as fit, the gap apart, each built as the list: rows from the faces' middle up and down along the surface, tiles left and right along each row, width along the fold line. Tiles that would cross the selection's edge or overlap another are left out. The tiles are instances of one, so one undo removes them all.");
            drawer.Button("Build tiles", onBuildTiles, ref tilesTip);
            if (tileStatus.Length > 0)
                drawer.InfoField(tileStatus, 2);
        }

        private static void DrawPresets(IGUIElementDrawer drawer)
        {
            drawer.Header("Presets");
            // Problems are reported when a preset is loaded, not on every draw
            Dictionary<string, List<Layer>> presets = Layers.Load(Plugin.Presets.Value, id => Materials.All.Any(m => m.Id == id), new List<string>());
            List<string> names = presets.Keys.OrderBy(n => n).ToList();
            // An empty dropdown shows the game's placeholder text
            if (names.Count == 0)
                drawer.InfoField("No presets saved yet.", 1);
            else
                EditorGui.Dropdown(drawer, "Load", names, names.IndexOf(preset ?? ""), i =>
            {
                preset = names[i];
                presetText = preset;
                int problems;
                Dictionary<string, List<Layer>> current = ReadPresets(out problems);
                if (problems > 0)
                    editor?.operations.NotifyError("Part of the preset couldn't load; see the BepInEx log.");
                if (!current.ContainsKey(preset))
                    return;
                rows.Clear();
                foreach (Layer layer in current[preset])
                    AddRow(layer);
                window?.Redraw();
            }, "Replaces the list with a saved one.");
            presetName ??= new StringProperty(
                "Name",
                (Func<string>)(() => presetText),
                (Action<string>)(value => presetText = value),
                "Name to save the list under.");
            drawer.InputField(presetName);
            onSave ??= Callback(SavePreset);
            var saveTip = new UITooltip("Save preset", "Saves the list under the name above, replacing a preset of that name. Presets are kept in BepInEx/config, not in vehicles.");
            drawer.Button("Save preset", onSave, ref saveTip);
            onDelete ??= Callback(DeletePreset);
            var deleteTip = new UITooltip("Delete preset", "Deletes the preset named above.");
            drawer.Button("Delete preset", onDelete, ref deleteTip);
        }

        // The saved presets; each problem reading them is logged, and counted in problemCount
        private static Dictionary<string, List<Layer>> ReadPresets(out int problemCount)
        {
            List<string> problems = new List<string>();
            Dictionary<string, List<Layer>> presets = Layers.Load(Plugin.Presets.Value, id => Materials.All.Any(m => m.Id == id), problems);
            foreach (string problem in problems)
                Plugin.Logger.LogWarning($"Composite presets: {problem}");
            problemCount = problems.Count;
            return presets;
        }

        private static void SavePreset()
        {
            string name = presetText.Trim();
            if (name.Length == 0)
            {
                editor?.operations.NotifyError("Type a name for the preset first.");
                return;
            }
            Dictionary<string, List<Layer>> presets = ReadPresets(out int _);
            presets[name] = Current().Select(l => l.Clone()).ToList();
            Plugin.Presets.Value = Layers.Save(presets);
            preset = name;
            window?.Redraw();
        }

        private static void DeletePreset()
        {
            string name = presetText.Trim();
            Dictionary<string, List<Layer>> presets = ReadPresets(out int _);
            if (!presets.Remove(name))
            {
                editor?.operations.NotifyError("No preset has that name.");
                return;
            }
            Plugin.Presets.Value = Layers.Save(presets);
            preset = null;
            window?.Redraw();
        }

        /// <summary>Builds the list behind <paramref name="current"/>'s selected faces, one add-on per plate layer, as one undoable edit; with <paramref name="tiles"/>, as separate tiles covering them.</summary>
        private static void Build(FreeformPlateStructureEditor current, bool tiles)
        {
            PlateStructureEditOperations operations = current.operations;
            for (int i = 0; i < rows.Count; i++)
            {
                Layer layer = rows[i].Layer;
                string? problem = Layers.Problem(layer);
                if (problem != null)
                {
                    operations.NotifyError($"Layer {i + 1}: {problem}.");
                    return;
                }
                if (layer.Kind != LayerKind.Air && layer.Material == null)
                {
                    operations.NotifyError($"Layer {i + 1} has no material; pick one.");
                    return;
                }
            }
            List<PlacedLayer> plan = Layers.Plan(Current());
            if (plan.Count == 0)
            {
                operations.NotifyError("The list has no layers that make plates.");
                return;
            }

            var built = new List<(MeshBlueprint Mesh, string Material)>();
            // Where every tile goes, the one built first; empty unless building tiles
            var tilePlaces = new List<SurfaceFrame>();
            try
            {
                MeshBlueprint before;
                ushort own;
                Selection? selection = Select(current, out before, out own);
                if (selection == null)
                    return;
                bool inward = FreeformEditGuiPatch.inward;
                if (tiles)
                {
                    // What each place takes up along its height: a tile, or a chevron of two
                    float placeHeight = tileHeight;
                    float depth = plan.Max(p => p.Start + p.Layer.Depth);
                    if (tileChevrons)
                    {
                        (float above, float below) = Shapes.ChevronReach(tileHeight, depth, tileUpper, tileLower);
                        placeHeight = above + below;
                        // Inward, the two tiles would run into each other behind the ridge
                        inward = false;
                        selection.Sign = 1f;
                    }
                    (Surface surface, SurfaceFrame centre) = Shapes.TileFrame(selection);
                    Vector3? up = null;
                    if (tileLevel)
                        up = ToMesh(current, 1, "Up doesn't map into this compartment's mesh; turn Level rows off.");
                    tilePlaces = Shapes.Fill(surface, centre, tileWidth, placeHeight, tileGap, TileStep, up);
                    if (tilePlaces.Count == 0)
                        throw new InvalidOperationException($"No whole {Mm(tileWidth)} by {Mm(MathF.Round(placeHeight))} {(tileChevrons ? "chevron" : "tile")} fits on the selected faces; select more of the plate or make the tile smaller.");
                    if (tileChevrons)
                        tilePlaces = Shapes.Chevrons(tilePlaces, tileHeight, depth, tileUpper, tileLower);
                    selection = Shapes.TileAt(selection, tilePlaces[0], tileWidth, tileHeight, before.vertexPositions.Length / 3);
                }
                // Inward, the stack starts behind the faces' own thickness; outward, at their surface
                float origin = 0f;
                if (inward)
                    origin = own;
                for (int i = 0; i < plan.Count; i++)
                {
                    Sheet sheet = Shape(selection, plan[i], origin, inward);
                    if (sheet.Faces.Count == 0)
                        throw new InvalidOperationException($"A {plan[i].Layer.Kind.ToString().ToLowerInvariant()} layer made no plates; try a smaller spacing or a different fold line.");
                    built.Add((ToBlueprint(sheet, before), plan[i].Layer.Material!));
                }
            }
            catch (InvalidOperationException e)
            {
                operations.NotifyError(e.Message);
                return;
            }
            try
            {
                // One group, so one undo removes every add-on
                int group = current.Gateway.Editor.VehicleOperations.GetNewGroupID();
                var parts = new List<VehicleObject>();
                foreach ((MeshBlueprint mesh, string material) in built)
                {
                    PlateStructure structure = FreeformEditGuiPatch.AddAddon(current, mesh, group);
                    // A new add-on: undo removes it whole, so its material needs no undo step of its own
                    structure.Blueprint.armourTechID = material;
                    structure.SetArmourMaterial(material);
                    parts.Add(structure.vehicleObject);
                }
                if (tilePlaces.Count > 0)
                {
                    VehicleEditor? vehicleEditor = current.Gateway.Editor.TryCast<VehicleEditor>();
                    if (vehicleEditor == null)
                    {
                        operations.NotifyError("Built one tile, but couldn't reach the designer to copy it.");
                        return;
                    }
                    // The rest are the first moved rigidly along the surface: its height and turn on the plate carry over
                    var placements = new List<(Quaternion Turn, Vector3 Shift)>();
                    for (int k = 1; k < tilePlaces.Count; k++)
                    {
                        Quaternion turn = SurfaceFrame.Turn(tilePlaces[0], tilePlaces[k]);
                        placements.Add((turn, tilePlaces[k].Point - Vector3.Transform(tilePlaces[0].Point, turn)));
                    }
                    int count = tilePlaces.Count;
                    PlateStructureEditOperations later = operations;
                    // The game applies the first tile's new mesh a frame or more after it's loaded; copied any sooner, the
                    // copies get the add-on's default shape, a copy of the hull. Same undo group, so one undo still removes all
                    Frames.Later(TileWait, () =>
                    {
                        try
                        {
                            Repeater.Place(vehicleEditor, parts, placements, group, true);
                            tileStatus = $"Built {count} tiles of {Mm(tileWidth)} by {Mm(tileHeight)}, {Mm(tileGap)} apart.";
                            Plugin.Logger.LogInfo($"Tile builder: {tileStatus}");
                        }
                        catch (Exception e)
                        {
                            Plugin.Logger.LogError($"Couldn't copy the tile: {e}");
                            later.NotifyError("Built one tile, but couldn't copy it; see the BepInEx log. Undo removes it.");
                        }
                        window?.Redraw();
                    });
                }
            }
            catch (Exception e)
            {
                Plugin.Logger.LogError($"Couldn't add the designed stack: {e}");
                operations.NotifyError("Couldn't add the stack; see the BepInEx log. Undo removes any part that was added.");
            }
        }

        /// <summary>
        /// The plates of <paramref name="placed"/>, measured from
        /// <paramref name="origin"/> mm off the faces. Inward, a plate's
        /// surface is its near side and it thickens away from the face;
        /// outward, its surface is its far side and it thickens back toward the face.
        /// </summary>
        private static Sheet Shape(Selection selection, PlacedLayer placed, float origin, bool inward)
        {
            Layer layer = placed.Layer;
            float start = origin + placed.Start;
            float end = start + layer.Depth;
            if (layer.Kind == LayerKind.Plate)
            {
                if (inward)
                    return Shapes.Copy(selection, start, layer.Depth);
                return Shapes.Copy(selection, end, layer.Depth);
            }
            (float near, float far) = Layers.Span(layer, start, inward);
            if (layer.Kind == LayerKind.Chevron)
            {
                // The ridge faces the threat: the face side inward, the far side outward
                if (inward)
                    return Shapes.Chevron(selection, near, far, layer.PlateThickness);
                return Shapes.Chevron(selection, far, near, layer.PlateThickness);
            }
            return Shapes.Blinds(selection, near, far, layer.PlateThickness, layer.Angle, layer.Spacing);
        }

        /// <summary>
        /// The selected faces of <paramref name="current"/>'s mesh (with their
        /// mirrors under symmetry), how the stack moves from them, and the
        /// mesh before any change. Null, after telling the player, when
        /// nothing usable is selected.
        /// </summary>
        /// <exception cref="InvalidOperationException">The axis or fold line can't be used with these faces.</exception>
        private static Selection? Select(FreeformPlateStructureEditor current, out MeshBlueprint before, out ushort own)
        {
            PlateStructureEditOperations operations = current.operations;
            MeshEditor meshEditor = current.meshEditor;
            EditMesh mesh = meshEditor.Mesh.EditMesh;
            mesh.ReIndex();
            before = new MeshBlueprint(mesh);
            own = 0;

            Il2CppReferenceArray<Face> picked = ElementSelection.GetSelectedFaces(mesh, false);
            if (meshEditor.Symmetry)
                picked = ElementSelection.AppendMirrors(mesh, picked);
            var selection = new Selection();
            var seen = new HashSet<int>();
            foreach (Face face in picked)
            {
                var normal = new Vector3(face.normal.x, face.normal.y, face.normal.z);
                // Zero-area faces have a NaN or zero normal; there is nothing to stack behind them
                if (!FreeformEditGuiPatch.Usable(normal))
                    continue;
                if (!seen.Add(face.index))
                    continue;
                int[] vertices = before.serializedFaces[face.index].vertices.ToArray();
                selection.Faces.Add((face.index, vertices, Vector3.Normalize(normal)));
                own = Math.Max(own, before.serializedFaces[face.index].thicknesses.Max());
            }
            if (selection.Faces.Count == 0)
            {
                operations.NotifyError("Select the faces to stack first.");
                return null;
            }
            foreach ((int _, int[] vertices, Vector3 _) in selection.Faces)
            {
                foreach (int v in vertices)
                    selection.Positions[v] = new Vector3(before.vertexPositions[3 * v], before.vertexPositions[3 * v + 1], before.vertexPositions[3 * v + 2]);
            }
            selection.Sign = 1f;
            if (FreeformEditGuiPatch.inward)
                selection.Sign = -1f;

            Vector3? axis = null;
            if (FreeformEditGuiPatch.axis > 0)
                axis = ToMesh(current, FreeformEditGuiPatch.axis - 1, "That axis doesn't map into this compartment's mesh; pick another.");
            // With an axis, the faces' mean |axis · normal|
            float along = 1f;
            if (axis != null)
            {
                along = selection.Faces.Average(f => MathF.Abs(Vector3.Dot(axis.Value, f.Normal)));
                if (along < 0.05f)
                    throw new InvalidOperationException("That axis runs along the selected faces; pick another.");
            }
            var normals = new Dictionary<int, List<Vector3>>();
            foreach ((int _, int[] vertices, Vector3 normal) in selection.Faces)
            {
                foreach (int v in vertices)
                {
                    if (!normals.TryGetValue(v, out List<Vector3>? list))
                    {
                        list = new List<Vector3>();
                        normals[v] = list;
                    }
                    list.Add(normal);
                }
                selection.FaceDirections.Add(FreeformEditGuiPatch.Direction(new[] { normal }, axis, along));
            }
            foreach ((int v, List<Vector3> list) in normals)
                selection.VertexDirections[v] = FreeformEditGuiPatch.Direction(list, axis, along);
            selection.Fold = ToMesh(current, fold, "The fold line doesn't map into this compartment's mesh; pick another.");
            return selection;
        }

        /// <summary>World axis <paramref name="index"/> (0 X, 1 Y, 2 Z) as a unit direction in <paramref name="current"/>'s mesh space.</summary>
        /// <exception cref="InvalidOperationException">It doesn't map; the message is <paramref name="error"/>.</exception>
        private static Vector3 ToMesh(FreeformPlateStructureEditor current, int index, string error)
        {
            float x = 0f;
            float y = 0f;
            float z = 0f;
            if (index == 0)
                x = 1f;
            else if (index == 1)
                y = 1f;
            else
                z = 1f;
            var world = new UnityCoreModule::UnityEngine.Vector3(x, y, z);
            UnityCoreModule::UnityEngine.Vector3 local = current.meshEditor.context.WorldToMesh.MultiplyVector(world);
            var mapped = new Vector3(local.x, local.y, local.z);
            if (!FreeformEditGuiPatch.Usable(mapped))
                throw new InvalidOperationException(error);
            return Vector3.Normalize(mapped);
        }

        /// <summary>
        /// <paramref name="sheet"/> as a mesh. Faces copied from
        /// <paramref name="source"/> keep its thicken modes and edges, and
        /// copied edges keep their flags; new faces thicken along their normal.
        /// </summary>
        /// <exception cref="InvalidOperationException">A vertex isn't finite, or the mesh has too many edges.</exception>
        internal static MeshBlueprint ToBlueprint(Sheet sheet, MeshBlueprint source)
        {
            var positions = new float[sheet.Vertices.Count * 3];
            for (int i = 0; i < sheet.Vertices.Count; i++)
            {
                Vector3 p = sheet.Vertices[i];
                bool finite = float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z);
                if (!finite)
                    throw new InvalidOperationException("Building made a broken vertex; nothing was added. Try fewer or different faces.");
                positions[3 * i] = p.X;
                positions[3 * i + 1] = p.Y;
                positions[3 * i + 2] = p.Z;
            }

            // Source vertex pair, its edge index in the source mesh
            var sourceEdges = new Dictionary<(int, int), int>();
            for (int e = 0; e < source.serializedEdges.Length / 2; e++)
                sourceEdges[FreeformEditGuiPatch.Key(source.serializedEdges[2 * e], source.serializedEdges[2 * e + 1])] = e;
            // Source vertex, its copy in this sheet (copied plates only)
            var copies = new Dictionary<int, int>();
            for (int i = 0; i < sheet.VertexSource.Count; i++)
            {
                if (sheet.VertexSource[i] >= 0)
                    copies[sheet.VertexSource[i]] = i;
            }

            // The sheet's edges, in the order first met
            var edges = new List<(int A, int B)>();
            var edgeIndex = new Dictionary<(int, int), int>();
            foreach (int[] loop in sheet.Faces)
            {
                for (int i = 0; i < loop.Length; i++)
                {
                    (int, int) key = FreeformEditGuiPatch.Key(loop[i], loop[(i + 1) % loop.Length]);
                    if (edgeIndex.ContainsKey(key))
                        continue;
                    edgeIndex[key] = edges.Count;
                    edges.Add((loop[i], loop[(i + 1) % loop.Length]));
                }
            }

            // Each face's thicken edge per corner, as indices into edges (-1 for none)
            var thickenEdges = new List<int[]>();
            var thickening = new HashSet<int>();
            for (int f = 0; f < sheet.Faces.Count; f++)
            {
                int[] loop = sheet.Faces[f];
                int[] corner = Enumerable.Repeat(-1, loop.Length).ToArray();
                int from = sheet.FaceSource[f];
                if (from >= 0)
                {
                    MeshBlueprint.SerializedFace original = source.serializedFaces[from];
                    for (int c = 0; c < loop.Length && c < original.thickenEdgeIndicies.Length; c++)
                    {
                        ushort e = original.thickenEdgeIndicies[c];
                        if (e == FreeformEditGuiPatch.NoEdge)
                            continue;
                        int a = source.serializedEdges[2 * e];
                        int b = source.serializedEdges[2 * e + 1];
                        if (!copies.TryGetValue(a, out int ca) || !copies.TryGetValue(b, out int cb))
                            continue;
                        if (!edgeIndex.TryGetValue(FreeformEditGuiPatch.Key(ca, cb), out int mine))
                            continue;
                        corner[c] = mine;
                        thickening.Add(mine);
                    }
                }
                thickenEdges.Add(corner);
            }

            // Edge 0 reads as "no thicken edge", so edges no corner thickens along go first
            List<int> order = Enumerable.Range(0, edges.Count).OrderBy(e => thickening.Contains(e)).ToList();
            if (order.Count > ushort.MaxValue + 1)
                throw new InvalidOperationException(FreeformEditGuiPatch.TooManyPlates);
            var renumber = new int[edges.Count];
            var flat = new int[edges.Count * 2];
            var flags = new MeshBlueprint.SerializedEdgeFlags[edges.Count];
            for (int n = 0; n < order.Count; n++)
            {
                (int a, int b) = edges[order[n]];
                renumber[order[n]] = n;
                flat[2 * n] = a;
                flat[2 * n + 1] = b;
                int sa = sheet.VertexSource[a];
                int sb = sheet.VertexSource[b];
                if (sa >= 0 && sb >= 0 && sourceEdges.TryGetValue(FreeformEditGuiPatch.Key(sa, sb), out int se))
                    flags[n] = source.serializedEdgeFlags[se];
            }

            var faces = new Il2CppReferenceArray<MeshBlueprint.SerializedFace>(sheet.Faces.Count);
            for (int f = 0; f < sheet.Faces.Count; f++)
            {
                int[] loop = sheet.Faces[f];
                var face = new MeshBlueprint.SerializedFace(loop.Length);
                face.vertices = loop;
                ushort mm = (ushort)Math.Clamp(MathF.Round(sheet.Thickness[f]), 1f, ushort.MaxValue);
                face.thicknesses = Enumerable.Repeat(mm, loop.Length).ToArray();
                var modes = new ThickenMode[loop.Length];
                int from = sheet.FaceSource[f];
                if (from >= 0)
                {
                    ThickenMode[] original = source.serializedFaces[from].thickenModes.ToArray();
                    for (int c = 0; c < loop.Length && c < original.Length; c++)
                    {
                        modes[c] = original[c];
                        // Its thicken edge led off the selection and wasn't copied; an edge mode would thicken along edge 0, which isn't at this corner
                        if (thickenEdges[f][c] < 0)
                            modes[c] &= ~(ThickenMode.AlongEdgeAuto | ThickenMode.AlongEdgeManual);
                    }
                }
                face.thickenModes = modes;
                var corners = new ushort[loop.Length];
                for (int c = 0; c < loop.Length; c++)
                {
                    int e = thickenEdges[f][c];
                    if (e < 0)
                        corners[c] = FreeformEditGuiPatch.NoEdge;
                    else
                        corners[c] = (ushort)renumber[e];
                }
                face.thickenEdgeIndicies = corners;
                faces[f] = face;
            }
            return new MeshBlueprint(positions, flat, flags, faces);
        }
    }
}
