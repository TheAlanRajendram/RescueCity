using System.Collections.Generic;
using RescueCity.Contracts;
using RescueCity.Core;
using UnityEngine;
using static RescueCity.Missions.Content.MissionHelpers;

namespace RescueCity.Missions.Content
{
    /// <summary>Registers all dispatch calls and the 4-part story campaign (3 tutorials + Storm Day finale).</summary>
    public sealed class MissionContentInstaller : IGameInstaller
    {
        [UnityEngine.Scripting.Preserve]
        public MissionContentInstaller() { }

        public int Order => 450;

        public void Install(GameContext context)
        {
            var mgr = MissionManager.Instance;
            if (!mgr) return;

            var radarGo = new GameObject("PoliceRadarHud");
            radarGo.transform.SetParent(context.Root, false);
            radarGo.AddComponent<PoliceRadarHud>();

            var rng = new Rng(System.Environment.TickCount);
            int Seed() => rng.Int(1, 1_000_000);

            // Police dispatch calls
            mgr.RegisterCall(Role.Police, () => new DispatchCallSpec
            {
                role = Role.Police,
                title = "Speeding car!",
                body = "A driver is racing through the streets. Stop them safely!",
                create = () => PoliceMissions.CreatePursuit(Seed()),
            });
            mgr.RegisterCall(Role.Police, () => new DispatchCallSpec
            {
                role = Role.Police,
                title = "Speed patrol",
                body = "Neighbours say someone is driving too fast. Pull them over with your siren.",
                create = () => PoliceMissions.CreatePatrol(Seed()),
            });
            mgr.RegisterCall(Role.Police, () => new DispatchCallSpec
            {
                role = Role.Police,
                title = "Lost in the park",
                body = "Someone got lost in a park and their family needs your help.",
                create = () => PoliceMissions.CreateLostAndFound(Seed()),
            });

            // Fire dispatch calls
            mgr.RegisterCall(Role.Fire, () =>
            {
                int s = Seed();
                var b = FireMissions.PickFireBuilding(new Rng(s));
                var (front, _) = BuildingFront(GameServices.Get<IWorldQuery>().City, b);
                return new DispatchCallSpec
                {
                    role = Role.Fire,
                    title = "Building fire!",
                    body = $"Smoke is coming out of a building at {Where(front)}.",
                    create = () => FireMissions.CreateBuildingFire(s, b),
                };
            });
            mgr.RegisterCall(Role.Fire, () => new DispatchCallSpec
            {
                role = Role.Fire,
                title = "Cat up a tree",
                body = "A kitten climbed too high and needs your ladder!",
                create = () => FireMissions.CreateLadderRescue(Seed(), true),
            });
            mgr.RegisterCall(Role.Fire, () => new DispatchCallSpec
            {
                role = Role.Fire,
                title = "Balcony rescue",
                body = "Someone is stuck on a balcony - bring the ladder truck!",
                create = () => FireMissions.CreateLadderRescue(Seed(), false),
            });

            // Ambulance dispatch calls
            mgr.RegisterCall(Role.Medic, () => new DispatchCallSpec
            {
                role = Role.Medic,
                title = "Someone needs help",
                body = "A person got hurt and needs a smooth ride to City Hospital.",
                create = () => MedicMissions.CreateTransport(Seed()),
            });

            // 4-part story campaign (available at the matching station's star marker)
            mgr.RegisterStory(new StoryMissionSpec
            {
                id = "story-1",
                title = "First Day on the Job",
                role = Role.Police,
                description = "Learn to drive your police car and pull over a speeding driver.",
                create = () => PoliceMissions.CreatePatrol(101, true),
            });
            mgr.RegisterStory(new StoryMissionSpec
            {
                id = "story-2",
                title = "Here, Kitty Kitty!",
                role = Role.Fire,
                description = "A cat is stuck in a tree. Rescue it with your fire truck's ladder!",
                create = () => FireMissions.CreateLadderRescue(202, true, true),
            });
            mgr.RegisterStory(new StoryMissionSpec
            {
                id = "story-3",
                title = "Helping Hands",
                role = Role.Medic,
                description = "Pick up a patient and drive them gently to the hospital.",
                create = () => MedicMissions.CreateTransport(303, true),
            });
            mgr.RegisterStory(new StoryMissionSpec
            {
                id = "story-4",
                title = "Storm Day",
                role = Role.Police,
                description = "The grand finale: fire, patient rescue and a chase in a thunderstorm!",
                create = () => CreateStormDay(Seed()),
            });
        }

        static MissionDef<MissionRuntime> CreateStormDay(int seed)
        {
            var rng = new Rng(seed);
            var fireElapsed = new float[1];
            var fireHit = new bool[1];
            var comfort = new float[] { 100f };
            var spikesHit = new bool[1];
            var bumps = new int[1];
            var b = FireMissions.PickFireBuilding(rng, 180f, 580f);

            var steps = new List<MissionStep<MissionRuntime>>();
            steps.Add(Instant("storm-start", c =>
            {
                var gs = GameServices.Get<IGameState>();
                gs.Rain = 1f;
                c.Scope.Add(() => { if (GameServices.TryGet<IGameState>(out var g)) g.Rain = 0f; });
                FireAndForget(GameServices.Get<IDialog>().Show("Chief Rivera",
                    "A big storm is hitting Rescue City! Lightning started a fire, someone needs help, and a car is speeding in the rain. The city needs you!",
                    new[] { "I'm ready!" }));
            }));
            steps.AddRange(FireMissions.BuildingFireSteps(b, fireElapsed, fireHit));
            steps.Add(Instant("storm-2", __ => GameEvents.RaiseToast("Great work! Next: someone slipped in the rain and needs an ambulance!", ToastKind.Good)));
            steps.AddRange(MedicMissions.MedicSteps(rng, comfort, true));
            steps.Add(Instant("storm-3", __ => GameEvents.RaiseToast("Last call: a car is speeding in the storm. Get your police car!", ToastKind.Warn)));
            steps.AddRange(PoliceMissions.PursuitSteps(rng, spikesHit, bumps));
            steps.Add(Instant("storm-end", __ =>
            {
                if (GameServices.TryGet<IGameState>(out var gs)) gs.Rain = 0f;
                FireAndForget(GameServices.Get<IDialog>().Show("Chief Rivera",
                    "The storm is over and everyone is safe thanks to you! You are a true Rescue City Hero!",
                    new[] { "Thank you, Chief!" }));
            }));

            return new MissionDef<MissionRuntime>
            {
                id = "story-4",
                title = "Storm Day",
                role = Role.Police,
                xp = 600,
                story = true,
                steps = steps,
                bonuses = _ => new List<Bonus> { new Bonus(Mathf.RoundToInt(comfort[0] / 100f * 60f), "Smooth ride in the storm") },
            };
        }
    }
}
