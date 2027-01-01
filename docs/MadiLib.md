# MadiLib API

MadiLib is the shared library for the plugins in this repo. This page covers each public API with an example. The same docs ship as `MadiLib.xml` beside `MadiLib.dll`, so your editor shows them on hover.

## Setup

Reference `MadiLib.dll` (in this repo, `<ProjectReference Include="../MadiLib/MadiLib.csproj" Private="false" />`) and declare the dependency so MadiLib loads first:

```csharp
[BepInPlugin("you.yourplugin", "yourPlugin", "1.0.0")]
[BepInDependency("madi.madilib", ">=26.10.12")] // the MadiLib version you built against
public sealed class Plugin : BasePlugin { ... }
```

Plugins in this repo use `">=" + ModInfo.Version`.

## Keybinds

Rebindable keys, stored as text in the `[Keybinds]` section of your plugin's config and shown on the **MadiLib** Settings tab.

```csharp
Keybinds.Register(this, "madiUtil", "Save vehicle", "Ctrl+S", SaveVehicle);
```

| Parameter | |
| --- | --- |
| `plugin` | Your plugin; its config file stores the key. |
| `subtab` | The Settings subtab whose Keybinds section shows it, as passed to `SettingsTab.AddSection`. Left out (`Register(plugin, name, defaultKey, onPressed)`), it's your plugin's name. |
| `name` | Label on the Settings tab and config key. Keep it stable, or players lose their binding. |
| `defaultKey` | A key such as `S` or `F9`, optionally with `Ctrl+`, `Shift+` or `Alt+` in front. |
| `onPressed` | Called on the frame the key is pressed. Not called while the player is rebinding a key or typing in a text field. |

For a key that acts while held, `RegisterHeld` takes the same parameters without `onPressed` and returns a check to call each frame. It's false while the player is rebinding a key or typing:

```csharp
Func<bool> raise = Keybinds.RegisterHeld(this, "Hydropneumatic", "Raise", "PageUp");
// in a per-frame update: if (raise()) height += rate * Time.deltaTime;
```

## SettingsTab

Sections on the **MadiLib** Settings tab, grouped in subtabs. The tab only appears once something uses it. Apply does nothing, so values must save as soon as they change; a BepInEx `ConfigEntry` does by default.

```csharp
var distance = Config.Bind("Staging", "Ready rack distance", 1.5f, new ConfigDescription(
    "Racks this many metres or closer to the breech are ready racks.",
    new AcceptableValueRange<float>(0f, 100f), new SoftMax(10f), new Step(0.1f)));
var indicator = Config.Bind("Display", "Show indicator", true, "Show ready/stowed counts.");
SettingsTab.AddSection("Staged ammo", "Staging", distance, indicator);
```

The first argument is the subtab. A subtab is created the first time it's named, and subtabs show in that order as tabs at the top. An add-on plugin passes its parent's subtab to join it (highExplosive and subcaliber pass `"Rounds"`). Each subtab's keybinds come last, under a Keybinds header.

