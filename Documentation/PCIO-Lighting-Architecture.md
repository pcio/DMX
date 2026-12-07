# PCIO Lighting – Application Architecture Proposal

## 1. Project goal

Build a Windows desktop application for controlling four DMX lighting fixtures through an **ENTTEC Open DMX USB** interface.

The application should have a highly graphical, modern interface:

- Show all four fixtures in an overview.
- Display each fixture's name, type, DMX start address and current state.
- Allow the user to select a fixture and open its detailed controls.
- Generate controls from fixture profiles rather than hardcoding controls for each lamp.
- Provide colour controls and sliders for the relevant DMX channels.
- Generate a concise, human-readable text summary of the current lighting state.
- Support saving and recalling scenes.

Initial fixtures:

1. 2 × PAR-100
2. 1 × TMH-13
3. 1 × QTX Tetra

The exact manufacturers, DMX channel modes, channel tables and starting addresses still need to be confirmed from the fixture labels/manuals. Do not assume channel layouts or addresses based only on model names.

## 2. Recommended technology

**Use C# with WPF (XAML) on .NET 10.**

Reasons:

- Excellent Windows desktop UI capabilities.
- XAML supports reusable controls, templates, styles, animations and custom graphical components.
- Strong data binding and MVVM support.
- Good access to USB/serial hardware APIs.
- Well suited to a polished, graphical lighting console.
- The developer already has experience with C#, WPF and XAML.

Suggested libraries:

- `CommunityToolkit.Mvvm` for MVVM.
- `System.Text.Json` for JSON fixture profiles, scenes and settings.
- ENTTEC/FTDI D2XX API or the appropriate FTDI driver/API for Open DMX USB communication, subject to verifying the current ENTTEC documentation and driver requirements.

## 3. Important hardware facts

The interface is **ENTTEC Open DMX USB**, not DMX USB Pro.

Open DMX USB is an unbuffered interface: the PC is responsible for generating the DMX timing. It uses an FTDI USB interface and outputs one DMX512 universe.

Design implications:

- Run DMX transmission on a dedicated background service/thread.
- Do not perform USB communication on the WPF UI thread.
- Maintain a complete 512-channel universe (plus the DMX start code as required by the driver/protocol).
- Continuously transmit DMX frames, even when no controls are changing.
- Start with a target update rate around 30–40 frames per second, then validate timing and stability with the actual interface and driver.
- Handle connection errors and reconnection cleanly.
- Ensure the application exclusively owns the USB device while controlling it.
- Verify the precise FTDI/Open DMX timing and break/MAB implementation against ENTTEC documentation and working examples. Do not assume a generic serial write is sufficient.

Keep the hardware implementation behind an interface so it can be replaced by a simulator or another DMX adapter later.

## 4. Proposed Visual Studio solution

```text
Pcio.Lighting.sln
│
├── Pcio.Lighting.App
│   └── WPF application
│       ├── Views
│       ├── ViewModels
│       ├── Controls
│       ├── Themes
│       └── Resources
│
├── Pcio.Lighting.Core
│   └── Domain models and abstractions
│       ├── Fixture
│       ├── FixtureProfile
│       ├── DmxChannelDefinition
│       ├── DmxUniverse
│       ├── LightingScene
│       ├── FixtureState
│       └── LightingSummary
│
├── Pcio.Lighting.Engine
│   └── Lighting functionality
│       ├── FixtureManager
│       ├── ChannelMapper
│       ├── SceneManager
│       ├── ColorManager
│       ├── SummaryGenerator
│       └── DmxOutputCoordinator
│
├── Pcio.Lighting.Enttec
│   └── Hardware implementation
│       ├── EnttecOpenDmx
│       ├── DmxOutputService
│       └── FtdiConnection
│
└── Pcio.Lighting.Infrastructure
    └── Persistence
        ├── FixtureProfileRepository
        ├── SceneRepository
        └── SettingsRepository
```

