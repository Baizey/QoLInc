using System.Collections.Generic;

namespace QoLInc
{
    // Never change a team, active worker, car or employee trait. Only reschedule
    // trips that are still in the game's waiting list.
    internal class Arrivals
    {
        private HashSet<Actor> previous = new HashSet<Actor>();
        private HashSet<Actor> current = new HashSet<Actor>();
        private Dictionary<uint, int> held = new Dictionary<uint, int>();
        private Dictionary<uint, int> nextHeld = new Dictionary<uint, int>();
        private readonly List<KeyValuePair<Actor, int>> trips = new List<KeyValuePair<Actor, int>>();

        public void Save(WriteDictionary data)
        {
            data["Carpools"] = new Dictionary<uint, int>(held);
        }

        public void Load(WriteDictionary data)
        {
            held = new Dictionary<uint, int>(data.Get("Carpools", new Dictionary<uint, int>()));
        }

        public void Sync(ActorManager manager, HashSet<HRManagement> enabled, int now)
        {
            current.Clear();
            nextHeld.Clear();
            foreach (Team team in manager.Teams.Values)
            {
                if (!enabled.Contains(team.HR))
                    continue;
                bool split = team.WorkHours == ShiftClock.Hours;
                if (!split)
                    enabled.Remove(team.HR);
                PlanTeam(manager, team, now, split);
            }

            // Vanilla preserves the old arrival offset even on team transfer.
            foreach (Actor actor in previous)
            {
                if (actor == null || current.Contains(actor))
                    continue;
                Team team = actor.GetTeam();
                if (team != null)
                {
                    int next = Plan(manager, actor, now, team.WorkStart, 0);
                    if (next >= 0)
                        Queue(manager, actor, next);
                }
            }
            HashSet<Actor> old = previous;
            previous = current;
            current = old;
            Dictionary<uint, int> oldHeld = held;
            held = nextHeld;
            nextHeld = oldHeld;
        }

        private void PlanTeam(ActorManager manager, Team team, int now, bool split)
        {
            trips.Clear();
            int first = int.MaxValue;
            List<Actor> roster = team.GetEmployeesDirect();
            for (int i = 0; i < roster.Count; ++i)
            {
                Actor actor = roster[i];
                if (actor == null)
                    continue;
                current.Add(actor);
                int next = Plan(manager, actor, now, team.WorkStart, split ? i : 0);
                if (next < 0)
                    continue;
                trips.Add(new KeyValuePair<Actor, int>(actor, next));
                if (next < first)
                    first = next;
            }
            foreach (KeyValuePair<Actor, int> trip in trips)
            {
                int dispatch = split ? ShiftClock.Dispatch(now, first, trip.Value) : trip.Value;
                // The game shifts queued times by the change in WorkStart on
                // edits and transfers. Match the offset, not the old clock time.
                if (dispatch != trip.Value)
                    nextHeld[trip.Key.DID] = dispatch - team.WorkStart * 60;
                Queue(manager, trip.Key, dispatch);
            }
        }

        private int Plan(ActorManager manager, Actor actor, int now, int start, int index)
        {
            if (actor.AItype != AI.AIType.Employee || actor.isActiveAndEnabled ||
                actor.SpecialState != Actor.HomeState.Default || actor.TakingCourses ||
                actor.employee == null || actor.employee.Dismissed || manager.ReadyForBus.Contains(actor))
                return -1;

            SDateTime? arrival = manager.GetArriveTime(actor);
            if (!arrival.HasValue)
                return -1;
            int queued = arrival.Value.ToInt();
            int offset;
            if (held.TryGetValue(actor.DID, out offset) && offset == queued - start * 60 &&
                queued - now >= ShiftClock.Day)
                queued -= ShiftClock.Day;
            if (ShiftClock.DeferredByGame(actor.DespawnTime.ToInt(), queued, start))
                return -1;
            return ShiftClock.Retime(now, queued, start, index);
        }

        private static void Queue(ActorManager manager, Actor actor, int next)
        {
            if (manager.GetArriveTime(actor).Value.ToInt() != next)
                manager.AddToAwaiting(actor, SDateTime.FromInt(next), true);
        }
    }
}
