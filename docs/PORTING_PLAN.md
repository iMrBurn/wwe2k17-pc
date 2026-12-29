# WWE 2K17 PC: porting plan and work log

Goal: same result as WWE 2K15 PC / WWE 2K16 PC (game + Title Update 2 + DLC, 60 fps, launcher, native renderer),
on the stock ReXGlue v0.10.1 release.

## Game facts

- Title ID 545408BA, media ID 4F44F525, disc v0.0.0.1 (XGD2, XDVDFS partition at 0x2080000).
- Title Update 2: package `tu00000001_00000000` (28,569,600 bytes), patches the image to v0.0.2.1. Besides
  `default.xexp` it carries updated `pac/` files: the runtime needs them as an overlay on the disc files.
- DLC: content type 00000002, six packages.

## Open work

- [x] Project created with `rexglue init`, codegen from the TU2 image passes.
- [x] First build of `wwe2k17.exe`.
- [x] Boot to the menus.
- [x] setjmp / longjmp addresses.
- [x] TU2 `pac/` (update:) and DLC (dlc_inbox, all 6 open).
- [ ] Port from 2K15 / 2K16: launcher, crash reports, framerate hook, keyboard, native renderer.

## 2026-11-12

- ReXGlue v0.10.1 (prebuilt Windows release). `tools/xiso_get.py` pulls `default.xex` out of the ISO,
  `tools/stfs_extract.py` pulls `default.xexp` out of the TU2 package.
- First codegen: "XEX patch applied successfully" (0.0.0.1 -> 0.0.2.1), then 3 UnresolvedCall
  targets reached only by `b` tail calls (0x82DE01CC, 0x826CC0E0, 0x8309C808), added to
  `config/functions.toml`. Second codegen: 591 files written in 97 s.
- First build (Clang 23.1.3, `win-amd64-release`, 300 steps): links cleanly, `wwe2k17.exe` 104 MB.
  `rexglue init` leaves out the GPU plugin: `rexglue_setup_target(wwe2k17 GPU_PLUGINS xenos)`, as in
  2K15, so `rexgpu-xenos.dll` lands next to the exe. The SDK now lives in the repo's ignored `sdk/`.

### First boot (2026-11-12, stock SDK, Intel UHD, D3D12)

The game reaches its menus (One on One match type list). What it took, in order:
- `--game_data_root=<folder>` (not a positional argument) and the whole disc extracted
  (`tools/xiso_get.py --all`). Title Update 2's `default.xexp` must sit beside `default.xex` in the game
  folder: the loader applies the update only from there ("XEX patch applied successfully ... 0.0.2.1").
  The rest of TU2 (pac files) is mounted as `update:` from `userdata/title_update` (`stfs_extract.py --all`).
- Missed entry points: `tools/find_functions.py` (from WWE 2K16 PC) on the decrypted TU2 image
  (`XexTool -p default.xexp -e u -c u`), then `tools/make_fptrs.py`: 206 pointer targets in
  `config/functions_fptrs.toml` (code-built addresses 0x100 bytes or less after their reference are
  dropped as in-function labels), setjmp 0x831BA200 / longjmp 0x831B9EE0 in `config/setjmp.toml`.
  The first FATAL was 0x83278B38, a static initialiser only reached through a pointer.
