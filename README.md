# Foothold

A KSP 1.12 mod about founding colonies on other worlds: bases built from [Kerbal Konstructs](https://github.com/GER-Space/Kerbal-Konstructs) statics on a hex grid, with habitats, mines, greenhouses, refineries and workshops, and real KK launch sites that build vessels from the colony's ship parts.

**Work in progress.** This is the core framework (roadmap phase 2): colonies, buildings, the grid, the resource stock and the simulation. There are no models, no construction and no UI yet.

## Requirements

- KSP 1.12.x
- Kerbal Konstructs, `Dev` branch or newer (uses `API.OnStaticPlaced`, `API.OnStaticRemoved`, `StaticInstance.ModelName`)
- Community Resource Pack (the resources of the example buildings)

## How it works

- **Colony:** the buildings of one KK group. It's founded when a core building is placed; the group center is cell (0, 0) of the colony's grid.
- **Grid:** flat-top hexagons with a 10 m edge (about 17 m across). A building covers a disk of cells: radius 0 = 1 cell, 1 = 7, 2 = 19, 3 = 37.
- **Connections:** buildings work when they're connected to a core: their footprints touch, directly or through road and tunnel pieces (one-cell buildings; roads and tunnels count the same).
- **Resources:** one stock per colony, limited by the storage of its working buildings.
- **Simulation:** mines, recipes and the colonists' food run all the time, also in the background, and catch up after loading a game. Mines produce by the abundance of the planet's resource map at their spot (the planet must be scanned); the ground never runs out.
- **Outposts:** terrain work and decoration without a colony, e.g. a dirt runway with lights next to the pyramid. An outpost is a KK group without a core: no stock, no colonists, no simulation. Decoration is a building definition with `requiresColony = false`; levelled ground is a terrain work (a square, or a strip along a heading) made of KK map decals with the flat height map. A runway like this is decoration only, not a launch site.
- **Buildings** are configs: `FOOTHOLD_BUILDING` nodes map a KK model to a footprint, storage, recipes and mines. See `GameData/Foothold/Buildings/Buildings.cfg`.

## Building

```bash
./build.sh                  # Release build, copy GameData into KSP
./build.sh -b feature/x     # fetch and switch to a branch first
./build.sh --help
```

The KSP folder comes from `--ksp-root`, the `KSPRoot` environment variable, or `C:\Steam\SteamApps\common\Kerbal Space Program`. Kerbal Konstructs must be installed there (the build references its DLL).

## License

MIT, see `LICENSE`.
