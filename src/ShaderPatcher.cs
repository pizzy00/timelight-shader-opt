// Copyright (C) 2026 TimeLight contributors
// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Concurrent;
using System.Threading;

namespace TimeLightShaderOpt;

internal static class ShaderPatcher
{
    internal static readonly ConcurrentDictionary<string, int> PassHits = new ConcurrentDictionary<string, int>(StringComparer.Ordinal);
    private static long _shadersTagged;
    private static long _glslPatched;

    internal static long ShadersTagged => Interlocked.Read(ref _shadersTagged);
    internal static long GlslPatched => Interlocked.Read(ref _glslPatched);

    // Postfix on ShaderOverrides.Source(string source, string stage)
    internal static void PostfixSource(ref string __result, string stage)
    {
        if (string.IsNullOrEmpty(__result) || !ShaderOptConfig.AnyEnabled)
        {
            return;
        }
        if (__result.Contains("// tlso:", StringComparison.Ordinal))
        {
            return;
        }

        string s = __result;
        bool modified = false;

        if (string.Equals(stage, "fragment", StringComparison.OrdinalIgnoreCase))
        {
            if (ShaderOptConfig.ReliefShadow && ApplyReliefShadow(ref s))
            {
                RecordPass("relief_shadow");
                modified = true;
            }
            if (ShaderOptConfig.ReliefRefine && ApplyReliefRefine(ref s))
            {
                RecordPass("relief_refine");
                modified = true;
            }
            if (ShaderOptConfig.TerrainWeightSkip && ApplyTerrainWeightSkip(ref s))
            {
                RecordPass("terrain_weight");
                modified = true;
            }
            if (ShaderOptConfig.TerrainFarSkip && ApplyTerrainFarSkip(ref s))
            {
                RecordPass("terrain_far");
                modified = true;
            }
            if (ShaderOptConfig.GtaoFadeEarly && ApplyGtaoFadeEarly(ref s))
            {
                RecordPass("gtao_fade");
                modified = true;
            }
            if (ShaderOptConfig.CloudBodySkip && ApplyCloudBodySkip(ref s))
            {
                RecordPass("cloud_skip");
                modified = true;
            }
            if (ShaderOptConfig.ReliefTrim && ApplyReliefTrim(ref s))
            {
                RecordPass("relief_trim");
                modified = true;
            }
        }

        if (modified)
        {
            Interlocked.Increment(ref _glslPatched);
        }

        // Always append cache tag before ShaderCache.Key hashes the source so -O0 vanilla cache never collides.
        string tag = ShaderOptConfig.CacheTag();
        __result = s + "\n// tlso:" + tag + "\n";
        Interlocked.Increment(ref _shadersTagged);
    }

