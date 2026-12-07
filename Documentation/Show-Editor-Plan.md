# Show editor plan

## Scope and safety

Build an offline show editor: editing must never change the live rig or transmit DMX. Shows are versioned JSON files under `%LOCALAPPDATA%\PcioLighting\Shows`. Scene library items are copied into show states, not linked to the original. Fixture snapshots are keyed by stable fixture/profile IDs and retain channel values and patch metadata; never assume a fixed fixture count. Report missing or incompatible profiles explicitly. Stored master-dimmer metadata must not release live blackout.

## Editor requirements

- New, load, save, rename and delete shows; confirm deletion and unsaved changes. Use safe IDs, atomic writes and validation; no filename derived from user input.
- Canvas with zoom, pan, fit-to-view and individually movable/resizable state cards. Persist positions and sizes. States display a name and a colour indicator for each fixture; unknown/effect colours are shown as unknown rather than guessed.
- Drag existing library scenes onto the canvas; duplicate, edit and delete states. Editing a state uses an isolated fixture/channel model, not the live coordinator. Confirm deletion of connected transitions.
- Directed transition lines with title and duration. Create, edit, duplicate/reuse and delete transitions. New transitions default to the differences between source and destination; default duration is configurable per show (initially 5 seconds). Show stale endpoints after state edits.
- Transition rows are grouped by fixture and contain channel ID/offset, from/to values and interpolation. Allow adding/removing channels. Linear is the default for explicitly continuous channels; discrete and unknown channels switch at the end. Curves are future work until their behavior is defined. Never interpolate unrelated discrete DMX functions or laser effects blindly.
- Triggers: timer with default state hold time 0 seconds, and manual. Sound is explicitly deferred. Model a visit counter per state, incremented on entry, reset when the show starts. Conditional outgoing branches use non-overlapping visit intervals; one unconditional transition or multiple provably mutually exclusive conditional transitions, never both. Reject ambiguous overlapping rules and zero-time cycles before playback; flag incomplete branches as potentially waiting indefinitely.
- Editor validation must detect missing fixtures/profiles, channel limits, duplicate IDs, stale endpoint values, invalid references, ambiguous branches and unsafe timing. Do not silently substitute fixtures or profiles. A show may be saved as an editable draft with warnings, but playback must reject unresolved errors.

## Implementation stages

1. Versioned show model, isolated scene snapshot copying, persistence, basic structural validation and tests.
2. Show management and canvas, including pan/zoom/resize, node CRUD, arrows and durable layout.
3. Offline state editor, fixture-aware pictograms and compatibility diagnostics.
4. Transition editing, diff defaults, discrete/continuous metadata, triggers and visit-condition validation.
5. Offline split-screen show simulation, with fixture previews and highlighted graph position; it never sends hardware output.
6. Default show-player workspace and reusable offline player lifecycle, with saved-show preview and access to the existing manual console and editor.
7. Live playback through the existing output session, with monotonic scheduling, complete-look updates, patch validation and master/blackout handling. Physical adapter timing and fixture behavior remain unverified.

## Open design questions for future playback work

Define counter reset behavior for repeated/nested loops, any optional conditional fall-through/waiting behavior, precise curve shapes, and a policy for simultaneous/manual triggers. Profile metadata must explicitly classify interpolation-safe channels, including coarse/fine movement. Confirm hardware behavior (particularly Tetra laser and PAR DMX-loss behavior) before live playback.

## Implementation progress

The Core show/state/transition models, independent scene snapshot copying, structural/branch validation, and an ID-named atomic JSON repository are implemented and covered by hardware-free tests.

### Show player and live output

The application starts in the show-player workspace, applies blackout and attempts to reconnect the previously verified adapter when automatic reconnection is enabled. If no adapter is connected, startup opens the manual console's USB tab to show the problem and allow connection; closing it returns to the player even if no connection was made. Configure the patch and select and verify the adapter there on first use. Closing the console does not disconnect the shared output session. **Preview selected show** remains an offline simulation, although the startup output connection may already be active.

Select a saved show and choose **Play / Resume**. Playback requires an active USB output and checks every state against the current rig: fixture IDs, profiles, addresses, channel counts, limits and non-overlapping patch ranges must match. Every rig fixture must appear in every state, even if not physically connected. The player displays show warnings and state/visit/transition status. **Manual trigger** fires an eligible manual transition; **Pause** holds the current look and **Play / Resume** continues. Changing the selected show, previewing or refreshing requires stopping first. Opening manual control stops playback.

Playback applies complete looks through the existing coordinator and output worker, using monotonic elapsed time. The current master is preserved, including blackout; the player master slider controls the same level as the console. Connecting starts in blackout, so raise the master deliberately to see output. **Stop / Blackout** resets playback and sets the master to zero; restarting does not raise it. Closing the player shuts down the output using the existing blackout-frame procedure. If USB output fails, playback stops and blackout is applied locally, with an explicit error. Delivery cannot be guaranteed once the connection fails. A zero value or software blackout is not a guarantee of fixture behavior; check the actual rig and independent physical protections as appropriate.

