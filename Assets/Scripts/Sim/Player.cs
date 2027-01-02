using System;
using System.Numerics;

namespace DH.Sim
{
    public enum Act { Free, Gather, PumpFake, Layup, Dunk, Hang, Dribble, Pass, Steal, Jump, Charge, Stagger, Down, GetUp, Cheer }
    public enum DribbleMove { Crossover, BehindBack, Spin, StepBack, Hesi, InOut }
    public enum DunkStyle { TwoHand, Tomahawk, Reverse, Windmill, Spin360, BetweenLegs, OneHand, Windmill360, Legs360, Cradle }

    /// <summary>One tick of controller state. The same struct is meant to be what clients send to the server later.</summary>
    public struct PlayerInput
    {
        public Vector2 Move;        // world X/Z, length 0 to 1
        public Vector2 Stick;       // right stick as pushed: x right, y up
        public Vector2 StickWorld;  // right stick turned into world X/Z by the camera
        public bool Sprint, Stance; // RT, LT
        public bool Shoot, Pass, Bounce, Lob; // X, A, B, Y (steal, switch, take charge, block on defense)
        public bool Screen;         // LB
        public bool Icon;           // RB: hold, then press the receiver's button
    }

    public sealed class Stats
    {
        public int Pts, Fgm, Fga, Twom, Twoa, OReb, DReb, Ast, Stl, Blk, Tov, Dunks, PlusMinus, Highlights, Layups, Ankles, Ftm, Fta, Fouls;
        public int Reb => OReb + DReb;
    }

    public sealed class Player
    {
        public int Id, Team, Slot;
        public Build Build;
        public Vector3 Pos, Vel;
        public float Facing;
        public Act Act;
        public float T, Dur;
        public float Stamina = 1;
        public bool Hot;
        public int Streak;
        public readonly Stats Stats = new Stats();
        public PlayerInput In, Prev;

        // Dribbling
        public float DribblePhase;
        /// <summary>How far through a cycle of two steps, 0 to 1. The left foot lands at 0 and the right at a half.</summary>
        public float Stride;
        public int Hand = 1;                 // 1 right, -1 left
        public DribbleMove Move;
        public int MoveSide;
        /// <summary>The hand the ball was in as a dribble move started, and whether it stays there.</summary>
        public int FromHand = 1;
        internal bool Keeps, Went;
        internal Vector3 Go;                 // where the feet drive the body once the fake is over
        /// <summary>The key poses this player's dribble moves and dunks are made of.</summary>
        public MoveBook Moves = MoveBook.Default;
        public int DribblesSinceCatch;

        /// <summary>Where to look when standing still with the ball. The basket, unless this is set.</summary>
        public Vector3? Eyes;

        // Shooting and finishing
        public float MeterDur = 0.6f, GreenHalf = 0.05f;
        public DunkStyle Dunk;
        public bool Euro, Oop, HandsUp, Stance, Sprinting, Post, BoxOut;
        public float FollowThrough;
        public Vector3 From, To, Into;       // where a drive to the rim starts and ends, and how fast it was going as it began
        public float JumpH, Spin;
        /// <summary>How high a dunk floats above the rim before it comes down on it, and the speed it is carrying through.</summary>
        internal float Loft, Carry;
        internal int Met;                    // who has already had a hand on this dunk
        internal float Lift, Fly;            // a dunk: seconds of gather before the feet leave the floor, and speed across the floor in the air
        internal Vector3 Off;                // where they leave it
        internal float Step;                 // hurries or holds the stride in the gather
        internal float Whirl;                // turning speed a spinning dunk still has after the rim, radians a second
        /// <summary>How far through the move in hand, 0 to 1. A dunk leaves the floor at 0.34 however long the gather takes.</summary>
        internal float Share => Act != Act.Dunk ? M.Clamp01(T / Dur) : T < Lift ? 0.34f * T / Lift : 0.34f + 0.66f * M.Clamp01((T - Lift) / (Dur - Lift));
        internal Vector2 Ask;                // a dunk asked for too early, started as soon as it is in range
        internal float AskAt = -9, AskFrom;  // when it was last asked for, and first
        internal Vector3 BallAt;             // where they were last tick with the ball,
        internal float Going;                // and how fast they are really getting anywhere, which is not Vel when somebody is in the way
        internal enum Throw { Chest, Lob, Bounce, Special, Oop, Shot }
        internal Throw Pass;                 // the pass they are turning to make,
        internal int PassTo = -1;            // and who to
        internal float PassYaw, PassAim;     // which way the body turns for a pass, and which way the ball goes
        internal int PassWay;                // the side the body turns to for a pass
        internal Throw Press;                // the last pass or shot button pressed, for when they are free to do it,
        internal int PressTo = -1;           // who to, as the stick was then,
        internal float PressAt = -9;         // and when
        internal Vector2 Next, NextWorld;    // a stick press made before the last move was over
        internal float NextAt = -9;
        internal float Glide;                // forward speed a dribble move at a run carries through it, or 0
        internal float Coast;                // seconds left of running out a dunk after landing
        internal bool Grip;                  // asked to hang on the rim once the dunk was down
        /// <summary>Where the hands hold the rim.</summary>
        internal Vector3 Hold;
        /// <summary>Where the ball was as a layup or dunk began: forward, up and right of the player. The hands sweep it up from there.</summary>
        internal Vector3 PickUp;

