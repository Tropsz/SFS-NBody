<p align="center">
  <img src="SFSNBody/art/N-Body-Eclipse-512.png" width="128" alt="A violet flight path around a silver crescent">
</p>

# SFS N-Body

**By Tropsz** · Spaceflight Simulator for Windows (Steam) · Built against **1.6.00.24**

SFS N-Body simulates how multiple bodies pull on your spacecraft. Plan gravity assists, follow the purple trajectory and track remaining Δv during burns. Enable **Dynamic bodies** to let planets and moons influence each other’s orbits.

[**Download 0.8.10 (test release)**](https://github.com/Tropsz/SFS-NBody/releases/download/v0.8.10/SFSNBody-0.8.10.zip) · [Guia em português](SFSNBody/README.pt-BR.md) · [Report a bug](https://github.com/Tropsz/SFS-NBody/issues)

## Install

1. Download **SFSNBody-0.8.10.zip** under **Assets** on the [test release page](https://github.com/Tropsz/SFS-NBody/releases/tag/v0.8.10).
2. In the SFS main menu, open **Mod Loader → Open Mods Folder**. Close the game.
3. Extract the `SFSNBody` folder into `Mods`. When updating, replace the previous copy.
4. Start the game, check that **SFS N-Body** is enabled and press **F8** in flight.

```text
Mods/
└── SFSNBody/
    ├── SFSNBody.dll
    └── NBodyIcon.png
```

Keep the DLL and icon together. Both work offline. The **Source code** archives are for developers.

## Plan your first flight

- **Map view** lets you switch reference bodies and frames. Press **F7** to adjust prediction length. Click the purple curve for **Timewarp Here**.
- **Orbit Maneuver** finds launch windows. Choose a parking orbit, then list your destinations in order. You can revisit planets and plan flybys, captures or landings.
- **Route** compares Δv and flight time. You can limit post-departure Δv or cancel a long search.
- In **Maneuver**, enable **Map guide** to see the burn direction and transfer. **Back** hides the guide. **Resume mission** restores your saved plan.

## Reading the launch corridor

Select **Departure**, turn on **Map guide** and zoom in on the dashed blue path. The faint gray corridor follows the planned route through departure, transfer and approach. The white arrow shows thrust direction.

| Map cue | Meaning |
| --- | --- |
| Purple line | The ship's predicted trajectory |
| Blue dashes | Planned flight path |
| Green tick | The estimated correction fits your remaining Δv budget |
| Amber tick | You’re inside the corridor, but a correction within budget could not be confirmed |

The corridor narrows as you spend spare Δv. If all of it is reserved for later burns, only the dashed guide remains. Timing and velocity matter too. Check the purple prediction after each burn.

The Δv meter works throughout the launch window, even on **Route** or with the panel minimized. For burns more than two minutes early or late, the plan can adjust to your actual departure time when the ship is aligned. If you’re off course, **Δv +** shows Δv spent and **~** marks the estimated Δv remaining.

## Experimental features

Try **Dynamic bodies** in a separate world first. Some custom packs have decorative layers or unstable orbits. The mod may skip those layers or restore the original motion of affected bodies. Check the predicted encounter after each burn.

## Build and test

Run these commands in PowerShell from the repository root. The build uses the .NET SDK and the game libraries from your Steam installation.

```powershell
.\SFSNBody\Build.ps1
.\SFSNBody\Build.ps1 -Test
.\SFSNBody\Build.ps1 -TestPacks
```

For a custom install, pass `-GameDir "D:\Games\Spaceflight Simulator Game"`. The DLL and icon appear in `SFSNBody\bin\SFSNBody`. Tests cover orbital calculations, planning, burn tracking and local planet packs. Check rendering and engine behavior in flight.

When [reporting a bug](https://github.com/Tropsz/SFS-NBody/issues/new), include the game and mod versions, planet pack, warp speed and steps to reproduce it. Remove personal paths from logs.

Independent community mod for Spaceflight Simulator.
