# Plan — smooth rendering above the sim tick

Two stages to make motion smooth at any display refresh rate: **interpolation** (stage A), then **prediction** for the machines where latency is felt (stage B). Stage A is the live presentation path against the 60 Hz sim. Stage B is still unbuilt.

## Where rendering stands

- The simulator runs a fixed-step accumulator (`Cockpit/SimulationStepper.cs`, called from `SimulatorFrame.Update`): `SimWorld.Tick` at `SimWorld.TicksPerSecond` = 60, with mixed Q8 deltas of 33 and 34. Retail ticks and renders in the same 40 ms loop (`Time_BeginSimTick`, `004677bc`); see [`../retail/rendering/dts-node-posing.md`](../retail/rendering/dts-node-posing.md#evaluation-cadence--per-tick-not-per-rendered-frame).
- After each tick the host saves render poses. Each host frame draws the blend between the last two ticks. Every path goes through a small number of places:

  - `WorldDrawItems`' movers → `MissionScene.TransformOf` → `SimObject.WorldFrame`
  - `WorldDrawItems`' posed parts → `MissionScene.PosedTransformOf` → `WorldFrame` × `NodeTransform`
  - the pools: `WorldDrawItems.RefreshWreckItems`, and `TransientDrawItems`' `RefreshProjectileItems`, `RefreshDebrisItems`, `RefreshDropPodItems`, `RefreshWeaponItems`, `RefreshSpriteBatches`
  - the cockpit eye (`pilotMech.EyeTransform`), the view chain's `ViewCamera` (placed once a tick), `ExternalCamera.Place`, and the fly camera
- Player input is written to `pilotMech.Controls` every frame in `window.Update` and read by the sim once per tick.
- Some presentation already runs per frame and is not affected: cockpit pan, the view kick and the hit shake (`Render/`), and the gauges driven by coarse ticks.

## Constraints

- **The simulation is not written by the blend.** Per-tick state, RNG draws, tape replay and the [differential harness](plan-differential-harness.md) see integer tick state.
- **Discrete state stays discrete.** Flipbook effects (`ImpactEffect.Frame`), shape cell swaps (`CellFrames`), the HUD, radar and gauges keep stepping with the tick. Only continuous transforms are smoothed.

## Rejected approaches

| Approach | Why not |
|---|---|
| Raise the sim tick rate and leave per-tick steps raw | Changes behaviour. Retail never ran a `SimTickDelta` below 64 (`0x40` clamp floor, 81 in practice). Rolls not gated by a timer scale with tick count. The live 60 Hz clock converts those steps; interpolation is independent of that conversion. |
| Make movement authoritative every frame and keep logic on ticks | Movement cannot be separated from logic. A Herc moves by root motion, which is tied to the gait state machine, `Mech_CollisionTest` with its push/pop restore, and footfalls. A projectile's movement is its hit test, and a hit draws RNG. Results would depend on frame rate, which is the retail defect this engine removed, and tape replay would break. Splitting integer steps also does not add up: the sum of the truncated parts differs from the truncated whole. |

## Stage A — interpolation

This is the live presentation path. At the end of each tick the host saves a render snapshot. Each frame it draws the blend between the last two snapshots at `alpha = tickAccumulator / SecondsPerTick`. Joiners already lerp snapshot poses and do not run this blend on top.

1. **Snapshots per render item.** After each tick, compute each item's model matrix from the paths above, move the old "current" to "previous", and store the new one. Snapshot the computed render matrix rather than sim state, so node poses (`NodeTransform`) come along for free and the sim needs no new API.
2. **Blend.** Decompose each matrix into translation and rotation, lerp the translation, slerp the rotation, and recompose. The transforms are rigid; check this once at snapshot time and snap any item that is not.
3. **Stable identity for pools.** The `Refresh*Items` functions rebuild items from sim pools. Key each item by its pool object (an object reference, or an id added to the pool type) so a projectile or piece of debris keeps its previous snapshot across ticks. An item with no previous snapshot is drawn at its current one.
4. **Snap instead of blend** when:
   - an object spawns or is deployed (`AwaitingDeployment` clears);
   - an object is removed;
   - the fly camera or developer keys teleport it;
   - on the first frame after a modal panel closes, a single step (`developerKeys.StepPending`), the tick-loop cap (`MaxAccumulatedSeconds`), or a tape seek;
   - the view switches between cockpit, external and fly camera.
5. **Cameras.** Snapshot the eye transform and the external camera's placement the same way. Leave cockpit pan, view kick and hit shake as they are; they already apply per frame on top of the camera.
6. **Beams and sprites.** Projectile billboards follow the round's blended pose. Beam chains are rebuilt each tick and stay on that tick.

**Cost:** up to one 60 Hz tick (~16.7 ms) of added visual latency, averaging half a tick. Other objects' motion does not feel this delay. The player's own view does, which is what stage B addresses.

## Stage B — prediction

Stage B replaces "blend previous → current" with "blend current → predicted next" for the objects where latency matters. The predicted state is computed and discarded; it is never written back to the sim.

1. **Predict once per tick, with full integer ticks.** After each real tick, compute each predicted object's state one tick ahead with the sim's own arithmetic at the normal `TickDelta`. This keeps the truncation problems from the rejected approaches out: nothing is ever evaluated at a fractional delta. Each frame, draw the blend from current to predicted at `alpha`.
2. **Re-predict the player's machine when input changes.** `pilotMech.Controls` is written every frame. When it differs from the value the last prediction used, re-run that machine's prediction, so a turn or twist shows in the same frame. Other objects are predicted once per tick.
3. **Predictors, in order of value:**

   | Object | Prediction | Building blocks |
   |---|---|---|
   | Player's Herc and cockpit eye | Throttle and turn control law, root motion, torso twist and pitch | `AnimationThread.Capture`/`Restore` and `MechObject`'s `Snapshot`, which already save and replay a step for a blocked move |
   | AI Hercs | The same step with the controls last written by their think | as above |
   | Flyers, RAZOR | Flight model step | `FlyerObject.Flight`, `FlightPhysics` |
   | Ground vehicles | Their movement step | `BaseObject.GroundVehicle` |
   | Rockets | Homing step | `Rocket` |
   | Projectiles, debris, drop pods | Straight-line or ballistic step | trivial |

   An object with no predictor falls back to stage A.
4. **No side effects.** A predictor must not draw RNG, play sounds, add to or remove from pools, raise mission events, write contacts, or leave `SimClock.TickDelta` (a global static) changed. The simplest structure is capture → step the motion code alone → read the transforms → restore, reusing the blocked-move save/restore.
5. **Collision.** Run `Mech_CollisionTest` in the prediction if it has no side effects; otherwise leave it out and accept that the next tick will correct a step that collision refuses.
6. **Correction.** A prediction goes wrong on a collision refusal, a gait or sequence change, death, knockback, an AI changing its controls, or a projectile hit. When the next real tick lands, carry the difference between the predicted and the real state as an offset and decay it over a few frames instead of snapping. The decay is chosen per class (see [Open](#open)).
7. **Projectile impacts.** A predicted round can pass through its target for part of a frame before the tick that registers the hit. Clamp the predicted segment at the first surface a raycast finds, or hide the round once the prediction crosses its target's bounds.

## Verification

- **Sim-state equality.** Interpolation must not change sim state. Stage B predictors must leave the same hash as an unpredicted tick.
- **Tape replay.** Playback uses each frame's recorded delta and does not apply live 60 Hz scaling.
- **Visual.** A capture at 144 Hz of a Herc walking, running, turning in place, and a projectile in flight shows blended motion with no spawn or death smear.

## Open

- **Open:** whether `Mech_CollisionTest` and the ground-contact code can be called in a prediction without writing state. Audit before building stage B.
- **Open:** whether every matrix the snapshot paths produce is rigid (step 2 of stage A). A shape with scaled nodes would not be.
- **Open:** the correction decay per class, which has to be tuned by eye.
- **Open:** stage B prediction for the local cockpit.
