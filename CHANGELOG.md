# Changelog

## 0.7.9.11 (Lost deliveries)

- Add a recovery choice to the Bellhart couriers' in-progress dialogue. Recovery moves the existing parcel without restoring durability or restarting the timer.
- Check possession before starting a delivery conversation. Release the receiver's reward only once, after the corresponding order completes.

## 0.7.9.10 (Room boundaries and swimming)

- Leave loose orders in their original room during play. Retrieving them restores hand-in eligibility. Carried orders still follow the player.
- Float thrown cargo on ordinary pools. Use the movement motor for surface swimming, variable jumps and directional water dashes. Keep native control in angled or hazardous currents.

## 0.7.9.9 (Delivery and damage)

- Drop carried deliveries on a damaging hit. Loose cargo takes its own contact and high-fall damage while native timers continue.
- Require recovering loose cargo before handing it over. Allow damaged single-target parcels to be delivered with their actual remaining durability.

## 0.7.9.8 (Consistent cargo rendering)

- Keep the parcel and rasher at their carried size throughout throws, drops and catches. Cargo stays behind the cloak and in front of the hero light, avoiding a sudden brightness change on release.

## 0.7.9.7 (Loaded walk)

- Sample the native Weak Walk frames while carrying cargo on foot. The stride follows distance travelled, with a forward lean and a slight shift of the load after each footfall.
- Keep existing movement speed, collision bounds, throw physics and sound cues.

## 0.7.9.6 (Back carry)

- Removed the custom courier drawings and pose overrides. Hornet keeps her normal animations with the native parcel or rasher on her back.
- Caught cargo goes straight back onto the cloak. Throw physics, delivery rules and local Theo sounds are unchanged.

## 0.7.9.5 (Hand carry and throw)

- Added articulated arms, steps and cloak folds under the native mask. Catching, cradling, lowering, winding up and releasing now share the same hand positions as the parcel.
- Local playtests use the Celeste Theo pickup, throw and impact cues. Added a softer landing variant and adjusted the pickup level.

## 0.7.9.4 (Courier animations)

- Hornet bends to pick up cargo and raises her needle to support it. Movement, jumps, throws and gentle drops use separate native animation frames.
- Practice parcels and actual deliveries share the same poses. The visuals sample the game library without firing tool events or changing pickup timing, collisions or durability.

## 0.7.9.3 (Courier deliveries)

- Fixed missing carry mechanics on ordinary courier jobs such as Songclave Supplies. The mod now follows the active delivery list, including orders already in progress when loading a save.
- Show native Silksong parcel and rasher sprites with their own damage effects. F9 uses the ordinary parcel. Carry, throw and catch physics remain unchanged.
- Practice mode defers to active deliveries. Each order retains its own native durability and timer rules.

## 0.7.9.2 (Mount Fay blue heart)

- Reduced the summit heart, effects and contact box to 1.6 times the reference pixel scale.
- The collection card displays 雪灵山 between the original ornaments. The confirmation controls are unchanged.

## 0.7.9.1 (Local Theo practice)

- Press F9 with Madeline equipped to summon or dismiss a practice crystal. Practice leaves the inventory and delivery timers alone. Active Courier's Rasher deliveries always take priority.

## 0.7.9 (Local Theo edition)

- Carry, throw, drop and catch the Courier's Rasher as a crystal while using the Madeline crest. The original delivery timer and damage rules remain active.
- Added optional local sprites, shatter animation, sound effects and an independent volume setting. Builds without Theo media keep vanilla delivery behavior.

## 0.7.8 (Local Blue Heart edition)

- Find a blue crystal heart above the summit of Mount Fay while wearing Madeline. Touch it to bounce or dash through it to collect it. Rest at a bench to bring it back.
- A normal touch refills dashes and stamina. A dash hit triggers a brief freeze, ten returning orbs and a slow fade into the heart screen. Press Jump or Enter to continue.

## 0.7.7 (Madeline)

- Upward and diagonal upward dashes now aim the burst behind the player, on the ground and in the air.
- Bind multiple keys or controller buttons to each Madeline action, or share one key across actions. For a one-button downward dash, assign the same key to Down and Dash. You can also bind a dedicated silk refill key. Existing bindings carry over and native controls stay active.

With ConfigurationManager installed, press F1 and search for Celeste Silk Input. Click + Add to bind a key or click an existing key to remove it.

## 0.7.6 (Madeline)

- Spend silk to restore a dash and hear the green crystal pickup sound from Celeste. The sound is built into CelesteSilk.dll.
- Meet Granny by the bench at the foot of Mount Fay. PeakVisitor.dll includes her animation and laughter, which fades with distance. She appears even with another crest equipped.
- Install both plugins together by merging the BepInEx folder. No extra media files are required. Existing local overrides still take priority.

