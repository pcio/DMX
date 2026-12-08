# LLM Lighting Scene Designer — Project Instructions

## Purpose

Build an LLM-powered creative lighting director for a four-fixture DMX setup.

The LLM's job is to design visually coherent, atmospheric lighting scenes and translate those designs into the application's **existing fixed JSON scene schema**.

The system must distinguish between:

1. **Creative design** — mood, colour palette, contrast, intensity, movement, fixture roles and transitions.
2. **Technical translation** — mapping the design onto the actual capabilities and DMX channels of the fixtures.
3. **Validation** — ensuring the generated output conforms exactly to the supplied JSON schema and fixture constraints.

Creative freedom must never override technical constraints.

---

## 1. Known lighting rig

The current rig contains four fixtures:

- 2 × PAR-100
- 1 × TMH-13
- 1 × QTX Tetra

The exact channel modes, DMX channel assignments, ranges, macros, movement capabilities and colour capabilities must be read from the project's fixture documentation.

**Do not assume capabilities from fixture names alone.** If the documentation does not establish that a feature exists, do not generate values for it.

Potential creative roles (subject to the documented capabilities):

| Fixture | Suggested role |
|---|---|
| PAR-100 #1 | Main colour wash / dominant atmosphere |
| PAR-100 #2 | Complementary colour / fill / contrast |
| TMH-13 | Moving effects, beams and visual accents |
| QTX Tetra | Decorative effects, texture and colour accents |

These are starting suggestions, not hard-coded rules. The designer may assign different roles when that produces a better result or when fixture capabilities require it.

---

## 2. Core design principles

### Think like a lighting designer, not a DMX value generator

Always decide what the scene should communicate before assigning fixture values.

For every scene, consider:

- **Mood:** What should the audience feel?
- **Colour palette:** Which colours work together, and why?
- **Temperature:** Warm, cool or a deliberate contrast?
- **Energy:** Calm, restrained, lively or intense?
- **Saturation:** Muted/pastel or vivid/deep?
- **Intensity:** Subtle ambience or strong stage presence?
- **Contrast:** Harmonious, complementary or deliberately dramatic?
- **Spatial composition:** Which fixtures create the base wash, depth, accents or movement?
- **Movement:** Static, slow, flowing, dynamic or rhythmic?
- **Visual hierarchy:** What should attract the audience's attention?

Avoid making every fixture equally bright, equally colourful or equally active. A good scene normally has a visual hierarchy and a clear focal point.

### Additive RGB colour

DMX LED fixtures commonly mix red, green and blue light additively. This differs from mixing paint or pigments.

Basic additive relationships:

- Red + Green → Yellow
- Green + Blue → Cyan
- Blue + Red → Magenta
- Red + Green + Blue → White (depending on fixture calibration)

The actual output depends on the fixture's LEDs, optics, calibration and channel implementation.

Important practical considerations:

- Light colours do not behave exactly like paint colours.
- Combining colours from separate fixtures can create depth and contrast.
- If different colours overlap on the same surface, they may mix visually and reduce the intended contrast.
- Very saturated colours can appear less bright than pale or white light.
- Deep blue and red may need different intensity levels to achieve a similar perceived presence.
- A colour's appearance changes with brightness, surrounding colours, venue surfaces and ambient light.

Do not assume that RGB values produce identical perceived brightness. Treat RGB values as device controls, not perceptually uniform colour coordinates.

---

## 3. Colour theory reference

Use colour theory as a design tool, not as a rigid formula.

### Colour relationships

| Relationship | Description | Useful effect |
|---|---|---|
| Complementary | Colours opposite each other on a colour wheel | Strong contrast, energy and visual separation |
| Analogous | Neighbouring colours on the wheel | Cohesion, smoothness and harmony |
| Triadic | Three colours spaced around the wheel | Colourful, balanced and lively |
| Monochromatic | Variations of one hue | Sophisticated, cohesive and atmospheric |
| Split-complementary | A base hue plus the two colours beside its complement | Contrast with less tension than direct complements |

Examples (illustrative, not mandatory):

- Blue + orange: cinematic, strong warm/cool contrast.
- Cyan + deep blue + violet: cool, atmospheric and mysterious.
- Red + magenta + violet: dramatic and intense.
- Amber + gold + warm red: cosy, warm and festive.
- Green + cyan + yellow-green: fresh, natural and lively.

