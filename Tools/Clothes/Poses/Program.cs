// Plays games and prints every pose, for pick.py to choose from:  dotnet run -c Release -- rest_M.txt 1.98 6 > M.txt
// The rest file holds the resting place of each bone in Rig.cs (x y z, in B order), and the next number is the height of that body.
using System;using System.IO;using System.Linq;using System.Numerics;using System.Collections.Generic;using DH.Sim;
var n=File.ReadAllText(args[0]).Split((char[])null,StringSplitOptions.RemoveEmptyEntries).Select(float.Parse).ToArray();
var rest=Enumerable.Range(0,B.Count).Select(i=>new Vector3(n[i*3],n[i*3+1],n[i*3+2])).ToArray();float h=float.Parse(args[1]);int games=int.Parse(args[2]);
for(int s=0;s<games;s++){
 var c=new GameConfig{Seed=50+s};c.Full=true;c.QuarterSeconds=60;Lineup.Fill(c,Build.Create((Archetype)(s%8)),new Archetype[0],5);var g=new GameSim(c);
 var d=g.Players.Select(_=>new Ragdoll()).ToArray();var r=g.Players.Select(p=>new Rig(rest,h,p.Build)).ToArray();
 for(int i=0;i<60*90&&g.Phase!=Phase.Over;i++){g.Tick();for(int k=0;k<d.Length;k++){var p=g.Players[k];d[k].Step(p,g.Ball,g.Time,GameSim.Dt,g.Turned);if(i<120||(i+k*7)%12!=0)continue;r[k].Solve(d[k].Pos,g.WorldFacing(p),g.Ball.Pos,Body.Hold(p));
  var q=Quaternion.CreateFromAxisAngle(Vector3.UnitY,-g.WorldFacing(p));Console.Write(p.Act+" "+r[k].Scale);
  for(int j=0;j<B.Driven;j++){var a=Vector3.Transform(r[k].Pos[j]-new Vector3(p.Pos.X,0,p.Pos.Z),q);var t=Quaternion.Normalize(q*r[k].Turn[j]);Console.Write($" {a.X:0.####} {a.Y:0.####} {a.Z:0.####} {t.X:0.#####} {t.Y:0.#####} {t.Z:0.#####} {t.W:0.#####}");}Console.WriteLine();}}}
// Every dunk, as the animation builder films it.
for(int m=MoveBook.Dribbles;m<MoveBook.Size;m++){var b=Build.Create(Archetype.Slasher);var lab=new MoveLab(MoveBook.Default,b);lab.Open(m);var r=new Rig(rest,h,b);var j=new Vector3[J.Count];
 for(int i=lab.From;i<Math.Min(lab.To+20,lab.Film.Length);i+=3){var f=lab.Film[i];int k=Reel.Head;float yaw=f[k];for(int q=0;q<J.Count;q++)j[q]=new Vector3(f[k+3+q*3],f[k+4+q*3],f[k+5+q*3]);r.Solve(j,yaw,new Vector3(f[0],f[1],f[2]),f[k+2]);
  var at=j[J.Pelvis];var t0=Quaternion.CreateFromAxisAngle(Vector3.UnitY,-yaw);Console.Write("Fly"+m+" "+r.Scale);
  for(int q=0;q<B.Driven;q++){var a=Vector3.Transform(r.Pos[q]-new Vector3(at.X,0,at.Z),t0);var t=Quaternion.Normalize(t0*r.Turn[q]);Console.Write($" {a.X:0.####} {a.Y:0.####} {a.Z:0.####} {t.X:0.#####} {t.Y:0.#####} {t.Z:0.#####} {t.W:0.#####}");}Console.WriteLine();}}