- Ranged physical allocations (Yuke's engine, 2K15/2K16 patched the SDK): `[[midasm_hook]]` at
  0x82241770 shifts [min, max] up by 0x1000 (`src/memory_hooks.cpp`). The ~458 "BaseHeap::Alloc failed
  to find contiguous range" lines remain after it: they look like the game probing free memory, not a
  blocker. To check later.
- `cache:` drive: not in the stock SDK, mounted from `userdata/xbox_cache` in `OnPostSetup` (as 2K16).
- `gpu_plugin = "xenos"` in `wwe2k17.toml` (copied from `wwe2k17_runtime.toml`): without it the stock SDK
  runs with no GPU and ignores the game's ring buffer. `gpu_backend = "vulkan"` was ignored on this run
  (log shows Direct3D 12 on the Intel UHD): to check.
- `NtQueryInformationFile(XFileXctdCompressionInformation) unimplemented` is expected; 2K15 found that
  answering "not compressed" hangs the first menu load. Leave it.

### Graphics, memory, DLC, first match on screen (2026-11-12 evening)

- GPU: the prebuilt `rexgpu-xenos.dll` of v0.10.1 has the D3D12 backend only (no Vulkan cvars at all), so
  `gpu_backend = "vulkan"` cannot work; D3D12 it is. The run used the Intel UHD because the laptop was on
  battery (its RTX disappears from Windows then): keep it plugged in for tests.
- The ~458 "BaseHeap::Alloc failed to find contiguous range" lines all come in the same 0.1 s at boot, on one
  thread, never again: the engine probing for its largest free block. Harmless, left alone.
- FATAL 0x82371598 after ~1.5 min: a virtual-call thunk (lwz r12,0(r3) / lwz r11,N(r12) / mtctr / bctr)
  reached only through a computed address. `tools/scan_thunks.py` (from 2K16, import stub start passed as
  argument 4: 0x8334CD0C) adds 95 of them in `config/functions_thunks.toml`. Run it on a generation made
  without that file.
- DLC: copy the packages into `userdata\dlc_inbox\`; `Wwe2k17App::InstallDlcInbox` installs each one with the
  SDK's own `ContentManager::InstallContent` and deletes the copy. The game lists all 6 and opens them as
  `dlc0`..`dlc5`.
- FATAL "Dispatch thread: deferred completion threw 'Invalid UTF-8'" ~30 s after boot, only with DLC: the
  title calls XamContentCreateEx("dlc0" on its stack, &content_data, ..., overlapped); the SDK runs the call
  100 ms later and only then reads the root name, by which time the stack buffer is garbage. Midasm hook at
  0x82B6084C (`src/content_hooks.cpp`) copies root name + XCONTENT_DATA into a ring of guest heap slots and
  points r4/r5 at them. The content data itself was fine (logged hex).
- Result: 2+ minutes without a crash, the attract-mode demo match renders correctly (Kevin Owens vs Sami Zayn,
  referee, crowd), title screen shows version 1.02, then the save warning screen. A played match from the
  menus is still to test (stopped: WWE '12 was open at the same time and the key script sends global keys).

### Title Update 1.04 (2026-11-12, night)

- In game, the Future Stars and Hall of Fame DLC said "requires a more recent version of the game" on TU2
  (1.02). The Xbox 360 got a later update, 1.04 (prepares Hall of Fame Showcase): package
  `tu00000001_00000000`, 109,420,544 bytes, image 0.0.4.1. Aurora's cached TU list only knew TU1/TU2.
- Same procedure as for TU2: 3 tail-call targets (0x826E3558, 0x830CA7D0, 0x82E0E38C), 209 pointer-only
  functions, setjmp 0x831ED470 / longjmp 0x831ED150, 237 thunks (import stubs from 0x83380E2C).
  Hooks moved: ranged physical alloc 0x822516F0, XamContentCreateEx 0x82B8E734.
- Result: 2+ minutes, all 6 DLC opened, RAW arena entrance renders. DLC message not re-checked yet (needs
  the menus).

### Discrete GPU (2026-11-12, night)

- The user's first real test ran on the Intel UHD although the laptop was plugged in and the RTX 5070 visible:
  the SDK's `d3d12_adapter = -1` takes the first DXGI adapter. `Wwe2k17App::OnPreSetup` now sets
  `d3d12_adapter` to the adapter with the most dedicated video memory (unless the player set it), and
  `main.cpp` exports NvOptimusEnablement / AmdPowerXpressRequestHighPerformance as 2K15 does.
- The 4,278 "page count too big" + ~4,800 parent-heap lines at match load are the same allocator probes 2K15
  measured (4,281) and found harmless.
- Not ported yet from 2K15 (TU4 addresses there, each needs its 2K17 function found by shape): render-thread
  ring-wait sleep (CPU), SetFrameRate 60 fps, job hand-off order (freezes on 2-4 thread CPUs), NULL-pointer
  crash guards, camera cuts on finishers, "Xbox 360" -> "PC" texts, crash reports, launcher.

### Render wait, pacing, and the D3D12 hang (2026-11-12, night)

- The XDK D3D library sits at a constant offset from 2K15 TU4 here too: D3DDevice_Swap (only VdSwap caller)
  is sub_82BB2488 = 2K15 sub_82BADF20 + 0x4568. Predicted ring poll sub_82BB0C18 (has the db16cyc delays),
  ring/fence waits sub_82BB46E8 / sub_82BB40E0 (both call the poll): all are function starts.
  `src/render_hooks.cpp`: 2K15's ring-wait yield + a "Guest pacing" log line every 5 s from Swap.
- Before the yield, on D3D12: game 221 % of a core, one thread 87 %.
- With the RTX 5070: 60.0 fps steady in the attract demo, then
  `D3D12 device removed: HRESULT 0x887A0006 - DEVICE_HUNG` about 100 s after launch, when the demo match
  loads. Same as 2K15 (TDR in the first 3D scene, NVIDIA and AMD; readback_resolve=none avoids it but draws
  nothing). 2K15/2K16 use the Vulkan backend; the prebuilt v0.10.1 plugin has none, so the SDK has to be
  built from source with REXGLUE_USE_VULKAN=ON (2K16: tools/setup.ps1 / build-sdk10.ps1).

## 2026-11-13: SDK from source, Vulkan, native renderer

- SDK: ReXGlue v0.10.1 source (tag clone with submodules, `sdk/rexglue-src`), WWE 2K15 PC's null GPU patch
  (`patches/sdk/0001-null-gpu.patch`, applies cleanly), built with clang-cl, REXGLUE_USE_VULKAN=ON, D3D12 ON,
  Tracy off (`tools/build-sdk.ps1`, ~10 min on 20 jobs), installed to `sdk/rexglue-install`. `tools/build.ps1` uses
  it when present. The Xenos plugin now has Vulkan and a "null" backend.
- wwe2k17.exe: `Wwe2k17App::OnPreSetup` loads the Xenos plugin with `wwe2k17_gpu_backend` (default "vulkan", then
  "any").
- wwe2k17_native.exe: WWE 2K16 PC's native renderer (re:Blue + plume, Vulkan; `src/reblue`, `src/native`,
  `src/native_xr`, `cmake/native_renderer.cmake`, deps copied to `native-deps/`), Xenos plugin in "null" mode for the
  guest command stream. The D3D library of 2K17 is reordered relative to 2K16: only Present/Swap/Sync are 2K16 -
  0x80088; all 22 hooked functions were found by instruction similarity (`tools/match_functions.py`, every one 1.00)
  in `src/native/wwe2k17_d3d_names.h`. Only link gap: `GetFileIoStats` (a 2K15 SDK patch), stubbed.
- First native run (RTX 5070, Vulkan 1.4): 611 game shaders converted on first start (~20 s, stutters meanwhile),
  then the NXT attract demo match renders correctly at 60.0 fps, whole game ~92 % of one core (Xenos D3D12: 221 %).
  No device hang (the D3D12 emulation hung at that point).
- Next: D3D12 and D3D11 builds of the native renderer from WWE '12 PC (it has wwe12_d3d12 / wwe12_d3d11 exes; 2K16's
  copy is Vulkan only), a played match from the menus, the remaining 2K15 ports (60 fps SetFrameRate, job hand-off,
  crash guards, texts), launcher integration.
- wwe2k17.exe on the Vulkan backend (same session): 140 s, past the attract demo match load, 58-60 fps, no hang.

## 2026-11-13: D3D12 and D3D11 native builds (from WWE '12 PC)

- User's decision: like WWE '12 PC, the D3D12 / D3D11 exes carry the game's shaders converted at build time
  (CLAUDE.md hard rules: exception). The Vulkan exe still converts them on the player's PC.
- Shaders: 2K17's .pac files are XCTD-compressed (0x0FF512ED), so WWE '12's find_shaders.py finds nothing in them.
  The game creates all 611 shaders at boot instead: `--wwe2k17_dump_shaders=<folder>` in the Vulkan exe writes each
  container; `tools/dump_shaders.ps1` runs that, builds reblue-XenosRecomp's CLI (work/xenosrecomp-build) and writes
  generated/native/shader_cache.cpp + work/shaders/d3d11/hlsl. (A first try passed the folder through `powershell
  -File` and its spaces cut it: 611 files landed in Desktop\WWE, moved back and the folder removed.)
- Renderer: a full 3-way merge of WWE '12's re:Blue (HEAD f06b344, base 5601b0a = the copy 2K15/2K16 took) gave 9
  conflicts, but the glue (svr_resources.cpp) had 12 more where 2K16 and WWE '12 both reworked attire read-backs:
  dropped. Instead WWE '12's D3D commits only (f1b5864 d106d11 71bd3f3 f220536 9d96e9e de87fc5 eaa5863 9bcd772 b47cf9d
  c987d89 8d97c15) replayed file by file on src/reblue: one conflict (device.cpp, kept 2K16's GPU fallback loop and
  made its Vulkan feature check Vulkan-only). Added `Wwe12DxcAvailable` (src/native/wwe2k17_dxc.cpp).
- plume: WWE '12's copy (D3D11 backend from the SvR 2011 PC port, D3D12 fixes) with 2K15/2K16's Vulkan pipeline cache
  merged in (two conflicts, both sides had a pipeline cache: kept ours). The old copy stays as native-deps/plume.2k16.
- XenosRecomp: WWE '12's shader_common.h / shader_recompiler.cpp / dxc_compiler.cpp (SVR_DXIL_DEPTH_FLIP: z' = w - z
  in vertex shaders, D3D12 cannot take MinZ > MaxZ). Without them the D3D12 picture was a blurred empty arena (no
  wrestlers, no ring): exactly WWE '12's "keep the reversed depth" trap. Our older files kept as *.2k16.
- cmake/native_renderer.cmake: three variants (Vulkan run-time shaders; D3D12 pre-linked DXIL from wwe2k17_prelink =
  WWE '12's wwe12_prelink; D3D11 DXBC by tools/convert_shaders_d3d11.py with the Windows SDK's fxc). D3D exes are
  built when generated/native/shader_cache.cpp exists.
- Results on the RTX 5070 (attire demo matches, no keys sent): D3D12 12_2, Cesaro vs The Miz, 60.0 fps, 100 s; D3D11
  11_1, Balor vs Joe, 59.4-59.9 fps, 100 s; wwe2k17_native.exe (Vulkan) rechecked after the converter change.

## 2026-11-13: fixes from WWE 2K15 / 2K16 PC

- 60 FPS scenes (`src/framerate_hooks.cpp`, from 2K16 PC's framerate_hook.cpp + 2K15 PC's automatic fallback): 2K16's
  60->30 / 30->60 switches found by instruction similarity, both 1.00 (sub_82A94AA8, sub_82A94B48; 2K16 sub_82B23E80 /
  sub_82B23F20), timing block 0x837C4710 (lis/addi of both). Skipping the switch to 30 keeps the engine's time step
  at 60; a scene that cannot hold 60 (2 x 90 frames over 19 ms) goes back to 30 for the session. Cvars
  wwe2k17_60fps, wwe2k17_60fps_auto, wwe2k17_60fps_auto_ms. Not seen firing yet: the attract demos have no entrance.
- PC texts (`src/text_hooks.cpp`, 2K15 PC's text_hook.cpp): "incorrect header check" at 0x82076718 is used by
  sub_82B5D9B8 (zlib 1.2 inflate shape, hooked) and sub_82BEB2B0 (a library's zlib 1.1 inflate, left alone).
  First run: 27 "Xbox 360" mentions changed at load. Cvar wwe2k17_pc_texts.
- `REX_LOAD_U32` is gone in SDK v0.10.1: `LoadGuestU32(base, addr)` helpers.
- Not ported: 2K15's job hand-off order fix (no function with its shape in 2K17, even with any offsets: written
  differently or fixed; it only matters on 2-4 thread CPUs), 2K16's NULL memset guard (best match 0.86 only, no crash
  seen), 2K15's crash guards and finisher camera cuts (need 2K15's generated code, not on this PC), 2K16's shadow
  toggle and EXIT menu.

### Shadows option, EXIT menu, scripted input (2026-11-13)

- `src/shadows.cpp`: the ring mat plane shadow pass (sub_82ACF100, 2K16 TU3 sub_82B5F7F0, similarity 1.00 with the
  same 2,764 instructions) can be skipped with `wwe2k17_shadows = false` (weak graphics chips).
- `src/exit_menu.cpp`: WWE 2K16 PC's EXIT menu ported. String 35178 ("WWE SHOP", same ID in 2K17) becomes EXIT and
  swaps with OPTIONS so it is last; the Xbox Live entry (35243) and its offline notice (30041) are removed; EXIT opens
  the game's Yes/No dialog and closes the window. The 12 functions were matched by instruction similarity (1.00 for
  most; CheckMenuItemVisible 0.95 and ResolveMenuAction 0.79, arguments checked by hand); the sentinel descriptor is
  menu_obj + 11480 (2K16: 11472) and the DialogManager global 0x8379A62C, both read from the matched code. 2K16's
  SetupMenuSlot brightness override is left out (its slot layout differs, 0.85). Seen in the log: string 35178
  patched. Off with `wwe2k17_exit_menu = false`. The menu itself is not navigated yet.
- `src/test_input.cpp`, `src/script_input.h`: WWE 2K16 PC's scripted controller (WWE2K17_TEST_INPUT=1, commands in
  logs\test_input.txt), plus XInputGetKeystroke events, which 2K17's "Press Start" screen reads instead of the button
  state. `tools/send_keys.ps1` posts keys to the game window only (safe while another game is in use).

### Movies: judder and ghost images (user report 2026-11-13, not fixed yet)

Measured on the user's screen recording of the intro (`game/movies/menu/WWE17_OPEN.bk2`) and the matching log:
- Presentation is perfect: 60.0 fps, max gap 19.5 ms, 0 hitches, GPU wait 0 %.
- The renderer uploads ~100 texture mirrors a second during the movie, costing 135-147 ms of render-thread CPU each
  second; render-thread work is 11.8-13.7 ms per 16.7 ms frame. A Bink frame is 3 k_8 planes (Y/cR/cB, see
  native_texture_mirror.cpp), so ~100/s = ~33 movie frames a second: the decode rate is right.
- In the recording the picture changes only ~20 times a second, in an irregular rhythm (runs of 3 and 7 changed
  frames separated by repeats): that is the judder.
- Root cause found in `GetOrCreateNativeMirror`: a mirror whose source changed is **evicted and recreated** (the old
  GPU texture goes to the pending-destroy list). For a movie that is 90 GPU texture creations and destructions a
  second instead of 90 content updates into the same textures.
- Ruled out: the 60 FPS hook (never fired in that run), the sampled hash (`svr_texture_full_hash`, added as a
  diagnostic, shows the sampling is not missing plane updates), presentation pacing.
- The doubled face on some shots is at least partly the video's own double-exposure style: the Xenos emulation build
  shows the same look on the Cena shot. To confirm once the judder is fixed.

### Movies fixed: textures refilled instead of recreated (2026-11-13)

`GetOrCreateNativeMirror` used to evict a mirror whose bytes changed and build a new host texture (with its view
and a new bindless slot), retiring the old one. A Bink movie frame is 3 k_8 planes, so the intro ran that 90 times a
second. Now, on the per-frame rebuild path only (`name_va == 0`, from `SvrResolveTexture`), the existing mirror is
offered to the builder: when it describes exactly the same texture (format, size, mips, view dimension, and it owns a
descriptor), `BuildBCMirrorCore` uploads into it and returns it, so the map entry, the view and the slot are kept and
nothing is retired. Anything else evicts and rebuilds as before. The fetch swizzle is only re-applied to a refilled
mirror when the game changed it (applying it rebuilds the view), tracked in `g_native_swizzles`.

Measured on the intro (`game/movies/menu/WWE17_OPEN.bk2`), native Vulkan, RTX 5070:

| | before | after |
|---|---|---|
| host textures created per second | ~100 | ~36 |
| render-thread CPU for them | 135-147 ms/s | 11-13 ms/s |
| render-thread work per frame | 11.8-13.7 ms (of 16.7) | 0.9-2.3 ms |
| frames over 25 ms | 1-2 per 600 | 0 |

The user confirmed the movie is smooth now. Vulkan, D3D12 and D3D11 all boot and play the intro with no FATAL; the
picture changes 32-38 times a second in all three (the measuring script tops out around 33-40 captures a second, so
that is its ceiling, not the game's). `svr_texture_refill = false` restores the old behaviour if a texture is ever
seen holding stale contents.

### CPU: dynamic geometry (2026-11-13)

WWE '12 PC's geometry work since our base was never taken: commits 3b6048c (dynamic geometry copied without a full
hash, hashed every 8 frames to catch it settling, settled after 60 frames instead of 300, and the game's own D3D
bodies timed inside our hooks) and 20676db (`svr_geometry_sample_min`, and the [perf] line now says how much of the
hashing is in buffers under 32 KiB) replayed on `src/reblue` and `src/native`. One conflict, `svr_hook.h`: kept our
`svr_hooks_off` switch and added their WWE12_CPU_ZONE(kGuestD3D) around the game's D3D body.

Measured on the attract demo match (two wrestlers, referee, crowd), same scene before and after:

| | before | after |
|---|---|---|
| render-thread work per frame (RTX 5070) | 8.0-12.5 ms | 5.0-5.3 ms |
| frames over 25 ms, per 600 | 1-4 | 0 |
| geometry hashed per frame | 2.33 MB | 1.77 MB (1.74 of it in buffers under 32 KiB) |
| Intel iGPU + 2 CPU threads | 30.0 fps | 46-52 fps |

The 2-thread case is now render-thread bound (work 18-21 ms per frame). Hashing itself is not the cost left: 1.74 MB
at xxHash speed is about 0.2 ms, so the win came from the copies and compares 3b6048c removes, not from hashing less.
Lowering `svr_geometry_sample_min` would buy ~0.2 ms and risks missing a change: left at 32 KiB.
The picture was checked on the demo match and the menus: no geometry or texture corruption.

Not taken yet from WWE '12 PC (they touch `svr_resources.cpp`, where 2K16 and WWE '12 diverged and a full merge gave
12 conflicts): e73b139 (remembered pipelines built at startup, shader stutters), c615578 (read-backs of a streak
become one copy at frame end, match start on weak GPUs), d1084cc / f8a431d / 6b9cb26 (turbo loading and fast boot),
6bef73b (adaptive V-sync). The render-thread split in the [perf] line is still Android-only here (WWE '12 enabled it
on PC in 31e4c93): worth taking before optimising the 2-thread case further.

### Shader stutters: remembered pipelines built at startup (2026-11-13)

WWE '12 PC's e73b139 replayed on `src/reblue` and `src/native` (one conflict, `svr_resources.h`: kept our
`SvrResolveTexture(u32)` signature, since the `check_every_use` argument comes from aaf6b78 which we did not take,
and added their `SvrPrecreateReplayObjects`). The pipelines remembered in `userdata/cache/pipelines.bin` now have
their shaders and vertex declarations made at startup in the background instead of in the draw that first needs them.
In the log: "recorder: 189 pipeline(s) loaded", "boot: 123 shader(s) and 0 vertex declaration(s) made at startup
(12 declaration(s) not known yet), 1 ms".

Honest result: this moves the cost rather than removing it, and that is the point. The first run with a
`pipelines.bin` to replay showed more hitches in the first 30 s (3, 3, 2 per 600 frames, max 48-68 ms) than runs with
no file to replay (1, 0, 0) and none after that. I could not show the gain it is meant to buy: a fast PC builds those
pipelines on demand without a visible stutter, and the weak-configuration comparison was invalid (the run happened to
sit on the title screen, not in the demo match). Kept because it is the trade WWE '12 PC made for real shader
stutters, it costs 1 ms of startup work, and the demo match and menus render correctly.

### Loading times: not portable from WWE '12 PC

`wwe12_load_turbo.cpp` is 619 lines hooking WWE '12's own code (its frame barrier sub_827DEA20, its loader
sub_82819258, its resource-name builder sub_825B85B8, its replay-phase global 0x8317B7BC). Fast boot
(`wwe12_intros.cpp`) is the same. Porting them means finding each of those in 2K17 first, a job of its own.
Before that, the port has no loading numbers at all: `GetFileIoStats` is stubbed to zero here
(`src/native/wwe2k17_native_stubs.cpp`), which is why every `[load]` line says "read 0.0 MB in 0 calls". WWE 2K15 PC
has an SDK patch for it (`rexglue-sdk-iostats.patch`); applying it to `patches/sdk` would give real read volumes and
times, and that is the step to take before optimising loading.

### First match actually played (2026-11-13, by the user)

A 9-minute session on `wwe2k17_native.exe` (Vulkan, 1920x1080): menus navigated, a full match played with entrances,
EXIT menu used. The user's verdict: "plutot propre" and the quit menu works. No FATAL, no crash.

What this verified that no amount of attract-mode testing could:
- The EXIT menu port works on screen, not just in the log: string 35178 patched, the Xbox Live offline notice
  suppressed (string 30041), "quit confirmation shown" and the game closed from it.
- The 60 FPS hook fires and holds: three scenes kept at 60 instead of 30, 22.1 s, 21.7 s and 15.8 s long
  (two entrances and a victory scene). The automatic fallback never triggered, so this PC holds 60 in them.
- A match runs at 59.2-59.9 fps.

What it also exposed, and the attract loop never did: **shader stutter at the entrance**. 63 pipelines were compiled
on the render thread during the session, 55 of them in the twenty seconds of the first entrance, and that is exactly
where the two freezes are: 1448 ms and 798 ms, plus a window with 34 frames over 25 ms. Those pipelines were not in
`pipelines.bin` because no one had ever played a match: the file only held what the attract loop needs. It grew from
29,500 to 39,328 bytes during the session, so the next run should build them at startup instead (e73b139). That is
the measurement I could not make earlier and it should be made now: play the same match again and count the
"render-thread compile (miss, not in residual)" lines and the freezes.

### Transition videos: the native renderer was cleared (2026-11-13 report, re-checked 2026-11-14)

The user reported "mini visual bugs" on the transition videos, like the intro. Compared the same attract transition
(the smoke sweep that ends the demo match and brings up the WWE / 2K17 logo) in both renderers, recorded with
`ffmpeg -f gdigrab -i title=<window title>` (the PrintWindow capture of `tools/capture_window.ps1` returns stale
frames on this window while the game is in some scenes: it gave 30 identical images while the log showed the game
rendering a 3D scene at 33 fps, so do not trust it for this):

| | Xenos emulation (reference) | native renderer |
|---|---|---|
| smoke sweep | soft gradient, fades over the scene | flat grey wash over the whole picture |
| WWE / 2K17 logo | clean edges, even fade | blocky black edges around the logo |

So it is not the source video: the Xenos build shows the same transition correctly. The look points at the
transition's transparency being applied as a flat layer instead of a gradient, i.e. the alpha of those video frames
(or the blend state of the draw that composites them) is mishandled in the native path. Next step: find the draw
that composites the transition video (the Bink planes are k_8 mirrors, see native_texture_mirror.cpp) and compare
its blend state and alpha source with what the Xenos path does. Frames kept for reference in the scratchpad
recordings (`nat_rec.mp4` around 31-33 s, `xen_rec.mp4` around 39-41 s).

### Universe: Story Collection unlocked (2026-11-13, finished and tested 2026-11-14, src/universe_stories.cpp)

The Story Collection lists the Universe storylines by category (rivalry, tag, championship, special, secret) with,
for each, a summary made of "clues". The game reveals them as you play: "Complete a story to unlock 15 clues, or
simulate a story to unlock 2 clues" (string 51792), a locked clue reads "???" (51760), and the secret stories need
a number of stories played (51764). The Story Collection also has its own "mark as played", which an achievement
counts (27241).

How it is stored, found from those strings (`tools/list_strings.py` over the tables dumped by the new
`wwe2k17_dump_strings`, then the generated code for the ids):

- `sub_82A59478(records, story_id)` = `records + story_id * 16`, one 16-byte record per story (up to 1024).
- `sub_82A59590` reads record byte +0 = played; `sub_82A596D8` reads byte +3, set beside it by the game's own
  "mark as played" `sub_82A59738`; `sub_82A595F0` reads byte +2.
- `sub_82A609E0(row, definition)` builds one Story Collection row: +0 story id, +4/+8 from the definition,
  +12 played, +16 byte +2, +24 "is in list table 8", +28 "is in table 9", +32 byte +3, +36 the story has clues.
- `sub_82A60AE8(clue)` answers the clue's string id if its +12 is set, else 51760 ("???").
- `sub_8281ACD8(categories, out)` is the STORY CATEGORIES screen: it walks every story
  (`sub_82A5A828` count, `sub_82A5A8C8(i)`), maps id to definition (`sub_82A60BA0` / `sub_82A60CA8`), reads the
  category index at definition+40 and counts with the three record queries above into per-category slots.
- `sub_8281B198` fills that screen's widgets and ends each category with
  `sub_8280B838(widget, count == 0)`: a category is greyed out **only** when its own count is zero. So there is no
  separate "locked" flag to clear - fill the counters and the greying goes away with them.

**First design, wrong.** Hooking only the row builder `sub_82A609E0` and setting row +12 / +32 filled the rows but
not the screen: `sub_8281ACD8` reads the save records directly, so the totals stayed 0/42 ... 0/793 at 0 % and
every category stayed greyed.

**What ships.** The hook forces the three record queries themselves to answer "yes" instead:
`sub_82A59590`, `sub_82A595F0`, `sub_82A596D8` return 1 when they would have returned 0. The save on disk is
never written. The one exception keeps Universe working: `sub_82A7CC20` looks for a story that has *not* been
played in order to schedule the next one, so a thread-local counter around it makes `sub_82A59590` give the real
answer while that call is on the stack. Off with `wwe2k17_universe_stories_unlocked = false`.

Tested 2026-11-14 on `wwe2k17_native.exe`: counters full, no category greyed, a story can be picked, no crash.

**2026-11-14: the comparison above was not like for like.** The two recordings were sampled at different
moments: `nat_rec.mp4` around 31-33 s is the smoke sweep over the demo match, while `xen_rec.mp4` around
39-41 s is a different clip (the standalone WWE logo movie on a black background). Re-sampled at the same
moment of the same transition (`xen_rec.mp4` 53-56 s against `nat_rec.mp4` 30-34 s), the two renderers agree:
both wash the whole picture with thick grey smoke, both show the dark, hard-edged W silhouette in the middle of
the sweep, and both finish on a clean WWE / 2K17 logo. The "flat grey wash" and the "blocky black edges" are
what the transition looks like, not a native-renderer fault.

The draw log confirms the native path handles it properly. The user pressed F9 during the Main Event
transition (`logs/run-20261114-092437.log`): the frame is two draws, one per Bink movie composited on top of
each other, and each binds **four** planes - Y 640x640, two chroma 320x320 and an **alpha plane** 640x640 - all
mirrored as R8_UNORM with swizzle (R,R,R,1). The guest blend register is 0x07060706, i.e. plain
SRC_ALPHA / INV_SRC_ALPHA on both colour and alpha, with alpha test GEQUAL 0.004. The alpha plane asks for
POINT filtering where the other three ask for LINEAR, and `sampler_cache.cpp` honours that per fetch constant.
No texture was rejected and no shader warning was logged.

Method worth keeping: F9 logs the next frame's draws (`src/native/svr_draw_log.cpp`, `SVR_DRAW_LOG=<frame>`
does the same by frame index), and it reads the guest's own register shadows, so it says what the game asked
for rather than what we did with it. And before chasing a renderer difference, sample both recordings at the
*same* moment of the *same* scene: the attract loop plays several different movies.

### Everything prepared at the first start (2026-11-14)

The user's call for the 0.1: the first start should do the graphics work once so a player is left alone
afterwards. The machinery was already there and half connected.

**The gap.** `svr_pso_boot_objects` builds the shaders and vertex declarations of the remembered pipelines at
startup so the pipelines are compiled in the background before any draw needs them. Its boot line said
`0 vertex declaration(s) made at startup ... (13 declaration(s) not known yet)`, and `userdata/cache/declarations.bin`
never appeared. The reason: `RememberDeclaration` was only called from the `WWE12_NO_CREATE_SHADERS` path,
because WWE '12 builds its `D3DVertexDeclaration` objects itself. WWE 2K17 calls
`D3DDevice_CreateVertexDeclaration`, so its declarations arrive through `SvrOnVertexDeclarationCreated`, which
did not remember them. Without the declaration a remembered pipeline cannot be built at startup, so it was
compiled on the render thread at its first draw - a stutter on each new screen.

Calling `RememberDeclaration` there too (outside `g_object_mutex`: the store takes its own lock and writes the
file) fixes it. Measured on the attract loop with the same `pipelines.bin`:

| | declarations made at startup | not known yet | render-thread compiles |
|---|---|---|---|
| before | 0 | 13 | 9 |
| after | 13 | 0 | 0 |

**Shipping it.** `tools/package.ps1` (new) builds `dist/WWE2K17-PC` with the four renderers, their settings and
libraries, the launcher when one is built, and the two seed caches from the developer's machine copied as
`pipelines_seed.w12p` and `declarations_seed.w12d`, which `ReplayBootCache` loads beside the per-player
`userdata/cache/pipelines.bin`. Same recipe as WWE '12 PC. The script copies nothing from `game/`, `game_tu/`
or `userdata/title_update/` and refuses to finish if a game file ends up in the folder. The package is about
440 MB, nearly all of it the four recompiled exes (100-110 MB each).

**What the seed still needs.** It only holds what this machine has drawn. To cover a player's first hours the
seed should be grown by exercising the game once across the menus, the creation suite, Universe and a match
with entrances, then re-packaging. That doubles as the first test of the parts never tried (saves, creation
suite, MyCAREER).

### The stutter was the texture copy, not the pipelines (2026-11-14)

The user recorded the RAW transition and said it was not smooth. The log of that exact minute agreed:
59.6-60 fps throughout, but one frame at **53.9 ms**, and the time was in render-thread *work*, not in a GPU
wait. With the pipelines now built at startup (above), the `[load]` lines pointed straight at textures - and at
something odd: one second built 92 mirrors in 18 ms while another built 90 in 143 ms. Same count, eight times
the time, so it was *which* textures, not how many.

**A wrong turn worth recording.** The first guess was that creating a host texture, its view and a bindless
slot was the cost, and that dropped mirrors should be pooled and refilled like the movie planes. Built and
measured: per-build time barely moved (0.59 -> 0.53 ms) and the worst frame got *worse*. Reverted. The lesson
is the cheap one: measure the thing itself before building the fix.

**What it was.** A `[texcost]` line (kept, in `SvrResolveTexture`: any build over 2 ms with the texture's size,
format and tiling) showed the same two addresses over and over - untiled **1280x720 k_8** buffers, 900 KB,
rebuilt every frame at 2.4 ms each. `UntileFace` walked the face block by block, calling `BaseBlockOffset` and
`CopySwapBlock` per block. A k_8 block is **one byte**, so each rebuild ran that loop 921,600 times to copy
900 KB.

An untiled face is already row by row in the guest, so whole rows can be copied. The fast path is taken only
where that is the same thing byte for byte - `Endian::kNone`, or one-byte blocks, which no endian can swap -
and tiled faces keep the general loop. Measured on the attract loop:

| | per texture build | worst second | builds over 2 ms |
|---|---|---|---|
| before | 0.63 ms | 97 textures in 110 ms | 200 |
| after | **0.09 ms** | 92 textures in **20 ms** | 2 (both tiled 512x512) |

The two that remain are tiled 512x512 mirrors (1-2 MB), which take the general loop as they must.

### Movie smoothness in the native renderer: open, with four causes ruled out (2026-11-14)

After the texture copy fix above the render thread is healthy (worst second 32 ms of texture work instead of
110, one 29 ms hitch per ten seconds), and the user still reports the movies as not smooth. The scene he judges
by is the **arena preview** on the match setup screen (WWE Superstars), a full-screen Bink movie.

**The one solid comparison.** The same arena preview on `wwe2k17.exe` (Xenos emulation) is smooth; on
`wwe2k17_native.exe` it is not. Same game, same movie, same machine: the fault is in the native path.

**Ruled out, each by a flag and a look, none of them it:**

| suspect | flag | result |
|---|---|---|
| the sampled change detection misses plane updates | `svr_texture_full_hash=true` | no change on screen, and the rebuild count per plane does not move, so nothing is missed |
| the in-place refill overwrites a plane the other in-flight frame still reads | `svr_texture_refill=false` | no change |
| the 60 fps hook unsettles the movie clock | `wwe2k17_60fps=false` | no change |
| the mirror pool / creation cost | (see the section above) | reverted, no gain |

**What is measured** (`svr_log_texture_cadence`, new): the preview's planes are rebuilt every 4 frames at
60 fps, so the movie runs at **15 Hz**, and none of its updates are lost. The gaps are not even though: for the
small chroma planes, 14 gaps of 4 against 10 of 3 or 5; for the big 491 KB luma plane, runs of **3 then 1**
frame. A rebuild one frame after another means the plane was mirrored twice for one movie frame, which is what
catching the decoder's write part way through would look like - and the bigger plane takes longer to write,
which is why only it shows the pattern.

**An attempt that made it worse, and is not in the tree.** Acting on that reading, a "settle" rule mirrored a
repeatedly-changing texture only once its content had held for a frame (at most two frames of waiting). The
user's verdict was immediate: *"c'est encore pire"*. Reverted. Either the tearing is not what he sees, or a
frame of latency on the movie costs more than the torn frame does.

**Where to look next.** Not at the change detection, the refill, the frame rate or the build cost - those are
measured and clean. The difference between the two renderers is *when* the plane's bytes are read: the Xenos
path reads guest memory as the GPU executes, a frame after we snapshot it into a mirror. The next thing worth
measuring is the native presented cadence against Xenos on the same scene with a frame-accurate capture, since
the screen recordings compared so far (30 fps, lossy) could not separate 15 Hz from 30 Hz reliably.

#### What WWE '12 PC's rendering session answered (2026-11-14)

Asked directly, since our native renderer descends from theirs through WWE 2K16. Summary of their reply:

- They have **never seen this**: no report of juddering Bink movies in their native build (titantrons, entrances,
  menus). So there is no ready-made fix to port. Their nearest note is a probe (`svr_texture_churn_probe`,
  off by default) that counted about 270 texture rebuilds a second during entrances, most likely the movie
  planes, and genuinely changing content - never studied for smoothness.
- Their full hash on every frame is **not** a movie-related choice: they simply never took 2K16's sampled-hash
  shortcut. So that difference carries no hidden fix either.
- They have **no special handling of the movie path**: no synchronisation with the decoding thread, no special
  upload order. What their projects do have is a rule never to submit or reopen the command list mid-frame
  (GPU waits go at the end of the frame, read-backs are deferred), and the frame cadence driven by the game's
  own SetFrameRate struct.
- Their hypothesis matches the one left open here: Xenos reads the texture's memory **as it executes the draw**,
  while our mirror snapshots the content at another moment, so a mirror taken while the Bink decoder's thread is
  mid-write lands early or late depending on the race - and more often on the bigger luma plane. Two things to
  try: check or mirror the texture as close as possible to the draw that samples it, and find the Bink player's
  **double buffer** (two sets of planes used in turn) and only ever take the set being displayed.
- For frame-accurate capture they use RenderDoc 1.46 (Vulkan layer through environment variables). For cadence
  they would log the Bink player's own frame counter beside the render frame, which would say directly whether
  a movie frame is skipped or shown twice.

**The double buffer is already visible in our own draw log** and was misread at the time as two movies playing
at once. In `logs/run-20261114-092437.log` (F9 during the Main Event transition), three captured frames hold two
draws each, and the plane addresses swap between the two pixel shaders from the third frame on:

| frame | ps 21D36E08AC63A6F4 | ps 9A353D5F5F1B7CD2 |
|---|---|---|
| 1 | 0x1DACB002 | 0x1D98B002 |
| 2 | 0x1DACB002 | 0x1D98B002 |
| 3 | 0x1D98B002 | 0x1DACB002 |

Two sets of four planes (Y 640x640, two chroma 320x320, alpha 640x640) used in turn: that is the player's double
buffer, not two movies. So the second suggestion is testable here with what is already logged - the next step is
to find which set the player considers displayed, and make sure a mirror is never built from the other one.

#### Following the double-buffer lead, and a correction (2026-11-14)

**The movie is 30 Hz, not 15.** The earlier reading here was wrong: a single plane address is rebuilt every
4 frames, but there are *two* sets of planes used in turn, so the movie's own rate is twice that. The arena
preview's planes, from `[texcad]` over the moment the user recorded:

- set A: `0xAF1B69E0` and `0xAF1B6B00` (491,392 bytes each), `0xAF1B6A40` and `0xAF1B6AA0` (163,648 each)
- set B: `0xAF1B6B60` and `0xAF1B6C80` (491,392), `0xAF1B6BC0` and `0xAF1B6C20` (163,648)

Four planes per set, two sets: the Bink player's double buffer, the same shape the F9 draw log showed for the
Main Event transition. Both renderers run this screen at 60 fps (`Guest pacing` says 60.0 in each), so a 30 Hz
movie should change picture every 2 render frames exactly.

**What is displayed is the game's own flip, not our rebuild.** `[texcad]` says when the decoder's write was
*seen*; what the picture shows is which set a draw *binds*. That needed a second line, `[texbind]` (same cvar),
logging every bind of a texture of 400 KB or more. Measured over the preview, the gaps between set flips:

    1 3 2 1 3 2 2 2 2 2 2 2 1 3

Mostly the expected 2, but about a quarter of the flips come as a **"1 then 3" pair**: one movie frame shown for
a single render frame, the next for three. That is the judder, and it is visible in the bind pattern.

**And here is the contradiction to resolve before writing any fix.** Which set a draw binds is decided by the
game's own logic, which is identical in both builds - the renderer does not choose it. If the flip itself is
uneven, Xenos should judder exactly as much, and the user reports it does not. One of these is wrong: either
the native build's bind pattern differs from the Xenos build's (which would mean something in our path feeds
back into the game's timing), or the two were not compared on the same thing.

Note while on the subject: during that capture Xenos had *worse* frame pacing than the native build
(`max gap` 70.1 ms and 98.7 ms against 18.5-28.9 ms) and was still judged the smooth one, which is a further
reason to trust the movie's own cadence over frame-time numbers here.

**Next**, and not more guessing: capture both renderers frame by frame on the same scene with RenderDoc 1.46
(WWE '12 PC's tool), or find the Bink player's own frame counter in the guest and log it beside the render
frame, which says directly whether a movie frame is skipped or shown twice. Until the contradiction above is
settled, any change to the mirror path is a shot in the dark - two have been tried today and both missed.

#### The contradiction is real, confirmed on the same arena (2026-11-14)

Re-run deliberately: the same screen, the same arena (WWE Superstars), about a minute of watching on each
build, one after the other, with the instruction to watch the moving background rather than a still logo.
Verdict unchanged - `wwe2k17.exe` (Xenos) smooth, `wwe2k17_native.exe` not.

The native side was measured over that exact viewing (`[texbind]`, `logs/run-20261114-105051.log`):

| flips of the movie's double buffer | 211 |
|---|---|
| held the expected 2 render frames | 146 (69%) |
| held 1 or 3 instead | **65 (31%)** |

So nearly a third of the movie's frames are shown for the wrong length of time, and the user sees it. The same
instrument cannot be pointed at the Xenos build - `svr_resources.cpp` is the native renderer's - so for that
side the comparison rests on the user's eye, which is why the protocol was made strict.

**What this rules in.** Which plane set a draw binds comes out of the game's own logic, which is the same
recompiled code in both builds. For the bind pattern to be uneven in one and not the other, something in the
native path has to feed back into the game's own timing. That is now the thing to find, and it is a different
question from everything tried so far (change detection, refill, build cost, frame rate hook) - all of which
asked what we do with a plane *after* the game chose it.

**What it rules out as the mechanism:** frame pacing. During the same captures the Xenos build had the *worse*
pacing of the two (`max gap` 70.1 and 98.7 ms against 18.5-28.9 ms) and is the smooth one. So the native
build's advantage in frame times is not what matters here, and a fix aimed at frame times would miss.

**Next instrument, not more hypotheses:** RenderDoc 1.46 on both builds over the same preview, or the Bink
player's own frame counter in the guest logged beside the render frame and beside `[texbind]`. Either one says
directly whether the two builds bind a different sequence, which is the question that decides where the fix
goes.

#### 2K16 against 2K17, and a native-only difference in the game's own present (2026-11-14)

The user's own observation closed in on it: he has never had this on WWE '12, 2K15 or 2K16, and WWE '12 PC's
rendering session says the same. 2K17 is the only one. Since our native renderer came from 2K16 and 2K16's
source is on this machine, the cheapest next step was a read, not a capture.

**The mirror path is not the difference.** `SvrResolveTexture` in 2K16's `src/native/svr_resources.cpp` and in
ours are the same function; the whole diff is this session's diagnostics plus the `svr_texture_full_hash`
condition. Same sampled hash, same rebuild rule, same refill. So nothing in what we do *with* a plane explains
why 2K17 judders and 2K16 does not.

**What 2K17 has that 2K16 does not** (files present only here): `content_hooks.cpp`, `framerate_hooks.cpp`,
`memory_hooks.cpp`, `render_hooks.cpp`, `string_tables.cpp`, `text_hooks.cpp`, `universe_stories.cpp`, and the
D3D11/DXC shader-linking files. Two of those touch timing, and `render_hooks.cpp` holds the find:

```cpp
#if !defined(SVR_NATIVE_RENDERER)
// D3DDevice_Swap.
extern "C" REX_FUNC(sub_82BB2488) {
  Wwe2k17PacingOnPresent();
  __imp__sub_82BB2488(ctx, base);
}
#endif
```

**In the Xenos build the game's own `D3DDevice_Swap` still runs** (`__imp__sub_82BB2488`, the only VdSwap
caller). **In the native build it does not**: re:Blue owns Swap, and `wwe2k17_native_stubs.cpp` only calls
`Wwe2k17PacingOnPresent` from the renderer's present instead. So the guest's render thread returns from its
present at a different moment, and under a different rule, in the two builds.

That is the shape of mechanism the measurements asked for: which plane set a draw binds is guest logic, so for
it to be even in one build and uneven in the other, the guest's *timing* has to differ - and here is a
native-only change to the guest's present path, the very thing a movie player paces itself against. It also
fits why frame pacing numbers pointed the wrong way: the native build's frame times are the better ones, but
its guest present is the altered one.

**Two knobs to test when the machine is free** (both already exist, no code needed):

- `--svr_hooks_off=D3DDevice_Swap` - skips the renderer's side of Swap (`svr_hooks_off` in
  `wwe2k17_native_stubs.cpp`).
- `--wwe2k17_render_wait_yield=false` - the other 2K17-only thing on that thread: the ring-wait poll
  `sub_82BB0C18` is hooked to sleep in 250 us slices after a 150 us spin instead of spinning, which changes
  when the guest render thread wakes.

Neither needs a human verdict: with `--svr_log_texture_cadence=true` the share of `[texbind]` flips that hold
2 render frames is the measurement, and the baseline to beat is **69% correct, 31% held 1 or 3**
(`logs/run-20261114-105051.log`, 211 flips).

#### Correction, and what the measurements really say (2026-11-15)

**The lead written up two sections above is wrong and is withdrawn.** It said the native build replaces the game's
own `D3DDevice_Swap` while the Xenos build runs it, and called that a native-only change to the guest's present
path. `src/native/svr_hook.h` says the opposite: the native hooks are `SVR_HOOK_AFTER`, which *runs the game's own
function* and then hands the same arguments to the renderer ("SvR's D3D library stays in charge of every D3D object
and all device state: it runs unmodified on the null GPU"). The guest's Swap runs in all four builds. The
`#if !defined(SVR_NATIVE_RENDERER)` in `render_hooks.cpp` only keeps the *pacing log* hook out of the native builds,
which call it from the renderer's present instead; I read that guard as if it removed Swap. The comments in
`render_hooks.cpp` and `wwe2k17_native_stubs.cpp` that said "re:Blue owns Swap" were misleading and are fixed.

**The game's bind decisions are equally uneven in both builds.** `wwe2k17.exe` now logs the same `[texbind]` line from
the game's own `D3DDevice_SetTexture` (`src/movie_bind_log.cpp`, cvar `wwe2k17_log_movie_binds`, off by default).
On the intro movie that both builds play identically (617 flips):

| build | flips held the expected 2 render frames |
|---|---|
| native, five runs | 76%, 76%, 80%, 81%, 86% |
| Xenos | **83%** |

So the 1-then-3 pairs are what the game itself does with this movie on this PC, in both builds, and the "31% against
a smooth Xenos" in the sections above was not a native-only defect. It also explains why four different knobs did not
move the number: none of them can, because the number is a property of guest logic that all builds share.
(`tools/movie_bench.ps1` runs the intro on its own and reads the result; same-build noise is about 5 points.)

**Ruled out this session, each by measurement:**

| suspect | result |
|---|---|
| frame limiter precision (`sleep_until`, about 1 ms) | spinning the last 1.5 ms of each frame: 76% with, 76% without |
| the 2K17-only ring-wait yield (`wwe2k17_render_wait_yield=false`) | 81%, inside the noise |
| skipping the renderer's Swap observation (`svr_hooks_off`) | stops presenting altogether, cannot be a test |
| a plane caught half written when mirrored | the same 1280x720 plane was rebuilt on the very next frame in 20% of its rebuilds, but in all 283 cases logged the pixels were **identical** (0.00% differ) and so was the descriptor: redundant rebuilds, not a visible defect. Waiting for the plane to settle before mirroring cut them to 9-13% and changed nothing on screen; reverted |

**What is left.** The bind decisions and the pixels shown are the same in both builds, so what the user sees as
smooth in Xenos and not in native has to be *when frames reach the display*, not what they contain. Two facts
point there: the machine's display runs at **165 Hz** (`Win32_VideoController.CurrentRefreshRate`) while the game
presents at 60, so each frame is held 3 or 2 refreshes (a 3-3-3-2 cycle) whichever builder presents it; and the two
builds present differently (the native renderer through its own plume swapchain with `bd_vsync` on and a
`sleep_until` limiter, the Xenos build through the SDK's presenter). Nothing here measures that yet.

**Two cheap tests, both for the user's eye, neither needs code:**
- native with `--bd_vsync=false` on the arena preview;
- the same preview with Windows set to 60 Hz (or a multiple: 120, 180) instead of 165.
If either makes the native movie smooth, the cause is how 60 fps is shown on a 165 Hz display, and the work moves
to the presenter. If neither does, the difference is somewhere none of this has looked.

#### The luma plane arrives a frame after the chroma: a fix, waiting for the user's eye (2026-11-15)

The user pointed out two things: he has no such problem on the other games (same renderer, same 165 Hz screen), and
his very first report said the movies were "not smooth **or** with small graphic bugs". Every measurement so far
looked at *which set* the game binds; none looked at whether the planes of one movie frame reach the screen
together. They do not.

**Measured** (the intro movie, frames 858-2100, the two sets of three planes: one big luma plane and two chroma
planes each, rebuild frames from `[texcad]`; the luma compared with its own two chroma planes):

| | luma and chroma on the same render frame | chroma ONE frame EARLIER than luma | chroma later |
|---|---|---|---|
| before, run 1 | 79% | 17% | 0% |
| before, run 2 | 74% | 22% | 0% |
| **with `svr_movie_plane_delay`** | **93%** | **2%** | 0% |

So in about one flip in five, the picture drawn is the chroma of movie frame *n* over the luma of frame *n-1*: a frame
of colour that does not match the brightness, which is what "mini graphic bugs" at the edges of moving things look
like, and the user's first report on 2026-11-13 also said "ghosting". The luma is the big 1280x720 plane (900 KB) and
it is the one that lags: waiting inside the frame for it to settle (an experiment earlier today) left this
percentage at 78%, so it genuinely arrives about a frame after the game flips to the set. The Xbox GPU executes
the draws after the game recorded them and reads the set whole, which is why `wwe2k17.exe` shows no such frame while
making the same bind choices.

**The fix** (`svr_resources.cpp`, `SvrResolveTextureAt`, cvar `svr_movie_plane_delay`, on by default): a plane that
keeps changing (k_8, at least 256x256, rebuilt twice in a row within 8 frames) is shown one render frame late - the
sampler slot gets the plane that was bound in it on the previous frame, read now. All planes of the set shift
together, so they match; the movie is one frame (16.7 ms) behind its sound. Anything that is not such a plane is
resolved as before. `SetTexture` in `hooks/state.cpp` now calls the slot-aware entry point.

**Not yet confirmed by eye.** Metrics told the wrong story three times today, so this is not "fixed" until the user
has watched the arena preview and a transition on `wwe2k17_native.exe`. The previous "settle" attempt measured
as an improvement and was judged worse by eye; this one needs the same test. `--svr_movie_plane_delay=false` is
the comparison.

**Verdict by eye, 2026-11-15:** the user watched the WWE Superstars arena preview on `wwe2k17_native.exe` with
`svr_movie_plane_delay` on and said it was **cleaner** ("plus propre"). The metric and the eye agree this time, unlike
the "settle" attempt earlier the same day. Not claimed: that the movie is now perfectly smooth (the game's own 1-then-3
flip choices are still there, in Xenos as well), nor that transitions and the intro were looked at.


## 2026-11-17: native renderer performance - measured, and the first two gains

Goal: run on as many PCs as possible at the highest steady frame rate, as a PC game rather than an emulator.
The game's logic is tied to 60 Hz, so "highest frame rate" means a steady 60 on the weakest hardware we can reach.

**Instruments (new).** The `[perf]` log's CPU lines were Android only: on PC they now give the render thread's own
CPU time, the whole process's, and the render thread split (draws, constants, textures, geometry, the game's own D3D
code inside our hooks). `tools/perf_probe.ps1` samples CPU per thread (by name) and the GPU engine load from outside;
`tools/perf_bench.ps1` runs the attract demo with no input, can pin the game to N logical CPUs to imitate a small
CPU, and averages the demo match's `[perf]` lines. The demo match is the same scene from launch to launch (same
constant block counts), so alternating runs on one build is a fair A/B.

