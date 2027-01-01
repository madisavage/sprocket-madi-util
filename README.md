# sprocket-madi

BepInEx 6 (IL2CPP) plugins for Sprocket, plus the library they share.
Design focus on lightweight additions to the game, perserving the sandbox and giving more options. Everything saves nicely in the blueprint, in the descriptions of parts, someone can load your tank without the mods, and nothing* should break.

*Barring like custom parts in future.

| Folder | Plugin | What it does |
| --- | --- | --- |
| `MadiLib/` | `MadiLib.dll` | Shared library: keybinds, the **MadiLib** Settings tab, HUD panels, editor panel controls, config helpers. Required by the others. |
| `madiUtil/` | `madiUtil.dll` | Designer sliders, a save keybind and a scenario era unlock toggle. |
| `stagedAmmo/` | `stagedAmmo.dll` | Ready racks, stowage, re-racking and autoloaders. |
| `rounds/` | `rounds.dll` | Named rounds per cannon, one or a split per ammo rack, picked in game with a keybind. Other plugins add round types. |
| `subcaliber/` | `subcaliber.dll` | Discarding sabot rounds: a projectile narrower than the gun, with long-rod penetration. Needs `rounds.dll`. |
| `highExplosive/` | `highExplosive.dll` | HE and HESH rounds that penetrate by mass alone and spall catastrophically, HEAT rounds whose jet penetrates the same at any range, and APHE rounds that burst into spall behind the armour. Needs `rounds.dll`. |
| `rocketPropelled/` | `rocketPropelled.dll` | Rocket motors for any round: it leaves the gun slow and speeds up in flight, hitting as its own round type. Needs `rounds.dll`. |
| `guidedMunitions/` | `guidedMunitions.dll` | SACLOS and beam-riding guidance for rocket rounds: they steer onto their gunner's sight line, yours or the AI's. Needs `rocketPropelled.dll`. |
| `fireControl/` | `fireControl.dll` | Rangefinders and superelevation: range the target and the gun rises for the loaded round. |
| `composite/` | `composite.dll` | Pseudo-composite armour: stack thin plates behind selected faces, in add-ons that can each have their own material. |
| `stabilizer/` | `stabilizer.dll` | Naive gun stabilization for traverse motors and laying drives. |
| `hydropneumatic/` | `hydropneumatic.dll` | Adjustable suspension: change your vehicle's ride height, pitch and roll while driving. |
| `shellCam/` | `shellCam.dll` | Replay your last hits in a panel: the shell's path and every spall fragment. Needs `rounds.dll`. |
| `armourMaterial/` | `armourMaterial.dll` | Pick any armour material for a plate structure. |

## Install

Download the DLLs from the latest release and put them in `BepInEx/plugins`. Always include `MadiLib.dll`; add whichever plugins you want.

## MadiLib

Adds a **MadiLib** tab to the game's Settings screen, shown once any plugin uses it. Changes there save at once.

**Scroll speed** (slider 1–30, type up to 300; default 7) sets how far a mouse wheel step scrolls an open dropdown list, for every dropdown in the game. 7 matches the edit panel; the game's dropdowns use 0.05, a fraction of a pixel per step. It's on the MadiLib tab, and in `BepInEx/config/madi.madilib.cfg` under `[Dropdowns]`.

**Profile** (default off; `[Debug]` in the same file) logs, every 5 seconds, the frame rate and how long each plugin's per-frame hooks took (milliseconds per second and per frame, calls per second), slowest first, to `BepInEx/LogOutput.log`. Turn it on and send the log with a performance report.

For plugin authors: `MadiLib.dll` has keybinds, Settings tab sections, HUD panels, the player's vehicle, editor panel controls (collapsible sections, dropdowns, live readouts), floating windows, pictures, the armour materials list, a per-object cache and `Profile.Measure` to time your own hooks in the Profile log. See the [API reference](docs/MadiLib.md); the same docs ship as `MadiLib.xml` for your editor.

## madiUtil

Utilities because file editing tanks on Linux is really annoying, you will not catch me navigating to `/home/madi/.steam/steam/steamapps/compatdata/1674170/pfx/drive_c/users/steamuser/Documents/My Games/Sprocket/Factions/Default/Blueprints/Vehicles`.

### Efficiency
Selecting a crew seat in the vehicle designer shows a **Base efficiency** slider (0–100, type up to 1000; step 0.25) in the edit pane. The slider reads and writes `CrewSeatBlueprint.BaseEfficiency`.

### Laying drive torque
Selecting a laying drive shows **Elevation torque multiplier** and **Azimuth torque multiplier** sliders (0–100, type up to 1000; step 0.25). They read and write `LayingDriveBlueprint.Elevation.TorqueMultiplier` and `LayingDriveBlueprint.Azimuth.TorqueMultiplier`.

### Operating pressure
Selecting a cannon shows an **Operating pressure** slider, from 10% of the era's chamber pressure up to the era's (step 500). Lower pressure fires every round slower, for a low-pressure gun-launcher such as the Sheridan's. It sets the cannon's own saved pressure (`"PSI"` in the vehicle file), which the game's interior ballistics already use. The game resets that to the era's whenever it reapplies the cannon's design, so the pick is also kept in the cannon's description (`"pressure"`) and put back each time; without madiUtil the cannon reverts to its era's pressure. Era pressures come from the cannon tech files in the game's Technology folder, read at launch; the era is the designer's year.

### Breech and recoil
Selecting a cannon shows five more settings:

