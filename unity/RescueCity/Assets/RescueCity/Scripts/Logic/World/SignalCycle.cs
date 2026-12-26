namespace RescueCity.World
{
    /// <summary>
    /// Global synchronized traffic-signal cycle (port of traffic.ts SignalCycle):
    /// N-S green, yellow, all-red, then E-W green, yellow, all-red.
    /// </summary>
    public sealed class SignalCycle
    {
        public const float Green = 13f;
        public const float Yellow = 3f;
        public const float AllRed = 1.5f;
        public const float Half = Green + Yellow + AllRed;
        public const float Cycle = 2f * Half;

        public float t;

        public void Update(float dt) => t = ((t + dt) % Cycle + Cycle) % Cycle;

        /// <summary>0 = red, 1 = yellow, 2 = green.</summary>
        public int State(bool eastWest)
        {
            float x = t;
            if (eastWest) x = (x + Half) % Cycle;
            if (x < Green) return 2;
            if (x < Green + Yellow) return 1;
            return 0;
        }
    }
}
