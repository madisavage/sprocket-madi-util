using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace MadiLib
{
    /// <summary>
    /// An armour material: its tech ID (the file's <c>type</c>), display name,
    /// invention date and properties. Hardness and spall are NaN when the file
    /// leaves them out.
    /// </summary>
    /// <param name="Id">The tech ID, as a structure blueprint's <c>armourTechID</c> stores it.</param>
    /// <param name="Name">Readable name, from the file name.</param>
    /// <param name="Date">The file's invention date, as written there.</param>
    /// <param name="Rha">rhaFactor: protection per mm against rolled armour.</param>
    /// <param name="Hardness">hardness, NaN if the file has none.</param>
    /// <param name="Spall">spallFactor, NaN if the file has none.</param>
    /// <param name="Density">density in kg/m³.</param>
    /// <param name="Cost">costMultiplier.</param>
    public sealed record Material(string Id, string Name, string Date, float Rha, float Hardness, float Spall, float Density, float Cost)
    {
        /// <summary>Protection per kilogram relative to RHA: rhaFactor over density, with steel's density as 1.</summary>
        public float RhaPerKg => Rha * 7850f / Density;
    }

    /// <summary>The armour materials in the game's Technology folder.</summary>
    public static class Materials
    {
        private static List<Material>? all;

        /// <summary>
        /// Every armour material in <see cref="TechFiles.Folder"/>, read on
        /// first use. Which ones a vehicle can use depends on its era; check
        /// with the editor's <c>GetTech(id)</c>.
        /// </summary>
        public static IReadOnlyList<Material> All
        {
            get
            {
                if (all == null)
                    all = Load(TechFiles.Folder);
                return all;
            }
        }

        /// <summary>
        /// The tech files in <paramref name="directory"/> that are armour
        /// materials. A material is a tech whose properties have
        /// an <c>rhaFactor</c>; engines, cannons, transmissions and the like
        /// don't. Files that can't be read are skipped with a warning.
        /// </summary>
        public static List<Material> Load(string directory)
        {
            var materials = new List<Material>();
            foreach ((string path, JsonObject root) in TechFiles.Read(directory))
            {
                try
                {
                    JsonObject? properties = root["properties"] as JsonObject;
                    if (properties == null)
                        continue;
                    // Not an armour material
                    if (!properties.ContainsKey("rhaFactor"))
                        continue;
                    string name = Path.GetFileNameWithoutExtension(path);
                    // "RolledHomogeneousArmour" -> "Rolled Homogeneous Armour"; names with spaces are already readable.
                    if (!name.Contains(' '))
                        name = Regex.Replace(name, "(?<=[a-z])(?=[A-Z])", " ");
                    float Get(string key, float fallback)
                    {
                        JsonNode? value = properties[key];
                        if (value == null)
                            return fallback;
                        return value.GetValue<float>();
                    }
                    materials.Add(new Material(TechFiles.Text(root["type"]) ?? throw new KeyNotFoundException("type"), name,
                        TechFiles.Text(root["date"]) ?? "",
                        Get("rhaFactor", 1f), Get("hardness", float.NaN), Get("spallFactor", float.NaN), Get("density", 7850f), Get("costMultiplier", 1f)));
                }
                catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException or FormatException)
                {
                    // No logger in unit tests
                    Plugin.Logger?.LogWarning($"Skipping {Path.GetFileName(path)}: {e.Message}");
                }
            }
            return materials;
        }
    }
}
