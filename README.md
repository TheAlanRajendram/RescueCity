# Rescue City

A kid-friendly (under 15) open-world game where **you are the good guy**: drive the police car, the fire truck and the ambulance, answer dispatch calls, put out fires, rescue cats from trees and get patients to hospital safely.

No weapons, no blood, nobody ever gets hurt, and there's no chat, ads, purchases or data collection.

## Repository layout

| Folder | What it is |
|---|---|
| `web-prototype/` | Playable browser prototype (TypeScript + Vite + Babylon.js). Used as the design and logic reference. |
| `unity/` | The main game: Unity 6.7 LTS (URP), Windows desktop. Project in `unity/RescueCity/`. |
| `tools/` | `test.ps1` (EditMode + PlayMode tests) and `build.ps1` (Windows IL2CPP build). |

See [CONTRIBUTING.md](CONTRIBUTING.md) for the project structure, rules and git workflow.

## Web prototype

```powershell
cd web-prototype
npm install
npm run dev        # http://localhost:5173
npm test           # unit tests
npm run build      # production build in dist/
```

## Unity game

- Editor: Unity 6.7 LTS (`6000.7.1f1`) with Windows Build Support (IL2CPP); install via the [Unity CLI](https://docs.unity.com/en-us/unity-cli).
- Open: `unity open unity/RescueCity`
- Test: `./tools/test.ps1` · Build: `./tools/build.ps1` → `unity/RescueCity/Builds/Windows/RescueCity.exe`
- Large binaries (models, textures, audio) are stored with Git LFS (see `.gitattributes`); third-party assets are listed in `unity/THIRD_PARTY.md`.