Sections with a header collapse: they start collapsed, and opening one closes the others in its subtab, so a subtab fits on screen (the Settings screen doesn't scroll). The subtab shown and the open section stay as left for the session.

- `AddSection(subtab, header, entries...)` draws a collapsible header, then a slider per `float` entry and a toggle per `bool` entry, labelled with the config key and described by the config description. An `AcceptableValueRange<float>` sets the hard range, a `SoftMax` tag ends the slider early (typed values may still go up to the hard max, like the game's sliders) and a `Step` tag sets its step. Other entry types are skipped.
- `AddSection(subtab, header, ui => ...)` draws anything else with the game's `IGUIElementDrawer`, under a collapsible header, or without one when `header` is null. It's called every time the tab is drawn (while expanded), so cache any properties you draw (see `ObjectCache`), or their callbacks get collected.
- The older overloads without a subtab still work: `AddSection(header, ...)` puts the section in a subtab named `header`, and `AddSection(ui => ...)` in the "MadiLib" subtab.

## Hud

Text boxes in the bottom-left corner of the screen, sized to their text and stacked upward in the order added.

```csharp
Hud.AddPanel(() => ShowIndicator.Value ? $"Ready {ready} / Stowed {stowed}" : null);
```

The function is called every GUI frame. Return null or empty to hide the panel. If it throws, the panel is removed and the error logged.

`Hud.AddPanel((left, bottom) => ...)` adds a panel that draws itself with IMGUI (`GUI.Box`, `GUI.Label`, ...), upward from its bottom-left corner in screen pixels. It returns its height, or 0 to hide it. Panels only draw on the Repaint pass.

## Frames

`Frames.Add(action)` calls `action` once every frame, in or out of battle, for work with no game method to patch. A handler that throws is removed and the error logged. Keep it cheap, and wrap it in `Profile.Measure`. `Frames.Later(frames, action)` calls `action` once, that many frames from now, for work that has to wait for the game to catch up (copying a part whose mesh was just changed: the game applies a changed mesh a frame or more later).

```csharp
Frames.Add(() =>
{
    using var _ = Profile.Measure("rounds: keep spent ERA hidden");
    KeepHidden();
});
```

## HudDraw

Drawing helpers for drawn panels, so every plugin's panel looks the same. `GUI.DrawTexture` is stripped from the game, so these draw through label styles.

- `Fill(rect, color)`, `Outline(rect, color)` (a `HudDraw.Frame`-wide frame), `Bar(rect, fraction, color)`, `CentredBar(rect, value, limit, color)`.
- `Label(rect, text, fontSize, color, anchor)`: bold text.
- `Icon(assembly, "name.png")` loads an embedded PNG once (null if missing); `Icon(key, bytes)` from bytes. `Image(rect, icon, color)` draws it scaled to fit, tinted. Draw icons light grey with a dark outline so the tint shows (see `tools/hudicons.py`).
- Colours: `Ok` (green: running, on), `Next` (yellow: next up, paused, over a limit), `Blocked` (red), `Off` (grey: switched off by the player), `Idle`.

```csharp
Hud.AddPanel((left, bottom) =>
{
    if (HudDraw.Icon(typeof(Plugin).Assembly, "thing.png") is { } icon)
        HudDraw.Image(new Rect(left, bottom - 40f, 40f, 40f), icon, on ? HudDraw.Ok : HudDraw.Off);
    return 40f;
});
```

## PlayerVehicle

- `PlayerVehicle.Root` is the root `Transform` of the vehicle the player controls, or null outside vehicle control. It's looked up at most once a second, so it can lag a vehicle switch by that long.
- `PlayerVehicle.Contains(part)` returns whether a component belongs to that vehicle.

```csharp
if (PlayerVehicle.Contains(__instance))
    showOnHud = true;
```

## EditorGui

Controls for the game's editor panels: a designer editor's `OnGUI(IGUILayout)` and an overlay config's `Draw(IGUILayout)`. The game builds these panels once per selection, not every frame, which is why `Section` needs a redraw and `Readout` needs `Refresh`. Get the drawer with `layout.TryCast<IGUIElementDrawer>()`.

### Section

A collapsible header like the game's own panel sections. Draw the section's contents only when it returns true. Sections start collapsed and stay as the player left them for the session.

```csharp
if (!EditorGui.Section(drawer, "subcaliber.cannon", "Penetrator", __instance.RequestRedraw))
    return;
drawer.Float(diameter);
```

| Parameter | |
| --- | --- |
| `id` | Remembers the section's state across redraws. Make it unique, such as `"yourplugin.panel"`. |
| `header` | The header text. |
| `redraw` | Asks the panel to build again when the header is clicked. In a designer editor pass its `RequestRedraw`; in an overlay config, `() => config.GUIRedrawRequired = true`. Without it, the section only opens after the player reselects. |

### Dropdown

A dropdown of strings. It handles the Il2Cpp list and Unity callback the game's own `Dropdown` wants.

```csharp
List<string> names = Materials.Keys.ToList();
EditorGui.Dropdown(drawer, "Material", names, names.IndexOf(current), i => current = names[i], "Penetrator material.");
```

`selected` is the index shown as chosen, or -1 for none. `onSelect` gets the index the player picks. The label should be short, or it wraps onto the next row.

### Readout and Refresh

A read-only row whose text updates without rebuilding the panel. Make the rows once (cache them), draw them with `drawer.Readonly`, and call `Refresh` whenever their values may have changed, usually from the setters of the controls that change them.

```csharp
StringProperty[] readouts =
{
    EditorGui.Readout("Muzzle velocity", () => $"{Velocity():0} m/s"),
    EditorGui.Readout("Penetration", () => $"{Penetration():0} mm"),
};
var diameter = new FloatProperty("Diameter", (Func<float>)(() => d), (Action<float>)(value =>
{
    d = value;
    EditorGui.Refresh(readouts);
}));
```

## Window

A floating window in the game's own panel style, for a tool too big for an editor panel section. It has a title bar to drag it by and draws its contents with the same `IGUIElementDrawer` calls as an editor panel.

```csharp
var window = new Window("Composite designer", 440f, 720f, drawer =>
{
    drawer.Header("Layers");
    foreach (Row row in rows)
        drawer.Float(row.Depth);
    drawer.Button("Add layer", onAdd, ref addTip);
});
window.Open();
```

- `Open()` shows it in the middle of the screen, or draws it again if already open. The × on its title bar hides it, and `Open()` brings it back where it was. `Close()` removes it; `IsOpen` says whether it's on screen. A scene change destroys it.
- `Redraw()` draws the contents again on the next frame. Call it after a change that adds or removes controls, even from a control's own callback. For a value that only changes text, use `Readout` and `Refresh` instead, so a slider drag isn't cut off.
- The draw function runs on every redraw, so cache the properties and callbacks it draws, as for editor panels. If it throws, the window keeps what was drawn before the error and the error is logged once.

## Picture

A picture drawn from pixels, shown beside a `Window`, such as a diagram of what a tool will build. `Set` replaces its pixels (`Color32[width * height]`, rows from the top) and updates it on screen without redrawing the window; `ShowBeside(window)` puts it outside the window's right edge, level with its top, at its pixel size. It moves and hides with the window. Call it from the window's draw function.

```csharp
var picture = new Picture(400, 180);
picture.Set(pixels);
picture.ShowBeside(window);
```

It's its own UI image, not one of the game's pooled panel widgets: changing a pooled widget's size or icon leaks into whatever control the game hands it to next.

## Materials

The armour materials in the game's Technology folder: any tech file whose `properties` has an `rhaFactor`. `Materials.All` reads them on first use. Each `Material` has its tech `Id` (what a structure blueprint's `armourTechID` stores), a readable `Name`, `Date`, `Rha`, `Hardness` and `Spall` (NaN when the file has none), `Density`, `Cost` and `RhaPerKg`. Which ones a vehicle can use depends on its era:

```csharp
bool invented = editor.GetTech(material.Id)?.GetFloat("rhaFactor", -1f) >= 0f;
```

`Materials.Load(folder)` reads another folder.

## ObjectCache\<T\>

One value per game object, such as the properties a panel draws for each blueprint. Panels rebuild often, so cache what you draw: a cached property keeps its callbacks alive and its state between redraws.

```csharp
private static readonly ObjectCache<FloatProperty> properties = new();

drawer.Float(properties.Get(blueprint, () => new FloatProperty(
    "Base efficiency",
    (Func<float>)(() => blueprint.BaseEfficiency),
    (Action<float>)(value => blueprint.BaseEfficiency = value))));
```

`Get(owner, create)` returns the value for `owner`, calling `create` on first use. Entries are keyed by native pointer, so two wrappers of the same game object share an entry. Entries are never removed.

## Descriptions

Settings kept as JSON in a blueprint's description, which the game saves and loads untouched but has no UI for. Plugins share one description, each under its own keys; a description holding other text (a player's notes) is left alone.

