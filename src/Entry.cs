// Copyright (C) 2026 TimeLight contributors
// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Meitou.Modding;

namespace TimeLightShaderOpt;

public sealed class Entry : IMod
{
    private const string Usage = "shaderopt [status|balanced|safe|off|saved]";
    private readonly ShaderOptOptions _options = new ShaderOptOptions();

    public void Initialize(ModContext context)
    {
        if (context == null) return;
        try
        {
            var group = context.AddSettings(_options);
            group.Changed += _ => ShaderOptConfig.ApplyPreset(_options.Preset);
            ShaderOptConfig.ApplyPreset(_options.Preset);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("[TimeLightShaderOpt] warning: settings init failed: " + ex.Message);
        }

        try
        {
            context.AddConsoleCommand(
                "shaderopt",
                Usage,
                "Inspect or switch TimeLight Shader Optimizer presets. Use Settings > Mods to persist.",
                ctx => HandleCommand(ctx.Arguments));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("[TimeLightShaderOpt] warning: console command registration failed: " + ex.Message);
        }

        try
        {
            SpirvOptHook.Install(context.Harmony);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("[TimeLightShaderOpt] warning: shader hook install failed: " + ex.GetType().Name + ": " + ex.Message);
        }
    }

    private string HandleCommand(IReadOnlyList<string> args)
    {
        if (args.Count > 1)
        {
            return Usage;
        }

        string cmd = args.Count == 0 ? "status" : args[0].Trim().ToLowerInvariant();
        if (cmd == "saved")
        {
            ShaderOptConfig.ApplyPreset(_options.Preset);
        }
        else if (cmd == "balanced" || cmd == "safe" || cmd == "off")
        {
            if (cmd == "balanced") ShaderOptConfig.ApplyFlags("balanced");
            else if (cmd == "safe") ShaderOptConfig.ApplyFlags("safe");
            else ShaderOptConfig.ApplyFlags("off");
        }
        else if (cmd != "status")
        {
            return Usage;
        }

        var passes = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, int> kv in ShaderPatcher.PassHits.OrderBy(static k => k.Key, StringComparer.Ordinal))
        {
            passes[kv.Key] = kv.Value;
        }

        var payload = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["preset"] = ShaderOptConfig.ActivePreset,
            ["savedPreset"] = _options.Preset,
            ["envOverride"] = ShaderOptConfig.HasEnvOverride ? ShaderOptConfig.OverrideRaw : null,
            ["cacheTag"] = ShaderOptConfig.CacheTag(),
            ["spirvHookActive"] = SpirvOptHook.SpirvHookActive,
            ["glslHookActive"] = SpirvOptHook.GlslHookActive,
            ["spirvNativeOpt"] = SpirvOptHook.SpirvNativeOpt,
            ["spirvLegacyOpt"] = SpirvOptHook.SpirvLegacyOpt,
            ["spirvZero"] = SpirvOptHook.SpirvZero,
            ["spirvFallbacks"] = SpirvOptHook.SpirvFallbacks,
            ["glslPatched"] = ShaderPatcher.GlslPatched,
            ["glslFallbacks"] = SpirvOptHook.GlslFallbacks,
            ["shadersTagged"] = ShaderPatcher.ShadersTagged,
            ["passes"] = passes,
        };
        return JsonSerializer.Serialize(payload);
    }
}
