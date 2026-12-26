using System;
using System.Collections.Generic;
using RescueCity.Core;

namespace RescueCity.Missions
{
    /// <summary>Result of a step update: keep going, finish the step, fail, or jump.</summary>
    public readonly struct StepResult
    {
        public enum Kind { Continue, Done, Fail, Goto }
        public readonly Kind kind;
        public readonly string arg;

        StepResult(Kind k, string a)
        {
            kind = k;
            arg = a;
        }

        public static readonly StepResult Continue = new StepResult(Kind.Continue, null);
        public static readonly StepResult Done = new StepResult(Kind.Done, null);
        public static StepResult Fail(string reason) => new StepResult(Kind.Fail, reason);
        public static StepResult Goto(string id) => new StepResult(Kind.Goto, id);
    }

    public class MissionStep<C>
    {
        public string id;
        public Func<C, string> objective = _ => "";
        public Action<C, MissionRunner<C>> enter;
        public Func<C, float, MissionRunner<C>, StepResult> update;
        public Action<C, MissionRunner<C>> exit;

        public MissionStep(string id, string objective = "")
        {
            this.id = id;
            this.objective = _ => objective;
        }
    }

    public struct Bonus
    {
        public int xp;
        public string reason;
        public Bonus(int xp, string reason)
        {
            this.xp = xp;
            this.reason = reason;
        }
    }

    public class MissionDef<C>
    {
        public string id;
        public string title;
        public Role role;
        public int xp;
        public bool story;
        public List<MissionStep<C>> steps = new List<MissionStep<C>>();
        public Action<C> cleanup;
        public Func<C, List<Bonus>> bonuses;
    }

    public enum MissionState { Running, Success, Failed }

    /// <summary>Step state machine with optional countdown (port of missionRunner.ts).</summary>
    public class MissionRunner<C>
    {
        public readonly MissionDef<C> def;
        public readonly C ctx;
        public MissionState state = MissionState.Running;
        public string failReason = "";
        public int stepIndex;
        public float elapsed;
        public float stepElapsed;
        public float? timeLeft;
        bool _cleaned;

        public MissionRunner(MissionDef<C> def, C ctx)
        {
            if (def.steps.Count == 0) throw new ArgumentException($"Mission {def.id} has no steps");
            this.def = def;
            this.ctx = ctx;
            EnterStep();
        }

        public MissionStep<C> Step => def.steps[stepIndex];
        public string Objective => state != MissionState.Running ? "" : Step.objective?.Invoke(ctx) ?? "";

        public void StartTimer(float seconds) => timeLeft = seconds;
        public void StopTimer() => timeLeft = null;

        public void Update(float dt)
        {
            if (state != MissionState.Running) return;
            elapsed += dt;
            stepElapsed += dt;
            if (timeLeft.HasValue)
            {
                timeLeft -= dt;
                if (timeLeft <= 0)
                {
                    timeLeft = 0;
                    Fail("Time ran out!");
                    return;
                }
            }
            var res = Step.update?.Invoke(ctx, dt, this) ?? StepResult.Continue;
            if (state != MissionState.Running) return;
            switch (res.kind)
            {
                case StepResult.Kind.Done: Advance(); break;
                case StepResult.Kind.Fail: Fail(res.arg); break;
                case StepResult.Kind.Goto: Goto(res.arg); break;
            }
        }

        public void Advance()
        {
            Step.exit?.Invoke(ctx, this);
            stepIndex++;
            if (stepIndex >= def.steps.Count)
            {
                state = MissionState.Success;
                stepIndex = def.steps.Count - 1;
                Finish();
                return;
            }
            EnterStep();
        }

        public void Goto(string id)
        {
            int idx = def.steps.FindIndex(s => s.id == id);
            if (idx < 0) throw new ArgumentException($"Unknown step {id}");
            Step.exit?.Invoke(ctx, this);
            stepIndex = idx;
            EnterStep();
        }

        public void Fail(string reason)
        {
            if (state != MissionState.Running) return;
            Step.exit?.Invoke(ctx, this);
            state = MissionState.Failed;
            failReason = reason;
            Finish();
        }

        /// <summary>Stops the mission without success/failure bookkeeping.</summary>
        public void Abort()
        {
            if (state == MissionState.Running)
            {
                Step.exit?.Invoke(ctx, this);
                state = MissionState.Failed;
                failReason = "Mission cancelled";
            }
            Finish();
        }

        void EnterStep()
        {
            stepElapsed = 0;
            Step.enter?.Invoke(ctx, this);
        }

        void Finish()
        {
            if (_cleaned) return;
            _cleaned = true;
            def.cleanup?.Invoke(ctx);
        }
    }
}