```csharp
float mils = Descriptions.Parsed(gun)?["elevation"] is JsonValue v && v.TryGetValue(out float f) ? f : 0f;
if (Descriptions.Set(gun, "elevation", 2.5f))
    slot.MarkModified();
```

- `Parsed(blueprint)` is the description as a `JsonObject`, parsed again only when the text changes, so hooks can read it every frame; null when it isn't JSON. It's shared between plugins, so never change it.
- `Set(blueprint, key, value)` sets one key (removes it for null), keeping the others; false when the description isn't JSON. `Read(blueprint)` gives a fresh copy to edit by hand.
- `Parse(text)` and `With(text, key, value)` do the same on plain text, for tests.

## NameTags

Settings kept as `[tags]` in a part's blueprint name, such as `[stab 30]`: names save with the vehicle but don't show in game. Each plugin keeps its own regex, one group per number, matching the space before the tag.

```csharp
static readonly Regex tag = new(@"\s*\[stab(?:\s+([0-9]*\.?[0-9]+))?\]", RegexOptions.IgnoreCase);
float? limit = NameTags.Numbers(tag, blueprint.Name, new[] { 0f })?[0];
blueprint.Name = NameTags.With(blueprint.Name ?? "", tag, $"[stab {NameTags.Format(30f)}]");
```

- `Numbers(tag, name, defaults, anyTag?)` gives each group's number, or its default when the group didn't match; null when untagged. With `anyTag`, a malformed tag counts as none.
- `With(name, tag, newTag)` removes every match and appends `newTag` (none for null). `Format(value)` writes a number as tags do.

## TechFiles

The game's Technology folder (`TechFiles.Folder`), parsed once and shared: `Read(folder)` gives each file's path and root `JsonObject`, read as the game reads them (trailing commas and comments allowed), unreadable files left out. Never change them. `Text(node)` reads a string value, or null.

## Introduced

Limits designer choices to the vehicle's tech year, such as round types (`Rounds.Loadout.Introduce`), and later ATGMs, rangefinders or active protection. It is a designer rule only: a vehicle that already has something too new keeps it, and battles never check, so loading an old file loses nothing. MadiLib's **Historical availability** setting (Designer section, on by default) turns every limit off.