**Where the time goes** (wwe2k17_native.exe, Vulkan, attract demo match, i7 Raptor Lake 28 threads + RTX 5070, on
the charger; on battery Windows hides the NVIDIA GPU and throttles the CPU, and measurements are noise):

| | per frame / share |
|---|---|
| whole game | ~16-17 ms of CPU per 16.7 ms frame = about one core in total |
| render thread (records the frame) | 5.0 ms: draws 2.4 (constants 1.7 of it), geometry 0.5, textures 0.2, game D3D 0.6-1.5, the rest is the game's own code |
| other busy threads | two game threads (~13% and ~9% of a core), the null GPU's `GPU Commands` (~11%), the SDK's `rex::thread::TimerQueue` (**~15%**), Wwise |
| GPU | RTX 5070: 3D engine ~10% at the automatic 2560x1440. Intel Raptor Lake iGPU (battery): 40% at its automatic 720p, 60 fps held |
| waits | GPU wait 0, GPU-ring wait 0%: nothing waits on the GPU; shader compiles are already done at start-up |

**Minimum hardware, as measured here:** an Intel iGPU of this generation holds 60 at 720p. Pinned to 4 logical CPUs
the demo match holds 60 (hitches only during loads); pinned to 2, 55-56 fps. So the CPU, not the GPU, is what shuts
out older PCs, and the D3D11 build (feature level 11_0) already covers old GPUs.

