// Copyright (C) 2026 TimeLight contributors
// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Meitou.Modding;

namespace TimeLightShaderOpt;

public sealed class ShaderOptOptions
{
    [Setting("Preset", Options = new[] { "Balanced", "Safe", "Off" },
        Hint = "Balanced enables SPIR-V -O plus all verified GLSL passes. Safe enables strictly math-preserving optimizations. Off restores stock -O0 compilation. Changes apply on newly compiled shaders or after restart.")]
    public string Preset { get; set; } = "Balanced";
}

internal static class ShaderOptConfig
{
    internal static volatile string ActivePreset = "Balanced";
    internal static volatile bool SpirvNative;
    internal static volatile bool SpirvLegacy;
    internal static volatile bool ReliefShadow;
    internal static volatile bool ReliefRefine;
    internal static volatile bool TerrainWeightSkip;
    internal static volatile bool TerrainFarSkip;
    internal static volatile bool GtaoFadeEarly;
    internal static volatile bool CloudBodySkip;
    internal static volatile bool ReliefTrim;
    internal static volatile string OverrideRaw = "";
    internal static readonly bool HasEnvOverride = InitializeEnvOverride();

    private static bool InitializeEnvOverride()
    {
        string raw = Environment.GetEnvironmentVariable("TIMELIGHT_SHADEROPT_FLAGS");
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }
        OverrideRaw = raw.Trim();
        ApplyFlags(OverrideRaw);
        return true;
    }

    internal static void ApplyPreset(string preset)
    {
        if (HasEnvOverride)
        {
            return;
        }
        string p = (preset ?? "Balanced").Trim();
        if (string.Equals(p, "Off", StringComparison.OrdinalIgnoreCase))
        {
            ApplyFlags("off");
            ActivePreset = "Off";
        }
        else if (string.Equals(p, "Safe", StringComparison.OrdinalIgnoreCase))
        {
            ApplyFlags("safe");
            ActivePreset = "Safe";
        }
        else
        {
            ApplyFlags("balanced");
            ActivePreset = "Balanced";
        }
    }

    internal static void ApplyFlags(string csv)
    {
        SpirvNative = false;
        SpirvLegacy = false;
        ReliefShadow = false;
        ReliefRefine = false;
        TerrainWeightSkip = false;
        TerrainFarSkip = false;
        GtaoFadeEarly = false;
        CloudBodySkip = false;
        ReliefTrim = false;

        if (string.IsNullOrWhiteSpace(csv))
        {
            ActivePreset = "Off";
            return;
        }

        string normalized = csv.Trim().ToLowerInvariant();
        if (normalized == "off" || normalized == "none" || normalized == "0")
        {
            ActivePreset = "Off";
            return;
        }
        if (normalized == "safe")
        {
            ApplyFlagsInternal(new[] { "spirv_native", "spirv_all", "terrain_weight" });
            ActivePreset = "Safe";
            return;
        }
        if (normalized == "balanced" || normalized == "all")
        {
            ApplyFlagsInternal(new[] { "spirv_native", "spirv_all", "terrain_weight", "relief_trim" });
            ActivePreset = "Balanced";
            return;
        }

        ApplyFlagsInternal(normalized.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        ActivePreset = "Custom(" + normalized + ")";
    }

    private static void ApplyFlagsInternal(IEnumerable<string> tokens)
    {
        foreach (string raw in tokens)
        {
            switch (raw.Trim().ToLowerInvariant())
            {
                case "spirv_native":
                    SpirvNative = true;
                    break;
                case "spirv_all":
                case "spirv_legacy":
                    SpirvLegacy = true;
                    break;
                case "relief_shadow":
                    ReliefShadow = true;
                    break;
                case "relief_refine":
                    ReliefRefine = true;
                    break;
                case "terrain_weight":
                case "terrain_splat_skip":
                    TerrainWeightSkip = true;
                    break;
                case "terrain_far":
                    TerrainFarSkip = true;
                    break;
                case "gtao_fade":
                    GtaoFadeEarly = true;
                    break;
                case "cloud_skip":
                    CloudBodySkip = true;
                    break;
                case "relief_trim":
                    ReliefTrim = true;
                    break;
            }
        }
    }

    internal static bool AnyEnabled =>
        SpirvNative || SpirvLegacy || ReliefShadow || ReliefRefine || TerrainWeightSkip || TerrainFarSkip || GtaoFadeEarly || CloudBodySkip || ReliefTrim;

    internal static string CacheTag()
    {
        if (!AnyEnabled)
        {
            return "off";
        }
        return $"v2:sn{(SpirvNative ? 1 : 0)}:sl{(SpirvLegacy ? 1 : 0)}:rs{(ReliefShadow ? 1 : 0)}:rr{(ReliefRefine ? 1 : 0)}:tw{(TerrainWeightSkip ? 1 : 0)}:tf{(TerrainFarSkip ? 1 : 0)}:gt{(GtaoFadeEarly ? 1 : 0)}:cl{(CloudBodySkip ? 1 : 0)}:rt{(ReliefTrim ? 1 : 0)}";
    }
}