### Architecture principle

The lighting engine must not depend on WPF.

The UI communicates with application/engine services through view models and interfaces. The ENTTEC implementation is also isolated behind an output abstraction.

This allows:

- Testing lighting logic without hardware.
- Running a simulated DMX universe during UI development.
- Replacing the ENTTEC adapter later.
- Potentially adding other control interfaces without rewriting the lighting engine.

## 5. Fixture profiles

Fixture profiles are central to the design.

A profile describes a fixture model and a particular DMX channel mode. A fixture instance refers to a profile and has its own name and DMX start address.

A profile should define:

- Manufacturer.
- Model.
- Display name.
- DMX mode name and channel count.
- Channel offsets (zero-based within the fixture profile).
- Channel names and descriptions.
- Channel functions and semantic types.
- Default values.
- Minimum/maximum values.
- Control type and UI grouping.
- Value ranges and named options.
- Fine/coarse channel relationships (e.g. 16-bit pan/tilt).
- Colour component relationships (RGB, RGBW, etc.).
- Any relevant capabilities such as pan/tilt, dimmer, shutter, colour wheel, gobo, macros or effects.

Example JSON profile (illustrative only; not a real fixture profile):

```json
{
  "manufacturer": "Example",
  "model": "RGB PAR",
  "name": "RGB PAR - 3 channel",
  "mode": "3-channel",
  "channelCount": 3,
  "channels": [
    {
      "offset": 0,
      "name": "Red",
      "function": "ColorComponent",
      "component": "Red",
      "control": "Slider",
      "defaultValue": 0
    },
    {
      "offset": 1,
      "name": "Green",
      "function": "ColorComponent",
      "component": "Green",
      "control": "Slider",
      "defaultValue": 0
    },
    {
      "offset": 2,
      "name": "Blue",
      "function": "ColorComponent",
      "component": "Blue",
      "control": "Slider",
      "defaultValue": 0
    }
  ]
}
```

Use a versioned JSON schema or equivalent validation so profiles can evolve safely.

### Automatic fixture configuration: important limitation

DMX512 generally does not provide automatic discovery of connected fixtures. The controller cannot simply ask a conventional DMX lamp what model it is or what address it uses.

Interpret “automatic profiles” as:

1. The user selects a manufacturer/model/profile from a built-in fixture library.
2. The user selects the appropriate DMX mode.
3. The user assigns the fixture's DMX start address.
4. The application creates the appropriate fixture instance.
5. The UI automatically generates the relevant controls from the profile.

Also support custom profiles, profile editing and JSON import/export.

Do not assume that every fixture model has only one DMX mode.

## 6. Core domain model

A fixture instance should contain at least:

- Unique ID.
- User-facing name (e.g. “PAR 100 – Left”).
- Fixture profile reference.
- DMX start address.
- Selected DMX mode/profile.
- Current semantic state and/or channel values.
- Enabled/disabled status.

A fixture profile should be immutable while in use, or profile changes should be handled explicitly so that existing fixtures cannot silently become invalid.

A channel definition should include:

- Profile-relative offset (zero-based).
- Name.
- Semantic function.
- Control type.
- Default value.
- Value ranges/options.
- Optional grouping and UI metadata.

The DMX universe should own the 512 channel values. The channel mapper translates fixture-relative channel values to absolute DMX universe slots.

Remember that DMX addresses are conventionally 1-based, while array indexes are 0-based. Make this distinction explicit and test boundary conditions.

## 7. User interface concept

Use a modern dark theme and a graphical layout.

### Main overview

Show four fixture tiles/cards. Each tile should display:

- Fixture name and model.
- DMX start address and channel count.
- Current colour (where applicable).
- Dimmer/brightness level (where applicable).
- Relevant state indicators.
- Short text summary of the fixture's current state.
- Connection/status information where useful.

Selecting a tile opens the detailed control view for that fixture.

### Fixture detail view