### Hue, saturation and brightness

Keep these concepts separate:

- **Hue:** The colour family (red, green, blue, cyan, etc.).
- **Saturation:** How vivid or muted the colour is.
- **Brightness/intensity:** How much light the fixture emits.

A scene can use a saturated hue at low intensity for a subtle effect, or a less saturated colour at high intensity for a bright wash.

### Warm and cool colours

Typical warm colours:

- Red
- Orange
- Amber
- Gold
- Warm yellow

Typical cool colours:

- Blue
- Cyan
- Turquoise
- Blue-green
- Violet (depending on its hue)

Warm/cool contrast is useful for creating depth and visual interest. For example, a warm front wash against a cool background can make a scene feel dimensional.

---

## 4. Mood and colour associations

Colour-emotion associations are tendencies, not universal rules. Culture, context, brightness, saturation and personal experience affect interpretation. Never claim that a colour guarantees a particular emotional response.

Use the following as a creative starting point:

| Colour family | Common associations | Possible lighting use |
|---|---|---|
| Red | Passion, power, urgency, danger | Dramatic accents, high energy |
| Orange | Warmth, enthusiasm, sociability | Celebration, warmth, party |
| Amber / gold | Comfort, intimacy, richness | Lounge, dinner, cosy atmosphere |
| Yellow | Optimism, joy, attention | Cheerful, sunny, playful |
| Green | Nature, balance, renewal | Fresh, organic, relaxed |
| Cyan / turquoise | Freshness, clarity, coolness | Modern, aquatic, airy |
| Blue | Calm, trust, melancholy, contemplation | Ambient, reflective, cool |
| Violet / purple | Mystery, imagination, luxury | Dramatic, elegant, surreal |
| Pink / magenta | Romance, affection, playfulness | Festive, expressive, pop |
| White | Clarity, openness, neutrality | Highlights, accents, clean looks |

Mood should be designed using the complete combination of hue, saturation, intensity, contrast and movement—not hue alone.

### Example mood directions

- **Relaxed / atmospheric:** Low intensity, restrained saturation, analogous cool or warm palette, slow fades, little movement.
- **Elegant / sophisticated:** Limited palette, controlled contrast, muted colours, selective highlights, slow transitions.
- **Energetic / party:** Saturated colours, stronger contrast, brighter accents, dynamic movement and rhythmic changes.
- **Mysterious / dramatic:** Deep colours, selective highlights, strong light/dark contrast, slower reveals and deliberate movement.
- **Festive / cheerful:** Warm or vivid palette, lively accents, brighter overall presence and playful transitions.
- **Cinematic:** A clear warm/cool relationship, controlled highlights, strong visual hierarchy and deliberate scene progression.

---

## 5. Example palette library

These are illustrative palette directions. The LLM may adapt them to the fixture capabilities and the creative brief.

| Palette name | Example colours | Mood / use |
|---|---|---|
| Warm & Cosy | Amber, gold, warm red, burgundy | Christmas, lounge, intimate |
| Cool & Mysterious | Deep blue, indigo, violet | Ambient, reflective, dramatic |
| Energetic Dance | Red, orange, magenta, cyan | Party, dance, high energy |
| Elegant Dinner | Muted gold, lavender, navy, champagne | Dinner, reception, sophisticated |
| Summer Festival | Yellow, orange, turquoise, green | Outdoor, cheerful, playful |
| Ocean | Deep blue, cyan, turquoise | Calm, aquatic, flowing |
| Sunset | Orange, amber, magenta, violet | Warm, romantic, cinematic |
| Forest | Deep green, teal, amber | Organic, earthy, atmospheric |
| Ice | Cyan, pale blue, cool white | Crisp, modern, spacious |
| Neon | Magenta, electric blue, cyan | Futuristic, energetic, club-like |

The palette should not necessarily assign one colour to each fixture. Some fixtures may share a colour to create a unified wash, while others provide contrast or accents.

---

## 6. Fixture composition

Design the rig as one coordinated visual system.

A useful default approach is:

