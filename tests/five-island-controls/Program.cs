using KingdomThreeIslands.Presenters;
using Rewired;
using UnityEngine;
using Controls = KingdomThreeIslands.Models.FiveIslandControls;
using static KingdomThreeIslands.Models.FiveIslandControls.Action;

int count = 0;
void Check(bool success, string label)
{
    if (!success) throw new Exception(label);
    count++;
}

var c = new Controls();
var idle = new Controls.Pad(10, false, 0, false, 0);
var all = new Controls.Pad(10, true, 1, true, 1);
Check(c.Sample(None, all).Pressed == None, "ignore held buttons on entry");
c.Sample(None, idle);
var run = c.Sample(None, idle with { RT = 1 });
Check(run.Running && run.Pressed == None, "RT only runs");
var burst = c.Sample(None, all);
Check(burst.Pressed == (Monarch | Mount | Artifact) && burst.Running, "all skills while sprinting");
for (int i = 0; i < 120; ++i) c.Sample(None, all);
Check((c.MonarchPresses, c.MountPresses, c.ArtifactPresses) == (1, 1, 1), "hold 120 frames");
foreach (float level in new[] { .64f, .66f, .4f, .9f, .36f })
    Check(c.Sample(None, idle with { LT = level }).Pressed == None, "LT hysteresis");
c.Sample(None, idle with { LT = .35f });
Check(c.Sample(None, idle with { LT = .65f }).Pressed == Mount, "LT rearmed");
Check(c.Sample(Mount, idle).Pressed == None, "seamless overlap");
c.Sample(None, idle);
Check(c.Sample(Monarch, idle with { LB = true }).Pressed == Monarch && c.MonarchPresses == 2, "two devices one press");
Check(c.Sample(None, all with { Device = 11 }).Pressed == None, "reassigned device held");
Check(c.Sample(Artifact, null).Pressed == Artifact, "keyboard input on pad disconnect");
c.Reset();
Check(c.Sample(Artifact, all).Pressed == None && c.Latest == None, "regain focus held");
Check(!c.Sample(None, idle with { LT = float.NaN }).Gamepad, "invalid trigger");
Check(c.Sample(None, all).Pressed == None, "resume valid sample held");

var preview = new FiveIslandInputPreview();
var first = ReInput.players[7] = new Player(7);
var second = ReInput.players[31] = new Player(31);
var a = new Stick(32);
var b = new Stick(2);
first.controllers.Joysticks.Add(a);
first.controllers.hasKeyboard = true;
second.controllers.Joysticks.Add(b);
preview.Tick();
a.Template!.leftBumper.value = true;
b.Template!.rightBumper.value = true;
preview.Tick();
Check(preview.Hint(0).Contains("ID 7 ") && preview.Feedback(0).Contains("君主 1") && preview.Feedback(0).Contains("神器 0"), "assigned LB");
Check(preview.Hint(1).Contains("ID 31 ") && preview.Feedback(1).Contains("神器 1") && preview.Feedback(1).Contains("君主 0"), "independent RB");
a.Template.leftBumper.value = false;
b.Template.rightBumper.value = false;
Input.Keys.UnionWith(new[] { KeyCode.W, KeyCode.RightShift });
preview.Tick();
Check(preview.Hint(0).Contains("W 坐骑") && preview.Feedback(0).Contains("坐骑 1") && preview.Feedback(0).Contains("奔跑中"), "keyboard hint and shift");
Check(preview.Hint(1).Contains("LT 坐骑") && preview.Feedback(1).Contains("坐骑 0"), "independent hints");
Input.Keys.Clear();
preview.Tick();
a.Template.leftTrigger.value = 1;
a.Template.rightTrigger.value = 1;
preview.Tick();
Check(preview.Hint(0).Contains("LB 君主") && preview.Feedback(0).Contains("坐骑 2") && preview.Feedback(0).Contains("奔跑中"), "return to pad");
second.controllers.Joysticks.Clear();
second.controllers.Joysticks.Add(a);
preview.Tick();
Check(preview.Hint(0).Contains("冲突") && preview.Hint(1).Contains("冲突"), "shared controller blocked");
second.controllers.Joysticks.Clear();
second.controllers.Joysticks.Add(b);
preview.Tick();
Check(preview.Feedback(0).Contains("坐骑 0"), "no stale press after ownership change");
ReInput.isReady = false;
preview.Tick();
Check(preview.Feedback(0) == "" && preview.Feedback(1) == "", "roster cleared");
Console.WriteLine($"PASS {count} input checks: two players, hints, hold, trigger drift, hotplug and shared pad");