Generate the UI dynamically from the selected fixture profile.

Possible controls include:

- Large colour preview.
- RGB/RGBW colour picker or colour wheel when supported.
- Individual channel sliders with numeric values.
- Numeric entry for precise channel values.
- Pan/tilt controls for moving heads.
- Colour-wheel selectors.
- Gobo selectors.
- Dimmer and shutter/strobe controls.
- Macro/effect selectors.
- Reset fixture action.

Only show controls supported by the selected profile. Do not display generic RGB controls for fixtures that do not support RGB.

### Global controls

- Master dimmer (where semantics are well-defined).
- Blackout.
- Scene save/recall.
- DMX connection status.
- Universe/output status.

Blackout should be a reliable global operation. Define its behavior carefully: for fixtures with a known dimmer channel, set dimmer to zero; for fixtures without a conventional dimmer, use a profile-defined blackout strategy. Avoid blindly setting every DMX channel to zero if that could cause unwanted behavior.

## 8. Text summary feature

Implement a `SummaryGenerator` as a first-class engine service.

It should summarize semantic fixture state rather than merely listing raw DMX channel values.

Example (illustrative):

```text
LIGHTING SCENE: Warm Evening

PAR 100 - Left:
Warm white, 75% brightness.

PAR 100 - Right:
Warm white, 75% brightness.

TMH-13:
Position: Centre stage.
Colour: Blue.
Dimmer: 60%.
Gobo: Open.

QTX Tetra:
Static red/blue effect.
Brightness: 80%.
```

The summary should:

- Be concise and human-readable.
- Include only meaningful properties.
- Use semantic labels and named values from the fixture profile.
- Be deterministic and suitable for display, copying or later use as input to an LLM.
- Handle unknown/unmapped channel values gracefully.

Consider supporting both a short overview summary and a detailed per-fixture summary.

## 9. Scenes and transitions

A scene should capture the semantic/channel state of all configured fixtures, with enough profile identity/version information to detect incompatible changes.

Features to plan for:

- Save current state as a named scene.
- Recall a scene.
- Fade between scenes.
- Optional fade duration and easing.
- Avoid abrupt changes when a transition is requested.
- Blackout and restore.
- Scene persistence as JSON.

A scene transition should run in the engine, not in the UI, so it continues reliably regardless of UI rendering.

## 10. Development roadmap

Build in stages and use a simulated DMX output before connecting hardware.

### Phase 1 – Foundation

- Create the solution and projects.
- Define domain models and interfaces.
- Implement fixture profile JSON loading/validation.
- Implement fixture instances and DMX address/channel mapping.
- Add unit tests for channel mapping and address boundaries.

### Phase 2 – WPF UI and simulation

- Create the dark-themed WPF application.
- Build the four-fixture overview.
- Implement profile-driven fixture detail controls.
- Add a simulated DMX output and a visible 512-channel monitor.
- Implement the first text summary.
- Verify that UI state and simulated universe remain synchronized.

### Phase 3 – ENTTEC hardware

- Implement the Open DMX USB adapter using the verified FTDI/ENTTEC method.
- Implement background DMX frame generation/transmission.
- Add connection status, errors and safe shutdown.
- Validate output with a DMX tester or fixture.
- Confirm stable frame rate and timing.

### Phase 4 – Actual fixture profiles

- Obtain manuals and confirm exact manufacturer/model variants.
- Identify supported DMX modes and channel tables.
- Create and test profiles for both PAR-100 fixtures, TMH-13 and QTX Tetra.
- Confirm DMX start addresses and ensure fixtures do not overlap.

### Phase 5 – Controls and lighting features

- Add colour controls.
- Add fixture-specific controls.
- Add moving-head pan/tilt controls where appropriate.
- Add dimmer, shutter, gobo, colour-wheel and effect controls as supported.

### Phase 6 – Scenes and polish

- Scene save/recall.
- Smooth transitions.
- Master controls and blackout.
- Improved text summaries.
- Settings persistence.
- Error handling and installer/package.