## 0.7.5 (Madeline)

- Bounce away from spikes and saws according to the surface you strike. A side hit pushes outward and up. A hit from underneath gives a short downward kick.
- Check the first three frames of clearance against nearby terrain and hazards. Keep full dash refills and the existing redash timing. Fruit and flying enemies keep their previous bounce.

## 0.7.4 (Madeline)

- Dash from any direction to bounce upward and refill all charges on spikes, saws and objects that accept downward strikes. Horizontal and diagonal hits keep their horizontal direction.
- Successful dash hits on regular flying enemies give the same bounce, including kills. Enemy damage, silk rewards and repeat-hit cooldowns still apply.
- Build a separate single-file DLL with a custom crystal sound using the optional `-RefillWav` parameter. The standard release keeps its original built-in sound.

## 0.7.3 (Madeline)

- The crest selection screen explains how to spend silk to restore one dash and shows the current cost. The native Up + Bind prompt follows your key bindings.
- The refill flash and both charged HUD crystals are green. Empty slots, stamina and cloak colors stay the same.

## 0.7.2 (Madeline)

- Each successful silk refill plays a short original crystal sound alongside the flash. Adjust `Audio.RefillVolume` or set it to zero to mute.
- To use a local sound, place a 16-bit PCM `DashRefill.wav` next to the plugin DLL and restart the game.

## 0.7.1 (Madeline)

- A successful silk refill flashes a blue crystal above the hero and briefly enlarges the restored HUD gem. The flash stays visible with the HUD off. You can dash immediately.

## 0.7.0 (Madeline)

- Open all six Madeline slots on new and existing saves. Keep equipped items under the existing seven-slot migration rules. Previously spent Memory Lockets are not refunded.
- Hold Up and tap Bind in the air or on a wall to trade three silk for one dash. Each press restores at most one charge. Set the cost with `Movement.DashRefillCost`. Bind alone still heals.

## 0.6.9 (Madeline)

- Upward diagonal dashes keep their horizontal direction when bouncing off pods, balloons and mushrooms. Wavedashes follow the bounce unless you steer the other way.

## 0.6.8 (Madeline)

- Jump after a horizontal dash hits a pod, balloon or mushroom to perform a Super. Aim in the opposite direction to reverse the jump.
- Share the fruit wavedash timing and refill rules. Preserve high bounces without a jump press and when striking through speed alone.

## 0.6.7 (Madeline)

- Use the remaining dash and wallbounce timing for jumps off fruit. Allow at least six ticks for wavedashes and eight for wallbounces even when contact comes late.
- Match the full jump buffer on the contact tick. Keep the original high bounce and third-tick redash timing.

## 0.6.6 (Madeline)

- Jump on a straight upward dash hit against a pod, balloon or mushroom to wallbounce once wall jumping is unlocked. Hold Jump for a taller wallbounce on walls and fruit.

## 0.6.5 (Madeline)

- Press jump on a diagonal dash hit against a pod, balloon or mushroom to wavedash. Use the normal Hyper launch and variable jump, with an optional reverse and a three-tick grace period.
- Retain full dash refills, normal high bounces without a new jump press, and the existing recovery timing for the next dash.

## 0.6.4 (Madeline)

- Launch upward from active pods, balloons and mushrooms. Keep horizontal direction on side and downward diagonal hits and reverse it on upward diagonals.
- Give diagonal hits full horizontal reach and calibrate rise per object against native downward strikes. Preserve straight-down launches, dash refills, cocoon reactions and combat.

## 0.6.3 (Madeline)

- Place the silk skill inside a five-peak snow crest and the red tool above its summit star. Move the blue and yellow sockets clear of the ridges.
- Preserve equipped items, unlocks, menu navigation, bindings and the silk orb HUD.

## 0.6.2 (Madeline)

- Change the Chinese crest name to 蔚蓝 and the equip prompt to 装备蔚蓝. Keep the English name and saved crest ID.
- Frame the red tool and silk skill with separate open rings. Keep the original silk orb frame in the HUD.

## 0.6.1 (Madeline)

- Update the bounce hook and needle imbuement lookup for Silksong 1.1.33404 (Steam build 27374781). Restore dash charges only when a successful bounce resets air moves.

## 0.6.0 (Madeline)