**Gain 1 - the SDK timer thread** (`patches/sdk/0002-timer-queue-sleep.patch`, cvar `timer_queue_sleep`). On Windows
the SDK's TimerQueue only runs the 1 ms `KeTimeStampBundle` tick, and its disruptorplus spin-wait (spin, then yield,
sleep 1 ms one time in 20) kept that thread at ~15% of a core doing nothing. It now sleeps on a high-resolution
waitable timer until the next tick.

| | stock | sleeping |
|---|---|---|
| TimerQueue thread, 28 threads | 15.4% of a core | below 2% (not in the top 8) |
| whole process, demo match | 98% of a core | 89% |
| 2 threads, 4 alternating runs (frame interval in the match) | 18.2 ms | 18.4-18.65 ms |

On 2 threads the 1,000 wake-ups a second cost slightly more than the stock spin, which yields to the game's threads,
so the default `auto` sleeps only with 8 or more threads (where the freed time is power and heat a laptop can spend
on its GPU boost). `tools/build-sdk.ps1` now applies a patch added after the first build.

**Gain 2 - shader-constant blocks reused on PC** (`svr_reuse_constant_blocks`, now on by default, as on Android and
WWE '12 PC 1.2): ~45% of the ~1,950 4 KiB blocks a frame are identical to the previous one of their stage and are
reused instead of copied. Constants 1.7 -> 1.1 ms, render thread 5.0 -> 4.6 ms (same scene, same build, A/B).

Both checked by eye by the user on the demo match: nothing visibly different.

**Tried and dropped:** the null GPU worker's idle loop (500 yields before waiting on the write pointer event) cut to
16: `GPU Commands` stayed at ~11%, so that thread's time is real packet processing, not idling. Reverted.

**What is left, biggest first:**
1. The 2-thread case (55-56 fps): it is contention, not one slow thread - render thread 5 ms, game threads, `GPU
   Commands` 11% all share two cores. The one emulation cost left there is the guest command stream (the game's D3D
   library writes PM4 packets the null GPU then parses); removing it means letting the hooked D3D calls skip the
   packet writing, a large change worth a session of its own.
2. Constants: 1.1 ms is still a full 4 KiB copy and byte swap per changed block; copying only the registers a shader
   reads would cut it further but needs the converter to record that range (relative addressing reads the whole
   window).
3. Load-time log spam: ~5,000 `BaseHeap/PhysicalHeap::Alloc` error lines at the match load (guest allocator probes
   that fail by design), worth silencing for loading hitches.

### The 2-thread case: what the null GPU thread really does (2026-11-17)

`tools/thread_sampler.ps1` (new) suspends one thread about every millisecond, reads where it is and names the
function from the SDK's PDBs. On `GPU Commands` in the demo match (3,000 samples): **84% asleep** inside
`WAIT_REG_MEM` (the guest's command stream waits on a register or memory value, and the SDK sleeps 1 ms per poll),
7% waiting for new commands, and only **~8% working**: single register writes (`ExecutePacketType0` ->
`WriteRegister`, with its register-table lookup). So this thread is not spinning and not swamped with shader
constants: two guesses built on that idea (fewer idle yields; storing constant ranges in one pass) were measured,
moved nothing, and were reverted. What is left of it is ~1.5 ms of CPU per frame of real packet parsing, which only
goes away by not writing the guest command stream at all.

On 2 threads the process uses ~130% of the 200% available, and the render thread's wall time per frame is twice its
CPU time: frames are late because the threads wait on each other through scheduling, not because the CPU is full.
No single cheap fix exists there; 4 threads already hold 60 in the match, so the 2-thread case is left as is.

### Small graphics chips: where the GPU frame goes (2026-11-17)

`svr_gpu_timing=true` (new, off by default, `src/reblue/gpu/gpu_timing.cpp`) writes a GPU timestamp each time a
render target is bound and around the present, and every 10 s logs a `[gputime]` line: GPU time per frame and the
targets that took it. D3D12's numbers are sound (2.7 ms per frame on the RTX 5070 at 2560x1440); Vulkan's came out
about 60 times too small on the Intel chip, so this is read on `wwe2k17_d3d12.exe`. On D3D12 `svr_gpu_device=Intel`
picks the integrated GPU of a laptop. Note for measuring: `run.ps1` passes arguments through `Start-Process`, so a
GPU name with spaces must be quoted inside the argument, or the game silently keeps the default GPU.

Intel Raptor Lake UHD Graphics (the laptop's integrated chip), attract demo match, 60 fps held in every case:

| | 720p (automatic) | 540p (`svr_render_scale=540`) |
|---|---|---|
| GPU time per frame | **6.0 ms** (36% of 16.7) | 5.0 ms |
| main scene (1280x736 / 960x552) | 2.4 ms | 1.8 ms |
| second full-size pass (1280x720 / 960x540) | 0.75 ms | 0.42 ms |
| 512x512 RGBA16F target | 0.57 ms | 0.60 ms |
| present (scale to the window, gamma) | 0.45 ms | 0.45 ms |
| 64x64 target | 0.38 ms | 0.39 ms |
| other small targets (512x512, 256x256, 320x180...) | ~1.2 ms | ~1.2 ms |

Windows' "GPU engine" load (`perf_probe.ps1`) said 41% and moved little whatever was changed: neither
`bd_anisotropy=0` (42%) nor `wwe2k17_shadows=false` (41%) helped, and 540p only went to 35%. It is a load figure
at whatever clock the chip chose, not GPU time, so it cannot rank settings; the timestamps can.

**Conclusion.** The GPU is not what keeps a PC out. This integrated chip has close to 3x headroom at 720p; a chip
half as fast (UHD 620 class) would still be near 12 ms, inside 16.7. Lowering the resolution saves little because
about 60% of the frame does not scale with it (shadow and reflection targets, small post-processing passes, the
present), so a dynamic-resolution system would buy little for its risk and is not worth building. The automatic
720p on integrated chips and on discrete GPUs under 3.5 GB stays as it is; `svr_render_scale=540` remains the manual
fallback for the weakest chips.


## 2026-11-17: CAW black silhouette on the select screen - an Intel depth buffer, fixed

**Symptom.** A created superstar showed as a black figure on the superstar select / VS screen ("SUPERSTAR /
OVERALL 79"), on every build including `wwe2k17.exe` (Xenos), while the same CAW looked right in the creation
suite, matches and entrances.

**What the game does (TU 1.04).** The select-screen picture of a CAW is not drawn live: it is taken **once, when
the CAW is saved**, and stored in the save. A singleton at [0x83852480] (ctor `sub_831C7A90`, state at +48) runs
it: state 2 draws the CAW (`sub_831C8188` -> `sub_831C7BF8`) into a new 768x1280 surface, resolves it in four
736x320 strips into a 736x1280 k_8_8_8_8 texture (11 mips); state 3 waits 2 frames; state 4 queues the worker
`sub_831C81D8` -> `sub_831C7200`, which locks that texture, crops (15,130)-(705,1150) = 690x1020, resizes it
twice and DXT5-compresses it (`sub_831C6FA8` -> `sub_831B11A0`); state 6 = done. In `00CustomSuperStar.cas`
(zlib chunks; chunk 0 is the 1.8 MB index, then 8 slots of 5 MB) the picture is a 512x512 linear DXT5 image with
mips. Decoded, the broken one had colour exactly 0 everywhere and a correct alpha shape. The Xenos build never
redrew it: it only showed what the native build had saved on 2026-11-15, which is why it "showed the same".

**Why it was black.** That save was made while the laptop ran on its **Intel Raptor Lake iGPU** (on battery,
Windows hides the NVIDIA GPU; hence also the 1x render scale that day). Reproduced with
`--svr_gpu_device="Intel(R) RaptorLake-S Mobile Graphics Controller"`; on the RTX 5070 at 1x and 2x the portrait
came out right. The game draws the portrait twice: a colour pass (RB_COLOR_MASK 0xF, alpha blending, depth test
GEQUAL with a reversed range), then `Clear(Z | STENCIL)`, then the same meshes again writing **alpha only**
(mask 0x8) for a clean cut-out. It never clears depth before the first pass. The host depth surface is new and
its first bind discards it (`discardTexture`); new colour surfaces are cleared (`svr_clear_new_surfaces`) but
depth ones were skipped (`ClearColorTargetLocked` refuses depth formats). On NVIDIA that memory reads as 0 and
every fragment passes; on Intel it held leftovers, **the colour pass drew nothing**, and only the alpha-only pass
after the game's own depth clear landed: shape without colour. Measured on Intel with the new read-back logs:
the drawing surface itself had 0 colour (so not the copy); with the alpha-only draws skipped (`SVR_SKIP_DRAWS=256`)
it was empty (0% alpha). Same shaders, constants, textures and render state as the editor view, which is fine
on Intel (it clears its depth each frame).

**Fix.** `svr_clear_new_depth` (on by default, `src/reblue/gpu/draw_framebuffer.cpp`): the first time a new depth
surface is bound, it is cleared to depth 0 / stencil 0, which is what NVIDIA happens to hand out, so NVIDIA
behaves as before. **Checked by eye by the user on the Intel iGPU:** the CAW (re-saved there) shows in colour on
the select screen. A CAW saved on Intel with 0.1.0 keeps its black picture until it is opened and saved again.

**Leads tried and dropped on the way** (each disproved by a measurement): the delayed (2-frame) read-back at 1x
(fine on NVIDIA at 1x); Intel render-target compression (`svr_rt_no_compression=true`: no change); the depth
clear wiping colour (clear moved to a depth-only pass: no change); partial colour write masks (alpha-only pass
done through blending: no change). A per-draw GPU copy of the portrait caused a device loss on Intel and was
removed.

**Dev aids kept.** `svr_log_readbacks` now logs, for the portrait (a mipmapped one-off 1024+ px tall), its mean
colour and coverage at read-back time and the same for the 768x1280 surface it was drawn into; with
`svr_dump_readbacks` both are dumped to `logs\readback_portrait*.rgba`. `SVR_PORTRAIT_TRACE=1` draw-logs the
frame the portrait is drawn, with every float constant of the skin shaders (`60C885D930508D72`,
`2D2D8AF656F1E7A8`, also on F9 frames). `SVR_SKIP_DRAWS` bit 256 skips alpha-only draws.

**Checked after the change, by the user:** attires in the creation suite on the Intel iGPU, "it works" (a
2-minute session, nothing saved; the log shows the attire composites written back and 60 fps); a match on the
RTX 5070 (`wwe2k17_native.exe`, default settings), "nickel" (60 fps, no device error). Not checked: AMD GPUs, the
D3D12 / D3D11 exes (same change, shared code), and a full match on the Intel iGPU.

## 0.2.0: 30 fps mode, low-end preset, texture packs (2026-12-29)

- `wwe2k17_30fps`: the engine only calls its 60/30 switches around scenes, so a match started without one stays at
  60; the 30 fps timing is loaded from the present tick as well (`src/framerate_hooks.cpp`). Attract demo match:
  a steady 30.0 fps, normal speed to the user's eye, about 35 % less CPU per second. Not tested: a played match.
- Texture dumps and packs ported from WWE '12 PC. Dump: 340 files. Replacement: the log shows the test file used;
  not seen in a capture.
- Roadmap (user, 2026-12-29): a Mod Maker later.
