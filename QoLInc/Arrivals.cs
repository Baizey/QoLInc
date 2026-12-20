using System.Collections.Generic;

namespace QoLInc
{
    // Shift edits never move employees between teams or interrupt active workers.
    // Only reschedule trips that are still in the game's waiting list.
    internal class Arrivals
    {
        private HashSet<Actor> previous = new HashSet<Actor>();
        private HashSet<Actor> current = new HashSet<Actor>();
        private Dictionary<uint, int> held = new Dictionary<uint, int>();
        private Dictionary<uint, int> nextHeld = new Dictionary<uint, int>();
        private Dictionary<uint, int> deferred = new Dictionary<uint, int>();
        private readonly List<KeyValuePair<Actor, int>> trips = new List<KeyValuePair<Actor, int>>();

        public void Save(WriteDictionary data)
        {
            data["Carpools"] = new Dictionary<uint, int>(held);
            data["Deferred"] = new Dictionary<uint, int>(deferred);
        }

        public void Load(WriteDictionary data)
        {
            held = new Dictionary<uint, int>(data.Get("Carpools", new Dictionary<uint, int>()));
            deferred = new Dictionary<uint, int>(data.Get("Deferred", new Dictionary<uint, int>()));
        }

        public void MoveStart(ActorManager manager, HashSet<HRManagement> enabled, int now, Team team, int step)
        {
            // ChangeWorkStart offsets every queued trip by the raw clock delta
            // (00 -> 23 adds 23 hours). Rephase only regular trips instead.
            int oldStart = team.WorkStart;
            team.WorkStart = (oldStart + step + 24) % 24;
            team.WorkEnd = ShiftClock.StartHour(team.WorkStart, 1);
            Sync(manager, enabled, now, team, oldStart);
        }

        public void Sync(ActorManager manager, HashSet<HRManagement> enabled, int now)
        {
            Sync(manager, enabled, now, null, 0);
        }

        private void Sync(ActorManager manager, HashSet<HRManagement> enabled, int now, Team moved, int oldStart)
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
                PlanTeam(manager, team, now, split, team == moved ? oldStart : team.WorkStart);
            }

            // Vanilla preserves the old arrival offset even on team transfer.
            foreach (Actor actor in previous)
            {
                if (actor == null || current.Contains(actor))
                    continue;
                Team team = actor.GetTeam();
                if (team != null)
                {
                    int next = Plan(manager, actor, now, team.WorkStart, team.WorkStart, 0);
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

        private void PlanTeam(ActorManager manager, Team team, int now, bool split, int sourceStart)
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
                int next = Plan(manager, actor, now, sourceStart, team.WorkStart, split ? i : 0);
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

        private int Plan(ActorManager manager, Actor actor, int now, int sourceStart, int start, int index)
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
            if (held.TryGetValue(actor.DID, out offset) && offset == queued - sourceStart * 60 &&
                queued - now >= ShiftClock.Day)
                queued -= ShiftClock.Day;
            // An extra day off may resemble a normal shift after a clock edit.
            // Protect that exact trip until vanilla schedules a different one.
            int protectedTrip;
            if (deferred.TryGetValue(actor.DID, out protectedTrip))
            {
                if (protectedTrip == queued)
                    return -1;
                deferred.Remove(actor.DID);
            }
            if (ShiftClock.DeferredByGame(actor.DespawnTime.ToInt(), queued, sourceStart) ||
                queued - now > ShiftClock.Day)
            {
                deferred[actor.DID] = queued;
                return -1;
            }
            return ShiftClock.Retime(now, queued, sourceStart, start, index);
        }

        private static void Queue(ActorManager manager, Actor actor, int next)
        {
            if (manager.GetArriveTime(actor).Value.ToInt() != next)
                manager.AddToAwaiting(actor, SDateTime.FromInt(next), true);
        }
    }
}