- **Breech width**, **Breech height** and **Breech length** (0.01–1, default 1): the breech's size as a share of the game's. Its mass shrinks with it, and comes off the gun. A breech a few mm thick, or a short one (the barrel starts at its front, so it's pulled back into the mantlet), can stop the gun elevating.
- **Recoil** (0–1, default 1): the share of the gun's recoil that pushes the vehicle. 0 is a recoilless gun.
- **Backblast**: a flash behind the gun as it fires, as from a recoilless gun's vented gas.

Real recoilless guns wasted most of their gas, so pair no recoil with a lower **Operating pressure**. Kept in the cannon's description (`"breech"`); without madiUtil the cannon is the game's.

### Vehicle year
The designer's era dropdown (renamed **Year**) lists every year of each era ("1943 (Midwar)") in place of the eras, up to the year of the latest tech in the game's Technology folder (read at launch, so added tech counts). A year row sets the vehicle's tech date to 1 January of that year (the era's start in its first year), so only tech invented by then is available. A vehicle from without madiUtil (dated its era's last day) shows its year, and keeps its date until a year is picked. The game saves the date in the vehicle file, so the year stays with shared vehicles, also for players without madiUtil. To get the game's era dropdown back, turn off **Year dropdown** (madiUtil's Settings tab, Designer section, default on); it takes effect the next time the designer opens. This is separate from MadiLib's **Historical availability**, which only hides round types and guidance newer than the vehicle's year.

### Save keybind
**Save vehicle** (default Ctrl+S) saves the vehicle open in the designer, the same as its save button. Rebind it on the MadiLib tab.

### Repeat
**Repeat window** (default Ctrl+Shift+R, rebind it on the MadiLib tab) opens a window in the designer that copies the selected parts into a row or grid, such as a rack of rocket tubes or a wall of armour tiles. Pick the direction of each of the two axes from the first selected part's own right, up or forward, a **Count** (1–50, the originals included; 1 on the second axis makes a single row) and a **Spacing** centre to centre (mm). **Kind** is **Instance** (default), copies linked as the game's instanced parts are, or **Copy**, independent parts. **Repeat** adds them all as one undo step; to fit a big grid, it raises the designer's undo history limit for the rest of the session. The copies are ordinary parts, so the vehicle loads the same without madiUtil. **Follow surface** (off by default) bends the grid round the plates the parts sit on, such as a rounded turret: spacing is measured along the surface, each copy is turned to sit on it the way the original does, at the original's height above it, and rows go up the second axis first, then along the first. Rows wrap over sharp edges too. Copies past the end of the plates are left out, and the window says how many. Parts that don't sit on a hull, turret or add-on can't follow a surface.

### Unlock scenario eras
**Unlock scenario eras** on the MadiLib tab toggles the `UnlockScenarioEras` setting, which was removed from the cheats menu. On, scenarios accept vehicles from any era. 

### Missing parts
A vehicle with parts from a mod you've since removed loads without them, where the game would refuse the whole vehicle. The parts the game doesn't have are left out, and so is anything mounted on them; a part mirrored by a missing one loses its mirror link. The BepInEx log lists what was left out. The file on disk isn't changed when the vehicle loads: the first time, a copy is kept next to it as `name.blueprint.bak`, so reinstalling the mod and restoring that copy brings the parts back. Saving the vehicle writes it without them. A vehicle whose root part (usually the hull) is missing still fails as the game's would. Without madiUtil the game won't load such a vehicle.

### Era and material editor
`tools/techedit.py` is a Qt app for the game's `StreamingAssets/Eras` and `StreamingAssets/Technology` folders. Run it with `uv run tools/techedit.py` (uv installs PySide6); pass the game folder if the repo isn't inside it.

- A timeline of eras (greyed when not playable) with every technology as a marker on its date, one row group per type (materials first); year gridlines and dashed era starts run through every row, and hovering a marker shows its date. Click a row name to collapse it to one strip of markers (remembered between runs). Ctrl+wheel zooms; click an entry to jump to it.
- **Eras**: create, copy, delete and edit file name, name, start date, playable and the medium/heavy vehicle masses.
  Below the form, every technology in the selected era (dated from its start up to the next era's) with its properties: edit file, type and date in place (a new date can move it to another era), edit, rename, add and remove properties, and copy or delete technologies.
- **Materials**: a sortable table of every tech with an `rhaFactor`. Edit cells in place; a blank optional cell removes the key. New copies the selected material.
- **Save all** (Ctrl+S) writes changed files to the game folder and to the repo's `eraExpansion/` package, mirroring renames and deletes there (`--no-mirror` saves to the game folder only). It always reads the game folder. Deleting renames the game file to `.json.bak` and removes the package copy.

`uv run tools/techedit.py --check` round-trips every file through the writer.

### Era expansion
`eraExpansion/` holds the era and technology files of the era expansion, laid out as they go under the game folder (`Sprocket_Data/StreamingAssets/Eras`, `.../Technology`). It adds a Postwar era (1945.09.03), moves the Cold War eras to 1958, 1966 and 1979, turns EarlyModern into PostColdwar (1991.12.26) and moves Modern to 2016; gun pressure, engine, drivetrain and traverse tiers and the post-war armour materials are dated to the years real tanks got them, three NERA interlayers are added (see [NERA](#nera)), and three ERA explosives (see [ERA](#era)). It replaces some of the game's own files (e.g. `MidwarCannon.json`, `LatewarCannon.json`), so install it through the mod manager (package `madisavage.era-expansion`) or copy the folder over the game folder after a backup. The release zips it as `EraExpansion.zip`.

### Penetration plot
`tools/penetration.py` plots real rounds' penetration against the game's de Marre, Lanz-Odermatt and subcaliber's Lanz-Odermatt with its length factor, and sweeps a rod's length in a 105 mm gun against the full-bore round. Run it with `uv run tools/penetration.py` (uv installs matplotlib), or pass a file name to save a PNG. The rounds' figures are rough; replace them in its `ROUNDS` list with sourced values. Keep its `FACTOR` in step with `LongRod.LengthFactor`.

`tools/shellicons.py` draws the ammo bar's round icons (AP, APHE, HE, HESH, HEAT, and sabot as a long rod or, under 8 calibers, APDS) into each plugin's `icons/` folder. Run it with `uv run tools/shellicons.py` (uv installs Pillow), or pass a file name to also save them side by side as one PNG.

## stagedAmmo

Staged ammunition. The loader only takes shells from **ready racks**, racks close to the gun's breech. Racks farther away are **stowage**; over time, crew move shells from stowage into the ready racks.

- A rack is a ready rack for a gun when the loader path from breech to rack is at most **Ready rack distance** (default 1.5 m).
- Tick **Ready rack** in an ammo rack's edit panel to flag it by hand (adds **[ready]** to its name). Once any of a gun's racks is flagged, only flagged racks are its ready racks, however far; distance no longer counts. Autoloader racks still take precedence.
- The loader ignores stowage racks. Once ready racks run dry, the gun waits for restock.
- With rounds installed, the loader only loads the gun's next round: from the ready racks holding it, or with none there, from stowage if **Load next round from stowage** (default on) is on. The walk to stowage takes as long as the game's loader rules say. Off, the gun waits for re-racking to bring one forward.
- While the gun has a living loader who isn't loading it, they re-rack (with rounds installed, racks holding the gun's next round first): one shell at a time into the closest ready rack with room, taken from the next matching rack farther out (ready or stowage). Ammo moves inward rack by rack. Each carry takes as long as the game's loader rules give for that shell: pick up, walk the crew path between the two racks, put down; divided by the loader's crew efficiency and scaled by **Re-rack time multiplier** (default 1). Loading pauses re-racking; it resumes where it left off.
- **Clip size** (default 1) in a rack's edit panel makes the loader re-rack that many shells into it per carry, for the time of one carry, drawing from the next racks out if the first runs short. Saved in the name as `[clip 5]` for 5; only matters on ready racks.
- **Toggle re-racking** (default Alt+R) stops your vehicle's loaders re-racking and starts them again, for when they have another role to perform; other vehicles' keep re-racking. Rebind it on the MadiLib tab.
- Each gun only counts and re-racks shells of its own caliber.
- A panel in the bottom-left corner shows a row per gun on your vehicle: a bar of ready shells against ready rack space, stowed shells, and a re-rack progress bar beside a loader icon. The icon is green while re-racking, yellow while paused for the loader loading the gun, red with no loader (or a stowage icon once stowage is empty), and grey with re-racking toggled off. With rounds installed, guns on its ammo bar show there instead: a green progress bar under the round being re-racked, and the loader icon at the row's end, with time left or why it's stopped. Toggle with **Show indicator**.

### Autoloaders

Tick **Autoloader** in an ammo rack's edit panel to make it an autoloader rack. The checkbox adds **[auto]** to the rack's name, so it travels with shared vehicle files; typing the tag yourself works too.

- A gun with any autoloader racks loads itself from those, with or without a loader. They are its ready racks; all its other racks are stowage, however close.
- The loader doesn't load an autoloaded gun. They only re-rack, from stowage into the autoloader racks, never from one autoloader rack to another, and don't pause for loading.
- **Reload speed** (slider 0.1–10, type up to 100; shown once **Autoloader** is ticked) sets that rack's speed: 1 is a loader at 100% efficiency. It's saved in the name as `[auto x2]` for 2. **Speed multiplier** (default 1) scales every autoloader on top.
- The indicator shows an autoloader icon instead of a loader for autoloaded guns.

Settings are on the MadiLib tab, and in `BepInEx/config/madi.stagedammo.cfg` under `[Staging]`, `[Autoloader]` and `[Display]`.

## rounds

Named rounds for each cannon, saved with the vehicle and with the cannon when you save it to the cannon library. **AP**, the game's own shell, is built in; other plugins add more types, such as subcaliber's **Sabot**.

Selecting a cannon in the vehicle designer adds a collapsible **Rounds** section. Each round has a name field, a **Type** dropdown and the type's own fields, then a **Delete** button; **Add round** adds one. Changing a round's type clears its old type's fields.

The **Type** dropdown only lists types the vehicle's year has reached: by default APHE from 1914, HEAT from 1942, Sabot from 1944, HESH from 1945; HE and AP always. A sabot round with a long rod (8 calibers or longer) is from 1960, and one of depleted uranium from 1978: before then the **Penetrator length** slider stops at 7.5 calibers and **Material** doesn't list depleted uranium. Each year is an **Introduced** setting in its plugin's section. A round already of a type that's too new keeps it, still fires, and shows a **Too new** row ("Not available until 1960"). Turn it all off with MadiLib's **Historical availability** setting.

Selecting an ammo rack, on a gun with several rounds, adds a slider per round: the rack's slots assigned to it. Each goes up to its own slots plus those unassigned, shown by an **Unassigned** readout: for a ready rack of 3 HE and 15 AP, lower AP to 15 and raise HE to 3. Unassigned slots hold an even balance of all the gun's rounds. A rack you haven't set is wholly its gun's first round.

In game:

- **Round 1** to **Round 9** (default the number keys) pick the next round to load for the active gun, by its place in the cannon panel's list; **Select gun** (default B) makes your next gun with rounds the active one. With more than one gun, the ammo bar frames the active gun's row in white and numbers its rounds. The round already loaded stays loaded; the next load takes the new one. Rebind them on the MadiLib tab.
- The gun only loads its next round; without one in reach it doesn't load and uses no ammo, and waits until one is or you pick a round that is. With stagedAmmo, the loader only goes to ready racks holding the next round, and re-racking brings one forward; with none in the ready racks, they fetch it from stowage (as long as the walk takes), unless stagedAmmo's **Load next round from stowage** is off. Without it, the loader goes to whichever rack the game picks, and waits there if it has none.
- AI vehicles load their round with the most penetration that still has shells on their vehicle, then the next best once it runs out. Penetration is rated at the round's speed at the range of the enemy vehicle nearest the gun's aim (within 15°), with its drag and any motor; a round that doesn't get there rates last. With no enemy in its aim, it's rated at the speed the AI leads it by. On each load, the AI's gunner leads and drops its shots by the round's mean speed to that enemy (drag and any motor counted); with none, by its launch speed (rockets: burnout speed). With **Log AI** on (MadiLib tab, Rounds), each pick is logged with the vehicle, why it picked again (first load, or out of a round), the target's range, and every round's penetration, speed and shells left; with guidedMunitions, so are the AI's guided shots: the vehicle they steer at, its distance and angle off the launch direction, and why guidance ends (wire or beam range, left the beam, terrain, gunner out, target gone). No end line means the round hit or expired while guided. **Log shells** (same place, default off) logs every shell taken from or put in a rack with rounds, which round it was and why, for tracking down a rack that holds the wrong round. **Log hit parts** (same place, default off) logs each plate a shell goes through and the part it belongs to, and each ERA tile it meets, whether it went off and why.
- A gun fires the round it has loaded. Before a load has been seen (a gun loaded at spawn), that's its first round; picking a next round doesn't change it.
- With stagedAmmo, re-racking fills a ready rack's assigned slots only with their round, the gun's next round first, then the round furthest short. Unassigned slots take whichever round is least represented in them, whatever's next, so they stay evenly balanced. A slot whose round can't be had anywhere takes another round, the next round first, rather than stay empty.
- Shells lost to damage come off a rack's unassigned slots first; a resupply refills its assigned slots first.
- An ammo bar in the bottom-left corner shows a row per gun with rounds, headed by the gun's name (its **Name** in the designer, without plugin tags), and a cell per round: its type's icon, its name and its shells left. With stagedAmmo, it shows them as `ready/all`, where ready is the shells in ready racks, plus re-rack progress and the loader's state (see stagedAmmo). A yellow frame marks the next round, red while the loader found none in the rack they went to. A green bar marks the loaded round. Rounds with none left are dimmed. Toggle it with **Show indicator** on the MadiLib tab, or in `BepInEx/config/madi.rounds.cfg` under `[Display]`.

Rounds are stored as JSON in the cannon blueprint's `description`, so they go with the cannon into the cannon library and onto other vehicles, keyed by a short id so renaming a round keeps the racks holding it: `{"rounds": {"3f9a01c2": {"name": "M829", "type": "sabot", "diameter": 25, ...}}}`. Earlier versions kept them in the shell slot's `description`; they move to the cannon the first time the vehicle loads, and stay there once it's saved. A rack's rounds are in its own `description`: `{"round": "3f9a01c2", "split": {"3f9a01c2": 15, "8b1d44e0": 3}}`, the slots assigned to each round. Without a split, `round` has the whole rack. The game has no UI for either field, but saves and loads them untouched.

Each round other than AP fires its own projectile type, which the game registers the first time the round is fired and again whenever its settings change. Shells in flight keep their own type, so two guns firing different rounds of the same shell don't change each other's shells.

With Dynamic Gun Sight (`SprocketDynamicSight.dll`) installed, its range marks follow the loaded round: its cache is pointed at the loaded round's projectile type, and cleared whenever a gun on your vehicle loads a different round, so it reads that round's muzzle velocity, mass and drag. After changing a round's settings in the designer, change scene before trusting the marks.

For plugin authors: `Rounds.Loadout.Register(type, label, draw, projectile, hit, icon)` adds a round type (`"ap"` is taken). `icon` is a PNG stream for the ammo bar, an upright shell on a transparent background; without one the bar shows `label`. Embed it in your own plugin (rounds only carries AP's). For icons that differ by round, add more with `Loadout.AddIcon(key, png)` and pass `Register` an `iconOf(cannonBlueprint, id)` that returns a round's key, or null for the type's own. `Loadout.IsReady` is set by a staging plugin to tell the bar which racks are ready racks. `projectile` returns the `RoundShape` its projectile flies with (mass, diameter, length, launch length, drag) and can add to or change the game's function definitions (AP, Propellant, HE); `hit` runs on each of its projectiles' hits on armour, and can call `Impacts.SetPenetration` and set `Impacts.SpallBursts` and `Impacts.FragmentMass` for that hit. `Impacts.Burst(simulation, point, direction, mass, fragments, speed, spread, parent, from)` spawns a spall burst mid-simulation, copied from the hit's last plate spall, its fragments starting where fragment `from` is; `Impacts.HitEnded` is raised once each hit is done. Call `Loadout.Invalidate()` when a setting your `projectile` reads changes. `Impacts.Normalize(ref penetrator, degrees)` lets a hit turn toward the plate's normal by that much (90 is square on, for HESH). `Impacts.Simulated` is raised for the armour view's simulated shots. `Impacts.ArmourPanel` is raised as the armour view's panel draws, with its drawer and a redraw action, to add sections; use it rather than patching `ArmourOverlayConfig.Draw`, as two plugins patching it can lose one. Likewise `Impacts.FragmentSimulating` and `Impacts.FragmentSimulated` are raised around each fragment the game simulates in a hit, and `Impacts.HitSimulated` with each hit's penetrator and simulation, in place of patching `CompoundStructure.SimulateFragment` or `Penetrate`. Hits are matched to their round by the shell's projectile definition. `RoundShape.Thrust` (m/s² along the path at an age) tells rounds a projectile has a motor, for the AI's speed at range. `Loadout.FullBoreDrag(caliber)` is a full-bore shell's drag force at a speed, for designer readouts; `MadiLib.Trajectory.Fly` is the flight simulator rounds, fireControl and guidedMunitions share. `draw` draws a round's fields in the cannon panel and calls the `changed` it's passed after each edit. `Loadout.Get<T>(cannonBlueprint, id, type)` and `Loadout.Edit<T>(cannonBlueprint, id, change)` read and change a round as your own class `T` (its public properties are the fields, camelCase in the file; fields it doesn't have are kept). `Loadout.Fired<T>(cannonBehaviour, type)` is the round a gun has loaded, or null if it isn't of your type. `Loadout.LoadedChanged` is raised with the cannon when a gun's loaded round changes. `Loadout.RoundOf(rack)` is the round a rack mostly holds by design, and `Loadout.Contents(rack)` its shells per round. `Loadout.Rerack(from, to, id)` moves a shell of a round between racks as a re-rack, which may take from a rack not holding the next round, and `Loadout.Wanted(rack)` lists the rounds to bring to a rack, best first. `Loadout.Rerack(move)` runs any take-and-put as a re-rack, without saying which round moves. `Loadout.HoldsNext(rack)` is whether a rack holds its gun's next round. Pass `Register` a `penetration(cannonBlueprint, id, speed)` in mm so the AI can rank your rounds; without one they rank last. `Loadout.Introduce(type, year, ofRound)` limits a type to vehicles dated `year()` or later (see `Introduced` in [the MadiLib docs](docs/MadiLib.md)); `ofRound(cannonBlueprint, id)` gives one round's year when it differs, as sabot's does for long rods and depleted uranium. `Fragments.Get` and `FragmentArray` read and change a hit's fragments mid-simulation, `ArmourMesh.Read(sim)` is its armour in sim space (`Face` and `Distance` cast rays against it), `Nera.Loss(sim, plate, room)` is what NERA takes (mm, as against a HEAT jet) off a penetrator leaving a plate, and `Era.React(sim, plate, leaving, penetration)` is the ERA tile (`EraTile`) a penetrator sets off leaving a plate, if any, with `EraModel.JetCut` and `RodCut` its share. `Plates.Stack(sim, plate, most)` lists the plates touching back from one, and `Plates.Ahead(sim, gap)` how far a gap will go before it meets armour. Declare `[BepInDependency("madi.rounds")]`.

## subcaliber

Needs `rounds.dll`. Adds the **Sabot** round type. A sabot round in a cannon's **Rounds** section has:

- **Projectile diameter** (1 mm to the caliber). Below the caliber, the shell is a sabot round.
- **Penetrator length** in calibers of its own diameter (1 to 30; the vanilla shells are 3).
- **Sabot coverage**, the fraction of the penetrator's length the sabot covers (0.05 to 1, default 1; about 0.25 to 0.35 for a long rod's saddle sabot), and **Sabot density** relative to steel (0.3 to 1, default 0.35, about aluminium); they only matter below the caliber.
- **Material**, a dropdown of the materials file.
- Readouts that update as you change them: **Muzzle velocity**, **Penetration** (at the muzzle) and **Penetrator / sabot mass**.

How it works:

- The cartridge stays full-bore: same charge, case and rack size.
- The sabot fills the bore around the penetrator, along **Sabot coverage** of its length, at **Sabot density** times steel's. Muzzle velocity comes from the game's interior ballistics with the full-bore charge pushing penetrator plus sabot. The sabot is discarded at the muzzle.
- The charge has to push its own gas too: about a third of its mass moves at projectile speed, so light projectiles leave slower than the game's formula says. Charge mass is the case's length at bore width times **Propellant density** (default 800 kg/m³; 0 turns it off). Scaled so a full-bore 3-caliber projectile is unchanged; a light sabot round can lose 30–40% (a 25 mm, 3.5-caliber DU rod in a 105 mm gun with a 600 mm case keeps about 0.68 of the game's velocity).
- Every muzzle velocity is softly capped at **Max muzzle velocity** (default 2200 m/s): `v / (1 + (v/max)⁸)^⅛`. Rounds under about three quarters of it lose well under 1%; none pass it.
- In flight the penetrator drags at its own diameter and hits with its own diameter and mass. Penetration comes from the Lanz-Odermatt long-rod equation (below).

The armour view's penetration simulator also gets a **Penetrator** section with **Penetrator length** and **Material**. Set **Calibre** to the penetrator's diameter and **Penetration** as usual; These make very small changes to the penetration characteristics.

Materials are in `BepInEx/config/madi.subcaliber.materials.json`, written on first run as material name to density in kg/m³ (steel 7850, tungsten carbide 15600, tungsten heavy alloy 17600, depleted uranium 19100). Edit it and restart to add or change materials.

A gun with no rounds, or firing a round of another type such as **AP**, fires the game's own shell with the game's penetration. So does a full-bore **Sabot** round. Settings from older versions, which were keyed by projectile GUID in `madi.subcaliber.cfg`, aren't read; set them again as rounds.

The game's own designer readouts and the gunner's sight range marks still use the game's full-bore steel round.

### Long rods

A subcaliber penetrator's penetration is the Lanz-Odermatt perforation equation times a length factor: 1.35 up to 3.5 calibers long, 0.85 at 8.5, 0.95 from 20, linear between. De Marre gives small fast penetrators far too much (about 1.5x real APDS, 2–3x real APFSDS), and against real rounds Lanz-Odermatt gives APDS too little and early rods too much; the factor is fitted to the rounds `tools/penetration.py` plots. Matching both costs a rod up to about 6% of its penetration as it lengthens from about 4 to 8 calibers at a fixed speed; past that, longer penetrates more. A slower penetrator always penetrates less. With Lanz-Odermatt, length, material and target hardness count, not only mass. A penetrator 8 calibers or longer is a long rod and spalls more; the **Penetration** readout says which (full-bore, APDS or long rod).

- On impact, the game's penetrator constant is swapped for the one that makes its de Marre give this penetration at the impact speed. Obliquity, multiple plates, spall and damage are still the game's; through stacked plates, penetration falls off with speed as de Marre does.
- Below Lanz-Odermatt's minimum speed for the material (about 970 m/s for tungsten alloy, 1200 m/s for steel) the equation still applies and falls off steeply, so slow rods, steel ones especially, penetrate little.
- A sabot round's **Penetration** readout shows this value.
- **Spall multiplier** (slider 0–3, type up to 30; default 1.25) scales each spall burst a long rod makes. The game's burst is a fixed number of fragments; the whole part of the multiplier repeats it (2 is two bursts), and the rest adds one burst of that fraction of the mass (1.25 is a normal burst plus a quarter-mass one). 0 is no spall. The armour view's simulator uses it too when its **Penetrator length** is 8 calibers or more.
- **Target hardness** is the Brinell hardness long rods are rated against (default 260, rolled armour).
- **NERA share** (default 0.2) is how much of a NERA element's effect a long rod takes; **Log NERA** logs it (see [NERA](#nera)).
- Coefficients per material are in `BepInEx/config/madi.subcaliber.longrod.json`, keyed by material name: `A`, `C0`, `C1` (tungsten and DU form) or `A`, `C0`, `K`, `N`, `Hardness` (steel form, used when `K` isn't 0). Materials missing from it use tungsten's. Tungsten carbide's defaults are fitted to the 17pdr's APDS and the 3BM3 (lower `A` and `C0` than tungsten alloy: brittle, but hard); the file is only written on first run, so delete it to get new defaults.

The armour view's simulator fires at whatever **Penetration** you enter, so enter the long-rod value from the cannon panel (with **Calibre**, **Penetrator length** and **Material** matching the rod) and it behaves as combat does.

**Max muzzle velocity**, **Propellant density**, **Target hardness**, **Spall multiplier**, **NERA share** and **Log NERA** are on the MadiLib tab, and in `BepInEx/config/madi.subcaliber.cfg` under `[Muzzle velocity]` and `[Long rod]`.

## highExplosive

Needs `rounds.dll`. Adds the **HE** round type. An HE round in a cannon's **Rounds** section has **Shell mass** (0.25 to 4, default 1), over the game's full-bore shell for the gun, with readouts for **Muzzle velocity**, **Penetration** and **Shell weight**.

- The shell is full-bore, its length scaled by its mass, so a heavier shell leaves slower (by the game's interior ballistics, and subcaliber's charge mass and velocity cap if installed).
- It carries the game's own explosive (the one APHE shells have) with no fuse delay, so it explodes on contact. **Explosive power** (default 0) is its blast, times its shell mass; the game's APHE is 1000. At 0 the shell still explodes but the blast does no damage. The game's blast acts as if the shell were already inside, so above 0 it goes through armour the shell doesn't penetrate.
- It blows through plates up to **Penetration** (default 20 mm) times the cube root of the shell's weight in kg, whatever the speed: a 10 kg shell is about 43 mm at any range. The plate's spall gets in, but the shell itself goes no further than the plate's far face; thicker plates stop it outside.
- **Normalization** (0 to 90 degrees, default 30) turns a hit toward the plate's normal on impact, as the blast spreads over the face, so sloped plates and roofs count for less. 90 meets every plate square on. It never lowers the game's own normalization.
- Each hit's spall is **Spall multiplier** (default 16) times its shell mass, split evenly between more bursts and heavier fragments, but no more than **Max spall bursts** (1 to 8, default 1) bursts per one the game makes; the rest goes into heavier fragments. By default a 1x shell's hit has 16x heavier fragments and no extra bursts. The explosion already makes a few hundred bursts per hit, so each extra one costs frame rate. Spall that comes of spall is the game's, not multiplied.
- The blast also reaches plates near the one it hit, whether or not the shell got through, such as the hull roof under a turret hit. **Blast rays** (default 32, 0 for none) fragments leave the point of impact in the hemisphere facing back along the shell's path, in a cone of **Blast cone** (default 4, about 76 degrees). They penetrate **Blast penetration** (default 0.5) of the shell's own, together weigh **Blast mass** (default 0.5) of the shell, and reach **Blast radius** (default 1 m) times the cube root of its weight in kg. Plates close to the blast are met nearly square on, and farther ones at a glancing angle, so thin nearby plates are what it gets through.

### HESH

A **HESH** round is HE with a squash head: the same **Shell mass**, spall and explosive, but its own **Penetration** (default 25 mm for a 1 kg shell, a little more than HE's 20) and **Normalization** (default 90, so every plate is met square on and slope doesn't help). Like HE, it goes no further than the far face of the first plate it gets through. Its blast on nearby plates is weaker, with its own **Blast penetration** (default 0.25), as its head puts its force into the plate it hit. The settings are under `[HESH]`.

### HEAT

A **HEAT** round is a full-bore shell like HE, with the same **Shell mass**, explosive and detonation on contact, so it ends its flight at the first hit. Its hit is its jet instead of the shell:

- **Standoff** (0.5 to 6 calibers, default 2.5) is the nose length, the distance the jet has to form. Penetration peaks at 2.5, is about 0.41 of that at 0.5 and 0.77 at 6. Each caliber past the first adds **Standoff mass** (default 0.2) times the shell's mass, so it leaves slower and drops more, and **Standoff drag** (default 0.2) times its drag.
- **Cone angle** (30 to 120 degrees, default 60) is the liner's. Narrow makes a deep, thin jet with little spall, wide a shallower, fatter one with much more: 30 is 1.41 times the penetration and 0.35 times the spall, 120 is 0.71 and 2.8.
- The **Penetration** readout is the result, in mm, the same at any range: **Peak penetration** (default 4.5 calibers, a config setting for the whole game) times the two. Early HEAT is about 2 to 4 calibers, later rounds 5 to 7. Rounds saved with the old Penetration slider get the closest design, from about 1.3 to 6.4 calibers at the default peak; past that they're capped.
- The jet is **Jet diameter** (default 0.2, at a 60 degree cone) of the caliber wide and **Jet mass** (default 0.2) of the shell's mass. Spall is the game's for a projectile that size, so it spalls in a tighter cone than the shell would, aimed along the jet. It meets every plate by line of sight: slope counts only as the longer path through the plate.
- Its penetration is a budget: each plate takes its line-of-sight thickness (times its material's RHA factor) off it, and each gap after a plate takes **Air gap loss** (default 50 mm per metre). The game's own model is for a solid shot, which keeps far more after each plate. What's left is carried in the jet's mass at the speed it hit with, so a weakened jet does less damage and spalls less.
- Once the budget runs out the jet stops: in a plate, with no spall out of its back, even if the game lets it through; in a gap, where the gap used it up: there it breaks up into **Breakup fragments** (default 8, 0 to just stop) going on at its speed, together **Breakup mass** (default 0.25) of its mass, in a cone **Breakup cone** (default 1) times the plate spall's. They hurt what's in the way but rarely go through armour.
- The first plate the jet perforates spalls **First spall burst** (default 8) times the game's, as heavier fragments and more bursts up to **Max spall bursts**, like HE. Plates after it spall as the game's.
- The jet never ricochets, however steep the plate or spent the jet: it perforates or stops in the plate.
- **Log hits** (default off) logs each jet's setup, what each plate and gap took from its budget, and its path through the armour, to `BepInEx/LogOutput.log`.
- NERA elements take more off the jet (see below), times **NERA strength** (default 1, 0 to turn NERA off).
- ERA tiles take a share of what's left of the jet (see [ERA](#era)), times **ERA strength** (default 1, 0 to turn ERA off against jets).
- **Tandem charge** (a toggle under the round's sliders, off by default; offered from 1985, **tandem HEAT rounds** in the HEAT settings) puts a small precursor charge ahead of the main one. The precursor sets off the first live ERA tile in the way, so the main jet goes through it untouched and the tile is spent; a second layer of ERA behind it still works. It costs **Tandem cost** (default 0.1) of the round's penetration, shown in its **Penetration** readout. Saved with the round (`"tandem": true`); without highExplosive the round is the game's.

### NERA

Non-explosive reactive armour: a sandwich of steel, a springy interlayer and steel, with room behind it. As a penetrator goes through at an angle, the interlayer swells and pushes the plates across its path. Build one from ordinary plates (e.g. with composite's stacked add-ons), giving the middle plate a NERA material. The era expansion has three:

| Material | From | `nera` |
|---|---|---|
| NERA Rubber Interlayer | 1979 | 60 mm |
| NERA Polyurethane Interlayer | 1985 | 80 mm |
| NERA Elastomer Interlayer | 1995 | 100 mm |

Any armour material becomes one with `"nera": <mm>` in its file's `properties`; the BepInEx log lists the ones found at launch. The game ignores the key. The penetration sim knows a plate's material only by its spall factor, RHA factor and density, so a NERA material needs a combination of the three no other material has.

- A penetrator leaving the element into a gap loses `nera × sin²θ × min(1, interlayer / 10 mm) × min(1, gap / 30 mm)`: θ is its angle to the plate's normal (none head on, 75% at 60 degrees), the interlayer's thickness is measured square to the plate, and the gap is the room behind the element for the plates to bulge into. An element pressed against the next plate does nothing.
- The interlayer can be the plate the penetrator leaves or the one touching it in front (the back flyer plate between). Plates touch when there's no gap between them or one of up to 3 mm, measured square to the plate (as for ERA). The flyer plates are ordinary plates and take their own RHA.
- A HEAT jet loses all of it, times **NERA strength** under `[HEAT]`.
- A long rod (8 calibers or more) loses **NERA share** (default 0.2) of it under `[Long rod]`, off its mass as it leaves the element, so the next plate sees the weaker rod. **Log NERA** logs each element it meets. APDS and full-bore shells are unaffected.
- The armour view's simulated HEAT and long-rod shots count it.

### ERA

Explosive reactive armour: a layer of explosive between two steel plates, set off by the penetrator going through it, so the plates fly apart across its path. Build a tile from ordinary plates, giving the middle layer an ERA explosive (e.g. `steel 4, explosive 15, steel 4`). [Composite's designer](#composite-designer) adds those layers with **Add ERA tile** and covers the selected faces with them with **Build tiles**; madiUtil's **Repeat** window copies tiles you've already made. The era expansion has three explosives, which differ in what sets them off, not in power:

| Material | From | `era` (sets it off) |
|---|---|---|
| ERA Explosive (Sensitive) | 1982 | over 10 mm of penetration (heavy machine guns) |
| ERA Explosive (Insensitive) | 1985 | over 40 mm |
| ERA Explosive (Low Collateral) | 2005 | over 80 mm |

Any armour material becomes one with `"era": <mm>` in its file's `properties`; the BepInEx log lists the ones found at launch. The game ignores the key. As for NERA, it needs a spall factor, RHA factor and density no other material has.

- A tile's power comes from its design. The explosive throws each plate touching it at a speed set by the plate's mass and the explosive's (thicker explosive, faster plates), and the cut goes with the momentum the plates sweep across the penetrator, times tan of its angle to the tile: next to nothing head on, most at a steep angle. A Kontakt-1-like tile (3 mm steel, 10 mm explosive, 3 mm steel) at 60 degrees takes about half a HEAT jet.
- A HEAT jet always sets a tile off and loses its share of what it has left, times **ERA strength** under `[HEAT]`.
- A long rod sets it off over the threshold and loses up to **ERA share** (default 0.3) under `[Long rod]`. Only a thick front plate (15 mm or more for the full share) bites on a rod, and less on a fast one: a Kontakt-5-like tile (15 mm front plate) takes about a fifth, a Kontakt-1-like one almost nothing. **Log NERA** logs ERA tiles too.
- Full-bore AP, APHE and anything else over the threshold set a tile off and go through as without it.
- A tile goes off as the penetrator leaves its explosive. The flyer plates are the plates touching the explosive either side: no gap, or up to 3 mm square to the plate, each measured from its own add-on, so a back plate laid straight on the hull still counts. A plate over 25 mm thick is armour, not a flyer, and stays on.
- Each tile works once a battle. Once set off, its add-ons (the explosive layer and the flyer plates touching it) come off the vehicle: they disappear, and later shells go through where they were. Only add-ons come off, never the hull or turret a tile sits on. Opening the vehicle in the designer puts its tiles back, live again; other vehicles in the sandbox keep their damage. Tiles don't set off their neighbours. Two explosive layers behind each other are two tiles, so a tandem HEAT round's precursor uses up only the first (see [HEAT](#heat)). The armour view's shots find every tile live and use none up.
- The tile's part is the explosive layer's add-on, so each add-on with an explosive layer is one tile, whatever its size. Without the mods the tile is ordinary plates of those materials.

### APHE

An **APHE** round is the game's full-bore AP shell for the gun, carrying **Filler** (5 g up to 10% of the shell's weight, default 100 g) of explosive; its share of the shell (at most 10%, the slider's top) is what counts below, shown as **Filler share**. It penetrates as the game's shell less **Penetration loss** (default 3) percent per percent of filler, as the cavity weakens it (1.5% filler loses 4.5%), and the game's own explosive is taken off it. Once it has gone **Fuze delay** (0.05 to 3 m, default 0.5) past where it first entered a plate, it bursts, or if that's inside a plate, at that plate's far face, so a short fuze doesn't cost penetration:

- The shell stops there; whatever its path past that point would have hit or spalled doesn't happen.
- Its casing (the shell's mass less the filler, times **Fragment mass**, default 1) goes forward and back as spall: **Fragmentation** (default 4) fragments each way per percent of filler, up to **Max fragments** (default 32), the mass split between them. More filler means more, lighter fragments.
- Fragments leave at the filler's Gurney speed, `Explosive speed / √(casing/filler + 1/2)` (**Explosive speed** default 2440 m/s, TNT's), so more filler throws them faster: 1.5% is about 300 m/s, 10% about 730 m/s.
- The bursts are copies of the hit's own plate spall, their cone **Burst cone** (default 3) times its width. A shell that stops in the armour, or leaves the vehicle, before its fuze runs out doesn't burst inside it.

**Log bursts** (default off) logs each APHE shell's path to its burst, the burst, and what each fragment did after: its flags, material, distance and speed.

The armour view's penetration simulator gets an **Explosive rounds** section with **Simulate as**: **Shell** (the game's), **HE** (its normalization and spall), **HEAT** (the jet, at the panel's **Penetration** and the section's own **Cone angle**), **APHE** (bursting with the section's own **Filler** and **Fuze delay**). Set **Calibre** to the shell's and **Penetration** to the round's readout, and the view shows how deep it gets and the spall it makes. The simulated HEAT jet spends its budget as in game.

The settings are on the MadiLib tab, and in `BepInEx/config/madi.highexplosive.cfg` under `[High explosive]`, `[HESH]`, `[HEAT]` and `[APHE]`.

## rocketPropelled

Adds a **Rocket motor** picker under every round in the cannon panel's **Rounds** section. With **Rocket** picked, a full-bore motor section sits behind the round, set by these fields:

- **Motor length** (calibers): the propellant fills it, so a longer motor holds more. The gun's charge pushes the motor too, so the round leaves slower, and the motor's case stays on as dead weight after burnout.
- **Burn time** (s): the total push stays the same. A short burn is high thrust and reaches top speed close in; a long burn keeps pushing further out.
- **Ignition delay** (s): the round coasts at launch speed before the motor lights.
- **Sustainer length** (calibers, 0 for none) and **Sustainer burn time** (s): a second section that lights as the motor burns out and pushes gently, so a strong boost can be followed by a long, steady sustain, as on most wire-guided missiles. The boost carries the sustainer's propellant as weight.
- **Launch charge** (share of the gun's charge, default 1): gun-launched missiles use a reduced charge, so the round leaves slower and the motor does the work. The game fires the full charge at a heavier projectile to get the same speed.

Propellant mass, thrust (boost, then sustainer), launch velocity, burnout velocity, range to burnout and launch weight are readouts. The round's type is the warhead: a HEAT rocket hits as a HEAT round and an AP rocket as AP, at whatever speed it arrives. Burnout velocity and range count drag (a guided round's fins too) but not gravity. A round with a motor drags **Body drag** times as much as the same shell (default 4), as a long, finned body slows far more than a shell: the motor's push holds it near a cruise speed instead of piling speed on, and it slows quickly after burnout. Gravity is the game's. Without the mod the round is a plain shell again. The motor is saved in the round as `"motor"`, so it works with any round type.

**Exhaust velocity** (impulse per kg of propellant, default 2000), **Propellant density** (kg per m³ of motor section, default 1300) and **Case mass** (case over propellant mass, default 0.5) and **Body drag** (1 to 20, default 4) are on the MadiLib tab, and in `BepInEx/config/madi.rocketpropelled.cfg` under `[Rocket]`. **Log flights** (in the same file under `[Debug]`, default off) logs each rocket's speed at launch and burnout, and with Dynamic Gun Sight its prediction of them, to compare the two.

Readouts use a full-bore shell as the warhead and leave out drag and gravity; real flights use the round's own mass. The gunner AI leads rockets by their mean speed to the enemy nearest its gun's aim (burnout velocity with none). With Dynamic Gun Sight installed, its range ladder flies rockets under their motor (thrust only: its drag still uses the warhead's mass, as the game does). Changing a round's type drops its motor.

## guidedMunitions

Adds a **Guidance** picker under a rocket round's motor in the cannon panel (only rounds with a motor get one): **None**, **SACLOS** (wire) or **Beam riding**. Each is only listed from its year, by default SACLOS from 1966 and beam riding from 1981 (**SACLOS introduced** and **Beam riding introduced**, Guidance section); a round already using a newer one keeps it and shows a **Too new** row, as round types do. With either picked:

- **Max turn** (g): the hardest turn its fins pull at burnout velocity, holding up the round's weight too. Fins pull less as the round slows (with speed squared), so a slow round sinks and turns wide. More turns tighter and holds the line better, but adds drag.
- **Wire length** (SACLOS) or **Beam range** (beam riding) (m, default 3000): how far from launch it stays guided.
- **Response** (rad/s, default 1.5): the round settles onto the sight line in about 1/this s. Lower lags more, so it overshoots turns and needs more range to settle.

Turn radius at burnout velocity, **Hits at** (the target ranges it passes within 0.5 m of, fired at a still target under the crosshair, out to the wire, with a full-bore shell's drag and the fins') and the fins' extra drag are readouts. Fired from your vehicle, the round steers onto your sight line, the line from your camera through the crosshair, so it hits what you keep the crosshair on. Holding the game's lock turret key holds the line where it was. An AI gunner's round steers onto the line from its gun to the vehicle not on its team nearest its launch direction (within 15°), the one it fired at. It flies on unguided once it is further from launch than the wire length, when it leaves the sight's view (more than 15° off the sight line, past 20 m from it: turning away loses the round), when terrain comes between the sight and the round, or when the gunner (you or the AI) is lost or loses its target. Its speed is the motor's and drag's, less what turning costs. The sight tracks a beacon on the round, so it's guided from launch, before its motor lights and after burnout: a short boost can coast guided to the end of its wire, slowing as drag and turning take their toll. When the sight line moves (you track a moving target, or your vehicle moves), the round follows the line's motion rather than lagging behind it. The guidance unit and fins are dead weight: a full-bore section **Unit length** calibers long (default 1, MadiLib tab), plus **Fin weight** calibers more per g of **Max turn** (default 0.25, so 10 g adds 2.5 calibers), pushed by the charge with the motor, so guided rounds leave slower and gain less from their motor. The **Guidance weight** readout shows it in kg. Saved in the round as `"guidance"`, with `"mode"` `"saclos"` or `"beam"` (files from before beam riding are SACLOS).

A beam-riding round steers just as a SACLOS one, but by a beam along the sight line instead of a wire. It gathers into the beam over its first 200 m, lost only as SACLOS rounds are (out of the 15° view). After that, it is lost if it strays more than 5 m from the beam's centre, so swinging the sight faster than the round can follow loses it.

A wire-guided (SACLOS) round is held to **Max wire speed** (default 300 m/s, Guidance section) while its wire pays out, as a faster round would snap it; past the end of the wire it flies free. Its **Max turn**, **Turn radius** and **Hits at** are rated at that speed when burnout is faster. Beam riders have no limit.

**Fin drag** (extra drag per g of max turn, default 0.1: double the drag at 10 g) and **Fin weight** (calibers of guidance section per g of max turn, 0 to 2, default 0.25) and **Lift to drag** (default 4: every m/s² the fins pull, holding up the round's weight too, slows it by a quarter of that, so a round without a motor sinks and turning hard bleeds speed) are on the MadiLib tab, and in `BepInEx/config/madi.guidedmunitions.cfg` under `[Guidance]`.

While one of your guided rounds flies, a HUD panel shows it: green **GUIDED** with how far it is along its wire or beam, and red **Guidance lost** with the reason for 3 s after guidance ends. A box frames the round on screen in the same colour.

Guided rounds live at least 60 s in flight, so slow ones reach the end of their wire.

## fireControl

Adds a **Rangefinder** dropdown and a **Default elevation** field near the top of the cannon panel.

- **Rangefinder**: None, **Stereoscopic** or **Laser**. Press **Range** (default T) to range the point under the crosshair; your gun then rises by the superelevation its loaded round needs at that range (drag and gravity counted). A stereoscopic reading takes 4 s and is off by about error × range² ÷ base; a laser reading takes 0.3 s and is exact. A bar above the status panel fills while a reading is in progress. Out of the round's reach, the readout says so.
- **Default elevation** (mils, −50 to 300): how far the gun always sits above the sight's aim, e.g. a guided missile's climb above the sight line.

**Raise gun** / **Lower gun** (default mouse wheel) adjust the elevation by hand, in **Step** mils (default 0.5); **Reset elevation** (default Alt+T) clears that and the range. Each gun keeps its own by-hand mils and range. The keys and the HUD panel (range and mils) work on the gun you're using: in the selected fire group, one with a rangefinder first.

**Stereoscopic base length** (default 1 m), **Stereoscopic error** (default 0.03 mil), **Stereoscopic ranging time** (default 4 s) and **Laser ranging time** (default 0.3 s) are on the MadiLib tab, and in `BepInEx/config/madi.firecontrol.cfg` under `[Rangefinder]`. Saved in the cannon's description as `"rangefinder"` and `"elevation"`.

## composite

Pseudo-composite armour: a stack of thin plates. In a freeform compartment's edit panel, a collapsible **Composite** section:

- **Layers**: plates added behind the selected faces (1 to 50).
- **Layer thickness**: each added plate's thickness in mm; the selected faces keep theirs.
- **Gap**: air between plates, in mm.
- **Add-ons**: how many add-ons the plates alternate between, nearest first (1 to 10). With 3 and 6 layers, plates 1 and 4 go in the first, 2 and 5 in the second, 3 and 6 in the third, so Steel > Kevlar > SiC > Steel > Kevlar > SiC is three add-ons, each given its material.
- **Axis**: **Face normals** (default), or **X**, **Y** or **Z**. Face normals keeps every face's plates at the same depth and joined where faces meet. Along an axis, every plate is the same shape moved along that world axis, such as a glacis stacked straight up; the gap is still measured square to the plates. That gap is an average over the selected faces, so faces at different slopes get different gaps.
- **Stack inward**: on, new plates go behind the faces, clear of their thickness; off, they go out, the side the faces face.
- **Stack selected faces**: stacks copies of the selected faces (and their mirrors, with mirror on) in new add-ons on the compartment (see **Add-ons**), so each can have a material of its own (see armourMaterial). The selected faces are left as they are. One undo removes them all.

Copies of adjacent faces share corners, so a selected surface stacks as connected surfaces. Settings reset each session.

### Composite designer

The **Composite designer** button at the end of the Composite section opens a window to plan a whole stack layer by layer, nearest the face first, such as 50 mm Steel, 100 mm Textolite, 25 mm Steel, 50 mm air, 5 mm Kevlar. Drag the window by its title bar. **Build stack** builds the list behind the selected faces of the compartment open in the freeform editor.

Each layer has a header showing what it is (click it to fold the layer away) and these settings:

- **Kind**: **Plate** (a copy of the selected faces), **Air** (a gap), **Chevron** or **Blinds** (below).
- **Material**: any armour material the vehicle's era has invented (see armourMaterial). Air has none.
- **Depth**: how much of the stack the layer takes, 1 to 2000 mm. For a plate, its thickness; for air, the gap.
- **Move up**, **Move down**, **Remove**. **Add layer** adds a copy of the last layer at the back.
- **Add ERA tile** adds an explosive reactive armour tile's layers at the back: 2 mm air (a plate laid straight onto hull of its own material merges with it in a hit and can't fly), 4 mm steel, 15 mm of the newest ERA explosive the vehicle's year has, and 4 mm steel. At 60 degrees that takes about two thirds of a HEAT jet. They're ordinary layers to change after (see [ERA](#era)). Without an ERA explosive in the vehicle's year it says so and adds nothing.

The two shaped layers are built on each selected face separately, square to the face:

- **Chevron**: two plates meeting in a ridge on the threat side, along the **Fold line** through the face's middle, running back to the face's edges at the layer's full depth. Their angle follows from the face's size and the depth. **Plate thickness**: 1 to 500 mm (default 10), thinner than the depth.
- **Blinds**: a row of steeply tilted strips side by side, each crossing the layer's depth, clipped to the face's outline. **Plate thickness** as above; **Angle**: tilt from the face about the fold line, 5 to 85° (default 60); **Spacing**: distance between strips along the face, in mm (default 40). **Gap** shows the clear space between neighbouring blinds, square to them (Spacing × sin Angle − Plate thickness), or how much they overlap.

At the top: **Axis** and **Stack inward**, shared with the Composite section, and **Fold line**: the world axis chevron ridges run along and blinds tilt about (**Side to side (X)**, default, tilts strips up and down on a front plate; **Up and down (Y)**; **Front to back (Z)**).

Under the list: the total **Depth**, how many **Add-ons** the build makes, and **Along the normal**: the material, RHA equivalent and mass per m² a shot square to the face meets (chevrons not counted). To the right of the window, a cross-section picture of the stack, updated as you edit: the threat on the left, the face as a white line, each material in its own colour, with a legend under the totals (grey: no material picked). Chevrons are drawn for a face as wide as the picture, so on real faces their angle differs.

Building makes one add-on per plate layer and one per chevron or blinds layer, each with its material set, so one undo removes them all. Touching plates of the same material, with no air between, become one plate of their summed thickness: 50 mm Steel then 30 mm Steel builds one 80 mm plate. A layer with a problem (no material, plates thicker than the layer) shows `(!)` in its header and stops the build with a message.

**Tiles**: **Build tiles** covers the selected faces with as many whole tiles of **Tile width** by **Tile height** (10 to 5000 mm, default 250 by 130) as fit, **Gap** apart (0 to 1000 mm, default 10), each built as the list. Rows go up and down from the middle of the selected faces along the surface, and tiles left and right along each row, width along the **Fold line**, so they follow a curved plate. Each tile stacks square to the surface, whatever the **Axis**. **Level rows** (default on) keeps each row at one height with tile tops level as the plate curves, so on a tapered turret the space between neighbours widens toward one end, the gap at its narrowest; width then runs level, whatever the **Fold line**. Off, rows take the straightest line over the surface, with even gaps, and dip as they go round. It does nothing on faces lying nearly flat, such as a roof. A tile that would cross the edge of the selection or overlap another (rows draw together on a dome) is left out; select more faces to cover more. The tiles are instances of one, and one undo removes them all. The window says how many it built.

**Chevrons** (default off) builds the tiles in pairs that meet at a ridge pointing away from the plate, one leaning up and one down, as on Soviet turret cheeks. **Upper angle** and **Lower angle** (0 to 80 degrees, default 60) are how far each leans back from the plate: higher makes a sharper wedge that stands out further. On a plate that slopes back, make the lower angle larger than the upper to keep the wedge pointing forward (by twice the slope for an even one). **Tile height** is one tile's, and as many whole chevrons go up the selection as fit, so select a band one chevron high for a single row. The steeper tile's back edge rests on the plate. Chevrons are always built outward, whatever **Stack inward** says. Each tile of a pair goes off on its own.

**Presets**: type a **Name** and **Save preset** to keep the list; pick one under **Load** to bring it back, or **Delete preset**. Presets live in `BepInEx/config/madi.composite.cfg`, by material ID; a preset naming a material the game doesn't have loads that layer with no material and a note in the log. The list itself lasts the session.

The add-ons are ordinary add-on structures with the game's own material field set, so the vehicle loads the same without the mod.

## stabilizer

Naive gun stabilization. Tick **Stabilizer** in a traverse motor's or laying drive's edit panel. Each step, a stabilized drive turns back by however far the hull turned around its axes, so the gun holds its direction in the world; the drive then aims as usual, at its normal speed and torque. Elevation stays within the drive's limits.

- A traverse motor stabilizes its turret's traverse; a laying drive stabilizes its elevation and azimuth.
- Once ticked, **Stabilizer speed limit** (slider 0–100 km/h, type up to 1000) switches it off while the vehicle is faster than that; 0 keeps it on at any speed.
- Both are saved in the drive's name, as **[stab]** or **[stab 30]** for 30 km/h. The game saves drive names in the vehicle file but doesn't show them, so the setting travels with shared vehicles.
- **Toggle stabilizers** (default Alt+S) switches your vehicle's stabilizers off and back on; other vehicles' stay on. Rebind it on the MadiLib tab.
- A panel in the bottom-left corner shows an icon per stabilized drive on your vehicle (turret traverse, gun elevation, gun azimuth): green while on, yellow while off for being over its speed limit, grey when toggled off. A drive's speed limit is shown under its icon. Toggle it with **Show indicator** on the MadiLib tab, or in `BepInEx/config/madi.stabilizer.cfg` under `[Display]`.

## hydropneumatic

Adjustable (hydropneumatic) suspension, like a Strv 103's. Tick **Adjustable suspension** in the tracks' edit panel, then in battle hold the keys to raise, lower, pitch and roll your vehicle while driving.

- Once ticked, **Suspension travel** (mm each way, default 150) and **Suspension rate** (mm/s at the outermost wheel, default 50) set how far and how fast it moves.
- Both are saved in the track's name, as **[adjust 150 50]**. The game saves the name in the vehicle file but doesn't show it, so the setting travels with shared vehicles.
- The suspension's own travel also limits it: each wheel moves at most half of its arm's range, `arm length × travel angle / 2`. Pitch reaches about `atan(that / half the wheelbase)`; ±10° of pitch on a 4 m wheelbase needs about 350 mm each way, from long arms with a wide travel angle.
- Height and roll go through the game's own springs. Pitch is pushed in by equal and opposite forces at the loaded wheels, as struts would, so the hull never lifts off and the lighter end's wheels stay on the ground; a nose- or tail-heavy vehicle pitches less one way.
- Keybinds (rebind them on the MadiLib tab, **Hydropneumatic** subtab): **Raise** PageUp, **Lower** PageDown, **Pitch up** Home, **Pitch down** End, **Roll left** Insert, **Roll right** Delete, held; **Level** Backspace returns to level at the set rate.
- Only your own vehicle adjusts; AI vehicles stay level, and vehicles without the tag are unchanged.
- A panel in the bottom-left corner shows height, pitch and roll while you aren't level, each as a value and a gauge against how far it can go, and with hull aiming a crosshair icon, green while on. Toggle it with **Show indicator** on the MadiLib tab, or in `BepInEx/config/madi.hydropneumatic.cfg` under `[Display]`.

### Hull aiming

For a gun with no traverse or elevation of its own, Strv 103 style. Tick **Hull aiming** in the cannon's edit panel; in battle, the hull turns and pitches to put that gun on your crosshair.

- Azimuth: past 2° the tracks turn the hull through your own steering input. Within 1° a separate laying drive takes over, like the Strv 103's hydraulic steering. The engine is too coarse to lay a gun: it has to spool up and turns in steps. The laying drive is equal and opposite pushes along the two tracks, so it only turns the hull, and only while both tracks touch the ground.
- Elevation: through the suspension's pitch, so it needs **Adjustable suspension** on the tracks (the panel says so when it's missing). Its range is the suspension's pitch range above.
- Once ticked, **Laying speed** (°/s, default 3) and **Laying force** (% of the weight on each track, default 60) set the laying drive. Too little force and the hull sticks on its tracks' friction.
- They're saved in the cannon's name, as **[hullaim 3 60]**, so they travel with shared vehicles. The first tagged gun on a vehicle is the one aimed.
- The gun points straight at what's under the crosshair: no superelevation for range.
- Any steering key wins for as long as you hold it. Holding the game's **lock turret** (default middle mouse) pauses hull aiming, so you can look around; the hull holds its heading and pitch.
- **Toggle hull aiming** (default Alt+H, **Hydropneumatic** subtab) switches it off and on. While you have a tagged gun, the box in the bottom-left corner adds `hull aim on` or `hull aim off`.
- Only your own vehicle; AI vehicles don't hull-aim.

## shellCam

Replays your hits: after one of your shells hits, press **Alt+C** (Shell cam > Replay hit) to watch it play out in a panel in the bottom-right corner. The shell flies in, then its path through the armour and every spall fragment grow outward in the order they happened, slowed from the few milliseconds they really take: yellow for the shell, blue when it ricochets, red for spall (fainter when slower). Behind the lines, the vehicle hit is drawn as an X-ray of its armour as the hit saw it, turret turned as it was: each plate adds light, so where plates overlap is brighter. The panel looks from the side of the shell's path, slowly circling the vehicle, with a scale bar. The hit then stays a moment and fades.

- Your last 5 hits are kept. Press the key again while one plays to step back to the one before.
- The panel's title names the hit: `Hit 1 of 3: penetrated, 42 fragments`.
- **Replay seconds** sets how long a hit takes to play out, **Panel size** the panel's size in pixels, and **Auto replay** replays each hit as it lands. Both are on the MadiLib tab, or in `BepInEx/config/madi.shellcam.cfg` under `[Replay]`.
- Only your own shots are recorded: a hit counts as yours when its shell matches one your guns fired in the last 15 seconds.
- Once the fragments are done, parts the hit damaged (crew, engine, ammo racks...) light up by the health they have left, yellow through orange to red, and a list in the panel's corner names them, worst first: `Crew: destroyed`, `Engine: 100% to 40%`. Parts damaged by earlier hits show faintly.
- Your camera is left alone.

## armourMaterial

Replaces the plate structure edit panel's **Use RHA** checkbox with a **Material** dropdown of every armour material the game has. It sets the material of the whole structure; to give one plate its own material, split it into its own compartment (the Quality of Life mod can do this) or add-on (composite stacks plates into add-ons). Materials are read at startup from `Sprocket_Data/StreamingAssets/Technology`: any tech file whose `properties` has an `rhaFactor` (engines, cannons, transmissions and the like don't). The dropdown shows its file name and saves its `type` as the structure's `armourTechID`, so the choice travels with the vehicle file. Only materials invented by the vehicle's era are listed. Undo reverts a change.

A **Sort by** dropdown above it orders the list by **Protection**, **Protection per kg**, **Hardness**, **Spall factor**, **Density** or **Cost** (highest first), **Invented** (oldest first) or **Name** (A to Z). Materials whose file leaves the value out go last. The choice is kept across sessions, in `BepInEx/config/madi.armourmaterial.cfg` under `[Dropdown]`.

Under the dropdowns, rows show the selected material's **Protection** (against RHA, per mm and per kg), **Hardness**, **Spall factor**, **Density**, **Cost** and **Invented** date.

## Build

`Directory.Build.props` holds the shared settings. Building copies each plugin's DLL to `BepInEx/plugins`; pass `-p:SkipModDeploy=true` to only write to `bin/`. Build everything:

```powershell
dotnet build .\sprocket-madi.sln --configuration Release `
  -p:SprocketGameRoot="<Sprocket Location>"
```

`SprocketGameRoot` defaults to the `SPROCKET_GAME_ROOT` environment variable, then to the folder above this repo.

## Release

1. Set `<Version>` in `Directory.Build.props`. Every plugin's `[BepInPlugin]` version and DLL file version come from it (through a generated `ModInfo.Version`). Use CalVer, such as `26.10.12`; a suffix needs a hyphen (`26.10.12-a`), or the mod manager registry skips the release.
2. Commit and push to `main`.
3. Run `tools/release.sh` (needs the [GitHub CLI](https://cli.github.com/), logged in with `gh auth login`). It builds every plugin in Release against your local game, tags the version, and publishes a GitHub release with every DLL listed in `registry/packages/` plus `MadiLib.xml` for plugin authors. It refuses to run with uncommitted changes, off `main`, or when the tag already exists. `tools/release.sh --dry-run` only builds and lists the files.

The release notes start with the game versions it supports, which the mod manager registry reads (releases without it inherit the last release's). By default that's the local game's version as `a.b.c.x`, read from `Sprocket_Data/globalgamemanagers`; pass `--game` for another range, such as `tools/release.sh --game ">=0.2.55.5"`:

```html
<!-- sp-compat {"hamish.sprocket": ["0.2.55.x"]} -->
```

Every plugin shares the release tag as its version.

## Mod manager registry

`registry/packages/madisavage/` holds this repo's entries for the [SprocketModManager registry](https://github.com/furryaxw/SprocketModManager/blob/registry/CONTRIBUTING.en.md). This mirror the registry's paths: copy them into `packages/madisavage/` on its `registry` branch and open a pull request. The registry reads versions and DLLs from this repo's releases, so only update the entries when their metadata changes. Dependencies on MadiLib accept any version (`"version": "*"`); the plugins themselves refuse to load against a MadiLib older than they are, so the entries don't change per release. If a MadiLib release breaks older plugins, add a dependency rule with a `when` for the plugin versions that need the new MadiLib.