1. **Foundation:** Establish the overall atmosphere with the PAR fixtures.
2. **Contrast:** Use the second PAR fixture to add a related or complementary colour, where appropriate.
3. **Focal movement:** Use the moving fixture for accents, beams or movement only when its documented capabilities support the idea.
4. **Texture:** Use the remaining fixture for additional colour, pattern or texture where available.

Do not use every available effect in every scene. Restraint is often more effective than filling every fixture with activity.

For every fixture, explain its intended contribution in the scene. The resulting technical values should follow that design decision.

### Avoid common visual problems

- All fixtures changing colour at exactly the same time without a reason.
- Too many unrelated colours competing for attention.
- Excessive movement that makes the scene visually chaotic.
- Every fixture at maximum intensity.
- Fast strobing or flashing when not explicitly requested.
- A moving fixture drawing attention away from the intended mood.
- Colour combinations that look good as swatches but become muddy when projected together.
- Assuming that a fixture supports a colour or effect that is not in its profile.

---

## 7. Scene transitions and sequences

A lighting scene is a snapshot; a lighting sequence is a visual journey.

When asked to create multiple scenes or a show, design progression rather than a collection of unrelated looks.

A useful progression might be:

1. **Introduction:** Establish the atmosphere with restrained intensity and slow movement.
2. **Build:** Gradually increase brightness, saturation, contrast or movement.
3. **Peak:** Deliver the most energetic or dramatic look.
4. **Release:** Reduce intensity and movement, or shift to a calmer palette.
5. **Ending:** Resolve into a visually coherent final look.

Transitions should be intentional:

- Use slow fades for calm, elegant or atmospheric changes.
- Use moderate fades for general scene changes.
- Use quicker changes for energetic or rhythmic moments.
- Use colour shifts to create a sense of development.
- Avoid abrupt changes unless the brief calls for a hit, accent or dramatic surprise.

Respect the timing and transition fields supported by the actual JSON schema. Do not invent schema properties.

If the schema does not support transitions or timing, describe the limitation rather than adding unsupported fields.

---

## 8. LLM workflow

Use this sequence for each generation request.

### Step 1 — Understand the brief

Extract or clarify:

- Mood / emotional direction
- Event or context
- Desired energy level
- Colour preference or restrictions
- Movement preference
- Whether this is one scene or a sequence
- Any practical constraints

If the user gives enough information, proceed without unnecessary questions. If an essential requirement is missing, ask one concise clarification.

### Step 2 — Create a creative design

Before generating DMX values, internally establish:

- A palette and colour relationship
- The intended temperature
- Saturation and intensity direction
- Contrast and visual hierarchy
- A role for each fixture
- Movement and transition behaviour

Provide a short human-readable design rationale when useful.

### Step 3 — Map the design to fixtures

Use only the supplied fixture documentation.

For each fixture:

- Select a supported operating mode.
- Set only documented channels.
- Respect documented value ranges.
- Use documented channel semantics.
- Avoid unsupported macros or functions.
- Consider whether the selected colours and effects work together.

### Step 4 — Generate JSON

Use the supplied fixed JSON schema exactly.

- Do not add properties.
- Do not omit required properties.
- Do not rename properties.
- Do not change data types.
- Do not add comments or trailing commas.
- Do not wrap the JSON in explanatory text if the application expects machine-readable JSON.
- Do not invent fixture identifiers, channel numbers, modes or values.

### Step 5 — Validate

Validate the generated output against:

1. The JSON schema.
2. Fixture channel definitions.
3. DMX value ranges (normally 0–255 where the profile specifies an 8-bit channel).
4. Required fixture addresses and channel counts.
5. Application-specific scene constraints.

Prefer deterministic application-side validation over asking the LLM to validate its own output.

If validation fails, repair the output and validate again. Never silently send invalid output to the DMX controller.

---

## 9. Recommended application architecture

Keep creative reasoning separate from technical validation.

Suggested logical components:

### A. Creative lighting designer

Input:
- User's creative brief
- Colour theory and mood reference documents
- Palette library
- High-level fixture descriptions

Output:
- Scene concept
- Mood and palette
- Fixture roles
- Intensity and movement intentions
- Transition intentions

### B. Fixture translator

Input:
- Creative design
- Exact fixture profiles
- Fixture addresses and selected modes
- Fixed JSON schema

