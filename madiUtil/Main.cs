extern alias UnityCoreModule;

using System;
using System.Linq;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using MadiLib;
using Properties;
using Sprocket.Blueprints;
using Sprocket.SettingConfiguration;
using Sprocket.UI;
using Sprocket.VehicleDesigner;
using Sprocket.VehicleDesigner.UI;
using Sprocket.Vehicles.CrewSystems;
using Sprocket.Vehicles.CrewSystems.Editor;
using Sprocket.Vehicles.Weapons;
using Object = UnityCoreModule::UnityEngine.Object;

namespace MadiUtil
{
    /// <summary>
    /// BepInEx entry point. Applies every Harmony patch in this assembly and
    /// registers keybinds with MadiLib.
    /// </summary>
    [BepInPlugin("madi.madiutil", "madiUtil", ModInfo.Version)]
    [BepInDependency("madi.madilib", ">=" + ModInfo.Version)]
    public sealed class Plugin : BasePlugin
    {
        internal static BepInEx.Logging.ManualLogSource Logger = null!;
        internal static BepInEx.Configuration.ConfigEntry<bool> YearRows = null!;

        public override void Load()
        {
            Logger = Log;
            YearRows = Config.Bind("Designer", "Year dropdown", true,
                "Lists every year of each era in the designer's era dropdown (renamed Year). Off: the game's own era dropdown. Takes effect the next time the designer opens.");
            EraYears.LastTech = EraYears.LatestTech(TechFiles.Folder);
            Logger.LogInfo($"Latest tech: {EraYears.LastTech:yyyy.MM.dd}; era dropdown years stop there.");
            Pressure.Eras = Pressure.Read(TechFiles.Folder);
            Logger.LogInfo($"Cannon pressures: {string.Join(", ", Pressure.Eras.Select(e => $"{e.Date:yyyy}: {e.Pressure}"))}");
            new Harmony("madi.madiutil").PatchAll();
            Keybinds.Register(this, "madiUtil", "Save vehicle", "Ctrl+S", SaveVehicle);
            Keybinds.Register(this, "madiUtil", "Repeat window", "Ctrl+Shift+R", Repeat.Toggle);
            SettingsTab.AddSection("madiUtil", "madiUtil", ui => ui.Bool(unlockEras));
            SettingsTab.AddSection("madiUtil", "Designer", YearRows);
        }

        // The game's own setting, which its Settings screen doesn't show. Edits the
        // open Settings screen's working profile, which Apply and Accept save.
        private static readonly BoolProperty unlockEras = new(
            "Unlock scenario eras",
            (Func<bool>)(() => EditedSettings()?.UnlockScenarioEras ?? false),
            (Action<bool>)(value =>
            {
                Sprocket.GeneralSettings? general = EditedSettings();
                if (general != null)
                    general.UnlockScenarioEras = value;
            }),
            "Lets scenarios use vehicles from any era.");

        /// <summary>The general settings the open Settings screen is editing.</summary>
        private static Sprocket.GeneralSettings? EditedSettings() => Object.FindObjectOfType<SettingsMenu>()?.editProfile?.General;

        /// <summary>
        /// Saves the vehicle open in the designer, the same as its save button.
        /// Does nothing outside the designer or while saving isn't possible.
        /// </summary>
        private static void SaveVehicle()
        {
            VehicleDesignerCore? designer = Object.FindObjectOfType<VehicleDesignerCore>();
            if (designer != null && designer.DesignIOPossible)
                designer.RequestSave();
        }
    }

    /// <summary>
    /// Adds a "Base efficiency" slider to the crew seat editor panel.
    /// </summary>
    [HarmonyPatch(typeof(CrewSeatEditor), "OnGUI")]
    internal static class CrewSeatEditorOnGuiPatch
    {
        // Seat blueprint, Base efficiency; one entry for each seat
        private static readonly ObjectCache<FloatProperty> properties = new();