```csharp
// In Load: a setting players can change, shown in your Settings section
var introduced = Introduced.Bind(Config, "HEAT", "HEAT rounds", 1942f);
SettingsTab.AddSection("Rounds", "HEAT", introduced /*, ... */);

// In your editor panel: hide the choice, or flag one already picked
if (Introduced.Allowed(introduced.Value))
    options.Add("HEAT");
else if (picked == "HEAT")
    drawer.Readonly(EditorGui.Readout("Too new", () => Introduced.Note(introduced.Value)));
```

- `Year` is the vehicle's tech year in the designer, or null before the designer has run.
- `Allowed(year)` is true when the year has come, when Historical availability is off, or with no designer year.
- `Note(year)` is the text to show on something picked too early: `Not available until 1960`.
- `Bind(config, section, what, year, key = "Introduced")` binds a float year setting (1900 to 2100, step 1) whose description says what it is for. Pass `key` for several years in one section.

## Trajectory

A pure flight simulator (no game types). `Trajectory.Fly(position, velocity, range, maxTime, dt, gravity, decel, thrust, steer)` flies downrange along +Z (up is +Y) until the projectile crosses `range` m, turns back, or `maxTime` s pass, and returns its `State` (position, velocity, time, `Crossed`). `decel` is drag deceleration (m/s²) at a speed, `thrust` acceleration along the path at an age, `steer` changes the velocity after each step.

```csharp
// Height 1000 m out of an 800 m/s shell fired level, with drag
var end = Trajectory.Fly(Vector3.Zero, new Vector3(0f, 0f, 800f), 1000f, 60f, gravity: 9.81f, decel: v => 1e-4f * v * v);
float drop = end.Crossed ? end.Position.Y : float.NaN;
```

## Surface

A triangle mesh to walk across, for placing things that follow a curved hull (no game types). Build it from a mesh's points and triangles, or `Surface.FromPolygons(points, polygons)` for a plate mesh's faces, in the mesh's own space. `Anchor(point, forward)` is the nearest place on the surface as a `SurfaceFrame` (point, normal turned toward `point`, `forward` laid flat on the surface). `Walk(frame, distance, step)` walks `distance` along the surface in steps of `step`, bending round curves and over folds, and returns where it ends, or null where the surface ends. `SurfaceFrame.Turn(from, to)` is the rotation between two frames, to turn a part placed at one so it sits the same way at the other. `Surface.Along(direction, normal)` lays a direction flat on a surface. Normals follow the mesh's winding, so the mesh's faces must all be wound the same way.

```csharp
var surface = Surface.FromPolygons(points, faces);
SurfaceFrame start = surface.Anchor(tileCentre, Vector3.UnitX) ?? throw new InvalidOperationException("no surface");
// 120 mm round the turret, in 5 mm steps
SurfaceFrame? next = surface.Walk(start, 0.12f, 0.005f);
if (next != null)
{
    Quaternion turn = SurfaceFrame.Turn(start, next.Value);
    Vector3 copyCentre = next.Value.Point + Vector3.Transform(tileCentre - start.Point, turn);
}
```

## Repeater

Repeats parts in the designer as a row or grid with the game's own Duplicate, as madiUtil's Repeat window does; composite's tile builder uses `Place`. The settings are static fields that last the session: `Count1`, `Count2` (floats, as sliders edit them), `Spacing1`, `Spacing2` (mm), `Axis1`, `Axis2` (the first part's right 0, up 1, forward 2), `Instance` and `Follow`. `Repeater.Selected(editor)` is the designer's selected parts. `Repeater.Run(editor, parts)` copies `parts` into the grid those settings describe, along the first part's own axes, following the parts' parent plate surface if `Follow` is on; it raises the undo history's limit so the whole grid undoes in one step, and returns what happened for the player. It throws `InvalidOperationException` when an axis can't be laid on the surface. `Repeater.Place(editor, parts, placements, group, instance)` copies `parts` in undo group `group` (-1 for a new one) to any list of placements, each a rigid move `(Turn, Shift)` in the parent's space (see `SurfaceFrame.Turn`), and returns how many parts it made. `RepeatGrid.Offsets` and `RepeatGrid.OnSurface` are the pure grid maths.

```csharp
VehicleEditor editor = designer.Editor;
string result = Repeater.Run(editor, Repeater.Selected(editor));
```

## Native

Reading game structs at their native offsets, for structs Il2CppInterop wraps as classes (its arrays of them read garbage) and fields it can't reach. Offsets are looked up by name at runtime.

```csharp
int size = Native.ValueSize<ProjectileInstance>();
int velocity = Native.StructOffset<ProjectileInstance>("velocity");
byte* projectile = (byte*)Native.Element(pool.Pointer, index, size);
```

- `FieldOffset<T>(name)` is a field's offset in an object of class `T`; `StructOffset<T>(name)` in struct `T` unboxed (in an array, inside another object or behind a pointer).
- `ValueSize<T>()` is struct `T`'s size as an array element. `Length(array)` and `Element(array, index, size)` read IL2CPP arrays.
