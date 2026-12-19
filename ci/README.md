# headless — the game's managed host on a plain Linux runner

`.github/workflows/headless.yml` starts the real port (`RimWorld.dll` → `RimWorldWaylith.Program.Main`)
with `-Headless` on `ubuntu-latest`, x64, .NET 10, no GPU, no window, no device. The workflow
builds a temporary `run/` from the shipped closure plus documented CI-only dependencies in
`ci/deps/` and headless-only shims; repository source and game data are not modified.

## Why the process is started from an apphost, not `dotnet RimWorld.dll`

`RimWorldWaylith.Bootstrap.ConfigureRuntime` derives every path from
`Path.GetDirectoryName(Process.GetProcessPath())`:

```
dataPath   = <process dir>/RimWorld_Data      (Unity data dir: <dataPath>/Resources/Textures is the
                                               texture root ContentFinder reads)
Data/      = <process dir>/Data               (ModLister's official content folder: Core, Odyssey, …)
Assets.zip = <process dir>/Assets.zip
```

`dotnet RimWorld.dll` reports the *dotnet installation* as the process path, so the host looks for
`/usr/lib/dotnet/RimWorld_Data` and `/usr/lib/dotnet/Assets.zip`. `ci/apphost` is a throwaway
`AssemblyName=RimWorld` project: the SDK emits a native apphost that loads `RimWorld.dll` from its
own directory, which is how the game is started on the device too.

## What the host needs that the port ships natively

| need | why it stops the boot | what CI does |
|---|---|---|
| `libsteam_api.so` / `libsteam_api64.so` | `Verse.Steam.SteamManager.InitIfNeeded()` and Steamworks.NET probe the native Steam bridge; without it `SteamAPI.RestartAppIfNecessary` throws `DllNotFoundException` | `natives/steam_stub.c`: 941 exports, all return 0; `assemble.sh` publishes the same stub under both names so Steamworks.NET finds `libsteam_api64.so` and the game continues offline |
| `libwaylithaudio.so` | `MiniAudioBackend.Initialize()` runs before the headless branch and P/Invokes `wa_set_allocator`/`wa_init` | `natives/waylithaudio_stub.c`: 57 exports; `wa_init(.., nullBackend=1)` succeeds, nothing produces sound |
| `System.IO.Hashing.dll` | `AssetPack`/`AssetPackManifest` and `ResourceFiles` use XxHash; the Android bundle carries it, the shared framework does not | copied out of the .NET 10 SDK |
| `Rendering/Shaders/*.glsl` | `Waylith.Rendering.ShaderRegistry`'s static ctor resolves shader sources by file name; a missing `SceneDefault.frag.glsl` makes `BaseContent`'s static ctor throw, and *every* def that touches materials then fails to load | `game/Rendering/Shaders` (4 files + Compute/PostFX) |
| `Data/<DLC>/Defs` | the DefDatabase is empty without it | `game/Data/{Core,Royalty,Ideology,Biotech,Anomaly,Odyssey}` Defs + About + English keyed strings |
| `RimWorld_Data/Resources/Textures/...` | `Resources.Load`/`LoadAll` read `<Application.dataPath>/Resources`; without it every `Graphic_Collection` logs "No textures found" and falls back to `BaseContent.BadGraphic` | the five real `UniqueRevolverA..E` PNGs and their five `_m` masks (128×128, pulled out of the real `Odyssey` asset pack), plus the revolver and assault-rifle icons and four DDS from `assets/iconpipe` |
| `Config/ModsConfig.xml` | `ModLister.RebuildModList()` throws `Sequence contains no matching element` when no official mod can be found | `ci/ModsConfig.xml` (Core + Odyssey) written into the game's config folder before boot |
| `Microsoft.Extensions.*` / `System.Text.Json` 11.0.0 | `Brutal.Logging` and `Microsoft.Extensions.Logging.Console 11.0.0` bind to 11.0.0.0 assemblies; the .NET 10 shared framework supplies 10.0.0.0 copies | a temporary `net10.0` project restores `Logging.Console` + `ObjectPool` 11.0.0, then the workflow copies the exact 11.0.0 package DLLs (including `ObjectPool`, `DiagnosticSource`, `System.Text.Json`, `IO.Pipelines`, `Text.Encodings.Web`) into `dlls/` |
| `libstb.so` | `.dds` icons are decoded through the port's native `gli` bridge (`Brutal.Gli` → `libgli.so`, a C shim over g-truc/gli with `load`, `loadFromMemory`, `extent`, `format`, `levels`, …). Without it `Texture2D.LoadFromFile` logs *"Substituting magenta placeholder"* and the icon is a 2×2 magenta texture | `natives/stb_shim.c` compiles `stb_image`/`stb_image_write` into `libstb.so`, and `ci/dds_to_png.py` converts the DDS corpus to PNG first (BC7 via Pillow, BC4 block-by-block, both already used by `pipe/`) |
| `Waylith.Windowing.dll` | `RimWorld.dll`/`Program.Main` constructs `ApplicationIdentity` and the port's real windowing types; the 5 KB release stub lacks constructors and members, so the managed host aborts before `Root.Start` | real v0.0.47 game assembly committed at `ci/deps/Waylith.Windowing.dll` (2,780,160 bytes; SHA-256 `2be80d89b0ba0fc8667259826dcb205cf05c6f0ca5bc9769418cf9b28ba8c12d`), copied into `dlls/` before assembly; it is CI-only and never enters the mod zip |
| `com.rlabrecque.steamworks.net.dll` | `Verse.Steam.SteamManager` binds to the game's Steamworks.NET assembly during `Program.Main` | real v0.0.47 assembly committed at `ci/deps/com.rlabrecque.steamworks.net.dll` (453,120 bytes; SHA-256 `885f49b14a5ee3e463f0a7eb671c30e534c2ddf9f0faac4d8d1ee9a862086795`); CI-only |
| Additional real game assemblies in `ci/deps/` (`Waylith.UnityCompat`, `Waylith.AssetBake`, `Waylith.Injection`, `Waylith.VideoDecode`, `Brutal.ImGui`, `ISharpZipLib`, `ZstdSharp`, `K4os.*`, `PsdSharp`, `CommunityToolkit.HighPerformance`, `IndexRange`, `Microsoft.Bcl.Memory`) | direct `AssemblyRef` dependencies of `RimWorld.dll`, `Waylith.dll`, and `Assembly-CSharp.dll`; without them `Bootstrap.Initialize` or `Waylith` static initialization fails | real v0.0.47 DLLs committed under `ci/deps/`, verified by `ci/deps/SHA256SUMS` and documented in `ci/deps/PROVENANCE.md`; CI-only |
| `RimWorldWaylith.PrepatcherCompat.dll` | `Bootstrap.Initialize` binds to the port's Prepatcher facade before `Root.Start` | real v0.0.47 assembly committed at `ci/deps/RimWorldWaylith.PrepatcherCompat.dll` (66,048 bytes; SHA-256 `ef415ffb67d11449fc7857d2a35ae93544e7f6102bf9f90b855e6e0fade0c51b`); CI-only |
| name/backstory text | `PawnNameDatabaseShuffled`'s static ctor reads `Resources/Text/Names/*.txt`; `WorldGenerator` touches it, so world generation dies with a `TypeInitializationException` | `game/Resources/Text/Names` + `game/Resources/Backstories/Solid` (pulled out of the real `Assets.zip`) |

