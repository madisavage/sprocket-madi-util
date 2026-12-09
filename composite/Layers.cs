using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Composite
{
    /// <summary>What a layer of the stack is.</summary>
    internal enum LayerKind
    {
        /// <summary>A plate copied from the selected faces, Depth mm thick.</summary>
        Plate,
        /// <summary>A gap of Depth mm; makes no plate.</summary>
        Air,
        /// <summary>Two plates meeting in a ridge on the threat side, filling Depth mm.</summary>
        Chevron,
        /// <summary>A row of steeply tilted plates side by side, filling Depth mm.</summary>
        Blinds,
    }

    /// <summary>
    /// One row of the composite designer's list. Depth is how much of the
    /// stack the layer takes, in mm; for a plate that is its thickness.
    /// PlateThickness, Angle and Spacing only matter for chevron and blinds layers.
    /// </summary>
    internal sealed class Layer
    {
        public LayerKind Kind = LayerKind.Plate;
        // Tech ID of the armour material; null when unset (or air)
        public string? Material;
        public float Depth = 50f;
        // Thickness of each plate in a chevron or blinds layer, in mm
        public float PlateThickness = 10f;
        // Blinds: each plate's tilt from the face, in degrees (0 lies flat like a normal plate)
        public float Angle = 60f;
        // Blinds: distance between neighbouring plates along the face, in mm
        public float Spacing = 40f;

        public Layer Clone() => (Layer)MemberwiseClone();
    }

    /// <summary>A layer that makes plates, placed in the stack: Start mm from the face's surface.</summary>
    internal sealed record PlacedLayer(Layer Layer, float Start);

    /// <summary>Turning the designer's list into what gets built, and saving it as presets.</summary>
    internal static class Layers
    {
        // Chevron and blinds must fit in their layer with room to tilt
        internal const float MinTilt = 5f;
        internal const float MaxTilt = 85f;

        /// <summary>
        /// The layers that make plates, each with its distance from the face.
        /// Air only adds to the distance. Touching plates of the same material
        /// (nothing between them) merge into one plate of their summed depth.
        /// Layers of no depth are left out.
        /// </summary>
        internal static List<PlacedLayer> Plan(IReadOnlyList<Layer> layers)
        {
            var placed = new List<PlacedLayer>();
            float depth = 0f;
            Layer? previous = null;
            foreach (Layer layer in layers)
            {
                if (!(layer.Depth > 0f))
                    continue;
                if (layer.Kind == LayerKind.Air)
                {
                    depth += layer.Depth;
                    previous = null;
                    continue;
                }
                bool merges = previous != null
                    && previous.Kind == LayerKind.Plate
                    && layer.Kind == LayerKind.Plate
                    && previous.Material == layer.Material;
                if (merges)
                {
                    previous!.Depth += layer.Depth;
                }
                else
                {
                    // A copy, so merging doesn't change the designer's own rows
                    previous = layer.Clone();
                    placed.Add(new PlacedLayer(previous, depth));
                }
                depth += layer.Depth;
            }
            return placed;
        }

        /// <summary>Total depth of the list, plates and air, in mm.</summary>
        internal static float TotalDepth(IReadOnlyList<Layer> layers)
        {
            float total = 0f;
            foreach (Layer layer in layers)
            {
                if (layer.Depth > 0f)
                    total += layer.Depth;
            }
            return total;
        }

        /// <summary>
        /// A chevron or blinds layer's problem, or null if it can be built.
        /// Plain plates and air always can.
        /// </summary>
        internal static string? Problem(Layer layer)
        {
            if (layer.Kind == LayerKind.Plate || layer.Kind == LayerKind.Air)
                return null;
            if (!(layer.PlateThickness > 0f))
                return "plate thickness must be above 0";
            if (layer.PlateThickness >= layer.Depth)
                return "plates must be thinner than the layer's depth";
            if (layer.Kind == LayerKind.Blinds)
            {
                if (layer.Angle < MinTilt || layer.Angle > MaxTilt)
                    return $"angle must be {MinTilt:0} to {MaxTilt:0}°";
                if (!(layer.Spacing > 0f))
                    return "spacing must be above 0";
            }
            return null;
        }

        /// <summary>
        /// Clear gap between neighbouring blinds, square to them, in mm:
        /// Spacing is measured along the face, so neighbours' surfaces are
        /// Spacing × sin(angle) apart, less a plate's thickness. Below 0 they overlap.
        /// </summary>
        internal static float BlindsGap(Layer layer)
        {
            float tilt = layer.Angle * MathF.PI / 180f;
            return layer.Spacing * MathF.Sin(tilt) - layer.PlateThickness;
        }

        /// <summary>
        /// The depths, in mm from the face, that a chevron or blinds layer
        /// starting <paramref name="start"/> mm deep puts its plates' surfaces
        /// between, leaving room for their thickness. Inward a plate thickens
        /// away from the face, so the far end gives up the room; outward it
        /// thickens back toward the face, so the near end does.
        /// </summary>
        internal static (float Near, float Far) Span(Layer layer, float start, bool inward)
        {
            float end = start + layer.Depth;
            if (inward)
                return (start, end - layer.PlateThickness);
            return (start + layer.PlateThickness, end);
        }

        /// <summary>
        /// Material met along the face normal per square metre of face for an
        /// blinds layer, as a thickness in mm: each plate is crossed over
        /// PlateThickness / cos(angle), and a ray crosses run / spacing plates.
        /// </summary>
        internal static float BlindsLineOfSight(Layer layer)
        {
            double tilt = layer.Angle * Math.PI / 180.0;
            double run = (layer.Depth - layer.PlateThickness) / Math.Tan(tilt);
            double path = layer.PlateThickness / Math.Cos(tilt);
            return (float)(run / layer.Spacing * path);
        }

        // Kind names as saved in presets; stable, never renamed
        private static readonly Dictionary<LayerKind, string> kindNames = new()
        {
            [LayerKind.Plate] = "plate",
            [LayerKind.Air] = "air",
            [LayerKind.Chevron] = "chevron",
            [LayerKind.Blinds] = "angled", // shown as Blinds; the saved name stays "angled" so older presets load
        };

        /// <summary>
        /// <paramref name="presets"/> as the JSON kept in the config:
        /// <c>{"name": [{"kind": "plate", "material": "id", "mm": 50}, ...]}</c>,
        /// with plate, angle and spacing on chevron and blinds layers.
        /// </summary>
        internal static string Save(IReadOnlyDictionary<string, List<Layer>> presets)
        {
            var root = new JsonObject();
            foreach ((string name, List<Layer> layers) in presets)
            {
                var rows = new JsonArray();
                foreach (Layer layer in layers)
                {
                    var row = new JsonObject
                    {
                        ["kind"] = kindNames[layer.Kind],
                        ["mm"] = layer.Depth,
                    };
                    if (layer.Material != null)
                        row["material"] = layer.Material;
                    if (layer.Kind == LayerKind.Chevron || layer.Kind == LayerKind.Blinds)
                        row["plate"] = layer.PlateThickness;
                    if (layer.Kind == LayerKind.Blinds)
                    {
                        row["angle"] = layer.Angle;
                        row["spacing"] = layer.Spacing;
                    }
                    rows.Add(row);
                }
                root[name] = rows;
            }
            return root.ToJsonString();
        }

        /// <summary>
        /// The presets in <paramref name="json"/>, as written by <see cref="Save"/>.
        /// Rows of an unknown kind are skipped, and a material not in
        /// <paramref name="known"/> loads unset; each is added to
        /// <paramref name="problems"/>. Text that isn't valid JSON gives no presets.
        /// </summary>
        internal static Dictionary<string, List<Layer>> Load(string json, Func<string, bool> known, List<string> problems)
        {
            var presets = new Dictionary<string, List<Layer>>();
            JsonObject? root;
            try
            {
                root = JsonNode.Parse(json) as JsonObject;
            }
            catch (JsonException e)
            {
                problems.Add($"presets can't be read: {e.Message}");
                return presets;
            }
            if (root == null)
                return presets;
            foreach ((string name, JsonNode? node) in root)
            {
                var layers = new List<Layer>();
                JsonArray? rows = node as JsonArray;
                if (rows == null)
                {
                    problems.Add($"preset \"{name}\" isn't a list of layers");
                    continue;
                }
                foreach (JsonNode? rowNode in rows)
                {
                    try
                    {
                        Layer? layer = Row(rowNode as JsonObject, name, known, problems);
                        if (layer != null)
                            layers.Add(layer);
                    }
                    catch (Exception e) when (e is FormatException or InvalidOperationException)
                    {
                        problems.Add($"preset \"{name}\": skipped a layer that can't be read ({e.Message})");
                    }
                }
                presets[name] = layers;
            }
            return presets;
        }

        private static Layer? Row(JsonObject? row, string preset, Func<string, bool> known, List<string> problems)
        {
            if (row == null)
                return null;
            string kindName = row["kind"]?.GetValue<string>() ?? "plate";
            LayerKind? kind = null;
            foreach ((LayerKind k, string n) in kindNames)
            {
                if (n == kindName)
                    kind = k;
            }
            if (kind == null)
            {
                problems.Add($"preset \"{preset}\": skipped a layer of unknown kind \"{kindName}\"");
                return null;
            }
            var layer = new Layer { Kind = kind.Value };
            layer.Depth = Number(row, "mm", layer.Depth);
            layer.PlateThickness = Number(row, "plate", layer.PlateThickness);
            layer.Angle = Number(row, "angle", layer.Angle);
            layer.Spacing = Number(row, "spacing", layer.Spacing);
            string? material = row["material"]?.GetValue<string>();
            if (material != null && kind != LayerKind.Air)
            {
                if (known(material))
                    layer.Material = material;
                else
                    problems.Add($"preset \"{preset}\": material \"{material}\" isn't in this game, its layer is left unset");
            }
            return layer;
        }

        private static float Number(JsonObject row, string key, float fallback)
        {
            JsonNode? value = row[key];
            if (value == null)
                return fallback;
            return value.GetValue<float>();
        }
    }
}