- Support separate local WAV files for regular, up and down Needolin actions. Keep native audio for each missing or invalid file. Convert the playback position when switching between different sample rates and loop lengths.
- Retain the six-slot Madeline crest, monochrome artwork, cloak colours and graphical HUD. The text overlay stays removed.
- Keep all installed files inside BepInEx/plugins/CelesteSilk. Neither the loader nor replacement audio is bundled.

## 0.5.9.1 (Madeline)

- Remove the entire on-screen debug line and its configuration switch. Keep the orb, dash crystals, stamina arc and optional log output.

## 0.5.9 (Madeline)

- Rename the crest to Madeline (玛德琳) and remove the old label from the debug overlay and settings.
- Arrange the neutral skill and up-bound red tool between two blue and two yellow slots. Preserve the original save key and both blue unlocks.
- Keep the two outer yellow assignments, filling a vacancy from the old centre socket. If all three were used, the centre item returns to the inventory.

## 0.5.8 (Summit Crest, test build)

- Replace the multicolour inventory illustration with fine monochrome linework, a white silhouette and neutral glow.
- Fit the peak, wings and pendant around the native silk orb. Keep the central gauge clear even with both dash crystals lit.
- Follow the current dash count through native animation handoffs and atlas changes. Share one colour mapping for the worn and detached cloak.

## 0.5.7 (Summit Crest, playthrough test build)

- Release the motor before native death and hazard sequences change physics. Respect explicit scripted charge permission while control is relinquished.
- Preserve the forced Cloakless state and a playable native return crest in the save snapshot.
- Check platform travel against walls and ceilings, crouch when possible and release control if fully squeezed.
- Add isolated early-game unlock, menu reload, bench exit, scene transition and death recovery tests.

## 0.5.6 (Summit Crest, test build)

- Rebound on a special zero-HP transition even when a boss resets HP during the hit. Preserve ordinary kill and piercing rules.
- Respect the native receiver for linked body parts and weak points. Share the existing contact protection and hit interval across a single health pool.
- Allow native weapon clashes during body invulnerability. Resolve compound projectiles within their own rigidbody hierarchy.

## 0.5.5.1 (Summit Crest, test build)

- Launch away from a gripped wall when using the dedicated harpoon input or a direct Silkspear event. Keep the dash and stamina display visible during the wall launch.
- Recover control when a harpoon ends slightly inside a wall. At the foot of a wall, landing and dashing work without a sideways step.

## 0.5.5 (Summit Crest, test build)

- Use native wall launch positions, directions and animations for tool throws while gripping a wall.
- Allow silk skills and Bind to use their native wall exits. Keep tool selection, costs, cooldowns and recovery under game control.

## 0.5.4 (Summit Crest, test build)

- Check active NonSlider surfaces on the side used for grabs, slides, wall jumps and wallbounces.
- Stop upward climbs at the last usable position below a restricted section. Release immediately if the held surface becomes restricted, keeping outward dashes available.
- Leave run speed and Quickening behavior unchanged.

## 0.5.3.4 (Summit Crest, test build)

- Breaking the player's death cocoon with a dash or speed attack now reflects the incoming direction and refills unlocked dashes in Dash Only mode.
- Keep native cocoon recovery and require a confirmed break before granting the rebound.

## 0.5.3.3 (Summit Crest, test build)

- Press dash while attached to a harpoon ring to launch in any of eight directions. With no direction held, dash forward. A held button from before the catch requires a new press.
- Spend one dash and no additional silk. Preserve ring jumps, drops and forced releases.

## 0.5.3.2 (Summit Crest, test build)

- Rebound and refill unlocked dashes when striking active pods, mushrooms and balloons from any of the eight dash directions.
- Keep native vertical launches on straight down dashes. Reverse the incoming direction on other hits, including diagonals, with a three-tick redash window.
- Skip duplicate recoil and vertical launches. Keep spike and enemy behavior separate.

## 0.5.3.1 (Summit Crest, test build)

- Restore the upward impulse when leaving a harpoon ring. Hold jump for more height. Adjust Movement → RingJumpSpeed independently of ordinary jumps and spike rebounds.
- Refill unlocked dashes on a successful ring grab and native bounces, including pods, mushrooms and balloons. Clear the previous dash cooldown while retaining native bounce movement.
- Preserve downward releases, forced disconnects and the single-charge guarantee for ordinary air resets.

## 0.5.3 (Summit Crest, test build)

- Route dash and high-speed contacts through native environmental needle responders in DashOnly mode. Preserve enemy damage scaling and the same-target interval.
- Retain the incoming direction for close-range contacts with solid objects. Respect terrain blocking and deduplicate receivers across overlapping colliders.
- Support dedicated attack detectors, tagged environmental contacts and native bounce objects without enabling a second damaging hitbox.

