<p align="center">
  <img src="art/N-Body-Eclipse-512.png" width="128" alt="A violet flight path around a silver crescent">
</p>

# SFS N-Body

**By Tropsz** · Spaceflight Simulator for Windows (Steam) · Built against **1.6.00.24**

Plan a gravity assist, follow the purple trajectory and watch the remaining Δv as you burn. SFS N-Body models the gravitational pull of multiple bodies on your spacecraft. You can also enable mutual gravity for planets and moons.

[**Download the mod**](https://github.com/Tropsz/SFS-NBody/releases/latest) · [Guia em português](README.pt-BR.md) · [Report a bug](https://github.com/Tropsz/SFS-NBody/issues)

## Install

1. Download **SFSNBody-0.8.8.zip** under **Assets** on the [release page](https://github.com/Tropsz/SFS-NBody/releases/tag/v0.8.8).
2. In the SFS main menu, open **Mod Loader → Open Mods Folder**. Close the game.
3. Extract the `SFSNBody` folder into `Mods`. When updating, replace the previous copy.
4. Start the game, check that **SFS N-Body** is enabled and press **F8** in flight.

```text
Mods/
└── SFSNBody/
    ├── SFSNBody.dll
    └── NBodyIcon.png
```

The PNG is the icon for the Mod Loader. Both files work offline. GitHub's automatic **Source code** downloads are for building the mod yourself.

## Plan your first flight

- **Map view** lets you select the reference body and switch frames. Use **F7** to edit how far the prediction runs. Click the purple curve to use **Timewarp Here**.
- **Orbit Maneuver** finds departure windows and transfer plans. Choose a parking orbit, then add destinations in order. You can revisit a planet and plan flybys, captures or landings where available.
- **Route** compares mission costs and flight times. Set a custom post-departure Δv limit if needed. A difficult route can keep searching until you cancel.
- **Maneuver** shows the selected burn. Turn on **Map guide** to see its direction and the planned transfer. **Back** hides the guide. **Resume mission** reopens the saved plan for that world.

## Reading the launch corridor

Zoom in on the departure body's parking orbit with **Departure** selected. The dark band with bright edges covers possible burn locations for the remaining launch times. The white arrow shows the planned thrust direction.

| Map cue | Meaning |
| --- | --- |
| Purple line | The ship's predicted trajectory |
| Blue dashes | Planned flight path |
| Pale blue tick | Departure point for the current time |
| Green tick | The current position and velocity meet the parking-orbit alignment checks |

For green alignment, position error must be below 0.25% of orbital radius and velocity-vector error below 1% of circular speed. The band has a minimum visible width. Use the tick to judge timing. Long burns and gravitational perturbations can still require corrections.

The departure meter listens throughout the launch window, including on **Route** and with the panel minimized. On an early or late start more than two minutes from the planned burn, a matching parking state can update the departure time. If the ship is off course, **Δv +** shows measured expenditure and **~** marks estimated remaining Δv. Sideways thrust consumes fuel without reducing the prograde requirement.

## Experimental features

**Dynamic bodies** changes planetary motion. Try it in a separate test world first. Some custom packs use decorative layers or unstable initial orbits. Those layers may be excluded and some bodies may fall back to the game's original motion. The planner estimates transfer geometry, so verify the predicted encounter after each burn.

## Build and test

Use PowerShell with a .NET SDK and a local Steam installation of Spaceflight Simulator. The script references the game's own managed libraries. They are not distributed here.

```powershell
.\Build.ps1
.\Build.ps1 -Test
.\Build.ps1 -TestPacks
```

For a different game location, pass `-GameDir "D:\Games\Spaceflight Simulator Game"`. The compiled DLL and icon appear in `SFSNBody\`. The tests run outside Unity. They cover orbital calculations, transfer planning, maneuver tracking and compatibility with locally installed planet packs. In-game rendering and live engine callbacks require a flight test.

If you [open an issue](https://github.com/Tropsz/SFS-NBody/issues/new), include the SFS and mod versions, planet pack, warp speed and steps to reproduce the problem. Remove personal paths from any logs you share.

Independent community mod for Spaceflight Simulator.
