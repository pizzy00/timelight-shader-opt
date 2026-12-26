TimeLight Shader Optimizer [MeitouClient Only] v0.1.3
Requires MeitouClient >=0.29.0 (verified on official stable 0.52.0; open-ended gameVersion to survive future updates; does not work in stock Kenshi or RE_Kenshi).

What it does:
- Enables SPIR-V compiler optimization (-O / OptimizationLevel.Performance) with debug symbols preserved for SpirvReflection and automatic fallback to -O0 on any reflection or compile issue.
- Applies verified GLSL micro-optimizations (occlusion early-out, distance-adaptive relief refinement, near-zero blend skips) with separate shader cache keys so vanilla cache entries stay untouched.
- Provides Settings > Mods presets (Balanced / Safe / Off) and the `shaderopt` console command (`shaderopt status`, `shaderopt balanced`, `shaderopt safe`, `shaderopt off`).

Beta / Work in Progress:
This mod is an active work in progress / beta and there may be bugs.

AI Disclosure:
Built with AI-assisted coding and benchmarking tools (GPL-3.0-or-later).

Bug Reports:
Please report bugs and issues on the official MeitouClient Modding Discord:
https://discord.gg/uz6HxCxSWx
