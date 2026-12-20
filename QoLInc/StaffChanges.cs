using System.Collections.Generic;

namespace QoLInc
{
    internal static class StaffChanges
    {
        // Called only after a fresh roster check and explicit confirmation.
        public static bool Apply(StaffWindow window, ActorManager manager, StaffPlan plan)
        {
            HashSet<Actor> known = null;
            if (plan.Hires > 0)
                known = new HashSet<Actor>(manager.GetAwaitingDict().Keys);

            foreach (StaffRow row in plan.Rows)
            {
                foreach (KeyValuePair<Actor, int> move in row.Moves)
                {
                    Actor actor = move.Key;
                    SetHours(actor, move.Value);
                    // Do not remove a worker from a car or bus en route.
                    if (!actor.isActiveAndEnabled && manager.GetArriveTime(actor).HasValue &&
                        !manager.ReadyForBus.Contains(actor))
                        SchedulePickup(manager, actor);
                }
                foreach (int hour in row.Hires)
                    if (!Hire(window, manager, row, plan.Group, hour, known))
                        return false;
            }
            return true;
        }

        private static void SetHours(Actor actor, int hour)
        {
            actor.StaffOn = hour;
            actor.StaffOff = (hour + actor.GetStaffHours()) % 24;
            CalendarWindow.ScheduleRefresh = true;
        }

        private static bool Hire(StaffWindow window, ActorManager manager, StaffRow row,
            string group, int hour, HashSet<Actor> known)
        {
            // EmployActor queues the hire synchronously. Actor.Start registers
            // it in Staff later, so Staff.Last() could be somebody else.
            window.EmployActor(row.HireCode);
            Actor hire = null;
            foreach (Actor actor in manager.GetAwaitingDict().Keys)
            {
                if (known.Contains(actor))
                    continue;
                if (hire != null || actor.AItype != row.Type || actor.OnCall)
                    return false;
                hire = actor;
            }
            if (hire == null)
                return false;
            known.Add(hire);
            if (group != null)
                hire.AssignedRoomGroups.Add(group);
            SetHours(hire, hour);
            SchedulePickup(manager, hire);
            return true;
        }

        private static void SchedulePickup(ActorManager manager, Actor actor)
        {
            // Use the native hiring rule for both moves and new hires: if
            // today's pickup minute passed but work has not started, go now.
            SDateTime now = SDateTime.Now();
            int minute = manager.GetArriveTime(actor).Value.Minute;
            int day = now.Day + (actor.StaffOn <= now.Hour ? 1 : 0);
            SDateTime trip = new SDateTime(minute, actor.StaffOn - 1, day, now.Month, now.Year);
            manager.AddToAwaiting(actor, trip, true);
        }
    }
}