// 从两只手柄和键盘经实际预览采样进入选岛逻辑，不直接注入航行结果。
ReInput.isReady = true;
a.Template.leftTrigger.value = a.Template.rightTrigger.value = 0;
var route = new FiveIslandRoutePreview(502);
void Tick(bool f8 = false)
{
    preview.Tick(f8);
    route.Navigate(preview.Navigation);
}
void Key(KeyCode key)
{
    Input.Keys.Add(key);
    Tick();
    Input.Keys.Clear();
    Tick();
}
void Confirm()
{
    a.Template.leftTrigger.value = 1;
    Tick();
    for (int frame = 0; frame < 60; frame++)
    {
        Tick();
        if (preview.Navigation != None) throw new Exception("held LT repeated");
    }
    a.Template.leftTrigger.value = 0;
    Tick();
}
Tick();
a.Template.rightBumper.value = true;
b.Template.leftTrigger.value = 1;
Tick();
Check(!route.Manual && route.Map[0].Current, "simultaneous navigation ignored");
a.Template.rightBumper.value = false;
b.Template.leftTrigger.value = 0;
Tick();
a.Template.leftBumper.value = true;
Tick();
a.Template.leftBumper.value = false;
Tick();
Check(route.Destination == 5 && route.Selection.Contains("锁定"), "left wraps to locked island 5");
Confirm();
Key(KeyCode.Q);
Tick(true);
Check(route.Destination == 4 && route.Map.Count(x => x.Torch) == 1, "no entry into 4 or 5");
Key(KeyCode.Q);
Check(route.Destination == 3 && !route.Map[2].Torch, "selection alone does not advance");
Confirm();
Check(route.Map[2].Current && route.Lines[1].Contains("石器点"), "LT confirms island 3");
Key(KeyCode.Q); Key(KeyCode.Q); Tick(true);
Check(route.Map[0].Current && !route.Map[3].CanSail, "return trip does not unlock 4");
b.Template.rightBumper.value = true;
Tick();
b.Template.rightBumper.value = false;
Tick();
Tick(true);
Check(preview.Selector == 31 && route.Map[0].Current && !route.Map[1].Torch, "other player cannot confirm a frame later");
b.Template.leftTrigger.value = 1;
Tick();
b.Template.leftTrigger.value = 0;
Tick();
Check(route.Map[1].Current && route.Map[3].CanSail && !route.Map[4].CanSail && route.Lines[2].Contains("150% · 混编"), "second pad chooses and confirms third distinct island");
Key(KeyCode.E); Key(KeyCode.E); Confirm();
Check(route.Map[3].Current && route.Map[4].CanSail && route.Lines[1].Contains("铁器点"), "iron opens route 5");
Key(KeyCode.E); Confirm();
Check(route.Map[4].Current && route.Map.All(x => x.Torch), "manual tour complete");
route.Next();
Check(!route.Manual && route.Map[0].Current && route.Map.Count(x => x.Torch) == 1, "reset manual tour");
Key(KeyCode.E);
a.isConnected = false;
Tick();
a.isConnected = true;
Tick();
Confirm();
Check(preview.Selector == null && route.Map[0].Current, "reconnect requires new selection");
Key(KeyCode.E); Confirm();
Check(route.Map[2].Current, "reselect after reconnect");
Console.WriteLine("PASS keyboard and two gamepads -> manual 1-3-1-2-4-5, locked routes, held LT, reset");

// 启动页可能将同一个键盘分给多位玩家。试航可以操作，但不能冒充任一玩家。
first.controllers.Joysticks.Clear();
second.controllers.Joysticks.Clear();
second.controllers.hasKeyboard = true;
route.Next();
Tick();
Key(KeyCode.E);
Check(route.Destination == 2 && preview.Selector == null && preview.Hint(0).Contains("试航键盘"), "shared keyboard preview");
Key(KeyCode.W);
Check(route.Map[0].Current, "W is not a preview confirmation");
Input.Keys.Add(KeyCode.E);
Tick(true);
Input.Keys.Clear();
Tick();
Check(route.Destination == 2 && route.Map[0].Current, "simultaneous move and F8 rejected");
Tick(true);
Check(route.Map[1].Current && preview.Feedback(1) == "", "one shared keyboard confirmation");
Key(KeyCode.E);
first.controllers.Joysticks.Add(a);
Tick();
Confirm();
Check(route.Map[1].Current, "pad cannot inherit shared cursor");
first.controllers.Joysticks.Clear();
Tick();
Tick(true);
Check(route.Map[1].Current, "return to shared keyboard requires reselection");
Key(KeyCode.Q); Key(KeyCode.Q); Tick(true);
Check(route.Map[0].Current, "shared keyboard reselected");
Console.WriteLine("PASS shared keyboard navigation, no player attribution or inherited confirmation");