A headless-only startup hook at `ci/depsresolver/` resolves the 11.0.0 `System.Text.Json`, `System.Diagnostics.DiagnosticSource`, `System.IO.Pipelines`, and `System.Text.Encodings.Web` assemblies from the run directory when the .NET 10 shared framework would otherwise shadow them with 10.0.0 copies. The scenario hook installs the same resolver before its own work.

No Vulkan loader, no Vulkan device, no GLFW, no ImGui: `EngineApplication`'s
constructor returns immediately after the audio stub when `Options.Headless` is set, `Bootstrap`
skips `ConfigureFrameRenderer`/`ConfigureTextureRuntime`, and `RunHeadlessLoop` is pure managed
code. Textures stay CPU-side (`UnityStubs.Texture2D` wraps `Waylith.Rendering.Texture2D`), which is
enough for `Widgets.GetIconFor`.

## Mod boot gate

Before the icon scenario, `headless.yml` builds `mod/AgentTouchFix.csproj`, installs the staged mod under `run/Mods/sleepsheep.waylith.wtio`, adds that package ID to the deterministic `ModsConfig.xml`, explicitly creates `/data/data/com.ports1de.waylith/files/game/agenttouchfix.diag` so this evidence run opts into file logging, and runs a short `-QuitAfterBoot -Verbose` boot. Normal gameplay does not create or write `agenttouchfix.log` unless the user enables the settings switch or that explicit diagnostics override exists.

Because the Android runtime injects `WaylithClr.*` into `System.Runtime`, the headless run replaces the real `Waylith.Injection.dll` and `RimWorldWaylith.PrepatcherCompat.dll` with minimal no-op shims from `ci/headlessshim/` inside `run/`. This is a documented boundary: the gate validates mod loading and the rest of the managed host, not the Android injection/prepatcher layer.