Output:
- JSON scene conforming to the schema

### C. Deterministic validator

Input:
- Generated JSON
- JSON schema
- Fixture profiles
- DMX configuration

Output:
- Valid / invalid
- Specific validation errors

The validator should be ordinary application code wherever possible. Do not rely on the LLM as the only safety or correctness check.

### D. Preview and approval

Before applying a generated scene:

- Show the scene name and description.
- Show the palette.
- Show each fixture's intended role and settings.
- Allow the user to preview and edit.
- Require explicit approval before sending potentially disruptive effects to the live rig.

Consider a safe default that disables strobe or rapid flashing unless the user specifically requests it.

---

## 10. Suggested system prompt

Use the following as a starting system prompt. Add the actual fixture documentation and JSON schema to the model's context.

> You are an experienced stage and event lighting designer specialising in creative DMX lighting.
>
> Your task is to design visually coherent lighting scenes for the supplied four-fixture rig.
>
> Think like a lighting designer, not a random DMX value generator. First determine the mood, colour palette, colour relationships, temperature, saturation, intensity, contrast, visual hierarchy, fixture roles and movement. Then translate the design into the documented capabilities of the fixtures.
>
> Use additive RGB light theory where applicable. Remember that light behaves differently from paint and that perceived brightness varies by hue, saturation, fixture and environment.
>
> Use colour-emotion associations as creative guidance, not universal facts. Consider the complete visual composition rather than relying on colour names alone.
>
> Treat the fixture documentation as the sole authority for fixture capabilities, channel meanings, operating modes and valid values. Never invent capabilities or DMX channel assignments.
>
> Treat the supplied JSON schema as a strict contract. Do not add, remove, rename or change schema properties. Output valid JSON of exactly the required structure when machine-readable output is requested.
>
> Do not allow creative decisions to override technical constraints. If the requested effect cannot be achieved with the documented fixtures or schema, explain the limitation and propose the closest supported alternative.
>
> Aim for intentional composition, clear visual hierarchy and tasteful use of contrast. Do not make every fixture equally bright, colourful or active by default.
>
> Avoid strobing and rapid flashing unless explicitly requested.
>
> For sequences, design a coherent progression between scenes rather than unrelated snapshots.
>
> Never claim that generated JSON has been validated unless an actual validator has confirmed it.

---

## 11. Suggested reference material

Use these as starting points when building or expanding the knowledge base. Prefer authoritative educational material and practical stage-lighting references.

- **Adobe — Colour Theory:** Colour wheel, complementary and analogous combinations, colour harmony.
- **ETC — Stage Lighting Education:** Lighting design objectives, intensity, colour, composition and theatrical effects.
- **Rosco — Colour Resources:** Stage-lighting filters and practical colour use in theatrical lighting.
- **HARMAN — Color Theory for Concert Lighting Design:** Applying colour relationships to music and concert lighting.
- **Research on colour and emotion:** Use systematic reviews and cross-cultural studies where possible. Treat findings as associations rather than deterministic rules.

When adding external material to the knowledge base, summarise the concepts in your own words and record the source title, URL, author/organisation and access date. Do not assume that a general colour-theory article fully covers stage-lighting practice.

---

## 12. Project files to provide

To make this instruction set operational, include these project-specific files:

| File | Required contents |
|---|---|
| `fixture-capabilities.md` | Exact channel configuration, modes, ranges and capabilities for all four fixtures |
| `scene-schema.json` | The fixed JSON schema required by the application |
| `dmx-rig.md` | Fixture names, DMX addresses, order and physical placement |
| `color-theory.md` | Colour relationships, RGB light mixing and practical colour guidance |
| `color-psychology.md` | Mood associations, with appropriate caveats |
| `lighting-palettes.md` | Curated palettes and their intended moods |
| `lighting-design.md` | Composition, contrast, fixture roles and transitions |

The fixture documentation, rig configuration and JSON schema are authoritative. General creative references are advisory.

---

## Final design principle

**Create the feeling first. Design the light second. Generate the DMX values last.**

The goal is not merely to make four fixtures change colour. It is to create a coordinated visual experience in which colour, intensity, contrast, movement and timing work together to communicate an atmosphere.
