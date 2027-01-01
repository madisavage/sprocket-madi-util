# Changelog

## Unreleased (since 26.11.15)

All plugins need this release's MadiLib. Vehicles saved with 26.11.15 load as before.

### New

- **Composite designer** (composite): a window, opened from the Composite section, that plans a whole stack layer by layer, each layer with its own material and depth. Besides plates and air gaps there are **Chevron** and **Blinds** layers. It shows a cross-section, the stack's RHA equivalent and its mass, and keeps stacks as presets.
- **ERA** (rounds, highExplosive, subcaliber): explosive reactive armour. Put an ERA explosive between two steel plates, and a penetrator that sets it off is cut by the plates as they fly apart. HEAT jets take the full effect (**ERA strength**), long rods up to a share of it (**ERA share**, default 0.3) and only from a thick front plate. Each tile works once a battle, then comes off the vehicle. Full-bore shells set tiles off but are unaffected.
- **Era expansion**: three ERA explosives: Sensitive (1982), Insensitive (1985), Low Collateral (2005). They differ in how much penetration sets them off.
- **ERA tiles** (composite): in the designer, **Add ERA tile** adds a tile's layers, and **Build tiles** covers the selected faces with whole tiles, following curved plates. **Level rows** keeps rows at one height, and **Chevrons** builds tiles in pairs that meet at a ridge.
- **Tandem charge** (highExplosive): a HEAT option, from 1985. A precursor charge sets off the first ERA tile in the way, for 10% of the round's penetration (**Tandem cost**).
- **Repeat window** (madiUtil, default Ctrl+Shift+R): copies the selected parts into a row or grid, flat or following the surface they sit on. One undo removes them all.
- **Year dropdown** (madiUtil): a setting to turn off the designer's year list and get the game's era dropdown back.

### Changed

- **Composite's Axis** now defaults to **Face normals** (was Y).
- **NERA**: plates up to 3 mm apart, measured square to the plate, count as touching (was 2 mm along the shot's path).
- **Logging**: new **Log hit parts** option (rounds), off by default. **Log NERA** (subcaliber) logs ERA tiles too.

### Fixed

- Composite's plates stacked along **Face normals** now line up where faces meet. At corners where one side was split into several faces, they could sit up to twice too deep.
- HEAT jets keep the right penetration through plates that touch with no gap between them.
- The designer no longer hangs on the loading screen when the last vehicle's file was deleted (madiUtil).
- stagedAmmo no longer logs a warning when a gun without a loader is destroyed.

## 26.11.15 (since 26.11.11)

All plugins now need MadiLib 26.11.15 or later. Vehicles saved with 26.11.11 load as before.

### New

- **fireControl** (new plugin): a **Rangefinder** dropdown (None, Stereoscopic, Laser) and a **Default elevation** field in the cannon panel. Press **Range** (default T) to range the point under the crosshair, and the gun rises by the superelevation the loaded round needs at that range. Stereoscopic takes 4 s and gets less accurate with range; laser takes 0.3 s and is exact. **Raise gun** / **Lower gun** (mouse wheel) adjust by hand, **Reset elevation** (Alt+T) clears it. A HUD panel shows range and mils.
- **NERA** (rounds, highExplosive, subcaliber): non-explosive reactive armour. Give the middle plate of a steel/interlayer/steel sandwich a NERA material, leave a gap behind it, and angled hits lose penetration. HEAT jets take the full effect (**NERA strength**), long rods take a share (**NERA share**, default 0.2). APDS and full-bore shells are unaffected. The armour view's simulator counts it.
- **Era expansion**: three NERA interlayer materials: Rubber (1979), Polyurethane (1985), Elastomer (1995).
- **Beam-riding guidance** (guidedMunitions): a third **Guidance** option next to None and SACLOS. It needs no wire, but the round is lost if it strays more than 5 m from the beam after its first 200 m.
- **Historical availability**: the cannon panel only lists round types and guidance the vehicle's year has reached. Defaults: APHE 1914, HEAT 1942, Sabot 1944, HESH 1945, long-rod sabot 1960, depleted uranium 1978, SACLOS 1966, beam riding 1981. Rounds that already use something too new keep it and show a **Too new** row. Turn it off with MadiLib's **Historical availability** setting.
- **Missing parts** (madiUtil): a vehicle with parts from a mod you've removed now loads without them, where the game used to refuse the whole vehicle. A `name.blueprint.bak` copy is kept the first time, so reinstalling the mod and restoring it brings the parts back.

### Changed

- **AI round choice**: the AI rates its rounds at the range of the enemy it's aiming at (within 15°), counting drag and any rocket motor, instead of at the muzzle. Its gunner also leads by the round's mean speed to that enemy, so rockets are no longer overled at close range.
- **Rockets** (rocketPropelled): rounds with a motor drag **Body drag** times more than a shell (default 4), so they cruise near a steady speed and slow quickly after burnout. Burnout velocity and range readouts now count drag.
- **Guided rounds** (guidedMunitions): fins add weight as well as drag (**Fin weight**, default 0.25 calibers per g of **Max turn**), shown in a new **Guidance weight** readout. SACLOS rounds are held to **Max wire speed** (default 300 m/s) while the wire pays out. **Hits at** now counts drag. Max turn, wire length and response now make a real difference in flight.
- **Logging**: new **Log shells** (rounds), **Log bursts** (APHE), **Log NERA** (subcaliber) and **Log flights** (rocketPropelled) options, all off by default. AI logs include the target's range.

### Fixed

- Composite's stacked plates no longer produce NaN geometry from bad face normals, or from selected faces pointing opposite ways (this now shows an error instead).
- Hits are matched to their round by projectile type, not by nudged shell mass.
- Hydropneumatic suspension and hull aim work on vehicles with more than one track per side.
- stagedAmmo's loader works with more than 64 racks.
- Rounds saved by older versions in the shell slot move to the cannon when loaded.
- Fixed one of the MelonLoader IL2CPP errors.
- Hooks that fail now log what went wrong once and fall back to the game's behaviour. Before, some failed silently.
- Many smaller fixes across fireControl, guidedMunitions, rocketPropelled, stabilizer, stagedAmmo and highExplosive.
