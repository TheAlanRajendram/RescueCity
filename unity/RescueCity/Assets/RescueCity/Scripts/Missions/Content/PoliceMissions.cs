using System;
using System.Collections.Generic;
using RescueCity.Bootstrap;
using RescueCity.Contracts;
using RescueCity.Core;
using RescueCity.World;
using UnityEngine;
using UnityEngine.InputSystem;
using static RescueCity.Missions.Content.MissionHelpers;

namespace RescueCity.Missions.Content
{
    /// <summary>Updates the police radar readout on the HUD while driving the police car.</summary>
    public sealed class PoliceRadarHud : MonoBehaviour
    {
        float _next;

        void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.2f;
            if (!GameServices.TryGet<IPlayer>(out var pl) || !pl.InVehicle || !pl.Vehicle.IsService || pl.Vehicle.ServiceRole != Role.Police)
            {
                if (VehicleHudFeeder.Radar != null) VehicleHudFeeder.Radar = null;
                return;
            }
            if (!GameServices.TryGet<ITrafficService>(out var traffic)) return;

            var myPos = pl.Vehicle.Transform.position;
            var fwd = pl.Vehicle.Transform.forward;
            IVehicle best = null;
            float bestD = 75f;
            for (int i = 0; i < traffic.Vehicles.Count; i++)
            {
                var o = traffic.Vehicles[i];
                if (o == null || o == pl.Vehicle || !o.Transform) continue;
                var d = o.Transform.position - myPos;
                float ahead = d.x * fwd.x + d.z * fwd.z;
                if (ahead < 3f || ahead > bestD) continue;
                float lat = Mathf.Abs(d.x * fwd.z - d.z * fwd.x);
                if (lat > 5.5f) continue;
                best = o;
                bestD = ahead;
            }
            if (best == null) VehicleHudFeeder.Radar = "Radar: --";
            else
            {
                int kmh = Mathf.RoundToInt(best.SpeedKmh);
                VehicleHudFeeder.Radar = kmh > 55 ? $"Radar: {kmh} km/h SPEEDING!" : $"Radar: {kmh} km/h OK";
            }
        }
    }

    /// <summary>Police missions: Pursuit (bump / spike strips), Speed Patrol (radar / pull over / ticket), Lost &amp; Found.</summary>
    public static class PoliceMissions
    {
        sealed class SpikeStrip
        {
            public GameObject go;
            public float life;
        }

        public static List<MissionStep<MissionRuntime>> PursuitSteps(Rng rng, bool[] statsSpikesHit, int[] statsBumps)
        {
            IVehicle suspect = null;
            GameObject driver = null;
            float will = 100f;
            float lost = 0f;
            float stopped = 0f;
            int spikesLeft = 2;
            var spikes = new List<SpikeStrip>();
            InputAction spikesKey = null;
            Action<IVehicle, float, Vector3> onImpact = null;

            return new List<MissionStep<MissionRuntime>>
            {
                GetInVehicle(Role.Police),
                Instant("spawn-suspect", c =>
                {
                    var traffic = GameServices.Get<ITrafficService>();
                    var pl = GameServices.Get<IPlayer>();
                    var gs = GameServices.Get<IGameState>();
                    spikesLeft = gs.Progress.HasUnlock("police_spikes") ? 4 : 2;
                    var paint = rng.Pick(new[] { new Color(0.84f, 0.18f, 0.13f), new Color(0.95f, 0.76f, 0.18f), new Color(0.45f, 0.25f, 0.65f) });
                    suspect = traffic.SpawnSpecial(pl.Position, 100f, 220f, TrafficMode.Flee, VehicleModel.Sedan, paint);
                    if (suspect != null)
                    {
                        suspect.Tag = "suspect";
                        c.Scope.AddMarker(new MarkerSpec { position = suspect.Transform.position, follow = suspect.Transform, color = new Color(1f, 0.23f, 0.23f), icon = "!", radius = 3f });
                        onImpact = (_, strength, __) =>
                        {
                            if (strength > 2.5f)
                            {
                                will -= strength * 5f;
                                statsBumps[0]++;
                            }
                        };
                        suspect.Impacted += onImpact;
                        c.Scope.Add(() =>
                        {
                            if (suspect != null && suspect.Transform)
                            {
                                if (onImpact != null) suspect.Impacted -= onImpact;
                                traffic.Release(suspect);
                            }
                            foreach (var sp in spikes) if (sp.go) UnityEngine.Object.Destroy(sp.go);
                            spikes.Clear();
                            VehicleHudFeeder.Tools = null;
                        });
                        GameEvents.RaiseRadio($"All units: a car is speeding near {Where(suspect.Transform.position)}!");
                        GameEvents.RaiseSound(UiSound.Radio);
                    }
                    var asset = Resources.Load<InputActionAsset>("RescueCity/Controls");
                    spikesKey = asset?.FindActionMap("Gameplay", false)?.FindAction("Spikes", false);
                }),
                new MissionStep<MissionRuntime>("chase", "Stop the speeding car! Bump it or press G to drop spike strips ahead.")
                {
                    enter = (_, __) => { will = 100f; lost = 0f; stopped = 0f; },
                    update = (c, dt, _) =>
                    {
                        if (suspect == null || !suspect.Transform) return StepResult.Fail("Suspect vehicle was lost");
                        var pl = GameServices.Get<IPlayer>();
                        var traffic = GameServices.Get<ITrafficService>();
                        float d = Vector3.Distance(suspect.Transform.position, pl.Position);
                        if (d > 340f) lost += dt;
                        else lost = Mathf.Max(0f, lost - dt * 2f);
                        if (lost > 12f) return StepResult.Fail("The speeding car got away");

                        if (pl.InVehicle && pl.Vehicle.IsService && pl.Vehicle.ServiceRole == Role.Police)
                        {
                            VehicleHudFeeder.Tools = new[] { $"Spikes x{spikesLeft} [G]" };
                            if (spikesKey != null && spikesKey.WasPressedThisFrame() && spikesLeft > 0)
                            {
                                Vector3 at = traffic.PredictAhead(suspect, 35f);
                                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                                go.name = "SpikeStrip";
                                go.transform.SetPositionAndRotation(new Vector3(at.x, 0.08f, at.z), suspect.Transform.rotation);
                                go.transform.localScale = new Vector3(6.8f, 0.14f, 0.7f);
                                UnityEngine.Object.Destroy(go.GetComponent<Collider>());
                                var r = go.GetComponent<Renderer>();
                                if (r) r.material.color = new Color(0.24f, 0.24f, 0.28f);
                                spikes.Add(new SpikeStrip { go = go, life = 25f });
                                spikesLeft--;
                                GameEvents.RaiseToast($"Spike strip placed ahead! ({spikesLeft} left)", ToastKind.Info);
                            }
                        }

                        for (int i = spikes.Count - 1; i >= 0; i--)
                        {
                            var sp = spikes[i];
                            sp.life -= dt;
                            if (sp.go && Vector2.Distance(new Vector2(suspect.Transform.position.x, suspect.Transform.position.z), new Vector2(sp.go.transform.position.x, sp.go.transform.position.z)) < 3.8f)
                            {
                                suspect.TireHealth = 0.12f;
                                will -= 40f;
                                statsSpikesHit[0] = true;
                                GameEvents.RaiseToast("Got them! The suspect's tyres are flat!", ToastKind.Good);
                                sp.life = 0f;
                            }
                            if (sp.life <= 0f)
                            {
                                if (sp.go) UnityEngine.Object.Destroy(sp.go);
                                spikes.RemoveAt(i);
                            }
                        }

                        if (suspect.TireHealth < 0.5f) will -= dt * 7f;
                        if (suspect.SpeedKmh < 5f && d < 25f) stopped += dt;
                        else stopped = Mathf.Max(0f, stopped - dt);

                        c.SetHud(lost > 0f ? $"Don't lose them! {Mathf.CeilToInt(12f - lost)}s" : $"Distance: {Mathf.RoundToInt(d)} m",
                            Mathf.Clamp01(will / 100f), new Color(1f, 0.35f, 0.18f));

                        if (will <= 0f || stopped > 2.5f)
                        {
                            traffic.SetMode(suspect, TrafficMode.Surrendered);
                            c.ClearHud();
                            GameEvents.RaiseToast("The driver gives up!", ToastKind.Good);
                            return StepResult.Done;
                        }
                        return StepResult.Continue;
                    },
                },
                Instant("spawn-driver", c =>
                {
                    var pos = suspect.Transform.position - suspect.Transform.right * 2.2f;
                    driver = SpawnNpc(c.Scope, new Vector3(pos.x, 0.16f, pos.z), WorldMath.RotationToHeading(suspect.Transform.rotation));
                    SetNpcWave(driver);
                }),
                TalkTo("arrest", "Walk up to the driver and talk to them", "Talk to the driver",
                    () => driver ? driver.transform.position : Vector3.zero,
                    async () =>
                    {
                        var dialog = GameServices.Get<IDialog>();
                        await dialog.Show("Driver", "Okay, okay! I'm sorry, officer. I was in a hurry and drove way too fast...",
                            new[] { "Speeding is dangerous! Let's keep everyone safe.", "Someone could have been hurt. Here is a big ticket." });
                        await dialog.Show("Driver", "You're right. I'll drive slowly from now on. Promise!", new[] { "Thank you for being honest." });
                        GameEvents.RaiseSound(UiSound.Ticket);
                    }),
            };
        }

        public static MissionDef<MissionRuntime> CreatePursuit(int seed)
        {
            var rng = new Rng(seed);
            var spikesHit = new bool[1];
            var bumps = new int[1];
            return new MissionDef<MissionRuntime>
            {
                id = "police-pursuit",
                title = "Stop the Speeder!",
                role = Role.Police,
                xp = 160,
                steps = PursuitSteps(rng, spikesHit, bumps),
                bonuses = _ => new List<Bonus>
                {
                    new Bonus(spikesHit[0] ? 40 : 0, "Spike strip pro"),
                    new Bonus(bumps[0] <= 2 ? 30 : 0, "Clean stop"),
                },
            };
        }

        public static MissionDef<MissionRuntime> CreatePatrol(int seed, bool story = false)
        {
            var rng = new Rng(seed);
            IVehicle speeder = null;
            float still = 0f;
            var steps = new List<MissionStep<MissionRuntime>> { GetInVehicle(Role.Police) };
            if (story)
            {
                steps.Add(new MissionStep<MissionRuntime>("tutorial-siren", "Drive with WASD. Press Q to turn on your siren!")
                {
                    update = (_, __, ___) =>
                    {
                        var pl = GameServices.Get<IPlayer>();
                        return pl.InVehicle && pl.Vehicle.IsService && pl.Vehicle.SirenOn ? StepResult.Done : StepResult.Continue;
                    },
                    exit = (_, __) => GameEvents.RaiseToast("Great! Cars pull over when they hear your siren.", ToastKind.Good),
                });
            }
            steps.Add(Instant("spawn-speeder", c =>
            {
                var traffic = GameServices.Get<ITrafficService>();
                var pl = GameServices.Get<IPlayer>();
                speeder = traffic.SpawnSpecial(pl.Position, 120f, 240f, TrafficMode.Normal, rng.Pick(new[] { VehicleModel.Hatch, VehicleModel.Sedan, VehicleModel.Pickup }));
                if (speeder != null)
                {
                    speeder.Tag = "speeder";
                    c.Scope.AddMarker(new MarkerSpec { position = speeder.Transform.position, follow = speeder.Transform, color = new Color(1f, 0.7f, 0.12f), icon = "!", radius = 3f });
                    c.Scope.Add(() => { if (speeder != null && speeder.Transform) traffic.Release(speeder); });
                    GameEvents.RaiseToast($"A car is driving too fast near {Where(speeder.Transform.position)}.", ToastKind.Info);
                    GameEvents.RaiseSound(UiSound.Radio);
                }
            }));
            steps.Add(new MissionStep<MissionRuntime>("catch-up", "Catch up with the speeding car (follow the GPS).")
            {
                update = (c, __, ___) =>
                {
                    if (speeder == null || !speeder.Transform) return StepResult.Fail("The speeding car left the city");
                    float d = Vector3.Distance(speeder.Transform.position, GameServices.Get<IPlayer>().Position);
                    c.SetHud($"Distance: {Mathf.RoundToInt(d)} m");
                    if (d > 520f) return StepResult.Fail("The speeding car drove away");
                    return d < 45f ? StepResult.Done : StepResult.Continue;
                },
            });
            steps.Add(new MissionStep<MissionRuntime>("pull-over", "Get behind the car and turn on your siren (Q) to pull it over.")
            {
                update = (c, __, ___) =>
                {
                    if (speeder == null || !speeder.Transform) return StepResult.Fail("The speeding car left the city");
                    var pl = GameServices.Get<IPlayer>();
                    float d = Vector3.Distance(speeder.Transform.position, pl.Position);
                    c.SetHud($"Distance: {Mathf.RoundToInt(d)} m");
                    if (pl.InVehicle && pl.Vehicle.IsService && pl.Vehicle.SirenOn && d < 36f)
                    {
                        GameServices.Get<ITrafficService>().PullOver(speeder);
                        speeder.Tag = "pulledOver";
                        GameEvents.RaiseToast("The driver is pulling over.", ToastKind.Info);
                        return StepResult.Done;
                    }
                    return StepResult.Continue;
                },
            });
            steps.Add(new MissionStep<MissionRuntime>("wait-stop", "Wait for the car to stop at the side of the road.")
            {
                enter = (_, __) => still = 0f,
                update = (c, dt, _) =>
                {
                    if (speeder == null || !speeder.Transform) return StepResult.Fail("The car left");
                    if (speeder.SpeedKmh < 4f) still += dt;
                    else still = 0f;
                    if (still > 0.8f)
                    {
                        GameServices.Get<ITrafficService>().SetMode(speeder, TrafficMode.Surrendered);
                        c.ClearHud();
                        return StepResult.Done;
                    }
                    return StepResult.Continue;
                },
            });
            steps.Add(TalkTo("ticket", "Get out and walk to the driver's window", "Talk to the driver",
                () => speeder != null && speeder.Transform ? speeder.Transform.position - speeder.Transform.right * 1.8f : Vector3.zero,
                async () =>
                {
                    int kmh = rng.Int(72, 85);
                    var dialog = GameServices.Get<IDialog>();
                    int pick = await dialog.Show("Driver", "Hello officer! Um... was I going a little too fast?",
                        new[] { $"Yes! {kmh} km/h in a 50 zone. Here is a ticket.", "Yes, just a warning this time. Please slow down!" });
                    GameEvents.RaiseSound(UiSound.Ticket);
                    await dialog.Show("Driver", pick == 0 ? "Oh no... You're right. I'll be more careful!" : "Thank you, officer! I'll drive slowly from now on.", new[] { "Drive safely!" });
                }));

            return new MissionDef<MissionRuntime>
            {
                id = story ? "story-1" : "police-patrol",
                title = story ? "First Day on the Job" : "Speed Patrol",
                role = Role.Police,
                xp = story ? 200 : 120,
                story = story,
                steps = steps,
            };
        }

        public static MissionDef<MissionRuntime> CreateLostAndFound(int seed)
        {
            var rng = new Rng(seed);
            var options = new[]
            {
                (name: "Mia", child: true, who: "her mom", clue: "She loves ducks - check near the pond!"),
                (name: "Leo", child: true, who: "his dad", clue: "He was chasing butterflies near the trees."),
                (name: "Grandpa Joe", child: false, who: "his granddaughter", clue: "He likes feeding birds on a quiet bench."),
            };
            var info = rng.Pick(options);
            var world = GameServices.Get<IWorldQuery>();
            var parks = world.City.blocks.FindAll(b => b.district == District.Park);
            var park = parks.Count > 0 ? rng.Pick(parks) : world.City.blocks[0];
            var meet = new Vector3(park.cx + rng.Range(-18f, 18f), 0.16f, park.z0 + 1.6f);
            var target = new Vector3(park.cx + rng.Range(-22f, 22f), 0.16f, park.cz + rng.Range(-16f, 22f));
            if (park.hasPond && Vector2.Distance(new Vector2(target.x, target.z), new Vector2(park.pond.x, park.pond.z)) < park.pond.r + 3f)
                target = new Vector3(park.x0 + 14f, 0.16f, park.cz);

            GameObject parent = null, lost = null;
            bool following = false;

            return new MissionDef<MissionRuntime>
            {
                id = "police-lost",
                title = $"Find {info.name}!",
                role = Role.Police,
                xp = 170,
                steps = new List<MissionStep<MissionRuntime>>
                {
                    Instant("spawn", c =>
                    {
                        parent = SpawnNpc(c.Scope, meet, Mathf.PI, false, new Color(0.9f, 0.3f, 0.25f), 0);
                        lost = SpawnNpc(c.Scope, target, rng.Range(0f, 6.28f), info.child, new Color(0.2f, 0.65f, 0.9f), 1);
                        SetNpcWave(parent);
                    }),
                    DriveTo("go", () => $"Go to {Where(meet)} to meet {info.who}", meet, 28f, RoleColor(Role.Police), "P"),
                    TalkTo("talk-parent", $"Talk to {info.who}", $"Talk to {info.who}", () => parent.transform.position, async () =>
                    {
                        await GameServices.Get<IDialog>().Show("Family", $"Officer, please help! {info.name} wandered off in the park. {info.clue}",
                            new[] { $"Don't worry, I'll find {info.name}!" });
                    }),
                    new MissionStep<MissionRuntime>("search", $"Search the park on foot to find {info.name}")
                    {
                        enter = (c, _) =>
                        {
                            c.Scope.AddMarker(new MarkerSpec { position = target + new Vector3(rng.Range(-10f, 10f), 0f, rng.Range(-10f, 10f)), color = RoleColor(Role.Police), radius = 32f, style = MarkerStyle.Area, gps = false });
                            GameEvents.RaiseToast("Look inside the blue circle on your map!", ToastKind.Info);
                        },
                        update = (_, __, ___) =>
                        {
                            var pl = GameServices.Get<IPlayer>();
                            if (Vector3.Distance(lost.transform.position, pl.Position) < 14f)
                            {
                                SetNpcWave(lost);
                                return StepResult.Done;
                            }
                            return StepResult.Continue;
                        },
                    },
                    TalkTo("found", $"You found {info.name}! Go say hello", $"Talk to {info.name}", () => lost.transform.position, async () =>
                    {
                        await GameServices.Get<IDialog>().Show(info.name, info.child ? "I got lost watching the ducks!" : "Oh my, all these paths look the same.",
                            new[] { "It's okay! Let's walk back together." });
                        following = true;
                    }),
                    new MissionStep<MissionRuntime>("return", $"Walk {info.name} back to {info.who}")
                    {
                        enter = (c, _) => c.Scope.AddMarker(new MarkerSpec { position = parent.transform.position, color = new Color(0.24f, 0.86f, 0.52f), icon = "H", radius = 2.5f }),
                        update = (_, dt, __) =>
                        {
                            var pl = GameServices.Get<IPlayer>();
                            if (following && lost)
                            {
                                var d = pl.Position - lost.transform.position;
                                d.y = 0f;
                                float dist = d.magnitude;
                                if (dist > 2.2f)
                                {
                                    float sp = Mathf.Min(6.5f, dist * 1.4f);
                                    lost.transform.position += d.normalized * (sp * dt);
                                    lost.transform.rotation = Quaternion.Slerp(lost.transform.rotation, Quaternion.LookRotation(d.normalized), dt * 8f);
                                    SetNpcSpeed(lost, sp);
                                }
                                else SetNpcSpeed(lost, 0f);
                            }
                            return Vector3.Distance(lost.transform.position, parent.transform.position) < 5.5f ? StepResult.Done : StepResult.Continue;
                        },
                    },
                    Instant("reunion", __ =>
                    {
                        SetNpcSpeed(lost, 0f);
                        SetNpcWave(parent);
                        FireAndForget(GameServices.Get<IDialog>().Show("Family", $"{info.name}! Thank you so much, officer!", new[] { "Happy to help!" }));
                    }),
                },
            };
        }
    }
}
