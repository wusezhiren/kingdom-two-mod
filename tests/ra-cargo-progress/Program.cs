using KingdomThreeIslands.Core;
using P = KingdomThreeIslands.Core.RaCargoProgress;

int checks = 0;
void Check(bool value)
{
    if (!value) throw new InvalidOperationException($"Failed check {checks + 1}");
    checks++;
}
void Reject(P value) => Check(!value.Valid);
var ground = P.FromObserved(P.Place.Ground(-10), P.Place.Ground(10), P.Place.Ground(0));
Check(ground.Valid && !ground.AllDelivered);
Check(P.FromObserved(P.Place.Ground(10), P.Place.Ground(-10), P.Place.Ground(0)) == ground);
var groundOrder = P.FromObserved((int)P.Location.Ground, BitConverter.SingleToInt32Bits(10),
    (int)P.Location.Ground, BitConverter.SingleToInt32Bits(-10),
    (int)P.Location.Ground, BitConverter.SingleToInt32Bits(0));
Check(groundOrder == ground);

var carried1 = P.FromObserved(P.Place.Carried(1), P.Place.Ground(10), P.Place.Ground(0));
var carried2 = P.FromObserved(P.Place.Ground(-10), P.Place.Carried(2), P.Place.Ground(0));
Check(ground.AllowsMove(carried1, P.Type.Mirror, P.Place.Ground(-10), P.Place.Carried(1)));
Check(ground.AllowsMove(carried2, P.Type.Mirror, P.Place.Ground(10), P.Place.Carried(2)));
Check(!ground.AllowsMove(carried1, P.Type.Mirror, P.Place.Ground(10), P.Place.Carried(1)));
Check(!ground.AllowsMove(carried2, P.Type.Mirror, P.Place.Ground(-10), P.Place.Carried(2)));
Check(!ground.AllowsMove(carried1, P.Type.Statue, P.Place.Ground(-10), P.Place.Carried(1)));
Check(!ground.AllowsMove(carried1, (P.Type)9, P.Place.Ground(-10), P.Place.Carried(1)));

var delivered1 = P.FromObserved(P.Place.Delivered(1), P.Place.Ground(10), P.Place.Ground(0));
var delivered2 = P.FromObserved(P.Place.Ground(-10), P.Place.Delivered(2), P.Place.Ground(0));
var statueCarried = P.FromObserved(P.Place.Ground(-10), P.Place.Ground(10), P.Place.Carried(2));
var statueDone = P.FromObserved(P.Place.Ground(-10), P.Place.Ground(10), P.Place.Delivered(3));
Check(carried1.AllowsMove(delivered1, P.Type.Mirror, P.Place.Carried(1), P.Place.Delivered(1)));
Check(carried2.AllowsMove(delivered2, P.Type.Mirror, P.Place.Carried(2), P.Place.Delivered(2)));
Check(ground.AllowsMove(statueCarried, P.Type.Statue, P.Place.Ground(0), P.Place.Carried(2)));
Check(statueCarried.AllowsMove(statueDone, P.Type.Statue, P.Place.Carried(2), P.Place.Delivered(3)));
var allDone = P.FromObserved(P.Place.Delivered(1), P.Place.Delivered(2), P.Place.Delivered(3));
Check(allDone.Valid && allDone.AllDelivered);

var droppedMirror = P.FromObserved(P.Place.Ground(40), P.Place.Ground(10), P.Place.Ground(0));
Check(carried1.AllowsMove(droppedMirror, P.Type.Mirror, P.Place.Carried(1), P.Place.Ground(40)));
var droppedStatue = P.FromObserved(P.Place.Ground(-10), P.Place.Ground(10), P.Place.Ground(40));
Check(statueCarried.AllowsMove(droppedStatue, P.Type.Statue, P.Place.Carried(2), P.Place.Ground(40)));

var invalids = new[]
{
    P.FromObserved(P.Place.Ground(1), P.Place.Ground(1), P.Place.Ground(2)),
    P.FromObserved(P.Place.Ground(1), P.Place.Ground(2), P.Place.Ground(2)),
    P.FromObserved(P.Place.Ground(float.NaN), P.Place.Ground(1), P.Place.Ground(2)),
    P.FromObserved(P.Place.Ground(float.PositiveInfinity), P.Place.Ground(1), P.Place.Ground(2)),
    P.FromObserved(new((P.Location)0, 1), P.Place.Ground(1), P.Place.Ground(2)),
    P.FromObserved(P.Place.Carried(0), P.Place.Ground(1), P.Place.Ground(2)),
    P.FromObserved(P.Place.Carried(3), P.Place.Ground(1), P.Place.Ground(2)),
    P.FromObserved(P.Place.Delivered(3), P.Place.Ground(1), P.Place.Ground(2)),
    P.FromObserved(P.Place.Ground(1), P.Place.Delivered(0), P.Place.Ground(2)),
    P.FromObserved(P.Place.Ground(1), P.Place.Ground(2), P.Place.Carried(3)),
    P.FromObserved(P.Place.Ground(1), P.Place.Ground(2), P.Place.Delivered(1)),
    P.FromObserved(P.Place.Ground(1), P.Place.Ground(2), new((P.Location)8, 1))
};
foreach (var invalid in invalids) Reject(invalid);