        /// <summary>Loading up for a jump: how long the last step and knee bend take. Act.Jump leaves the floor when T passes it.</summary>
        public float Load;
        /// <summary>How far the arms are up in a jump, 0 to 1, and how much the knees are still giving after a landing.</summary>
        public float ArmsUp, Land;
        /// <summary>Which foot takes the last step into a jump, and where the two will stand for it.</summary>
        public int StepSide = 1;
        /// <summary>0 as a jump starts loading up, 1 at takeoff.</summary>
        public float Loading => Act == Act.Jump && !Released && Load > 0 ? M.Clamp01(T / Load) : 0;

        // Momentum, read by the pose. Push is how hard the feet are driving the body, in metres per second squared.
        public Vector3 Push;
        /// <summary>0 running freely, 1 with the outside foot dug in for a cut or a hard stop. PlantFoot is where it is on the floor.</summary>
        public float Dig;
        public Vector3 PlantFoot;
        public int PlantSide = 1;
        internal float Plant, Burst;

        /// <summary>Going after a loose ball: 0 not at all, 1 fully stretched out to it. GrabAt is the spot the hands go for.</summary>
        public float Grab;
        public Vector3 GrabAt;
        public int GrabSide = 1;
        internal Vector3 CatchOff;           // where the ball was caught: forward, up and right of the player

        /// <summary>1 during live play, when nobody stands flat-footed. 0 in the Locker, at a check ball and after the whistle.</summary>
        public float Ready;
        /// <summary>1 with a defender close in front of the ball, when the free arm comes up to shield it.</summary>
        public float Pressure;

        /// <summary>Which hands go up to contest: -1 left, 1 right, 2 both. Aim is what they reach for.</summary>
        public int Hands = 2;
        public Vector3 Aim;
        /// <summary>This jump is at a shooter and not for a rebound.</summary>
        public bool Blocking;

        /// <summary>The nearest player on the floor, from head to feet, so legs go round and not through. Only when Beside is set.</summary>
        internal bool Beside;
        internal Vector3 FloorHead, FloorFeet;

        /// <summary>A fall: true onto hands and knees, false back onto the seat, and Flat when hit hard enough to land on the back.</summary>
        public bool FallFront, Flat;
        /// <summary>Which way a hit sent them.</summary>
        public Vector3 FallDir;
        /// <summary>Same knockdown, same pose: which leg is out further and which hand goes down first.</summary>
        public int FallSide = 1;

        // Contact, read by the ragdoll. Seq goes up once per hit.
        public Vector3 Impact;
        public int ImpactSeq;

        internal bool Released;
        internal float NoLobUntil = -9, LastFakeAt = -9, FakeSpeed, StealCooldown, NoCatchUntil, MoveCooldown;
        internal bool WaitShootUp, WaitPostUp, StickShot;
        internal float StickDownAt = -9, MovedAt = -9;
        internal int Chain;
        /// <summary>0 for a set shot, 1 for one pulled up into at a run.</summary>
        internal float OffDribble;

        /// <summary>Slot of the opponent this player guards. Swapped when a person switches matchups.</summary>
        public int Guards;

        /// <summary>The hand this player shoots with.</summary>
        public int ShotHand => Build.Lefty ? -1 : 1;
        public Vector3 Forward => M.Dir(Facing);
        public Vector3 RightDir => M.Right(Facing);
        public bool Airborne => Pos.Y > 0.02f;
        public float Mass => Build.Weight;
        public float Arm => Build.Wingspan * 0.44f;
        public float StandReach => Build.Height * 0.82f + Arm;
        public float Reach => Pos.Y + StandReach;
        public float Leap => M.Lerp(0.55f, 1.0f, Build.R.Vertical / 99f);
        public bool CanAct => Act == Act.Free;
        public bool OnFeet => Act != Act.Down && Act != Act.GetUp && Act != Act.Stagger;
        /// <summary>0 at the start of the shot, 1 at the perfect release.</summary>
        public float Meter => Act == Act.Gather && !Released ? T / MeterDur : 0;
        public float Speed => M.Flat(Vel).Length();

        public void Set(Act a, float dur) { StickDownAt = -9; Act = a; T = 0; Dur = dur; }
    }
}
