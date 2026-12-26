# Vehicles (RescueCity.Vehicles)

Arcade driving, the eight vehicle models, lights/siren/ladder visuals and the vehicle factory.

## Using it from other streams

```csharp
var factory = GameServices.Get<IVehicleFactory>();
IVehicle car = factory.Spawn(VehicleModel.Sedan, pos, heading);   // paint optional (civilians)
car.Driver = DriverKind.AI;                                        // DriverKind.None = parked (brakes held)
car.Controls = new VehicleControls { throttle = 1, steer = -0.3f }; // steer: -1 left .. 1 right
car.SirenOn = true;                 // service vehicles only (police, fire truck, ambulance)
car.TireHealth = 0;                 // spike strips: less grip and top speed
car.Impacted += (v, strength, point) => { };   // every collision except the ground (also GameEvents.Impact)
factory.Despawn(car);               // civilians are pooled, service vehicles destroyed
```

- The three station vehicles are spawned by `VehiclesInstaller` (Order 100) at `IWorldQuery.StationVehicleSpot(role)`,
  `Persistent = true`, with a "Get in the police car / fire truck / ambulance" interactable (on foot, radius length/2+2)
  that calls `IPlayer.EnterVehicle`. The interactables follow `IInteractionRegistry` replacements automatically.
- `((VehicleFactory)factory).RespawnServiceVehicle(role)` puts a service vehicle back at its station (it refuses while the
  player drives it). `ServiceVehicle(role)` returns the current one.
- `Vehicle` (the component behind `IVehicle`) also exposes `Horn` (state only, for Audio), `HeadlightsOverride`,
  `HeadlightsOn`, `BrakeLightsOn`, `ReverseLightsOn`, `SirenRedLit`, `SirenBlueLit`. Fire trucks implement `IFireTruck`
  (ladder yaw any angle, pitch 0..1.25 rad, extension 0..1, `LadderTip` reach ~22 m, `HoseMount`, `LadderDeployed`).
- Headlights switch on automatically while driven at night (before 6:48 / after 19:18) or when `IGameState.Rain > 0.35`.
- Physics: non-kinematic Rigidbody on layer `Vehicle` (10), box collider from the spec, no gravity (ride height follows
  the `Ground` layer via raycast, falling back to `IWorldQuery.GroundHeight`), X/Z rotation frozen so vehicles can never
  tip over. The pure `CarBody` model (ported from the prototype's carBody.ts) sets the velocity every FixedUpdate.

## Art: setting up a catalog prefab

Fill the catalog slots `vehicle/sedan`, `vehicle/hatch`, `vehicle/van`, `vehicle/pickup`, `vehicle/bus`,
`vehicle/police`, `vehicle/firetruck`, `vehicle/ambulance`. When a slot is empty a procedural placeholder is built.

Orientation and scale: meters, **+Z forward, +Y up**, pivot on the ground at the centre of the footprint. Match the
footprint in `VehicleSpecs` (e.g. sedan 4.5 x 1.9 m, bus 12 x 2.55 m, fire truck 8.8 x 2.5 m) – physics uses the spec
size, not the mesh. Colliders inside the prefab are disabled.

Name children like this (case-insensitive) or add a `VehicleRig` component and assign the fields yourself:

| Child name | Purpose |
|---|---|
| `Body` | Everything that rolls/pitches with the suspension. Optional – created automatically. |
| `Wheel_FL`, `Wheel_FR`, `Wheel_RL`, `Wheel_RR` (+ `Wheel_RL2`, `Wheel_RR2` for tandem axles) | Spin around local X, front wheels (`Wheel_F*`) steer around Y. Pivot at the hub. They are re-parented out of `Body`. Set `VehicleRig.wheelRadius`. |
| `Headlights` | Lamp renderers (all renderers below it). |
| `BrakeLights` | Tail lamps: dim with headlights, bright when braking. |
| `ReverseLights` | On while reversing. |
| `Siren_Red`, `Siren_Blue` | Light-bar lenses for the two flash groups (service vehicles). Several objects may share the prefix (`Siren_Red_Front`, ...). |
| `Lightbar` | Where the two real siren point lights are placed (optional). |
| `LadderPivot` | Fire truck turntable: yaws around local Y, pitches around local X; the ladder lies along local +Z at rest. |
| `LadderFly1..3` | Telescoping sections (children of the previous section) sliding along +Z by `ladderFlyTravel` (default 5.2 m) each. Without them the pivot is scaled along Z instead. |
| `LadderTip` | Child of the last section at the very end of the ladder (used for `IFireTruck.LadderTip`). |
| `HoseMount` | Where the fire hose connects. |

Lamp materials: URP/Lit with **Emission enabled** (emission colour black). The vehicle drives `_EmissionColor` per
renderer through a MaterialPropertyBlock (headlights warm white, brake/siren red, siren blue). Civilian paint: materials
whose name contains `Paint` get `_BaseColor` tinted with the requested colour.

## Dev scene

`Assets/RescueCity/Dev/Vehicles/VehiclesDev.unity` (rebuild with
`RescueCity.EditorTools.SceneBuilder.BuildDevScene("Vehicles", "Vehicles")`). It builds grey blocks for the whole stub
city plus a walled test arena east of the city, and a dev driver (editor only):
WASD/arrows drive, Space handbrake, Q siren, H horn, 1-8 switch model, T flat tyres, L headlights, N night,
R reset, Tab jump into the next station vehicle, fire-truck ladder Z/X yaw, C/V pitch, B/G extend.
Gamepad: left stick, triggers, A handbrake, Y siren, d-pad switches model.
