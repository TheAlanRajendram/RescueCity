# Rescue City

A kid-friendly (under 15) open-world game where **you are the good guy**: drive the police car, the fire truck and the ambulance, answer dispatch calls, put out fires, rescue cats from trees and get patients to hospital safely.

No weapons, no blood, nobody ever gets hurt, and there's no chat, ads, purchases or data collection.

## Repository layout

| Folder | What it is |
|---|---|
| `web-prototype/` | Playable browser prototype (TypeScript + Vite + Babylon.js). Used as the design and logic reference. |
| `unity/` | The main game: Unity 6 LTS (URP), Windows desktop. `unity/_port/` holds the C# ports of the prototype's core logic until the Unity project is created. |

## Web prototype

```powershell
cd web-prototype
npm install
npm run dev        # http://localhost:5173
npm test           # unit tests
npm run build      # production build in dist/
```

## Unity game

- Editor: Unity 6.7 LTS (`6000.7.1f1`) with Windows Build Support (IL2CPP).
- Tooling: [Unity CLI](https://docs.unity.com/en-us/unity-cli) for builds, tests and editor automation.
- Large binaries (models, textures, audio) are stored with Git LFS (see `.gitattributes`).