        /// <summary>
        /// Runs after the game draws the crew seat panel and appends the slider,
        /// reusing one <see cref="FloatProperty"/> per seat blueprint.
        /// </summary>
        /// <param name="__instance">The crew seat editor being drawn.</param>
        /// <param name="__0">The layout the game is drawing the panel into.</param>
        private static void Postfix(CrewSeatEditor __instance, IGUILayout __0)
        {
            CrewSeatBlueprint? blueprint = __instance.crewBlueprint;
            BlueprintSlot<CrewSeatBlueprint>? slot = __instance.Component?.blueprintSlot;
            IGUIElementDrawer? drawer = __0?.TryCast<IGUIElementDrawer>();
            if (blueprint == null || slot == null || drawer == null)
                return;
            FloatProperty efficiency = properties.Get(blueprint, () => new FloatProperty(
                "Base efficiency",
                (Func<float>)(() => blueprint.BaseEfficiency),
                (Action<float>)(value =>
                {
                    blueprint.BaseEfficiency = value;
                    // How the game knows the design changed, as for the laying drive
                    slot.MarkModified();
                }),
                "Crew member base efficiency multiplier.")
            {
                Min = 0f,
                Max = 1000f,
                SoftMin = 0f,
                SoftMax = 100f,
                UseSoftLimits = true,
                Step = 0.25f
            });
            drawer.Float(efficiency);
        }
    }

    /// <summary>
    /// Adds elevation and azimuth torque multiplier sliders to the laying drive
    /// editor panel.
    /// </summary>
    [HarmonyPatch(typeof(LayingDriveEditor), "OnGUI")]
    internal static class LayingDriveEditorOnGuiPatch
    {
        // Axis, Torque multiplier; one entry for each axis
        private static readonly ObjectCache<FloatProperty> properties = new();

        /// <summary>
        /// Runs after the game draws the laying drive panel and appends one
        /// slider per axis.
        /// </summary>
        /// <param name="__instance">The laying drive editor being drawn.</param>
        /// <param name="__0">The layout the game is drawing the panel into.</param>
        private static void Postfix(LayingDriveEditor __instance, IGUILayout __0)
        {
            BlueprintSlot<LayingDriveBlueprint>? slot = __instance.Component?.BlueprintSlot;
            LayingDriveBlueprint? blueprint = slot?.Blueprint;
            IGUIElementDrawer? drawer = __0?.TryCast<IGUIElementDrawer>();
            if (slot == null || blueprint == null || drawer == null)
                return;

            FloatProperty elevation = GetProperty(slot, blueprint.Elevation, "Elevation torque multiplier");
            FloatProperty azimuth = GetProperty(slot, blueprint.Azimuth, "Azimuth torque multiplier");
            drawer.Float(elevation);
            drawer.Float(azimuth);
        }

        /// <summary>
        /// Returns the cached slider property for <paramref name="axis"/>,
        /// creating it on first use. Changing the value marks the blueprint
        /// slot modified so the game knows the design changed.
        /// </summary>
        /// <param name="slot">The blueprint slot that owns the axis.</param>
        /// <param name="axis">The elevation or azimuth axis to edit.</param>
        /// <param name="name">The slider label.</param>
        private static FloatProperty GetProperty(BlueprintSlot<LayingDriveBlueprint> slot, LayingDriveBlueprint.Axis axis, string name) =>
            properties.Get(axis, () => new FloatProperty(
                name,
                (Func<float>)(() => axis.TorqueMultiplier),
                (Action<float>)(value =>
                {
                    axis.TorqueMultiplier = value;
                    slot.MarkModified();
                }),
                "Laying drive axis torque multiplier.")
            {
                Min = 0f,
                Max = 1000f,
                SoftMin = 0f,
                SoftMax = 100f,
                UseSoftLimits = true,
                Step = 0.25f
            });
    }

    /// <summary>
    /// Widens the armour overlay's penetration preview sliders, so very heavy
    /// rounds (thousands of mm) can be previewed.
    /// Patches Draw, not the constructor: Il2CppInterop can't hook this constructor.
    /// </summary>
    [HarmonyPatch(typeof(ArmourOverlayConfig), nameof(ArmourOverlayConfig.Draw))]
    internal static class ArmourOverlayConfigPatch
    {
        private const float MaxPenetration = 5000f, MaxCalibre = 1000f;

        private static bool logged;

        private static void Prefix(ArmourOverlayConfig __instance)
        {
            FloatProperty penetration = __instance.Penetration, calibre = __instance.Calibre;
            if (!logged)
            {
                logged = true;
                Plugin.Logger.LogInfo($"Stock overlay sliders: penetration {penetration.Min}-{penetration.Max} (soft {penetration.SoftMax}), calibre {calibre.Min}-{calibre.Max} (soft {calibre.SoftMax})");
            }
            Widen(penetration, MaxPenetration);
            Widen(calibre, MaxCalibre);
        }

        private static void Widen(FloatProperty property, float max)
        {
            // Max only: stock SoftMax is infinite with soft limits off, and setting it turns the slider into a text box.
            property.Max = Math.Max(property.Max, max);
        }
    }
}
