using System.Collections.Generic;
using RescueCity.Contracts;
using RescueCity.Core;
using UnityEngine;
using static RescueCity.Missions.Content.MissionHelpers;

namespace RescueCity.Missions.Content
{
    /// <summary>Ambulance missions: timed patient pickup + comfort-scored drive to City Hospital.</summary>
    public static class MedicMissions
    {
        static readonly (string says, string reply)[] Patients =
        {
            ("Ouch! I twisted my ankle playing football.", "Don't worry, we'll get you to the hospital to check it!"),
            ("I feel dizzy... I forgot to drink water in the sun.", "Let's get you somewhere cool. Here's some water!"),
            ("I fell off my scooter and hurt my wrist.", "Brave kid! We'll have a doctor look at it."),
            ("My tummy hurts a lot...", "We'll take you to the doctor right away."),
            ("I slipped on a wet step and bumped my knee.", "Let's put a bandage on it and see the doctor."),
        };

        public static List<MissionStep<MissionRuntime>> MedicSteps(Rng rng, float[] comfortOut, bool relaxed)
        {
            var (spot, normal, _) = PickSidewalkSpot(rng, 220f, 600f, b => !b.hasSpecial);
            var info = rng.Pick(Patients);
            var world = GameServices.Get<IWorldQuery>();
            var drop = world.StationEntrance(Role.Medic).position - new Vector3(0f, 0f, 9f);
            GameObject patient = null, friend = null;
            float comfort = 100f;
            float lastSpeed = 0f;
            float lastImpactToast = 0f;
            System.Action<IVehicle, float, Vector3> onImpact = null;
            IVehicle hooked = null;

            float Softer() => GameServices.Get<IGameState>().Progress.HasUnlock("medic_suspension") ? 0.5f : 1f;
            float toPatientDist = Vector3.Distance(spot, GameServices.TryGet<IPlayer>(out var pl0) ? pl0.Position : Vector3.zero);

            return new List<MissionStep<MissionRuntime>>
            {
                Instant("medic-setup", c =>
                {
                    float h = Mathf.Atan2(normal.x, normal.z);
                    patient = SpawnNpc(c.Scope, spot, h, rng.Chance(0.4), new Color(0.22f, 0.72f, 0.52f), 0);
                    friend = SpawnNpc(c.Scope, spot + new Vector3(normal.z * 1.5f, 0f, -normal.x * 1.5f), h, false, new Color(0.88f, 0.52f, 0.22f), 1);
                    SetNpcWave(friend);
                    c.Scope.Add(() =>
                    {
                        if (hooked != null && onImpact != null) hooked.Impacted -= onImpact;
                        c.ClearHud();
                    });
                }),
                GetInVehicle(Role.Medic),
                DriveTo("drive-patient", () => $"Hurry to the patient at {Where(spot)}!", spot + normal * 6f, 20f,
                    RoleColor(Role.Medic), "H", Role.Medic, relaxed ? null : Mathf.Round(toPatientDist / 11f + 48f)),
                TalkTo("help", "Get out and help the patient", "Help the patient", () => patient.transform.position, async () =>
                {
                    var dialog = GameServices.Get<IDialog>();
                    await dialog.Show("Patient", info.says, new[] { info.reply });
                    await dialog.Show("Patient", "Thank you! I feel better already knowing you're here.", new[] { "Let's get you into the ambulance." });
                    patient.SetActive(false);
                    GameEvents.RaiseToast("The patient is safely inside the ambulance.", ToastKind.Good);
                }, RoleColor(Role.Medic)),
                GetInVehicle(Role.Medic),
                new MissionStep<MissionRuntime>("to-hospital", "Drive gently to the City Hospital - bumps upset your patient!")
                {
                    enter = (c, r) =>
                    {
                        comfort = 100f;
                        comfortOut[0] = 100f;
                        c.Scope.AddMarker(new MarkerSpec { position = drop, color = RoleColor(Role.Medic), icon = "H", radius = 5.5f });
                        var pl = GameServices.Get<IPlayer>();
                        if (pl.InVehicle)
                        {
                            hooked = pl.Vehicle;
                            lastSpeed = hooked.ForwardSpeed;
                            onImpact = (_, strength, __) =>
                            {
                                comfort = Mathf.Max(0f, comfort - strength * 2.5f * Softer());
                                if (strength > 5f && Time.unscaledTime - lastImpactToast > 2f)
                                {
                                    lastImpactToast = Time.unscaledTime;
                                    GameEvents.RaiseToast("Careful! Drive smoothly for the patient.", ToastKind.Warn);
                                }
                            };
                            hooked.Impacted += onImpact;
                        }
                        if (!relaxed) r.StartTimer(Mathf.Round(Vector3.Distance(pl.Position, drop) / 10f + 55f));
                    },
                    update = (c, dt, _) =>
                    {
                        var pl = GameServices.Get<IPlayer>();
                        if (pl.InVehicle && pl.Vehicle.IsService && pl.Vehicle.ServiceRole == Role.Medic)
                        {
                            float jerk = Mathf.Abs(pl.Vehicle.ForwardSpeed - lastSpeed) / Mathf.Max(dt, 0.01f);
                            lastSpeed = pl.Vehicle.ForwardSpeed;
                            if (jerk > 18f) comfort = Mathf.Max(0f, comfort - (jerk - 18f) * dt * 0.6f * Softer());
                        }
                        comfortOut[0] = comfort;
                        var col = comfort > 66f ? new Color(0.24f, 0.86f, 0.52f) : comfort > 33f ? new Color(1f, 0.7f, 0.12f) : new Color(1f, 0.29f, 0.17f);
                        c.SetHud($"Patient comfort: {Mathf.RoundToInt(comfort)}%", comfort / 100f, col);
                        if (pl.InVehicle && pl.Vehicle.IsService && pl.Vehicle.ServiceRole == Role.Medic &&
                            Vector2.Distance(new Vector2(pl.Position.x, pl.Position.z), new Vector2(drop.x, drop.z)) < 14f && pl.Vehicle.SpeedKmh < 7f)
                            return StepResult.Done;
                        return StepResult.Continue;
                    },
                    exit = (c, r) =>
                    {
                        r.StopTimer();
                        c.ClearHud();
                        if (hooked != null && onImpact != null) { hooked.Impacted -= onImpact; hooked = null; }
                    },
                },
                Instant("handover", __ =>
                {
                    FireAndForget(GameServices.Get<IDialog>().Show("Nurse", "Thank you! We'll take great care of your patient. Great driving!", new[] { "Glad to help!" }));
                }),
            };
        }

        public static MissionDef<MissionRuntime> CreateTransport(int seed, bool story = false)
        {
            var rng = new Rng(seed);
            var comfort = new float[] { 100f };
            return new MissionDef<MissionRuntime>
            {
                id = story ? "story-3" : "medic-transport",
                title = story ? "Helping Hands" : "Patient Transport",
                role = Role.Medic,
                xp = story ? 220 : 160,
                story = story,
                steps = MedicSteps(rng, comfort, story),
                bonuses = _ => new List<Bonus> { new Bonus(Mathf.RoundToInt(comfort[0] / 100f * 80f), $"Smooth ride ({Mathf.RoundToInt(comfort[0])}% comfort)") },
            };
        }
    }
}