    internal static string RevertGlslPasses(string source)
    {
        if (string.IsNullOrEmpty(source))
        {
            return source;
        }
        string s = source;
        if (s.Contains("/*tlso:rs*/", StringComparison.Ordinal))
        {
            s = s.Replace("if (!lit || uSelfShadow <= 0.0 || strength <= 0.01) return 1.0;/*tlso:rs*/", "if (!lit || uSelfShadow <= 0.0) return 1.0;");
            s = s.Replace("if (occlusion >= 0.25) break;/*tlso:rs*/\n        ", "");
        }
        if (s.Contains("/*tlso:rr*/", StringComparison.Ordinal))
        {
            s = s.Replace("clamp(int(ceil(2.0 * length(viewSpan * tiling) / texel)), max(Steps / 2, 2), Steps * (reliefSteps <= 10 ? 3 : 4));/*tlso:rr*/",
                "clamp(int(ceil(2.0 * length(viewSpan * tiling) / texel)), max(Steps / 2, 2), Steps * 4);");
            s = s.Replace("for (int k = 0; k < (RELIEF_QUALITY >= 2 && reliefSteps > 10 ? 4 : 2); k++)/*tlso:rr*/",
                "for (int k = 0; k < (RELIEF_QUALITY >= 2 ? 4 : 2); k++)");
        }
        if (s.Contains("/*tlso:tw*/", StringComparison.Ordinal))
        {
            s = s.Replace("if (map.r > 0.004)/*tlso:tw*/", "if (map.r != 0.0)");
            s = s.Replace("if (w.x > 0.004)/*tlso:tw*/", "if (w.x != 0.0)");
            s = s.Replace("if (map.b > 0.004)/*tlso:tw*/", "if (map.b != 0.0)");
            s = s.Replace("if (map.a > 0.004)/*tlso:tw*/", "if (map.a != 0.0)");
        }
        if (s.Contains("/*tlso:tf*/", StringComparison.Ordinal))
        {
            s = s.Replace("float far = clamp(distance * fade.a - 0.3, 0.0, 1.0);\n    if (far >= 0.995)/*tlso:tf*/\n    {\n        Surface sf;\n        sf.albedo = vec4(fade.rgb * colour.rgb * layersB.z, 0.2);\n        sf.normal = vec4(0.5, 0.5, 1.0, 1.0);\n        sf.shade = relief.shade;\n        vec4 ab0f = P(b, 11), ab1f = P(b, 12);\n        float af = mix(ab0f.x, ab0f.w, map.r);\n        af = mix(af, ab0f.y, w.x);\n        af = mix(af, ab1f.x, map.b);\n        af = mix(af, ab1f.y, map.a);\n        sf.absorb = cliff ? mix(af, ab0f.z, w.y) : af;\n        return sf;\n    }",
                "float far = clamp(distance * fade.a - 0.3, 0.0, 1.0);");
        }
        if (s.Contains("/*tlso:gtao*/", StringComparison.Ordinal))
        {
            s = s.Replace("\n    if (z >= uFadeEnd) { fragColour = vec4(1.0, z, 0.0, 1.0); return; }/*tlso:gtao*/", "");
        }
        if (s.Contains("/*tlso:cloud*/", StringComparison.Ordinal))
        {
            s = s.Replace("\n    if (body <= 0.0) return 0.0;/*tlso:cloud*/", "");
        }
        if (s.Contains("/*tlso:rt*/", StringComparison.Ordinal))
        {
            s = s.Replace("int keep = RELIEF_QUALITY >= 2 ? 3 : RELIEF_QUALITY >= 1 ? 2 : 1;/*tlso:rt*/",
                "int keep = RELIEF_QUALITY >= 2 ? 5 : RELIEF_QUALITY >= 1 ? 2 : 1;");
            s = s.Replace("Steps = clamp(int(ceil(1.5 * length(viewSpan * tiling) / texel)), max(Steps / 2, 2), Steps * 2);/*tlso:rt*/",
                "Steps = clamp(int(ceil(2.0 * length(viewSpan * tiling) / texel)), max(Steps / 2, 2), Steps * 4);");
        }
        return s;
    }

    private static bool ApplyReliefShadow(ref string s)
    {
        const string oldEarly = "if (!lit || uSelfShadow <= 0.0) return 1.0;";
        const string oldAcc = "occlusion = max(occlusion, above * (1.0 - float(k) / float(ShadowSteps + 1)));";
        if (!s.Contains(oldEarly, StringComparison.Ordinal) || !s.Contains(oldAcc, StringComparison.Ordinal))
        {
            return false;
        }
        s = s.Replace(oldEarly, "if (!lit || uSelfShadow <= 0.0 || strength <= 0.01) return 1.0;/*tlso:rs*/");
        s = s.Replace(oldAcc, oldAcc + "\n        if (occlusion >= 0.25) break;/*tlso:rs*/");
        return true;
    }

    private static bool ApplyReliefRefine(ref string s)
    {
        const string oldSteps = "clamp(int(ceil(2.0 * length(viewSpan * tiling) / texel)), max(Steps / 2, 2), Steps * 4);";
        const string oldLoop = "for (int k = 0; k < (RELIEF_QUALITY >= 2 ? 4 : 2); k++)";
        bool changed = false;
        if (s.Contains(oldSteps, StringComparison.Ordinal))
        {
            s = s.Replace(oldSteps, "clamp(int(ceil(2.0 * length(viewSpan * tiling) / texel)), max(Steps / 2, 2), Steps * (reliefSteps <= 10 ? 3 : 4));/*tlso:rr*/");
            changed = true;
        }
        if (s.Contains(oldLoop, StringComparison.Ordinal))
        {
            s = s.Replace(oldLoop, "for (int k = 0; k < (RELIEF_QUALITY >= 2 && reliefSteps > 10 ? 4 : 2); k++)/*tlso:rr*/");
            changed = true;
        }
        return changed;
    }

    private static bool ApplyTerrainWeightSkip(ref string s)
    {
        const string anchor = "Surface biome(int b, vec3 n, float slope, vec4 map, vec4 colour, float distance, ReliefOut relief)";
        int idx = s.IndexOf(anchor, StringComparison.Ordinal);
        if (idx < 0)
        {
            return false;
        }
        int endIdx = s.IndexOf("return s;\n}", idx, StringComparison.Ordinal);
        if (endIdx < 0)
        {
            return false;
        }
        string head = s.Substring(0, idx);
        string body = s.Substring(idx, endIdx - idx);
        string tail = s.Substring(endIdx);

        string updated = body
            .Replace("if (map.r != 0.0)", "if (map.r > 0.004)/*tlso:tw*/")
            .Replace("if (w.x != 0.0)", "if (w.x > 0.004)/*tlso:tw*/")
            .Replace("if (map.b != 0.0)", "if (map.b > 0.004)/*tlso:tw*/")
            .Replace("if (map.a != 0.0)", "if (map.a > 0.004)/*tlso:tw*/");
        if (ReferenceEquals(updated, body) || updated == body)
        {
            return false;
        }
        s = head + updated + tail;
        return true;
    }

