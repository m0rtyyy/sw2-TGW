# Grab (The Grab Weapon)

A [SwiftlyS2](https://swiftlys2.net/) plugin for Counter-Strike 2 that gives you a **gravity gun**: with the grab weapon in hand, hold right click while aiming at a player or physics object and it will float following your crosshair. You can pull it closer or push it away while holding it.

## Features

- Grab **living players** and **physics objects** (props, dropped weapons, ragdolls, chickens...).
- Adjust the hold distance on the fly (pull closer / push away).
- The gravity weapon **cannot shoot** while grab mode is active (primary attack is blocked and any damage it could deal is nullified as a safety net), so it can't be abused to kill.
- Per-player translations (English and Spanish included) — each player sees messages in their game language.
- Fully configurable: weapon, distances, speeds, grabbable entity types, permission and chat prefix.
- Optional permission gating to restrict it to admins.

## Usage

1. Type `/grab` (or `!grab`) in chat → grab mode is enabled and you receive the gravity weapon (Zeus by default).
2. With the weapon in hand:
   - **Hold right click (Mouse2)**: grabs whatever you are aiming at. Release to drop it.
   - **Hold E**: pulls the target closer.
   - **Hold R**: pushes it away.
3. Type `/grab` again to disable the mode.

Weapons carried by a player cannot be grabbed — only dropped ones.

> Note: the commands `+grab` / `-grab` / `+acercar` / `+alejar` also exist in case your client forwards unknown binds to the server, but CS2 usually doesn't forward them — use the weapon mode via `/grab` instead.

## Installation

1. Install [SwiftlyS2](https://github.com/swiftly-solution/swiftlys2) on your CS2 server.
2. Download `Grab.zip` from the [latest release](../../releases/latest) (or build it yourself, see below).
3. Extract it into `game/csgo/addons/swiftlys2/plugins/`.
4. Restart the server or load the plugin from the server console.

## Configuration

The config file is auto-generated on first load at `addons/swiftlys2/configs/plugins/Grab/config.jsonc` and reloads on change.

| Option | Default | Description |
| --- | --- | --- |
| `ArmaGrab` | `weapon_taser` | Weapon that acts as the gravity gun. |
| `DistanciaMaxima` | `1500` | Maximum grab range (units). |
| `DistanciaMinima` | `80` | Minimum distance the target can be pulled to. |
| `VelocidadAjuste` | `8` | Units per tick while holding E / R. |
| `PasoAjuste` | `50` | Units per press of the standalone `acercar` / `alejar` commands. |
| `OffsetVertical` | `35` | Vertical drop relative to the crosshair when holding players (keeps them centered on screen). |
| `RadioBusqueda` | `60` | Radius around the crosshair line used to detect small objects (dropped weapons). |
| `AgarrarJugadores` | `true` | Allow grabbing players. |
| `AgarrarObjetos` | `true` | Allow grabbing physics objects. |
| `PrefijosObjetos` | `["prop_physics", "prop_ragdoll", "weapon_", "item_", "chicken"]` | Entity name prefixes that count as grabbable objects. |
| `Permiso` | `""` | Permission required to use grab. Empty = everyone can use it. |
| `Prefijo` | `[Grab]` | Chat message prefix. |

> To restrict it to admins, set e.g. `"Permiso": "grab.use"` and assign that permission through the SwiftlyS2 permission system.

## Translations

Translation files live in `resources/translations/`:

- `en.jsonc` — English (default / fallback)
- `es.jsonc` — Spanish

To add another language, copy `en.jsonc` to the corresponding language code (e.g. `fr.jsonc`) and translate the values. Players automatically receive messages in their game language; unsupported languages fall back to English.

## Building from source

Requires the [.NET 10.0 SDK](https://dotnet.microsoft.com/download).

```
dotnet publish -c Release
```

The release-ready zip is generated at `build/Grab.zip`.

## Credits

Made by **m0rtyyy!!** with [SwiftlyS2](https://github.com/swiftly-solution/swiftlys2).
