# TimeLight Shader Optimizer [MeitouClient Only] v0.1.1

**MeitouClient Only (`>=0.29.0 <0.44.0`)**: built and verified against official stable MeitouClient `0.30.2`, `0.32.0`, `0.33.0`, and `0.43.3`. Does **NOT** work in stock Kenshi or RE_Kenshi.

- **Steam Workshop:** https://steamcommunity.com/sharedfiles/filedetails/?id=3857756439
- **GitHub:** https://github.com/pizzy00/timelight-shader-opt

`TimeLightShaderOpt` (`TimeLightShaderOpt.dll`) removes the stock `-O0` (`OptimizationLevel.Zero`) shader compiler bottleneck in MeitouClient's Vulkan pipeline and applies empirically verified GLSL terrain micro-optimizations while preserving full visual fidelity and automatic fallback safety.

## How It Works

1. **SPIR-V Compiler Optimization (`GlslProgramCompiler.CompileStage`):**
   - Switches shader compilation from `OptimizationLevel.Zero` (`-O0`) to `OptimizationLevel.Performance` (`-O`) across native, legacy, tessellation, and compute stages (supports both legacy 5-arg and MeitouClient `0.43.x` 6-arg `CompileStage(..., bool half, bool legacy)` signatures).
   - Enables `CompileOptionsSetGenerateDebugInfo` so `SpirvReflection.Parse` retains all `OpName` / `OpMemberName` uniform and sampler names.
   - Automatically verifies SPIR-V reflection after compilation and falls back safely to `-O0` (reverting any GLSL pass if needed) if any shader fails.
2. **Cache Isolation (`ShaderOverrides.Source`):**
   - Appends a deterministic tag comment (`// tlso:<tag>`) before `ShaderCache.Key` hashes the source so optimized SPIR-V stays separate from vanilla `-O0` disk cache entries.
3. **Verified GLSL Passes (`Balanced` default vs `Safe`):**
   - `terrain_weight` (included in **Safe** and **Balanced**): skips tiny `<= 0.004` (`< 1/255`) overlay, slope, dirt, and road blend texture fetches inside terrain `biome()`.
   - `relief_trim` (included in **Balanced**): caps multi-biome relief layers at `3` instead of `5` on high relief quality and tightens grazing raymarch step multiplier from `4x` to `2x`.

## Installation & Controls

- Copy the `TimeLightShaderOpt` folder into your Kenshi `mods` directory and enable `TimeLightShaderOpt.mod` in the launcher (`after` `timelight-tessa-mountain` and `pza.leaf`).
- Configure in **Settings > Mods > TimeLightShaderOpt** (`Balanced`, `Safe`, or `Off`).
- DevConsole command: `shaderopt status | balanced | safe | off | saved`.

## Measured Performance & Visual QA

- **RTX 2080 Ti (Linux, Meitou `0.32.0`, full show mod stack with `TimeLightTessaMountain` + ground tessellation & parallax enabled):**
  - Rolling telemetry (`tessa status`): GPU time **`15.62 ms -> 10.94 ms` (`-30.0%`)**, terrain GPU time **`4.24 ms -> 2.82 ms` (`-33.5%`)**, FPS **`58.52 -> 59.96 fps`**, `shaderErrors = {}`, `0` fallbacks.
  - `gpu-times 60` / `cpu-times 60`: GPU **`14.29 -> 11.10 ms`** (`-22.3%`: `post` `3.37 -> 2.46 ms`, `gi` `1.44 -> 0.85 ms`), CPU **`5.88 -> 2.28 ms`** (`-61.2%`).
- **RTX 5090 (Windows, Meitou `0.30.2`, `2560x1440` Native):**
  - Clean 2x visual QA crops vs vanilla `-O0`: closeup terrain relief crop `MAE = 0.039 / 255`, rocky hillside crop `MAE = 0.008 / 255` (`shotB SSIM = 0.99927`).
  - Compatible with `TimeLightTessaMountain`, `pza.leaf` (`LEAF 5s` `faults=0, refused=0, exceptions=0`), and `TimeLight VR-Perf`.

## Notices

- **Beta / Work in Progress:** Active beta release; bugs or shader edge cases are possible.
- **AI Disclosure:** Built with AI-assisted coding and benchmarking tools (open-source `GPL-3.0-or-later`).
- **Bug Reports:** Report bugs and compatibility issues on the [MeitouClient Modding Discord](https://discord.gg/uz6HxCxSWx).
