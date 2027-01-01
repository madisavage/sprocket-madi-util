extern alias UnityCoreModule;

using System;
using System.Collections.Generic;
using System.Globalization;
using Il2CppInterop.Runtime;
using MadiLib;
using Properties;
using Sprocket.UI;
using Sprocket.VehicleDesigner;
using Sprocket.Vehicles;
using UnityAction = UnityCoreModule::UnityEngine.Events.UnityAction;

namespace MadiUtil
{
    /// <summary>
    /// The Repeat window, opened by a keybind in the designer: edits
    /// <see cref="Repeater"/>'s settings and runs it on the selected parts.
    /// </summary>
    internal static class Repeat
    {
        private static Window? window;
        private static readonly string[] axisNames = { "Part's right (X)", "Part's up (Y)", "Part's forward (Z)" };
        private static readonly string[] modeNames = { "Instance", "Copy" };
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
            count1Property ??= Count("Count", () => Repeater.Count1, value => Repeater.Count1 = value, "Parts along the first axis, the originals included.");
            spacing1Property ??= Spacing("Spacing (mm)", () => Repeater.Spacing1, value => Repeater.Spacing1 = value, "Centre to centre along the first axis.");
            count2Property ??= Count("Count", () => Repeater.Count2, value => Repeater.Count2 = value, "Rows along the second axis, the originals' row included. 1 makes a single row.");
            spacing2Property ??= Spacing("Spacing (mm)", () => Repeater.Spacing2, value => Repeater.Spacing2 = value, "Centre to centre along the second axis.");
            selectedReadout ??= EditorGui.Readout("Selected", Selected, "Parts selected in the designer; they're repeated together.");

            drawer.Readonly(selectedReadout);
            drawer.Header("First axis");
            EditorGui.Dropdown(drawer, "Along", axisNames, Repeater.Axis1, i => Repeater.Axis1 = i, "Direction of the row, in the first selected part's own axes.");
            drawer.Float(count1Property);
            drawer.Float(spacing1Property);
            drawer.Header("Second axis");
            EditorGui.Dropdown(drawer, "Along", axisNames, Repeater.Axis2, i => Repeater.Axis2 = i, "Direction the rows stack in, in the first selected part's own axes.");
            drawer.Float(count2Property);
            drawer.Float(spacing2Property);
            drawer.Header("Copies");
            EditorGui.Dropdown(drawer, "Kind", modeNames, Repeater.Instance ? 0 : 1, i => Repeater.Instance = i == 0,
                "Instance: copies linked to the original, as the game's instanced parts are. Copy: independent parts.");
            drawer.ToggleField("Follow surface", Repeater.Follow, (Action<bool>)(value => Repeater.Follow = value),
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
            return Repeater.Selected(editor).Count.ToString(CultureInfo.InvariantCulture);
        }

        private static void Run()
        {
            try
            {
                VehicleEditor? editor = Editor();
                if (editor == null)
                    status = "Open the designer first.";
                else
                    status = Repeater.Run(editor, Repeater.Selected(editor));
            }
            catch (Exception e)
            {
                // The game's own state stays as it was before the failing copy
                Plugin.Logger.LogError($"Repeat failed: {e}");
                status = "Couldn't repeat: " + e.Message;
            }
            window?.Redraw();
        }

    }
}