## 0.5.2.1 (Summit Crest, test build)

- Increase the same-target damage interval from 0.10 to 0.35 seconds. Tune it in Combat → SameTargetInterval.
- Early repeat contacts bounce without damage, silk, hit stop, renewed protection or a dash refund. Preserve immediate retargeting, piercing chains and spike bounces.

## 0.5.2 (Summit Crest, test build)

- Keep eight-way dash attacks and add contact attacks at horizontal speeds of 240 px/s or higher while empty-handed. Scale native needle damage up to 3× at 560 px/s.
- Carry speed through consecutive confirmed kills from 360 px/s. Downward strikes always bounce. Kills and damaging downward strikes restore all charges.
- Rebound from surviving targets, active guards and successful native parries. Restore one charge and allow a buffered dash on the third movement tick after hit stop.
- Respect invulnerability, special death sequences and terrain. Limit protection to the target that triggered the rebound.

## 0.5.1.5 (Summit Crest, test build)

- Toggle the cloak with H. Press once to detach it here, again to wear it, including during pickup or flight.
- Show the loose and open cloak using sprites already loaded by the game. Draw the cloth above the player and scenery, with separate suspension lines.
- Raise the default surface bounce speed from 145 to 225 px/s and refill every unlocked dash after a successful spike bounce. Configure the speed in Movement / PogoSpeed. Enemy impacts retain their existing rules.

## 0.5.1.4 (Summit Crest, test build)

- Downward dashes rebound from eligible spike surfaces when the native downward contact succeeds. Restore one charge and retain half the forward speed on diagonal approaches.
- Keep existing enemy rebounds, wall grabs and cloak controls. Add a live spike chain test in Bone_01 and checks for invalid surfaces.

## 0.5.1.3 (Summit Crest, test build)

- The carryable now looks like a detached cloak. The cloth unfolds over the holder, sways with motion and retains the dash indicator colors.
- Use the running game's cloakless poses during ordinary movement without changing the equipped crest or inventory. The pickup, throw, glide and bump rules are unchanged.

## 0.5.1.2 (Summit Crest, test build)

- Match pickup timing, carried movement, throws, drops and regrabs to 18 reference input sequences. Raising the jelly pauses the holder for 12 ticks. A falling catch brakes vertical speed while a rising catch retains lift.
- Allow catches during a dash. Release the jelly before dashing or climbing again. Keep wall priority for empty hands.
- Add offline reference replays and in-game checks for running, jumping, full hands, falling catches and recoil.

## 0.5.1.1 (Summit Crest, test build)

- Add a summonable jelly with a configurable key (H by default) and an optional second binding. Recall a loose jelly, carry it on the ground, throw it or drop it.
- Require a caught jelly for gliding and Jelly Bump. Empty-handed Grab retains wall controls through jumps and dashes. Silk Soar can queue a summon.

## 0.5.1 (Summit Crest, test build)

- Convert the double jump unlock to a second air dash while Summit is active.
- Use Grab for gliding, wind control, wall transitions and a single timed Jelly Bump after eligible moves.
- Carry same-direction speed out of normal airborne harpoon travel. Preserve native charge, cost and collision handling for vertical Silk Soar, with buffered dash, jump, wall and glide exits.
- Respect walk zones, native sliding and conveyor movement. Keep the existing dash strike rules.

## 0.5.0 (Summit Crest, test build)

- Route movement input to one controller per poll and leave native movement queues intact during native actions.
- Preserve cooldown, recharge delay and stamina across temporary handoffs. Respect explicit stops, momentum-preserving requests, native displacements and dash restrictions.
- Synchronize native air resets, successful bounces, landings and air dash costs. Log handoff reasons with LogTechniques.
- Keep the existing movement bindings and DashOnly behavior. Native airborne abilities and sprint follow-ups remain separate work.

## 0.4.1 (Summit Crest, test build)

- Increase held jump height and climbing speed independently of horizontal movement. Both settings can return to reference values.
- Use body clearance for ledge detection on thin walls. Close subpixel gaps and handle slight seams on both sides.
- Separate ascent, hold and descent poses. Advance climbing frames by distance traveled.

## 0.4.0 (Summit Crest, test build)

- Calibrate travel to the opening camera at 0.09 world units per movement pixel. Keep the existing body and attack dimensions. DistanceScale replaces TravelSpeed.
- Advance the controller at 60 Hz after input polling. Preserve fractional ticks across the three-tick dash pause and restore the ten-tick dash.
- Fix launch-frame jump cancels, released aim, unwanted chained dashes and ledge probes for larger bodies.
- Expand local reference coverage to 71 cases and 8760 frames.

