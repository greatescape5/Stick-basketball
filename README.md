# Street Ball (working title)

Arcade street basketball for Steam by Dirty Harry Studios. It has one court, physics-driven players, dribbling, the shot meter, 2v2, 3v3 and full-court 5v5 against the CPU, a free shootaround, remappable controls, and a Locker with five player slots that level up.

Every change so far, and where to adjust it, is in the [update log](CHANGELOG.md). Add a line there with each change.

## Play it in Unity

1. Install Unity 6.3 LTS from Unity Hub, with Windows Build Support.
2. In the Hub, choose Add, then Add project from disk, and pick this folder. Any 6000.3 patch version is fine.
3. Press Play. The game sets itself up in whatever scene is open.
4. For a Windows build, use the menu Street Ball > Build for Windows.

Commit the `.meta` files Unity creates the first time it opens the project.

## Play it in a browser

`Preview/build.sh` builds the same game rules into a web page in `Preview/dist`. It needs the .NET 8 SDK, Node, and `dotnet workload install wasm-tools`.

## How it is laid out

| Folder | What it is |
| --- | --- |
| `Assets/Scripts/Sim` | The whole game with no Unity code: rules, ball physics, contact, CPU players, poses and ragdoll. Fixed 60 Hz tick, and the same seed and inputs always give the same game, so a server can own it in phase 3 |
| `Assets/Scripts/Game` | The Unity side: input and remapping (`Controls.cs`), menus and Locker (`Screens.cs`, `Ui.cs`), the animation builder (`Lab.cs`), camera, court, player figures (`Figure.cs`, `Skin.cs`), sound, HUD |
| `Assets/Scripts/Editor` | The Windows build menu |
| `Assets/Resources/Court` | The court's models and textures, made by `Tools/Court` |
| `Assets/Art/Characters/Base` | The player bodies, made by `Tools/BaseBodies`. What the game loads is in its `Resources` folder |
| `Preview` | The browser version, which still has the simple figures and court |
| `Tests` | Checks and simulated CPU games |

## Rebuild the court art

`pip install bpy numpy pillow`, then run `python Tools/Court/build_textures.py` and `python Tools/Court/build_props.py`. Add names to rebuild only some, such as `build_props.py TreeA Hoop`. Files are stored with Git LFS, so run `git lfs pull` if models are missing.

## Tuning the feel

| To change | Look at |
| --- | --- |
| Shot meter speed | `MeterDur` in `GameSim.Actions.cs`, `Gather` |
| Green window | `GreenWindow` in `GameSim.cs` |
| How accurate shots outside the green are | `Wobble` (jump shots), `Touch` (layups) and `Mistimed` in `GameSim.cs`. `MakeChance` is only the computer's estimate |
| Ball bounce, grip and rolling | The numbers passed to `Hit` and `Bounce` in `Ball.cs` |
| Top speeds | `Run` in `GameSim.Actions.cs` |
| Acceleration, braking and cuts | `Drive` in `GameSim.Actions.cs` |
| Reaching, leaning and bending for loose balls | When: `Grab` in `GameSim.cs`. How far: `After` in `Body.cs` |
| Build-up before a jump | `LoadTime` in `GameSim.Actions.cs` |
| How long arms stay up in a jump | `ArmsUp` in `StepJump`, `GameSim.Actions.cs` |
| How quickly hands move to a loose ball | `Pull` and `Quickest` in `Body.cs` |
| Default camera | `BaselineAim` in `Match.cs` |
| How dribble moves and dunks look | Animations on the main menu. The ones that ship are `Defaults` in `Moves.cs` |
| Dribble moves and ankle-breakers | `Dribble`, `Ankles` in `GameSim.Actions.cs` |
| How much energy each dribble move costs | `MoveCost` in `GameSim.Actions.cs`. How fast it comes back: `rest` in `Step` |
| What pulling up off a run costs a shooter | `Rush` in `GameSim.cs` |
| How each archetype defends | `Styles` in `Cpu.cs`, one line each |
| Box outs, and how far help drops off | `SealRange`, `Position` and `Sag` in `Cpu.cs` |
| Falling and getting up | `Fall` in `Body.cs` |
| How one action blends into the next | `Carry` in `Body.cs` |
| Knockdowns and staggers | `Contact` in `GameSim.Actions.cs` |
| CPU builds and ratings | `Builds.cs` |
| Body tradeoffs, attribute points and caps for made players | `Roster.cs` |
| Experience, levels and badges | `Progress.cs` |
| 5v5 clocks, fouls and free throws | `GameSim.Full.cs` |
| Team chemistry | `Chemistry.cs` |
| What locker players do behind the main menu | `Likes`, `Intro` and `Spot` in `Warmup.cs` |
| Main menu camera flight | `Flight` (where it goes and looks), `Leg` (speed) and `Start` in `Drone.cs`, and `Fly` in `Game/Backdrop.cs` |
| Tutorial lessons | `Tutorial.cs` |
| Where the court's trees, buildings and lights go | `CageCourt.cs` |
| How the player models follow the game | `Rig.cs` |
| Running, dribbling and arm swing | `Body.cs`, following `Docs/movement-spec.md` |
| Replay recording and highlight clips | `Reel.cs` (viewer in `Game/Replay.cs`) |
| CPU skill | The three numbers at the top of `Cpu.cs` |
| How long CPU players hold the ball, and what they run | `HoldLeast`, `HoldMost`, `Hurry` and `Touch` in `Cpu.cs` |

After a change, run the checks. They play 60 CPU games of 2v2 24 of 3v3 and 16 of 5v5, and print a box score per build:

```
dotnet run -c Release --project Tests
dotnet build Tests/UnityCheck
```

To see how often each archetype's team wins, run `dotnet run -c Release --project Tests balance 1600`.

## What is saved

Controls and camera settings are in Unity's PlayerPrefs. The roster is one text file, `roster.txt`, in Unity's persistent data folder. Loading corrects any value outside the allowed range.

## Not built yet

URP, hair and clothing items, recorded animation, account Rep and unlocks, and anything online.