The gate requires the real host to reach `initialize finished` with `exit_code=0`, and reads `/data/data/com.ports1de.waylith/files/game/agenttouchfix.log` to require:

- `Ports1de.TouchSignal resolved (17 members)`
- `TouchGestureEngine patches not installed: PortUI copy has no managed caller in Waylith 0.0.47; pointer recovery N/A`
- `legacy RwHost input-release patches not applicable`
- `cursor park backend: UnityEngine.InputSystem.InputSystem.QueueMouseMove`
- a `patch summary:` line; `failed=0` passes, or every failure must be `The method or operation is not implemented.` with a `MonoMod.Core.Platforms.PlatformTriple.CreateCurrentSystem()` stack, which is the known stock-CoreCLR detour limitation

The log is copied to `out/agenttouchfix.log`; the deterministic vanilla config is restored before the icon scenario runs. This proves managed-host startup, mod loading, target resolution, and the 0.0.47 reflection contracts, but not Harmony detour execution or real Android touch gestures/UI behavior.

## The scenario

`ci/scenario` is a `DOTNET_STARTUP_HOOKS` assembly. It waits for
`Waylith.Runtime.WaylithAppState.BootCompleted` (raised on the main thread by
`Bootstrap.RaiseBootCompleteOnce` once `PlayDataLoader.Loaded` is true) and then:

1. reports the loaded `DefDatabase<ThingDef>` size, every def carrying a `CompProperties_UniqueWeapon`,
   and the five `Graphic_Single` sub-graphics behind `Gun_Revolver_Unique`'s `Graphic_Random`;
2. calls `SceneManager.LoadScene("Play")`. `Bootstrap.BuildPlayScene` adds a `Root_Play`, whose
   `Start()` creates `UIRoot_Play` (the cast `Find.MapUI` makes) and then queues the game's **own**
   quick-test long event: `SetupForQuickTestPlay` → `GameInitData.PrepForMapGen` →
   `Scenario.PreMapGenerate` (`ScenPart_PlayerFaction` plants the player `Settlement`) →
   `Game.InitNewGame` → `MapGenerator.GenerateMap`. No world or map is re-implemented here; the
   scenario only waits (off the main thread) for `Current.Game.CurrentMap` and then queues its own
   phase 2 as a non-async long event, i.e. on the main thread;
3. makes `Gun_Revolver_Unique` with `ThingMaker.MakeThing`, spawns it with `GenSpawn.Spawn` into that
   map, and calls `Widgets.GetIconFor(thing, size, rot, stackOfOne, …)` — the exact overload
   `Widgets.ThingIcon` uses, so the texture is the one the graphic picks for this thing id
   (`Graphic_Random.SubGraphicFor` → `thingIDNumber % subGraphics.Length`);
4. decodes the texture with `GetPixels32()` and writes a PNG with a small encoder inside the hook
   (deflate via `ZLibStream`, CRC32 written here — the engine's `EncodeToPNG` is not used), then
   prints coverage, mean RGB, mean alpha, distinct colours, bbox and the PNG's sha256;
5. asserts: five variants loaded, the icon is one of them, its index is the index the graphic picks
   for that thing, it is not `BaseContent.BadTex`, not the 2×2 placeholder, not a `*_m` mask,
   128×128, its material's main texture is the same texture, all 16384 pixels decoded, coverage in a
   plausible band, G and B are not zero (a BC4 mask would be (R,0,0)), the PNG is on disk, the thing
   is spawned, a second thing gets the variant its own id selects, and each of the five variants
   resolves to a real 128×128 texture. `RESULT=OK` requires all of them.

### Why the map mesh is left unbuilt

`Map.FinalizeInit` defers `MapDrawer.RegenerateEverythingNow()` to the end of the `GeneratingMap`
long event. On this runner that pass dies in `SectionLayer_Gas`'s constructor: `GasMat` is null
because `Things/Gas/GasCloudThickA` is not in the shipped texture subset, so only the first
`Section` is attempted and `sections` is left allocated with null entries. `Thing.SpawnSetup` →
`DirtyMapMesh` then dereferences a null `Section`. The scenario puts the drawer back into the state
`MapDrawer.MapMeshDirty` explicitly treats as a no-op (`sections == null`, the state every map is in
before that deferred pass) and logs `mapMesh=incomplete(0/225)->null`. The icon path never reads the
mesh; the spawn, the thing, the map and the def are all real.

`ci/report.py` is the gate: missing version line, missing `initialize finished`, non-zero exit code,
`RESULT != OK`, a map that is not `OK`, or **any** `assert=… ok=false` line fail the job; the table
it prints goes to the job summary, both full logs and the PNGs/`icon.json` go to the artifact.