The simulator and player share the show evaluator; the simulator remains offline. A separate raw frame composer validates and maps fixtures to a 512-slot universe; raw frames do not themselves apply master or blackout. The live path applies values through the coordinator instead. Physical adapter timing, actual lamp response and DMX-loss behavior have not been verified by the automated tests.

The offline canvas is accessible through **Scenes → Open show editor**. It supports creating, saving/renaming, loading and deleting shows with discard/delete confirmations; dragging or adding a saved scene as an independent state; moving, resizing, duplicating and deleting states; and zoom, pan, fit and reset view. Positions and sizes persist. RGB fixture indicators use profile RGB values; other/unknown fixtures are grey and numbered (hover for identity). The editor never writes to the live engine. Double-click a state or select it and choose **Edit state** to open an offline, staged fixture/channel editor. Use the mouse wheel over a slider to change its value, or Ctrl+wheel to scroll the fixture list. Show and channel dialogs open on the monitor containing the pointer. The state editor reuses the channel function dialog; Save state updates only the show draft and Cancel discards changes. Missing fixtures, unavailable profiles, profile mismatch and invalid channel values are explicitly reported; unavailable or incompatible saved channel layouts are retained without guessing.

Transitions can be created, selected on the canvas or in the sidebar, edited, reused as a copy, and deleted. The editor uses a staged copy; save the show afterward to persist it. The show default duration can be set in the sidebar (initially 5 seconds). New transitions derive channel rows from the state differences; rows can be added, removed or individually edited. Generate differences replaces the current rows. Source and destination must have matching fixtures and profiles. Rows whose values no longer match their state snapshots prompt for confirmation. Only known single-byte RGB and dimmer channels are treated as safe for linear interpolation; other channels, including coarse/fine pairs, use step-at-end until explicit metadata and 16-bit behavior are designed. Existing curves are not editable yet. Set visit ranges on an existing unconditional transition before adding disjoint branches; overlapping or unconditional competing exits are rejected. Lines have directional arrows and separately selectable curves, including loops. The sidebar scrolls and list selections use dark backgrounds and light text.

### Offline simulator

Select **Simulate show** in the editor sidebar. The simulator snapshots the current show draft (saving first is not required) and starts paused at the starting state. **Play / Pause**, **Reset**, and **Manual trigger** control the simulation. The left side shows fixture channel values, approximate RGB/dimmer previews and, where the profile supplies them, a pan/tilt position and named colour-wheel value. The right side highlights the current state and active transition; use wheel zoom, drag to pan, and **Fit diagram**. This read-only diagram never edits the show. No DMX is sent and neither live master nor fixtures are changed. Master-dimmer metadata, real beam geometry, shutters, strobe, effects and lasers are not simulated; a preview is not a guarantee of physical behavior.

A timer starts after its state hold time; a manual transition waits for its button while playing. Visits increment on state entry, including self-loops, and reset with the simulator. Conditions select the matching visit range; no matching branch waits indefinitely and incomplete ranges are warned. Linear rows interpolate from their stated values; step rows change at the end. On transition start, listed rows use their From values; on entry to the destination all channels take the destination snapshot. Missing or custom endpoints are warned because these can cause jumps. Starting state, profiles, channel limits, graph rules and interpolation compatibility are checked before simulation; unsupported curves and automatic zero-time cycles are rejected. Cycle detection conservatively rejects even zero-time cycles whose visit conditions might eventually break them; add a nonzero hold or duration. A runtime transition limit stops exceptionally fast loops rather than freezing the UI.

### Readiness check

Choose **Check readiness** in the editor sidebar to inspect the current draft without saving or changing live output. The report lists errors and warnings for structural problems, missing starting state, missing fixtures or profiles, profile/channel limits, differences from the live patch, stale or missing transition endpoints, uncovered visit counts, unsupported curves and automatic zero-time cycles. It also warns about channels whose physical behavior is not verified by the simulator and live fixtures absent from a state. Select a state or transition issue and choose **Show on diagram** (or double-click) to close the report and select and center the affected item. General structural errors may have no diagram target. Re-run the check after edits or changes to the rig; the report is a snapshot.

This is not a hardware safety certification: matching IDs and addresses cannot prove that a saved profile's physical fixture, wiring, firmware or behavior match the rig, and changes to a profile under the same ID cannot be detected from snapshots. Zero-time cycle analysis conservatively flags conditional cycles even when counters might break them. Explicit profile interpolation metadata and defined curves remain future work; state edits do not automatically rewrite transitions.

## Verification

Hardware-free regression tests cover persistence, graph validation, editor interactions, readiness diagnostics, simulator controls, strict universe composition, full-show patch checks, playback and master/blackout behavior, the player UI, shared console session, fake output publication and simulated output failure. Physical adapter timing and fixture behavior remain unverified.