## 11. Important implementation and testing notes

- Do not block the WPF dispatcher with USB I/O or long-running work.
- Use a single authoritative DMX universe state.
- Serialize writes to the hardware; avoid concurrent USB writes.
- Keep the output service alive and transmitting while the application is active.
- Define safe startup, disconnect and shutdown behavior.
- Validate fixture address ranges: start address must be at least 1 and start address + channel count - 1 must not exceed 512.
- Detect overlapping fixture address ranges.
- Test 8-bit and 16-bit channels, including coarse/fine ordering.
- Test profile loading failures and unknown channel functions.
- Make simulated output easy to enable.
- Do not use invented channel tables or guessed DMX addresses for the actual lamps.

## 12. Information still needed

Before implementing the real fixture profiles, obtain:

- Exact manufacturer and model/variant of each PAR-100.
- Exact manufacturer and model/variant of the TMH-13.
- Confirmation of the QTX Tetra model/variant.
- Manuals or DMX channel tables for each fixture.
- Preferred DMX start addresses and DMX mode for each fixture.

The initial addresses shown in any UI mock-up are placeholders only.

## 13. First development milestone

The first useful deliverable should be:

**A working WPF application with four graphical fixture tiles, profile selection, dynamically generated fixture controls, a simulated DMX universe, and live human-readable text summaries.**

Do not start with hardware integration. Get the profile model, engine, UI and simulator working first. Then implement and validate the Open DMX USB output.

## 14. Current implementation and hardware testing

