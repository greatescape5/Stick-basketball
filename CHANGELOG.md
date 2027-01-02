# Update log

Every change to the game, newest first. To change something, give Claude its number, such as "undo 30" or "make the fake in 36 quicker".

- **Where to change it** names the file, and the function or setting inside it.
- **Code** links to the exact edit on GitHub, with the old version beside the new one.
- Two commits that changed nothing in the game are left out: a preview picture and a moved file path.
- Dates are in UTC. Settings that are not tied to one change are in the [README's tuning table](README.md#tuning-the-feel).

**Adding an entry:** put it at the top with the next number. Never renumber old ones. If a change replaces or undoes an earlier one, say so in both.

## January 2, 2027: main menu

In [PR 7](https://github.com/greatescape5/stick-basketball/pull/7).

| # | Change | What it does now | Where to change it | Code |
| --- | --- | --- | --- | --- |
| 63 | **Scoreboard no longer shows through things** | The score was drawn on top of players and the backboard. | `ink` in [`CageCourt.cs`](Assets/Scripts/Game/CageCourt.cs), [`DHText.shader`](Assets/Resources/DHText.shader) | [`5ad80c4`](https://github.com/greatescape5/stick-basketball/commit/5ad80c4) |
| 62 | **Controls list behind a button** | The list covered the middle of the main menu. It now opens from a Controls button next to Quit. The pause menu still shows it. | `DrawMenu` in [`Screens.cs`](Assets/Scripts/Game/Screens.cs) | [`2a55901`](https://github.com/greatescape5/stick-basketball/commit/2a55901) |
| 61 | **Drone camera on the main menu** | It opens on your main player's shoes, comes up to their face, then lifts off over the court. After that it cuts to each of your other players in turn, with orbits, cranes, fly-overs and views from the rim. The player's name and archetype show in the corner. | The shots: `Place` in [`Drone.cs`](Assets/Scripts/Sim/Drone.cs). How long each lasts: `Usual` and `Longest` there, and `Intro` in [`Warmup.cs`](Assets/Scripts/Sim/Warmup.cs) | [`2a55901`](https://github.com/greatescape5/stick-basketball/commit/2a55901), [`5ad80c4`](https://github.com/greatescape5/stick-basketball/commit/5ad80c4) |
| 60 | **Your locker players shoot around behind the menu** | They replace the computer game that played there. Everyone has their own ball, gets their own rebounds and shoots like their archetype: slashers and hi-flyers dunk, sharpshooters and stretch big men shoot threes, glass cleaners put back misses. | How often each archetype takes each shot: `Likes` in [`Warmup.cs`](Assets/Scripts/Sim/Warmup.cs) | [`2a55901`](https://github.com/greatescape5/stick-basketball/commit/2a55901) |

## January 2, 2027: player bodies

In [PR 2](https://github.com/greatescape5/stick-basketball/pull/2).

| # | Change | What it does now | Where to change it | Code |
| --- | --- | --- | --- | --- |
| 66 | **Body shapes back to the version you picked** | Regular, Slim and Buff are as they were after 54, and the heavy build has a softer stomach. Undoes the shapes from 64 and 65. The smooth armpits and the closed gap in the shorts stay. | [`build_bodies.py`](Tools/BaseBodies/build_bodies.py) and [`body_fit.json`](Tools/BaseBodies/body_fit.json) | [`1431ee3`](https://github.com/greatescape5/stick-basketball/commit/1431ee3) |
| 65 | **Wide builds reshaped** | The muscular build has a V shape. The heavy build has a round belly, a full chest and a thicker neck. Armpits stay clean with the arms raised. Builds on 64. The shapes were undone by 66; the clean armpits stay. | [`build_bodies.py`](Tools/BaseBodies/build_bodies.py) and [`body_fit.json`](Tools/BaseBodies/body_fit.json) | [`98a932f`](https://github.com/greatescape5/stick-basketball/commit/98a932f), [`d8b3d84`](https://github.com/greatescape5/stick-basketball/commit/d8b3d84) |
| 64 | **Natural male proportions** | Shoulders are narrower, a little wider on thick builds, traps slope from the neck, and the lats taper cleanly into the armpits. The gap in the shorts and the skin showing through the shoes are fixed, for men and women. Builds on 54. The shapes were undone by 66. | [`build_bodies.py`](Tools/BaseBodies/build_bodies.py) and [`body_fit.json`](Tools/BaseBodies/body_fit.json) | [`eac27b8`](https://github.com/greatescape5/stick-basketball/commit/eac27b8), [`6af3a1e`](https://github.com/greatescape5/stick-basketball/commit/6af3a1e), [`b7a3e55`](https://github.com/greatescape5/stick-basketball/commit/b7a3e55) |
| 54 | **Natural shoulders and a fuller chest** | With the arms hanging, the shoulders were too wide and the ribs too narrow. Underarms no longer pinch or fold. | [`build_bodies.py`](Tools/BaseBodies/build_bodies.py) and [`body_fit.json`](Tools/BaseBodies/body_fit.json) | [`1b838df`](https://github.com/greatescape5/stick-basketball/commit/1b838df), [`76e9750`](https://github.com/greatescape5/stick-basketball/commit/76e9750), [`b7dd231`](https://github.com/greatescape5/stick-basketball/commit/b7dd231) |

## January 1, 2027: computer offense

In [PR 6](https://github.com/greatescape5/stick-basketball/pull/6).

| # | Change | What it does now | Where to change it | Code |
| --- | --- | --- | --- | --- |
| 48 | **Computer players run an offense** | The player with the ball picks one of four things: a pick and roll, a give and go, going one on one, or reading the defense. Off the ball, teammates cut, change spots more often, and keep moving while a pass is in the air. Screeners roll to the basket or pop out for a jumper. In 5v5, a player bringing it up keeps going if the lane is open. | How often each is picked: `pick`, `give` and `iso` in `Touch`. Cuts and spots: `OffBall`. Screens: `UseScreen` and `Roll`. All in [`Cpu.cs`](Assets/Scripts/Sim/Cpu.cs) | [`3979ee9`](https://github.com/greatescape5/stick-basketball/commit/3979ee9) |
| 47 | **No more instant shots** | Computer players, your teammates included, hold the ball or make a dribble move before a jump shot, and need room to take one. They need less room the longer the possession lasts. A good shooter left wide open can still shoot off the pass, and anyone who catches it under the basket goes straight up. | `HoldLeast`, `HoldMost` and `Hurry` above `Touch`, and `room` in `Offense`, in [`Cpu.cs`](Assets/Scripts/Sim/Cpu.cs) | [`3979ee9`](https://github.com/greatescape5/stick-basketball/commit/3979ee9) |

## January 1, 2027: physics

In [PR 5](https://github.com/greatescape5/stick-basketball/pull/5).

| # | Change | What it does now | Where to change it | Code |
| --- | --- | --- | --- | --- |
| 53 | **Players stand up straight** | Legs are nearly straight and the back upright when standing around, in the menus and on the court. Feet stay on the floor at any height for men and women, hands hang clear of the shorts, and they ease into a jump and in and out of a stance. They still bend their knees to run, dribble, guard and jump. | `Still`, `Solve` and `Arms` in [`Body.cs`](Assets/Scripts/Sim/Body.cs), `Short` in [`Rig.cs`](Assets/Scripts/Sim/Rig.cs) | [`b2ed9bf`](https://github.com/greatescape5/stick-basketball/commit/b2ed9bf) |
| 52 | **Computer players time their jumps** | They read the miss and load up so the top of the jump meets the ball. About 1 in 3 of their rebounds are caught in the air. Replaces the timing in 44. | The last lines of `Rebound` in [`Cpu.cs`](Assets/Scripts/Sim/Cpu.cs), and `Spare` in [`GameSim.Actions.cs`](Assets/Scripts/Sim/GameSim.Actions.cs) | [`5dea76a`](https://github.com/greatescape5/stick-basketball/commit/5dea76a) |
| 51 | **Rebound is triangle** | The lob and block button (triangle, Y or F) also goes up for a rebound. Right stick up no longer does. A late press right after the catch does not throw a lob. | `Buttons` in [`GameSim.Actions.cs`](Assets/Scripts/Sim/GameSim.Actions.cs), and `NoLobUntil` in [`GameSim.cs`](Assets/Scripts/Sim/GameSim.cs) | [`5dea76a`](https://github.com/greatescape5/stick-basketball/commit/5dea76a) |
| 50 | **Arms move with the jump** | They swing back during the knee bend, drive up with the legs, and come down as the player falls or once the ball is gone. Nobody keeps their hands up after the play is over. | `ArmsUp` in `StepJump` in [`GameSim.Actions.cs`](Assets/Scripts/Sim/GameSim.Actions.cs). The shapes: the `Act.Jump` part of `Arms` in [`Body.cs`](Assets/Scripts/Sim/Body.cs) | [`5dea76a`](https://github.com/greatescape5/stick-basketball/commit/5dea76a) |
| 49 | **Gather step before a jump** | For a rebound, players take a last step and bend their knees for 0.1 to 0.27 seconds before leaving the floor. A block goes up off a quicker dip. Knees give on the landing. | `LoadTime` and `p.Land` in [`GameSim.Actions.cs`](Assets/Scripts/Sim/GameSim.Actions.cs) | [`5dea76a`](https://github.com/greatescape5/stick-basketball/commit/5dea76a) |
| 46 | **Camera faces the baseline** | The default view is from behind the play, looking straight at the basket. In full-court games it swings round when the ball changes hands. The camera button goes to the view behind your player, then to the old angle. Replaces the default views from 3 and 9. | `BaselineAim` (position) and `Baseline` (the swing) in [`Match.cs`](Assets/Scripts/Game/Match.cs). What it hides when it is in the way: `Clear` in [`CageCourt.cs`](Assets/Scripts/Game/CageCourt.cs) | [`7d7e631`](https://github.com/greatescape5/stick-basketball/commit/7d7e631), [`ab1f804`](https://github.com/greatescape5/stick-basketball/commit/ab1f804), [`5305fb7`](https://github.com/greatescape5/stick-basketball/commit/5305fb7) |
| 45 | **Smoother arms when grabbing the ball** | Hands come up bent in front of the chest and stretch out only as the ball arrives, with a limit on how far the wrist bends. Players no longer reach for balls that will miss them, and the spare arm stays in front. Builds on 42 and 43. | The `p.Grab > 0` block in `Arms`, and `Pull` and `Quickest` (how quickly hands move), all in [`Body.cs`](Assets/Scripts/Sim/Body.cs). When they go: `Grab` in [`GameSim.cs`](Assets/Scripts/Sim/GameSim.cs) | [`7d7e631`](https://github.com/greatescape5/stick-basketball/commit/7d7e631), [`ab1f804`](https://github.com/greatescape5/stick-basketball/commit/ab1f804) |
| 44 | **More jumping rebounds** | Computer players leave the floor sooner, so about 1 in 5 rebounds are caught with their feet off the floor. | The last lines of `Rebound` in [`Cpu.cs`](Assets/Scripts/Sim/Cpu.cs) | [`6ceeefd`](https://github.com/greatescape5/stick-basketball/commit/6ceeefd) |
| 43 | **Hands catch the ball** | A loose ball counts as caught only within reach of the hands. It used to be anything within 0.7 m. One that arrives too fast comes off the hands, and one that hits someone who can't catch bounces off them. | `TryCatch` and `OffBodies` in [`GameSim.cs`](Assets/Scripts/Sim/GameSim.cs) | [`4ad43b4`](https://github.com/greatescape5/stick-basketball/commit/4ad43b4), [`6ceeefd`](https://github.com/greatescape5/stick-basketball/commit/6ceeefd) |
| 42 | **Reach, lean and bend for loose balls** | Players bend down for a ball on the floor, lean out for one beside them, and reach up for one overhead, then bring it in. Builds on 20. | When they go: `Grab` in [`GameSim.cs`](Assets/Scripts/Sim/GameSim.cs). How far they bend and lean: `After` in [`Body.cs`](Assets/Scripts/Sim/Body.cs) | [`4ad43b4`](https://github.com/greatescape5/stick-basketball/commit/4ad43b4), [`6ceeefd`](https://github.com/greatescape5/stick-basketball/commit/6ceeefd) |
| 41 | **Body leans with its momentum** | Forward out of a start, back against a stop, and into turns. On a cut, the outside foot stays planted. | The `p.Push` and `p.Dig` lines in [`Body.cs`](Assets/Scripts/Sim/Body.cs) | [`4ad43b4`](https://github.com/greatescape5/stick-basketball/commit/4ad43b4), [`6ceeefd`](https://github.com/greatescape5/stick-basketball/commit/6ceeefd) |
| 40 | **Players have momentum** | They need time to reach speed, curve when they turn, and plant a foot for a sharp cut or stop. Heavier, slower players take longer. Speed left at takeoff carries through a jump shot. | `Drive` in [`GameSim.Actions.cs`](Assets/Scripts/Sim/GameSim.Actions.cs). The jump shot's braking: `StepGather`, same file | [`4ad43b4`](https://github.com/greatescape5/stick-basketball/commit/4ad43b4) |
| 39 | **Passes leave from the ball** | A pass starts near where the ball is. It used to jump up to the chest first. | `FromHands` in [`GameSim.Actions.cs`](Assets/Scripts/Sim/GameSim.Actions.cs) | [`4ad43b4`](https://github.com/greatescape5/stick-basketball/commit/4ad43b4) |
| 38 | **The release decides makes and misses** | There is no roll for whether a shot goes in. The release sets the ball's speed and direction, and the rim does the rest. Green always drops, early is short and late is long. Ratings, defenders and tiredness set how much other shots vary. | `Wobble`, `Touch` (layups) and `Mistimed` in [`GameSim.cs`](Assets/Scripts/Sim/GameSim.cs) | [`4ad43b4`](https://github.com/greatescape5/stick-basketball/commit/4ad43b4) |
| 37 | **Physics ball** | The ball has spin and grip. Backspin checks up, it kicks off the rim and board, and it ends up rolling. | `Hit`, `Walls`, `Rim` and `Board` in [`Ball.cs`](Assets/Scripts/Sim/Ball.cs) | [`4ad43b4`](https://github.com/greatescape5/stick-basketball/commit/4ad43b4) |

## January 1, 2027: jump shot, movement and court

In [PR 3](https://github.com/greatescape5/stick-basketball/pull/3).

| # | Change | What it does now | Where to change it | Code |
| --- | --- | --- | --- | --- |
| 36 | **Smoother jump shot** | Hands ease into the shot and down after it. The pump fake went from 0.16 to 0.34 seconds, the follow-through from 0.7 to 0.85. Big players' off arm stays clear of the stomach. | Fake length: `StepGather`. Follow-through: `Release`. Both in [`GameSim.Actions.cs`](Assets/Scripts/Sim/GameSim.Actions.cs). Hand speed: `Ease` in [`Body.cs`](Assets/Scripts/Sim/Body.cs) | [`136e7c6`](https://github.com/greatescape5/stick-basketball/commit/136e7c6) |
| 35 | **New jump shot form** | The ball starts in a pocket by the shooting hip, rises to a set point above the forehead, then extends and the wrist snaps down. It used to go straight up overhead. | `ShotPath` in [`Body.cs`](Assets/Scripts/Sim/Body.cs), described in [`movement-spec.md`](Docs/movement-spec.md) | [`81cdf8a`](https://github.com/greatescape5/stick-basketball/commit/81cdf8a) |
| 34 | **Left- or right-handed shooters** | Each player's shooting hand is a button in Locker > Look. | The `Shoots left` button in [`Screens.cs`](Assets/Scripts/Game/Screens.cs), `Lefty` in [`Roster.cs`](Assets/Scripts/Sim/Roster.cs) | [`81cdf8a`](https://github.com/greatescape5/stick-basketball/commit/81cdf8a) |
| 33 | **Bright edges on faces removed** | Light no longer leaks around the eyes, nose and mouth. Done in three steps. | [`BodyImport.cs`](Assets/Scripts/Editor/BodyImport.cs), [`DHBody.shader`](Assets/Resources/DHBody.shader) | [`3a77e90`](https://github.com/greatescape5/stick-basketball/commit/3a77e90), [`84056f1`](https://github.com/greatescape5/stick-basketball/commit/84056f1), [`81cdf8a`](https://github.com/greatescape5/stick-basketball/commit/81cdf8a) |
| 32 | **Dribbling hand fixed** | The palm now faces the ball. It was mirrored, so the back of the hand did. | `Arm` in [`Rig.cs`](Assets/Scripts/Sim/Rig.cs) | [`3a77e90`](https://github.com/greatescape5/stick-basketball/commit/3a77e90) |
| 31 | **Real running stride** | Arms swing from the shoulder opposite the legs, hips and chest twist, and planted feet stay put. The free arm pumps while dribbling. | `Cycle`, `Planted` and `Arms` in [`Body.cs`](Assets/Scripts/Sim/Body.cs), described in [`movement-spec.md`](Docs/movement-spec.md) | [`3a77e90`](https://github.com/greatescape5/stick-basketball/commit/3a77e90) |
| 30 | **Open sides of the court filled in** | Buildings and trees added across from the benches and behind the half-court camera. | `Park` and the `Near end` block in [`CageCourt.cs`](Assets/Scripts/Game/CageCourt.cs) | [`b8c26b1`](https://github.com/greatescape5/stick-basketball/commit/b8c26b1) |
| 29 | **Lars wears a navy top** | The cream top blended into his skin. | `StretchBig` in [`Builds.cs`](Assets/Scripts/Sim/Builds.cs) | [`b8c26b1`](https://github.com/greatescape5/stick-basketball/commit/b8c26b1) |
| 28 | **Court remade to match the players** | New brick buildings, trees, hoop, benches, lights, scoreboard, worn asphalt and a dusk sky. | Placement, paint colors and lights: [`CageCourt.cs`](Assets/Scripts/Game/CageCourt.cs). Models and textures: [`Tools/Court`](Tools/Court) | [`30902d2`](https://github.com/greatescape5/stick-basketball/commit/30902d2) |
| 27 | **Your player models put in the game** | The bodies replace the simple figures and follow the game's movement. Build, face and colors are picked per player. | [`Skin.cs`](Assets/Scripts/Game/Skin.cs), [`Rig.cs`](Assets/Scripts/Sim/Rig.cs) | [`30902d2`](https://github.com/greatescape5/stick-basketball/commit/30902d2) |
| 26 | **Stand-in shoes, headbands and short hair** | Placeholders until the real clothes are made. | [`build_extras.py`](Tools/BaseBodies/build_extras.py) | [`30902d2`](https://github.com/greatescape5/stick-basketball/commit/30902d2) |

## December 31, 2026 to January 1, 2027: player bodies

In [PR 2](https://github.com/greatescape5/stick-basketball/pull/2).

| # | Change | What it does now | Where to change it | Code |
| --- | --- | --- | --- | --- |
| 25 | **Lips closed, tank top edges cleaned up** | Teeth showed through the lips and the straps were jagged. | [`build_bodies.py`](Tools/BaseBodies/build_bodies.py) | [`d7d4d00`](https://github.com/greatescape5/stick-basketball/commit/d7d4d00) |
| 24 | **Bodies remade from your Streetball-Movement PDF** | Regular, Slim, Buff and Stocky, male and female. **You approved these shapes, so they are locked:** changing them later means refitting all clothes. | Shapes: [`body_fit.json`](Tools/BaseBodies/body_fit.json). Still safe to change, sliders and face presets: [`body_config.py`](Tools/BaseBodies/body_config.py) | [`7f62021`](https://github.com/greatescape5/stick-basketball/commit/7f62021) |
| 23 | **Smaller arms and hands, straighter male torso** | Done after your first review. Replaced by the PDF version above. | History only | [`fe903bb`](https://github.com/greatescape5/stick-basketball/commit/fe903bb) |
| 22 | **First male and female bodies** | 1.98 m and 1.85 m on one shared skeleton, with 5 body sliders, 10 face sliders, 10 face presets each and 14 accessory sockets. | [`body_config.py`](Tools/BaseBodies/body_config.py) | [`9c2dad9`](https://github.com/greatescape5/stick-basketball/commit/9c2dad9) |

## December 31, 2026: gameplay and menus

In [PR 1](https://github.com/greatescape5/stick-basketball/pull/1).

| # | Change | What it does now | Where to change it | Code |
| --- | --- | --- | --- | --- |
| 21 | **Locker spin and zoom** | Drag to spin your player. Scroll to zoom toward the mouse. On a controller, the right stick spins and the triggers zoom. | Spin speed (1.7) and zoom speed (1.2) in [`Screens.cs`](Assets/Scripts/Game/Screens.cs) | [`0a9840c`](https://github.com/greatescape5/stick-basketball/commit/0a9840c) |
| 20 | **Easier rebounds** | Your player drifts toward a miss, and jumping pulls them to the ball. In a 2v2 simulation, a player near the miss got 38% of those rebounds, up from 11%. | `Reach` and `Crash` in [`GameSim.Actions.cs`](Assets/Scripts/Sim/GameSim.Actions.cs) | [`a688923`](https://github.com/greatescape5/stick-basketball/commit/a688923) |
| 19 | **CPU players react before rebounding** | They used to jump the instant the ball was catchable. | `GoUpAt` in [`Cpu.cs`](Assets/Scripts/Sim/Cpu.cs) | [`a688923`](https://github.com/greatescape5/stick-basketball/commit/a688923) |
| 18 | **Box out added** | Hold Down arrow or L2 while a shot is in the air. | Position: `Crash`. Strength (2.6): `BoxOut` in the push weight. Both in [`GameSim.Actions.cs`](Assets/Scripts/Sim/GameSim.Actions.cs) | [`a688923`](https://github.com/greatescape5/stick-basketball/commit/a688923) |
| 17 | **Rebound and stay-low buttons changed** | Rebound is Up arrow or D-pad up, no longer the lob button. Stay low is Down arrow or L2, and Q still works. | `DefaultKeys` and `DefaultPad` in [`Controls.cs`](Assets/Scripts/Game/Controls.cs) | [`a688923`](https://github.com/greatescape5/stick-basketball/commit/a688923) |
| 16 | **Tutorial move and sprint lessons simplified** | Any movement passes, with no marker to find. | [`Tutorial.cs`](Assets/Scripts/Sim/Tutorial.cs) | [`7d5748d`](https://github.com/greatescape5/stick-basketball/commit/7d5748d) |
| 15 | **Ring under your player shows in Unity** | It was facing the floor, so it could not be seen. | [`Figure.cs`](Assets/Scripts/Game/Figure.cs) | [`7d5748d`](https://github.com/greatescape5/stick-basketball/commit/7d5748d) |
| 14 | **Unity compile errors fixed** | A `PlayerInput` name clash, and a missing screen capture module. | [`Controls.cs`](Assets/Scripts/Game/Controls.cs), [`manifest.json`](Packages/manifest.json) | [`3571809`](https://github.com/greatescape5/stick-basketball/commit/3571809) |
| 13 | **Replays, highlight clips and photo mode** | Replay the last ten seconds with a free camera and slow motion. Up to six highlights are kept per game. Photo mode has four filters. | Clip lengths: [`Reel.cs`](Assets/Scripts/Sim/Reel.cs). Viewer and filters: [`Replay.cs`](Assets/Scripts/Game/Replay.cs) | [`3f17e3f`](https://github.com/greatescape5/stick-basketball/commit/3f17e3f) |
| 12 | **Tutorial** | Eight lessons, then you make your player. Replay it from Settings. | `Lessons` in [`Tutorial.cs`](Assets/Scripts/Sim/Tutorial.cs) | [`78b7592`](https://github.com/greatescape5/stick-basketball/commit/78b7592) |
| 11 | **Team chemistry** | Four archetype pairs give a small team bonus. | Pairs: [`Chemistry.cs`](Assets/Scripts/Sim/Chemistry.cs). Bonus sizes: search `Chemistry.` in [`GameSim.cs`](Assets/Scripts/Sim/GameSim.cs), [`GameSim.Actions.cs`](Assets/Scripts/Sim/GameSim.Actions.cs) | [`8d67779`](https://github.com/greatescape5/stick-basketball/commit/8d67779) |
| 10 | **Archetypes balanced** | Each archetype won 42 to 56% of CPU games. CPU defenders now match up by height. | Ratings: [`Builds.cs`](Assets/Scripts/Sim/Builds.cs). Matchups: `MatchUp` in [`GameSim.cs`](Assets/Scripts/Sim/GameSim.cs) | [`8d67779`](https://github.com/greatescape5/stick-basketball/commit/8d67779) |
| 9 | **Full-court 5v5** | Four quarters, 24-second shot clock, fouls and free throws. | [`GameSim.Full.cs`](Assets/Scripts/Sim/GameSim.Full.cs) | [`83dcd25`](https://github.com/greatescape5/stick-basketball/commit/83dcd25) |
| 8 | **3v3 against the CPU** | On the half court, with CPU teammates who space out and help on defense. | [`Cpu.cs`](Assets/Scripts/Sim/Cpu.cs) | [`08f9e6f`](https://github.com/greatescape5/stick-basketball/commit/08f9e6f) |
| 7 | **Shootaround** | Shoot alone, and the ball comes back to you. | `Practice` and `Feed` in [`GameSim.cs`](Assets/Scripts/Sim/GameSim.cs) | [`08f9e6f`](https://github.com/greatescape5/stick-basketball/commit/08f9e6f) |
| 6 | **Levels and badges** | 35 levels with 4 points each, and 8 badges with four tiers. The numbers are first guesses. | [`Progress.cs`](Assets/Scripts/Sim/Progress.cs) | [`08f9e6f`](https://github.com/greatescape5/stick-basketball/commit/08f9e6f) |
| 5 | **Locker with five custom players** | Body, 120 attribute points across 16 ratings, skin, colors and headband. | Points, caps and color choices: [`Roster.cs`](Assets/Scripts/Sim/Roster.cs). Screens: [`Screens.cs`](Assets/Scripts/Game/Screens.cs) | [`de6af7e`](https://github.com/greatescape5/stick-basketball/commit/de6af7e), [`b91e854`](https://github.com/greatescape5/stick-basketball/commit/b91e854) |
| 4 | **New controls and camera settings** | Right-stick shooting, icon passes, matchup switching, button remapping, camera sliders and a live box score. | [`Controls.cs`](Assets/Scripts/Game/Controls.cs), [`Screens.cs`](Assets/Scripts/Game/Screens.cs) | [`a199cef`](https://github.com/greatescape5/stick-basketball/commit/a199cef), [`b91e854`](https://github.com/greatescape5/stick-basketball/commit/b91e854) |

## December 31, 2026: first playable version

On the [main branch](https://github.com/greatescape5/stick-basketball/tree/main).

| # | Change | What it does now | Where to change it | Code |
| --- | --- | --- | --- | --- |
| 3 | **2v2 on The Cage in Unity** | Court, players, camera, controls, HUD and the Windows build menu. | [`Assets/Scripts/Game`](Assets/Scripts/Game) | [`b711133`](https://github.com/greatescape5/stick-basketball/commit/b711133) |
| 2 | **Browser preview** | The same game rules in a web page. | [`Preview`](Preview) | [`f42f96d`](https://github.com/greatescape5/stick-basketball/commit/f42f96d), [`dc2531f`](https://github.com/greatescape5/stick-basketball/commit/dc2531f) |
| 1 | **Core game** | Shot meter, dribble moves, dunks, blocks, steals, contact, ball physics and CPU players. | Shooting: `GreenWindow` and `MakeChance` in [`GameSim.cs`](Assets/Scripts/Sim/GameSim.cs). Moves and speed: [`GameSim.Actions.cs`](Assets/Scripts/Sim/GameSim.Actions.cs). CPU skill: [`Cpu.cs`](Assets/Scripts/Sim/Cpu.cs) | [`b1dda83`](https://github.com/greatescape5/stick-basketball/commit/b1dda83) |
