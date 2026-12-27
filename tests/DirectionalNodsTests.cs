using System;

// Standalone checks for DirectionalNods. Synthetic clocks only.
// Compile with the .NET Framework csc used by outputs/Build.ps1, both files, exe in temp.
class DirectionalNodsTests {
 static int bad, checks;

#if !AIRBRIDGE_TEST
 static int Main() { return Run(); }
#endif

 public static int Run() {
  bad=0; checks=0;
  ChinDownIsDown();
  ChinUpIsUp();
  RestAndWindow();
  DoubleSameDirection();
  OppositesAndReturn();
  InvalidSamples();
  if (bad==0) Console.WriteLine("PASS "+checks);
  else Console.WriteLine("bad="+bad+" checks="+checks);
  return bad;
 }

 // Live raw tracker pitch: negative is chin-down -> Down action.
 static void ChinDownIsDown() {
  DirectionalNods n=new DirectionalNods();
  EqInt(n.Push(0,0,0,0), -1, "center arms rest");
  EqInt(n.Push(300,0,-25,0), -1, "chin-down peak starts the nod");
  EqInt(n.Push(600,0,0,0), -1, "return to center is not a gesture");
  EqInt(n.Push(2000,0,0,0), DirectionalNods.Down, "chin down triggers nod down");
 }

 // Live raw tracker pitch: positive is chin-up -> Up action.
 static void ChinUpIsUp() {
  DirectionalNods n=new DirectionalNods();
  EqInt(n.Push(0,0,0,0), -1, "center arms rest");
  EqInt(n.Push(300,0,25,0), -1, "chin-up peak starts the nod");
  EqInt(n.Push(600,0,0,0), -1, "return to center is not a gesture");
  EqInt(n.Push(2000,0,0,0), DirectionalNods.Up, "chin up triggers nod up");
 }

 static void RestAndWindow() {
  DirectionalNods n=new DirectionalNods();
  EqInt(n.Push(0,0,0,0), -1, "short rest center");
  EqInt(n.Push(100,0,-25,0), -1, "peak before 200ms rest is ignored");
  EqInt(n.Push(1000,0,0,0), -1, "fresh center after the ignored peak");
  EqInt(n.Push(1300,0,-25,0), -1, "peak after a fresh 200ms rest starts");
  EqInt(n.Push(1600,0,0,0), -1, "return to center");
  EqInt(n.Push(2900,0,0,0), DirectionalNods.Down, "fresh nod fires at the window");

  DirectionalNods m=new DirectionalNods();
  EqInt(m.Push(0,0,0,0), -1, "hold center");
  EqInt(m.Push(300,0,-25,0), -1, "held peak starts the nod");
  EqInt(m.Push(600,0,-25,0), -1, "peak stays held");
  EqInt(m.Push(2000,0,-25,0), -1, "peak held past the window does not fire");
 }

 static void DoubleSameDirection() {
  DirectionalNods n=new DirectionalNods();
  EqInt(n.Push(0,0,0,0), -1, "center");
  EqInt(n.Push(300,0,-25,0), -1, "first chin-down peak");
  EqInt(n.Push(600,0,0,0), -1, "return to center");
  EqInt(n.Push(900,0,-25,0), -1, "second same-direction peak stays with Double nod");
  EqInt(n.Push(1200,0,0,0), -1, "center after second peak");
  EqInt(n.Push(2000,0,0,0), -1, "no single nod action for a double nod");
 }

 static void OppositesAndReturn() {
  DirectionalNods n=new DirectionalNods();
  EqInt(n.Push(0,0,0,0), -1, "center");
  EqInt(n.Push(300,0,-25,0), -1, "chin-down peak");
  EqInt(n.Push(600,0,0,0), -1, "return to center");
  EqInt(n.Push(800,0,25,0), DirectionalNods.Down, "opposite excursion returns the pending down");
  EqInt(n.Push(1100,0,0,0), -1, "center after opposite peak");
  EqInt(n.Push(2800,0,0,0), DirectionalNods.Up, "opposite peak queues nod up");
 }

 static void InvalidSamples() {
  DirectionalNods n=new DirectionalNods();
  EqInt(n.Push(0,0,0,0), -1, "center");
  EqInt(n.Push(300,0,-25,0), -1, "chin-down peak");
  EqInt(n.Push(400,double.NaN,0,0), -1, "nan yaw resets");
  EqInt(n.Push(500,0,0,0), -1, "fresh center after invalid");
  EqInt(n.Push(800,0,-25,0), -1, "fresh chin-down peak");
  EqInt(n.Push(1100,0,0,0), -1, "return to center");
  EqInt(n.Push(2500,0,0,0), DirectionalNods.Down, "valid nod after invalid fires down");
  EqInt(n.Push(2600,0,0,double.PositiveInfinity), -1, "pos inf roll resets");
 }

 static void Check(bool ok, string name) {
  checks++;
  if (ok) return;
  bad++;
  Console.WriteLine("FAIL "+name);
 }

 static void EqInt(int got, int want, string name) {
  checks++;
  if (got==want) return;
  bad++;
  Console.WriteLine("FAIL "+name+" got "+got+" want "+want);
 }
}