    private static bool ApplyTerrainFarSkip(ref string s)
    {
        const string anchor = "Surface biome(int b, vec3 n, float slope, vec4 map, vec4 colour, float distance, ReliefOut relief)";
        const string target = "float far = clamp(distance * fade.a - 0.3, 0.0, 1.0);";
        int idx = s.IndexOf(anchor, StringComparison.Ordinal);
        if (idx < 0)
        {
            return false;
        }
        int endIdx = s.IndexOf("return s;\n}", idx, StringComparison.Ordinal);
        if (endIdx < 0)
        {
            return false;
        }
        int tIdx = s.IndexOf(target, idx, StringComparison.Ordinal);
        if (tIdx < 0 || tIdx > endIdx)
        {
            return false;
        }

        const string replacement =
            "float far = clamp(distance * fade.a - 0.3, 0.0, 1.0);\n" +
            "    if (far >= 0.995)/*tlso:tf*/\n" +
            "    {\n" +
            "        Surface sf;\n" +
            "        sf.albedo = vec4(fade.rgb * colour.rgb * layersB.z, 0.2);\n" +
            "        sf.normal = vec4(0.5, 0.5, 1.0, 1.0);\n" +
            "        sf.shade = relief.shade;\n" +
            "        vec4 ab0f = P(b, 11), ab1f = P(b, 12);\n" +
            "        float af = mix(ab0f.x, ab0f.w, map.r);\n" +
            "        af = mix(af, ab0f.y, w.x);\n" +
            "        af = mix(af, ab1f.x, map.b);\n" +
            "        af = mix(af, ab1f.y, map.a);\n" +
            "        sf.absorb = cliff ? mix(af, ab0f.z, w.y) : af;\n" +
            "        return sf;\n" +
            "    }";

        s = s.Substring(0, tIdx) + replacement + s.Substring(tIdx + target.Length);
        return true;
    }

    private static bool ApplyGtaoFadeEarly(ref string s)
    {
        const string target = "if (z == 0.0) { fragColour = vec4(1.0, 60000.0, 0.0, 1.0); return; }";
        if (!s.Contains(target, StringComparison.Ordinal) || !s.Contains("uFadeEnd", StringComparison.Ordinal))
        {
            return false;
        }
        s = s.Replace(target, target + "\n    if (z >= uFadeEnd) { fragColour = vec4(1.0, z, 0.0, 1.0); return; }/*tlso:gtao*/");
        return true;
    }

    private static bool ApplyCloudBodySkip(ref string s)
    {
        const string target = "float body = clamp((n.r * profile - threshold) / 0.45, 0.0, 1.0);\n    float erosion = detail ?";
        if (!s.Contains(target, StringComparison.Ordinal))
        {
            return false;
        }
        s = s.Replace(target, "float body = clamp((n.r * profile - threshold) / 0.45, 0.0, 1.0);\n    if (body <= 0.0) return 0.0;/*tlso:cloud*/\n    float erosion = detail ?");
        return true;
    }

    private static bool ApplyReliefTrim(ref string s)
    {
        const string oldKeep = "int keep = RELIEF_QUALITY >= 2 ? 5 : RELIEF_QUALITY >= 1 ? 2 : 1;";
        const string oldSteps = "Steps = clamp(int(ceil(2.0 * length(viewSpan * tiling) / texel)), max(Steps / 2, 2), Steps * 4);";
        bool changed = false;
        if (s.Contains(oldKeep, StringComparison.Ordinal))
        {
            s = s.Replace(oldKeep, "int keep = RELIEF_QUALITY >= 2 ? 3 : RELIEF_QUALITY >= 1 ? 2 : 1;/*tlso:rt*/");
            changed = true;
        }
        if (s.Contains(oldSteps, StringComparison.Ordinal))
        {
            s = s.Replace(oldSteps, "Steps = clamp(int(ceil(1.5 * length(viewSpan * tiling) / texel)), max(Steps / 2, 2), Steps * 2);/*tlso:rt*/");
            changed = true;
        }
        return changed;
    }

    private static void RecordPass(string pass)
    {
        PassHits.AddOrUpdate(pass, 1, static (_, cur) => cur + 1);
    }
}
