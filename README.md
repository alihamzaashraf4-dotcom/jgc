# MeshCreatorAI — Unity AI Mesh Creator Agent

An in-Editor Unity agent that turns **text prompts** or **images** into 3D meshes.
Walls are generated with real thickness so the resulting building is visible and
walkable **from the inside and the outside** (ander se aur baher se dono terf se).

Supports both **Groq** and **OpenRouter** as LLM backends — pick any chat model
(or vision-capable model) from either provider.

---

## Features

- Two modes:
  - **Text-to-Mesh** — describe what you want (e.g. "a 3-room cabin with a porch").
  - **Image-to-Mesh** — drop in a reference image; a vision model estimates a layout.
- Two providers, user-switchable at runtime:
  - **Groq** (`https://api.groq.com/openai/v1`)
  - **OpenRouter** (`https://openrouter.ai/api/v1`)
- Model dropdown per provider + free-form **custom model ID** box for new models.
- API keys stored in Unity `EditorPrefs` (never committed).
- Procedural mesh generation (no external 3D-model service):
  - Exterior shell (box or custom polygon footprint), flat/gable/none roof, floor slab.
  - Interior rooms with their own footprint, height, and openings.
  - Walls are solid thickness boxes, so **inner and outer faces both render**.
  - Openings (doors/windows) carve the wall into segments — no CSG dependency.
  - Ear-clipping triangulation supports non-convex floor/roof polygons.
- Works in Unity 2022.3 LTS and newer (2023, Unity 6 also fine).
- Zero third-party runtime dependencies.

## Install

Drop `Assets/MeshCreatorAI/` into any Unity project, or clone this repo and open
it as a Unity project.

> The `Assets/MeshCreatorAI/Generated` folder is where you can save generated meshes
> as assets; the folder is committed but its contents are `.gitignore`d.

## Usage

1. **Open the window**: `Window ▸ MeshCreatorAI`.
2. Pick a **Mode** (Text-to-Mesh or Image-to-Mesh).
3. Pick a **Provider** (Groq / OpenRouter) and a **Model** (or `(custom)` → paste an ID).
4. Paste your API key. It is stored in `EditorPrefs` and never leaves your machine.
5. For image mode, drag a `Texture2D` asset into the Image field.
6. Click **Generate Mesh**. A new GameObject named `MeshCreatorAI_Build` is added
   to the scene with nested `Exterior` + `Room_*` children, each with
   `MeshFilter` + `MeshRenderer`.

### Recommended models

| Provider    | Text-only                         | Vision                                                      |
| ----------- | --------------------------------- | ----------------------------------------------------------- |
| Groq        | `llama-3.3-70b-versatile`         | `meta-llama/llama-4-scout-17b-16e-instruct`                 |
| OpenRouter  | `anthropic/claude-3.5-sonnet`     | `openai/gpt-4o`, `google/gemini-2.5-pro`, `qwen/qwen-2.5-vl-72b-instruct` |

## How it works

1. The Editor window builds a strict **system prompt** that defines a `SceneSpec`
   JSON schema (see `Assets/MeshCreatorAI/Runtime/Prompts/PromptTemplates.cs`).
2. Your prompt (and optional base64-encoded PNG image) is sent to the chosen
   provider's OpenAI-compatible chat completions endpoint with
   `response_format: json_object`.
3. The returned JSON is parsed with `JsonUtility` into `SceneSpec`.
4. `ProceduralMeshBuilder` walks the spec:
   - Builds the exterior shell (walls + floor + optional roof slab).
   - Builds each room as walls + floor slab, carving openings into the walls.
   - Builds any "detail" primitives (box/sphere/cylinder).

The `SceneSpec` schema:

```jsonc
{
  "units": "meters",
  "exterior": {
    "shape": "box" | "polygon",
    "width": 10, "depth": 8, "height": 3, "wallThickness": 0.2,
    "polygon": [{"x": 0, "z": 0}, ...],
    "roof": "flat" | "gable" | "none",
    "roofHeight": 0.5
  },
  "rooms": [
    {
      "name": "living",
      "footprint": [{"x": 0, "z": 0}, ...],
      "height": 2.8, "floorY": 0, "wallThickness": 0.12,
      "openings": [
        { "wallIndex": 0, "type": "door", "offset": 1.0,
          "width": 0.9, "height": 2.1, "bottom": 0 }
      ]
    }
  ],
  "details": [
    { "type": "box", "px": 0, "py": 0.5, "pz": 0,
      "sx": 1, "sy": 1, "sz": 1, "rotationY": 0 }
  ]
}
```

## Project layout

```
Assets/MeshCreatorAI/
├── Editor/
│   ├── MeshCreatorAI.Editor.asmdef
│   └── MeshCreatorAIWindow.cs
├── Runtime/
│   ├── MeshCreatorAI.Runtime.asmdef
│   ├── Generation/ProceduralMeshBuilder.cs
│   ├── Prompts/PromptTemplates.cs
│   ├── Providers/
│   │   ├── GroqProvider.cs
│   │   ├── ILLMProvider.cs
│   │   ├── OpenAICompatibleClient.cs
│   │   └── OpenRouterProvider.cs
│   └── Schema/SceneSpec.cs
└── Generated/   # outputs (gitignored)
```

## Roadmap / ideas

- Save generated `Mesh` objects as `.asset` files and bake prefabs.
- Gable/hip roofs (current implementation uses a flat slab for `"gable"`).
- Boolean CSG for curved or free-form openings.
- Multi-floor buildings driven by `floorY` stacking.
- Streaming LLM output for faster feedback.

## License

MIT.
