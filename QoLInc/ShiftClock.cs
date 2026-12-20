namespace QoLInc
{
    // All times except teamStart are absolute game minutes, not real-world dates.
    internal static class ShiftClock
    {
        public const int Hours = 8;
        private const int Shift = Hours * 60;
        public const int Day = 3 * Shift;

        // The game fills cars by team and DATE, regardless of departure hour.
        // While a pickup is imminent, keep later trips off today's passenger
        // list. Restore their true date as soon as the earlier cohort departs.
        public static int Dispatch(int now, int first, int trip)
        {
            if (first - now <= 120 && trip / Day == now / Day && trip - now > 180)
                return trip + Day;
            return trip;
        }

        public static int StartHour(int teamStart, int index)
        {
            return (teamStart + (index % 3) * Hours) % 24;
        }

        public static bool DeferredByGame(int left, int queued, int teamStart)
        {
            // A new night shift can be more than a day after yesterday's
            // departure. Only native start times can denote extra days off.
            int lead = (teamStart * 60 - queued % Day + Day) % Day;
            return left > 0 && queued - left > Day && lead <= 4 * 60;
        }

        public static int Retime(int now, int queued, int teamStart, int index)
        {
            // Vanilla schedules travel up to four hours before work. The queue
            // may already contain one of our shifts, including after a reload.
            int lead = (teamStart * 60 - queued % Shift + Shift) % Shift;
            if (lead > 4 * 60 || queued - now > Day || now - queued > 4 * 60)
                return queued;

            int target = StartHour(teamStart, index) * 60 - lead;
            if ((queued - target) % Day == 0)
                return queued; // Never push an already-due arrival into tomorrow.

            int wait = (target - now % Day + 2 * Day) % Day;
            return now + wait;
        }
    }
}
