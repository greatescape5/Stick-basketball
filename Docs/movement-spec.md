# Movement spec: dribbling and running

The brief for how players move until recorded clips replace it. `Sim/Body.cs` decides where the joints go and `Sim/Rig.cs` fits the modelled body to them.

**The prompt:** *Animate a street basketball player who is athletic, loose and always in rhythm. The ball leads and the body answers it. Nothing is ever still: each step starts in the hips, twists up through the chest, and comes out of the opposite arm. Every pose must be one a real player could hold.*

## Dribbling hand
1. The palm always faces the ball. It is on top in a normal dribble, never underneath, and the back of the hand never touches the ball.
2. The hand rides the ball down to about the waist, lets go, and waits there with the fingers tipped down. It does not chase the ball to the floor.
3. It rises with the ball again as the ball comes back, so the hand gives instead of stopping it dead.
4. The elbow stays bent at the top and is nearly straight at the push. The shoulder on that side dips with each push.
5. Half of any wrist twist is taken by the forearm, so the wrist never looks wrung.

## Running
1. **Feet:** a planted foot does not slide. Steps get longer with speed, about 2.5 m per cycle at a jog and 3.6 m at a sprint. The heel lifts before the toe leaves, the heel kicks up behind, then the knee drives through.
2. **Hips:** they turn with the leading leg, sink as the foot takes weight and rise between steps.
3. **Chest and shoulders:** they turn against the hips, and more with speed. The shoulder blades slide forward and back with the arms.
4. **Arms:** they swing from the shoulder, opposite the legs. Elbows are at about 90 degrees at a run and looser at a walk. Hands travel from the hip pocket to chest height, with palms facing in.
5. **Lean:** forward with speed, head level and eyes up.

## Running with the ball
1. The dribbling arm follows the dribble rules, with the ball pushed out in front.
2. The free arm still pumps, at about 70% of a full swing. It only comes up as a guard when the player is slow or sizing someone up.
3. The chest still turns against the hips, at a little over half of a normal run.

## Jump shot
1. **Pocket:** the ball drops to the hip on the shooting side, never the middle, as the knees bend to about 110 degrees.
2. **Rise:** it comes up that side and around the chin while the legs straighten.
3. **Set point:** above the forehead, just off the centre of the head. The shooting elbow is bent to about 90 degrees and points at the rim, under the ball. The wrist is cocked back with the hand behind and under the ball. The other hand only rests on the side.
4. **Extension:** the arm straightens up and out at about 60 degrees, and the perfect release is at full stretch, at the top of the jump.
5. **Follow-through:** the shooting arm stays up with the wrist snapped down. The other hand stays lower with its palm in. Both hold until the player lands, then drop.
6. Left-handers are a mirror image. Each player's shooting hand is picked in the Locker, under Look.
7. A pump fake shows the ball partway up the same path and brings it back.

## Starting, stopping and cutting
1. The body leans into the push: forward out of a start, back against a stop, and toward the inside of a turn.
2. Nobody turns on the spot at speed. Runners curve, and a sharp cut digs in the foot away from the new direction, sinks the hips, and pushes off it.
3. The foot that is dug in stays where it landed until the body has left it.

## Loose balls and rebounds
1. **On the floor:** the knees bend first, then the back, with a step toward the ball. The player stands back up with it.
2. **Out to the side:** the body leans after it and the near hand goes at full stretch, with the other arm out behind for balance.
3. **Overhead or close:** both hands go to it.
4. The hands set off before the ball arrives. It only counts as caught when it is within reach of them, and then they bring it in.
5. Someone boxing out keeps their arms wide until the ball is almost on them.

## Sliding and backpedalling
Short, quick, low steps. Feet never cross and heels never kick up.

## How it is checked
Automated checks in `Tests` cover the palm facing the ball, planted feet not sliding, and the free hand moving during a run with the ball, and for the jump shot the pocket side, set point, elbow and release for both hands. The rest is judged from frame strips. The same checks cover a cut planting a foot, and the hand being on the ball for one on the floor, one to the side and one overhead.
