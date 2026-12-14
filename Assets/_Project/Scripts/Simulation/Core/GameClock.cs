namespace HeroTown.Simulation
{
    /// <summary>1 real minute = 1 game hour, i.e. one game minute per real second (tunable).</summary>
    public sealed class GameClock
    {
        public const int MinutesPerDay = 24 * 60;

        public double TotalMinutes { get; private set; }
        public float GameMinutesPerRealSecond { get; set; } = 1f;
        public bool Paused { get; set; }

        public GameClock(double startMinutes = 8 * 60)
        {
            TotalMinutes = startMinutes;
        }

        /// <summary>Sets the time outright (loading a save).</summary>
        internal void SetTime(double totalMinutes) => TotalMinutes = totalMinutes;

        public int Day => 1 + (int)(TotalMinutes / MinutesPerDay);
        public int Hour => (int)(TotalMinutes % MinutesPerDay) / 60;
        public int Minute => (int)(TotalMinutes % 60);

        /// <summary>Advances the clock; returns elapsed game hours.</summary>
        public float Advance(float realSeconds)
        {
            if (Paused || realSeconds <= 0f) return 0f;
            float minutes = realSeconds * GameMinutesPerRealSecond;
            TotalMinutes += minutes;
            return minutes / 60f;
        }

        public override string ToString() => $"Day {Day}  {Hour:00}:{Minute:00}";
    }
}
