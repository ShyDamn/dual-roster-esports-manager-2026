using DualRoster.MapRotation;

var today = new DateTime(2027, 7, 1);
var maps = new[] { 0, 1, 2, 3, 4, 5, 7 };
var supported = Enumerable.Range(0, 9).ToArray();
var plan = RotationPlan.TryCreate(today, maps, supported, 4, 8)!;
Check(plan.Effective == today.AddDays(14), "fourteen days' notice");
Check(plan.After.SequenceEqual(new[] { 0, 1, 2, 3, 8, 5, 7 }), "a single map replaces its predecessor");
Check(RotationPlan.TryCreate(today, maps, supported, 4, 7) == null, "cannot add an already active map");
Check(RotationPlan.TryCreate(today, maps, supported, 6, 8) == null, "cannot remove an inactive map");
Check(RotationPlan.TryCreate(today, maps, supported, 4, 90) == null, "cannot add a map the build lacks");
Check(RotationPlan.TryCreate(today, new[] { 0, 1, 2, 3, 4, 4, 7 }, supported, 4, 8) == null, "a pool contains seven distinct maps");
Check(!plan.IsEffective(today.AddDays(13)) && plan.IsEffective(today.AddDays(14)), "activation starts on the announced date");
Check(plan.UsesPreviousPool(today.AddDays(10), today.AddDays(20)), "a tournament underway retains its pool");
Check(!plan.UsesPreviousPool(today.AddDays(14), today.AddDays(20)), "a later tournament uses the new pool");
Check(plan.BookingOpen(today.AddDays(27)) && !plan.BookingOpen(today.AddDays(28)), "booking closes two weeks after rotation");
var camp = MapCamp.Book("main", plan.Incoming, today, 7_000);
Check(!camp.Covers(today) && camp.Covers(today.AddDays(1)) && camp.Covers(today.AddDays(7)) &&
    !camp.Covers(today.AddDays(8)), "seven scheduled sessions starting tomorrow");
var session = camp.PlanSession(today.AddDays(1), 60)!;
camp = camp.Record(session);
Check(camp.Sessions.Length == 1 && session.MasteryAfter > 60, "one focused session raises mastery");
Check(camp.Record(session).Sessions.Length == 1, "repeating a session leaves the same progress");
Check(camp.PlanSession(today.AddDays(1), 80) == session, "retry grants the same absolute result");
Check(camp.PlanSession(today.AddDays(8), 80) == null, "an expired camp cannot train");
Check(camp.PlanSession(today.AddDays(2), 99.99f)!.MasteryAfter == 100f, "progress stays inside native mastery scale");
Check(camp.PlanSession(today.AddDays(2), float.NaN) == null, "reject a corrupt native score");
Console.WriteLine("MAP ROTATION CHECKS PASSED");

static void Check(bool pass, string label)
{
    if (!pass) throw new InvalidOperationException(label);
    Console.WriteLine("PASS " + label);
}