The application is in `DiskoMan\Pcio.Lighting.slnx`. Simulation is the first-run default; subsequent launches can reconnect the last successfully verified adapter in blackout. The USB tab now supports experimental Open DMX output through the installed FTDI D2XX driver (`ftd2xx.dll`, matching the application's process architecture). It does not support DMX USB Pro.

### Connecting and disconnecting

1. Verify each physical fixture's mode and start address against the selected profiles. The initial patch (1, 8, 15, 26) is not hardware discovery.
2. The USB list is scanned automatically on startup. On first use, select the intended adapter and confirm its identity. A generic FT232 description or VID:PID alone does not identify an ENTTEC product. Missing serial numbers, unsupported IDs, ambiguous serials and devices in use are rejected. Discovery alone never opens a device.
3. Connect explicitly on first use. A successful connection remembers the serial number and enables startup reconnection. Later launches restore the patch and attempt only that exact adapter, without repeating confirmation. The engine applies fixture-specific blackout before opening by serial number. Patch/profile editing is disabled while USB output is selected; scenes that change the patch are rejected. Channel controls and same-patch scenes remain available.
4. Check safe fixture placement before raising the master. The QTX Tetra includes a laser. Blackout is not an interlock or a substitute for the fixture's physical safety controls.
5. Disconnect explicitly to return to simulation and disable startup reconnection. Alternatively, uncheck **Reconnect remembered adapter at startup** to retain manual connection control. Normal application shutdown preserves the preference. The worker attempts three fixture-defined blackout frames before closing without blocking the WPF dispatcher. After a USB failure, blackout delivery cannot be guaranteed: the app reports the error and does not repeatedly retry. If the saved adapter is missing or busy at startup, the app stays in simulation with an explicit message and never substitutes another device.

### Persisted configuration

Validated fixture start addresses, profile/mode selections, remembered adapter serial/ID and the startup reconnection preference are saved immediately to `%LOCALAPPDATA%\PcioLighting\settings.json` using temporary-file replacement. Invalid edits are not saved. Scene recalls also persist their validated patch. The patch is restored and validated for compatibility, bounds and overlaps before automatic connection. Corrupt/incompatible settings produce a visible error and disable automatic USB connection rather than silently opening hardware using a guessed patch. Save failures are reported in the status bar.

Live channel intensities and the master level are intentionally not restored by configuration loading: use scenes for lighting looks. Every USB connection still starts in fixture-defined blackout.

Scenes capture fixture channel values and retain saved master metadata for compatibility. Recall leaves the live master unchanged unless the full-master checkbox is checked, even for scenes saved at 100%. A scene with a different patch still requires USB disconnection before recall.

The Scenes tab includes **Set master to 100% on recall**, unchecked by default on each launch. When checked, a successful recall sets the master to 255, including for legacy scenes, without modifying the saved scene. Unchecked recall preserves the current master, including blackout. Invalid or blocked recalls do not change the master. This override can illuminate fixtures immediately.

### Timing and validation limits

A single worker owns opening, configuration, writes and closing. It sends complete immutable 512-slot snapshots with a zero start code (513 wire bytes), at 250000 baud, 8 data bits, no parity, two stop bits, no flow control. Driver errors, short writes and a transmit queue that fails to drain within 500 ms stop output and are reported.

Break and mark-after-break use dedicated FTDI break calls separated by conservative 1 ms host sleeps. After the host transmit queue drains, the transport waits at least another 23 ms to allow a full UART frame to leave the chip before the next break. Queue completion is **not** proof of physical line completion. Scheduling targets approximately 30 FPS; Windows/USB scheduling can lower the actual rate. No microsecond precision or stable physical frame rate is claimed.

D2XX signatures were cross-checked against the FTDI header mirrored in [jSerialComm](https://github.com/Fazecast/jSerialComm/blob/master/src/main/c/Windows/ftdi/ftd2xx.h). Break/write sequencing was checked against the [OLA FTDI output implementation](https://github.com/OpenLightingProject/ola/tree/master/plugins/ftdidmx). Direct retrieval of the official FTDI programmer guide was blocked; physical validation remains required.

Hardware-free regression checks cover framing, break ordering, short writes, drain timeouts, immutable snapshots, continuous worker output, final blackout frames, disposal, connection/failure/reconnection states, and WPF startup/tab rendering. Run from the repository root:

```powershell
dotnet run --project .\DiskoMan\Pcio.Lighting.Tests\Pcio.Lighting.Tests.csproj
```

These executable checks use fake connections and do not open physical USB devices. They do not establish on-wire timing. Phase 3 remains incomplete until a DMX tester or physical fixture confirms correct break/MAB, 513-byte frame structure, stable refresh, blackout and disconnect behavior. Restart the app after these native/lifecycle changes; hot reload is insufficient.

The supplied `pic1.jpg` through `pic5.jpg` references have been visually reviewed. They guide the dark console palette, fixture-card overview and grouped colour/movement controls. Their illustrative four-channel PAR modes and addresses are not used as fixture specifications. The first Phase 5 graphical controls are implemented; see section 16.

## 15. JSON fixture library

The five existing modes now live in `DiskoMan\Pcio.Lighting.Core\Profiles\*.json`, embedded into the Core assembly and validated at load time. Their IDs, channel tables and default values are preserved, so saved patches and scenes keep their identities. Physical PAR/DMX testing is still pending; these software checks do not certify the lamp configuration.

Use the **Profiles** tab to export the selected fixture's profile or import a verified new mode. Imported profiles are saved under `%LOCALAPPDATA%\PcioLighting\Profiles` and loaded on subsequent launches. Editing is external: export, edit the JSON, give it a unique `id` and `mode`, then import. Existing IDs and family/mode pairs cannot be overwritten, avoiding changes to in-use fixtures and scenes. Profile editing/import is disabled while USB output is selected.

Import/export results are shown in an owner-bound popup message box: successful operations use an information icon, and rejected operations or errors use a warning icon. Cancelling the file picker shows no popup. The status bar retains the last result for reference. Importing an already exported profile reports **Profile already found ... Nothing changed**, identifies the existing profile, and leaves the library and selection unchanged.

### Version 1 format

Exported JSON is the authoritative format; the earlier example in section 5 is illustrative, not an importable version 1 document. Required top-level fields are `version` (1), `id`, `family`, `manufacturer`, `model`, `mode`, `channelCount`, and `channels`.

Each channel requires zero-based `offset`, `name`, and `description`. Optional fields are `defaultValue` (default 0), `minimum` (0), `maximum` (255), `fineOffset` (null), and `ranges` (empty). Each range has `minimum`, `maximum`, and `label`. Optional top-level `dimmerOffset`, `redOffset`, `greenOffset`, and `blueOffset` identify semantic channels. RGB references must be supplied together. Defaults and limits drive channel initialization and slider bounds. Blackout can still force output zero regardless of slider minimum.

Validation rejects unknown/duplicate JSON properties, missing identities, unsupported versions, counts outside 1-512, mismatched counts, null channels/ranges, duplicate/missing/unordered offsets, invalid limits/defaults, overlapping named ranges, and invalid semantic references. Fine channels must immediately follow coarse channels and cannot themselves reference another fine channel. Unmapped values outside named ranges retain the existing percentage description.

Custom modes currently support the existing PAR-100 RGB and TMH-13 dimmer families only. Custom Tetra layouts and other families are rejected until a profile-defined blackout strategy is implemented; selecting an existing family must not be taken as proof of physical compatibility. Optional `panOffset` and `tiltOffset` (both or neither) and `colourWheelOffset` enable graphical controls. Semantic references must be distinct, in bounds and not fine channels; a wheel requires named ranges. The coarse channel's existing `fineOffset` enables 16-bit positioning. Older JSON without these fields still loads but does not gain guessed movement/wheel controls. Extra grouping/control-type metadata, a graphical profile editor, and generalized fixture capabilities remain future work. Imported TMH modes use channel-label summaries rather than guessing built-in movement/colour offsets.

A malformed custom library produces a visible error, falls back explicitly to packaged profiles and disables automatic USB connection for that run. Fix/remove the offending custom JSON and restart. Regression checks cover JSON round trips, invalid documents, import/export, custom-mode restart restoration, defaults/limits, overlap and universe boundaries, coarse/fine slot order, and failure notification. The same test command in section 14 runs these checks.

## 16. Graphical colour and movement controls

The first Phase 5 UI increment sits above **Raw DMX channels** in the selected fixture's scrollable control panel. Controls are implemented in `Pcio.Lighting.App\Controls`, with profile-aware state in `FixtureControlsViewModel` and WPF-independent HSV conversion in the engine's `ColorManager`. Use Ctrl+wheel to scroll this panel, including over raw channel sliders. Over the graphical Pan and Tilt sliders, Ctrl+wheel remains the fine movement control; move the pointer elsewhere in the panel to scroll instead.

- PAR-100: saturation/brightness pad, hue strip, eight colour presets and live RGB/hex readout. Use the existing raw-channel dimmer; no duplicate dimmer is added. Dragging the upper pad changes saturation/brightness; the lower strip chooses hue. Arrow keys adjust saturation/brightness and Page Up/Down adjust hue.
- TMH-13: click/drag pan/tilt pad, separate axis sliders, **Centre position** and named colour-wheel choices (including the profile's explicitly labelled effects). Use the existing raw-channel dimmer. Top/left mean minimum tilt/pan; bottom/right mean maximum. Centre means the midpoint of the DMX ranges, not a calibrated physical home position. Arrow keys move one coarse step, Shift moves ten, and Ctrl moves the smallest supported step.
- Both Pan and Tilt sliders respond to the mouse wheel: one coarse step per notch, or one fine step with Ctrl. Partial wheel notches accumulate. Ctrl + drag on either slider or the position pad uses relative movement of one fine step per pixel, without jumping to the initial pointer position. The pad checks Ctrl throughout the drag; slider fine drag starts with Ctrl held. In 11-channel mode a fine step changes the combined 16-bit value by one (including coarse-byte carry); in 9-channel mode the smallest supported step is one coarse byte. Input stays bounded and preserves bindings.
- Both verified TMH modes explicitly declare their mappings: 9-channel uses pan 0, tilt 1 and wheel 2; 11-channel uses pan 0 + fine 1, tilt 2 + fine 3 and wheel 4. Offsets are zero-based. No movement or RGB layout is guessed for Tetra or an imported mode lacking semantic metadata.

Graphical controls and raw sliders share the existing channel states and synchronize after selection, mode changes, raw edits and scene recall. RGB and paired coarse/fine updates publish one coherent engine state. Channel reconstruction suppresses intermediate value callbacks; scene recall publishes only after every fixture's channels and saved values are restored, preventing graphical bindings from indexing incomplete collections. Existing channel bounds and master scaling apply. Colour, wheel and position controls never raise the fixture dimmer/master or release blackout. **Movement changes can move the head immediately even in blackout**; the UI warns accordingly. Live looks still persist through scenes, not startup settings.

Software regressions check HSV conversion and rendered picker gradients, actual preset/centre/wheel UI actions, both axis wheel handlers, fine drag calculations, wheel accumulation and endpoint clamping, binding-preserving keyboard edits, exact 8/16-bit byte mapping, raw/scene synchronization, channel bounds, profile validation/backward compatibility and blackout preservation. These checks do not open physical adapters. Validate movement with a safely placed fixture; physical DMX timing and PAR response remain unconfirmed. Graphical shutter/gobo/effect grouping, calibrated movement, smooth transitions and the profile editor remain future work.

### Fixture modal channel editors

Each raw channel slider for PAR-100, TMH-13 and QTX Tetra has an **Edit** button opening the same owner-bound modal dialog; right-clicking the slider opens it too. The wheel sits beside the table and the dialog measures its full content to grow taller within the desktop work area. All built-in function rows are verified visible without scrolling on the test desktop. Oversized custom tables retain scrolling if they cannot fit the available screen. Channels with named value ranges show a clickable table of DMX intervals and functions; choosing a row keeps the current value if it belongs to that interval, otherwise selects the interval's minimum. The rotary control spans the complete profile limits, and the selected row follows the value as it crosses function boundaries. RGB/dimmer channels without named ranges show only the rotary control. Drag vertically, use the mouse wheel, or press arrow keys to change one integer value; Shift changes ten and Home/End select channel endpoints. Dialog tooltips are disabled.

Every change immediately updates the existing channel, raw slider, graphical colour state and DMX output using normal master/blackout rules. There is no Apply button. **Cancel**, Escape, or clicking the dimmed area outside the dialog closes it without reverting live changes. The desktop-work-area modal backdrop intercepts outside clicks so they do not operate the console underneath. No extra dimmer is introduced and the master is never raised automatically. Auto/strobe changes can affect lights immediately. TMH movement edits can move the head even in blackout, and Tetra includes a laser: use safe placement and verify its physical mode before making live edits. Tables use profile labels rather than guessed lamp functions. Coarse and fine movement channels retain their individual byte editors; the graphical pad remains the combined-position control. Regression checks open the editor through every TMH/Tetra channel button and verify exact profile ranges, all-row visibility and immediate writes without opening a physical adapter.

Within **Raw DMX channels**, the fixture's profile-defined dimmer is always the first slider. Other channels retain DMX-offset order, and the underlying channel collection, scene arrays and wire addresses are unchanged. A fixture without a dimmer instead shows **Reset fixture to zero**, which clears only that fixture in a single engine update. Each channel has a **Clear** button to its left to set its value to exactly zero. These controls preserve the universe master and update existing sliders/graphical controls. For custom profiles with a nonzero minimum, Clear/Reset rejects zero with a visible warning rather than silently clamping to a nonzero value. Zero is a raw value change, not a universal safety command: it can move heads or select an effect. Use the existing blackout control for profile-defined output suppression.