// One moving and two stationary coordinates are required. A changed dropped
// object cannot be confused with its mirror peer across separately sorted states.
Check(!ground.AllowsMove(P.FromObserved(P.Place.Ground(41), P.Place.Ground(11), P.Place.Ground(0)),
    P.Type.Mirror, P.Place.Ground(-10), P.Place.Carried(1)));
Check(!ground.AllowsMove(P.FromObserved(P.Place.Delivered(1), P.Place.Delivered(2), P.Place.Ground(0)),
    P.Type.Mirror, P.Place.Ground(-10), P.Place.Carried(1)));
Check(!ground.AllowsMove(P.FromObserved(P.Place.Carried(1), P.Place.Carried(2), P.Place.Ground(0)),
    P.Type.Mirror, P.Place.Ground(-10), P.Place.Carried(1)));
Check(!ground.AllowsMove(P.FromObserved(P.Place.Ground(10), P.Place.Ground(20), P.Place.Ground(0)),
    P.Type.Mirror, P.Place.Ground(-10), P.Place.Carried(1)));
Check(!ground.AllowsMove(carried1, P.Type.Mirror, P.Place.Ground(-11), P.Place.Carried(1)));
Check(!ground.AllowsMove(carried1, P.Type.Mirror, P.Place.Ground(-10), P.Place.Delivered(1)));
Check(!ground.AllowsMove(carried1, P.Type.Mirror, P.Place.Ground(-10), P.Place.Ground(30)));
Check(!ground.AllowsMove(carried1, P.Type.Mirror, P.Place.Ground(-10), P.Place.Delivered(3)));
Check(!ground.AllowsMove(carried1, P.Type.Mirror, P.Place.Ground(-10), P.Place.Carried(3)));
Check(!ground.AllowsMove(carried1, P.Type.Mirror, P.Place.Ground(-10), P.Place.Ground(float.NaN)));
Check(!ground.AllowsMove(carried1, P.Type.Mirror, P.Place.Ground(-10), P.Place.Ground(10)));
Check(!ground.AllowsMove(carried1, P.Type.Mirror, P.Place.Carried(1), P.Place.Ground(-10)));
Check(!carried1.AllowsMove(ground, P.Type.Mirror, P.Place.Ground(-10), P.Place.Carried(1)));
Check(!ground.AllowsMove(null, P.Type.Mirror, P.Place.Ground(-10), P.Place.Carried(1)));
Check(!ground.AllowsMove(ground with { Statue = P.Place.Ground(float.NaN) }, P.Type.Mirror,
    P.Place.Ground(-10), P.Place.Carried(1)));
Check(!ground.AllowsMove(delivered1, P.Type.Statue, P.Place.Ground(0), P.Place.Delivered(1)));
Check(!ground.AllowsMove(statueDone, P.Type.Statue, P.Place.Ground(0), P.Place.Carried(2)));
Check(!statueCarried.AllowsMove(P.FromObserved(P.Place.Ground(-10), P.Place.Ground(10),
        P.Place.Delivered(2)), P.Type.Statue, P.Place.Carried(2), P.Place.Delivered(2)));

var encoded = System.Text.Json.JsonSerializer.Serialize(ground);
Check(System.Text.Json.JsonSerializer.Deserialize<P>(encoded) == ground);
Check(System.Text.Json.JsonSerializer.Deserialize<P>(System.Text.Json.JsonSerializer.Serialize(carried1)) == carried1);
Check(System.Text.Json.JsonSerializer.Deserialize<P>(System.Text.Json.JsonSerializer.Serialize(delivered1)) == delivered1);
Check(System.Text.Json.JsonSerializer.Deserialize<P>(System.Text.Json.JsonSerializer.Serialize(statueDone)) == statueDone);
Check(System.Text.Json.JsonSerializer.Deserialize<P>(System.Text.Json.JsonSerializer.Serialize(allDone)) == allDone);
Console.WriteLine($"PASS {checks} staged Ra cargo progress checks, one-step transition and snapshot round trips");
