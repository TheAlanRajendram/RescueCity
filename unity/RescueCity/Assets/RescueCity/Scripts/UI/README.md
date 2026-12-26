# Rescue City UI (`RescueCity.UI`)

UI Toolkit front end installed by `UiInstaller` (order 500). One `UIDocument` (`RescueCityUI`) holds the HUD, minimap,
big map, dialog box and menus; styles live in `Assets/RescueCity/UI/Resources/RescueCity/UI/RescueCity.uss`.

## Conventions for other streams

- **HUD** – get it with `GameServices.Get<IHud>()`.
  - Call `SetObjective`, `SetVehicle`, `SetDispatch` and `SetPrompt` every frame or on change; repeated identical values are cheap.
    `SetObjective(null)` / `SetDispatch(null)` / `SetPrompt(null)` hide them. Text supports `<b>`, `<color=#hex>` and `<br>`.
  - `SetPrompt(text, actionName)` takes a **Controls action name** (`"Interact"`, `"Use"`, `"Accept"`, …); the key/button
    glyph follows the last used device and any key rebinding.
  - XP, rank-up and unlock feedback come **only** from `IGameState.AwardXp` (GameEvents → toast / "RANK UP!" banner).
    Don't call `Toast`/`Banner` for them yourself. Mission results are **not** bannered automatically: the Missions
    stream calls `IHud.Banner("MISSION PASSED", …)` / `Banner("MISSION FAILED", …, fail: true)`.
  - The role panel and clock refresh themselves from `IGameState`/`IPlayer` (on XP, `RoleChanged` and entering Play).
    `SetRole`/`SetClock` still work and override for a moment.
- **Dialog** – `await GameServices.Get<IDialog>().Show(speaker, text, choices)` returns the 0-based choice. Calls made
  while a dialog is open are queued. It sets `IGameState.Mode = Dialog` and restores the previous mode.
- **Markers / GPS** – the minimap and big map draw `IMarkerService.All` (objective icons, `MarkerStyle.Area` circles) and
  route to `IMarkerService.GpsTarget`. Use a short ASCII `MarkerSpec.icon` ("!", "P", "★"); emoji are replaced by "!".
  The big map adds its own waypoint marker (purple ★, `gps = true`) and removes it when the player arrives.
- **Modes and time** – `Time.timeScale` is **0 while the mode is Pause, Dialog or Map** (1 otherwise). Gameplay can rely
  on scaled time stopping; UI-like code that must keep animating should use unscaled time. The UI frees the mouse cursor
  in Title/Pause/Map/Dialog and restores the previous lock state when Play resumes.
- **Settings** – `ISettingsService` persists `GameSettings` as JSON in PlayerPrefs (`RescueCity.Settings.v1`) and raises
  `Changed`. The UI applies quality level, `AudioListener.volume` (master) and keyboard binding overrides on the shared
  Controls asset; Audio (music/SFX), Player (look sensitivity, invert Y) and Look streams read the rest.
- **Input** – the UI uses `Resources/RescueCity/Controls` (`Gameplay/Pause`, `Gameplay/Map`, `UI/*`) and falls back to an
  identical code-built asset when it is missing. It creates an `EventSystem` + `InputSystemUIInputModule` if none exists.
- **Dev scenes** – the title screen only appears in the full game and in the UI Dev scene; other Dev scenes that include
  `"Ui"` auto-start a game (set `UiInstaller.ForceTitleInDevScenes` to override).
