# Working on Rescue City (humans and agents)

## Layout
```
unity/RescueCity/Assets/RescueCity/
  Scripts/Logic/       RescueCity.Logic      engine-free rules (city, roads, missions, fire, progression) – unit tested
  Scripts/Contracts/   RescueCity.Contracts  interfaces between systems, GameServices, GameEvents, PrefabCatalog, stubs
  Scripts/Bootstrap/   RescueCity.Bootstrap  composition root (GameBootstrap, GameStateService)
  Scripts/<Area>/      RescueCity.<Area>     one assembly per workstream (World, Vehicles, Player, UI, AI, Missions, Look, Audio, Fire)
  Editor/              RescueCity.Editor     SceneBuilder, BuildScript, CatalogTools
  Dev/<Area>/          private Dev scene + test prefabs per workstream
  Resources/RescueCity/PrefabCatalog.asset   asset slots (CatalogKeys)
  Tests/EditMode, Tests/PlayMode             shared test assemblies (areas may add their own test asmdefs)
tools/test.ps1, tools/build.ps1              test / Windows IL2CPP build (live Editor if open, else batch mode)
```

## Rules
1. **Own your folders.** Only edit `Scripts/<YourArea>/`, `Dev/<YourArea>/` and your area's tests. `Logic/`, `Contracts/`, `Bootstrap/`, `Editor/` and `Scenes/` belong to the integrator: ask for changes, don't make them.
2. **Plug in with an installer, never by editing scenes.** Add a class implementing `IGameInstaller` (public parameterless ctor + `[UnityEngine.Scripting.Preserve]`). Create your objects under `context.Root` and `GameServices.Register<IYourContract>(impl)` to replace the stub. Suggested `Order`: World 0, Vehicles 100, Player 200, AI 300, Missions 400, UI 500, Look 600, Audio 700.
3. **Scenes are generated.** `Main.unity` comes from `SceneBuilder.BuildMain()`. For your Dev scene call `SceneBuilder.BuildDevScene("<Area>", "<YourInstallerNameFragment>")` – only your installers (plus stubs) run there.
4. **New asmdef?** Reference `RescueCity.Logic` and `RescueCity.Contracts` (never another area's assembly – talk through contracts), and add the assembly name to `Assets/RescueCity/link.xml`.
5. **Assets** are requested through `PrefabCatalog.Instance.Instantiate(CatalogKeys.X, …)`; when it returns null, build a tidy placeholder. Never hard-reference third-party asset paths from code.
6. **Child safety:** no weapons, no blood, nobody gets hurt (pedestrians always dodge / are pushed clear), friendly dialog, no data collection, no online services.
7. **Done means:** your tests pass (`./tools/test.ps1`), your Dev scene runs with zero console errors, `./tools/build.ps1` still succeeds.

## Git workflow
- One worktree + branch per workstream: `git worktree add ../rescue-city-wt/<area> -b agent/<area>` (each worktree is its own Unity project copy; one Editor per worktree).
- Commit and push your branch after every milestone where tests pass: `git push -u origin agent/<area>`.
- The integrator merges into `main` after running the full suite and a Windows build.
- Commit messages: imperative summary line, body explaining why; include the `Co-authored-by: Copilot` trailer for agent commits.

## Unity CLI cheat sheet (run from the project folder or pass `--project-path`)
```
unity open .                                   # open the Editor for this project
unity status --until-ready --project-path .    # wait until it can be driven
unity command script recompile                 # then poll: unity command script recompile_status
unity command console status                   # errors / warnings count
unity command script eval "return 1+1;"        # run C# in the Editor
unity command package add --name <pkg> --confirm
```
Boolean parameters are bare flags (`--confirm`, `--async-tests`), not `--confirm true`.