## 0.3.5 (Summit Crest, test build)

- Read an optional local Needolin.wav next to the plugin. Check for changes at the start of ordinary performances and retain native sound when the file is missing or invalid.
- Move the synthesized voice to the developer test fixtures. No voice samples ship in the release DLL.

## 0.3.4 (Summit Crest, test build)

- Add synthesized speech sounds to ordinary Summit Needolin performances. Preserve scene overrides and memory playback.
- Add an independent voice toggle and gain control under Audio.

## 0.3.3 (Summit Crest, test build)

- Replace the compressed mesh with an interruptible crouch sequence using local sprite frames, including separate poses for tucked jumps and sliding dashes.
- Embed the new Summit illustration and derive a separate inventory silhouette and glow.
- Refresh the HUD with a crest, charge crystals and stamina gauge. ShowDebugText is independent of technique logging.

## 0.3.2 (Summit Crest, test build)

- Default to dash-only combat. Hold the game's attack binding to climb, with the extra grab bindings still available. Suppress queued needle slashes and charging while this mode is active.
- Aim neutral dashes away from the wall while climbing. Explicit direction still takes priority.
- Let dash strikes contact selected native interactables once per dash. Only enemy damage can grant a rebound.
- Disable Combat / DashOnly for the previous combat scheme. With ability gates enabled, keep ordinary attacks until dash is unlocked.

## 0.3.1 (Summit Crest, test build)

- Default TravelSpeed to 0.85 with live adjustment from 0.7 to 1. Slow running and dashes while keeping ordinary jump height and roughly the same dash reach.
- Aim horizontal attacks away from the wall while gripping it. Keep the motor attached through the swing and show a mint stamina bar during a grab.
- Check both wall orientations, recovery into a grab jump, actual landing velocity and buffered follow-up timing after a dash strike.

## 0.3.0 (Summit Crest, test build)

- Register an independent crest in the tools pane with its own icon, slot data and a vanilla fallback for saves.
- Bind the movement controller to that crest. Dash into enemies to deal needle damage, rebound and redirect.
- Preserve short taps and held jump input, filter analog diagonals symmetrically and clear only native movement queues.
- Add secondary bindings, move the default crouch dash off the taunt key, shorten the configurable aim pause and simplify the HUD.
- Exercise save serialization, native enemy damage, crest selection and switching in the developer harness.

## 0.2.2 (public test build)

- Preserve native recoil and high-bounce velocity when relinquishing the Celeste controller.
- Restrict controller acquisition to the active hero singleton; release destroyed runtime references.
- Hide the movement HUD on non-gameplay scenes.
- Add a developer-only three-save audit using copied saves, native ground wake-up and return-to-menu without saving.
- Add direct native recoil/bounce regressions and synchronize test teleports with both Transform and Rigidbody.

## 0.2.1 (public test build)

- Clear moving-platform tracking when reacquiring control after a teleport or native handoff; ignore disabled supports.
- Preserve an airborne technique across menu/inventory pause instead of resetting its state.
- Clear queued input even when disabling before acquiring the native body.
- Add 180,000 randomized input frames with mirrored counterparts for collision, finite-state and directional-symmetry checks.
- Expand real-game regression fixtures with eight-way dash, fast fall, crouch jump, moving supports, hyper/demo variants, wavedash, ultra and pause/resume.
- Position test geometry using the controller's fixed feet offset, avoiding stale per-frame collider bounds.

## 0.2.0

- Replace hybrid techniques with a fixed 60 Hz Celeste movement core.
- Add real crouch/hurtbox changes, demo/demohyper, climbing and stamina, neutral jumps, wall boosts, ultras and corner correction.
- Correct grounded ultra collision, climb-hop edge inclusivity and collision movement remainder against a local reference.
- Add 38 recorded reference trajectories (4800 frames) and independent geometry checks.
- Add isolated in-game integration fixtures and safe low-ceiling disable restoration.
- Keep native combat/control handoff and use private sprite geometry for crouch visuals.


## 0.1.0

- Eight-direction dash using existing game input bindings.
- Super, hyper, extended/reverse variants, wavedash and vertical wallbounce.
- Buffered technique jumps, variable jump height and horizontal momentum.
- Ability progression gate, opt-in practice mode, F8 toggle, configuration and HUD.
- Defensive interruption on control loss and rollback of hooks on startup failure.
- Dependency-free movement tests and reproducible offline build/package script.
- Verified 91 core assertions and 32 in-game regression assertions on game 1.0.30000.
- Clear owned jump state when disabling mid-technique; yield to native wallslide and other special moves.
