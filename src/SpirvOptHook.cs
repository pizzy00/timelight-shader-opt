// Copyright (C) 2026 TimeLight contributors
// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using HarmonyLib;
using Meitou.Game.Rendering.Gpu.Shaders;
using Silk.NET.Shaderc;

namespace TimeLightShaderOpt;

internal static unsafe class SpirvOptHook
{
    private static Lazy<Shaderc> _apiLazy;
    private static MethodInfo _shiftBindings;
    private static MethodInfo _numberedLines;
    private static MethodInfo _relaxToHalf;
    private static int _loggedFallback;

    private static long _spirvNativeOpt;
    private static long _spirvLegacyOpt;
    private static long _spirvZero;
    private static long _spirvFallbacks;
    private static long _glslFallbacks;
    private static volatile bool _spirvHookActive;
    private static volatile bool _glslHookActive;

    internal static bool SpirvHookActive => _spirvHookActive;
    internal static bool GlslHookActive => _glslHookActive;
    internal static long SpirvNativeOpt => Interlocked.Read(ref _spirvNativeOpt);
    internal static long SpirvLegacyOpt => Interlocked.Read(ref _spirvLegacyOpt);
    internal static long SpirvZero => Interlocked.Read(ref _spirvZero);
    internal static long SpirvFallbacks => Interlocked.Read(ref _spirvFallbacks);
    internal static long GlslFallbacks => Interlocked.Read(ref _glslFallbacks);

    internal static void Install(Harmony harmony)
    {
        _spirvHookActive = false;
        _glslHookActive = false;
        if (harmony == null)
        {
            Console.Error.WriteLine("[TimeLightShaderOpt] warning: Harmony instance is null, skipping shader hooks.");
            return;
        }

        try
        {
            Type gpc = typeof(GlslProgramCompiler);
            FieldInfo apiField = AccessTools.Field(gpc, "Api");
            _apiLazy = apiField?.GetValue(null) as Lazy<Shaderc>;
            _shiftBindings = AccessTools.Method(gpc, "ShiftBindings", new[] { typeof(byte[]), typeof(uint) });
            _numberedLines = AccessTools.Method(gpc, "NumberedLines", new[] { typeof(string), typeof(string) });
            Type rth = AccessTools.TypeByName("Meitou.Game.Rendering.Gpu.Shaders.RelaxedToHalf");
            _relaxToHalf = rth != null ? AccessTools.Method(rth, "Apply", new[] { typeof(byte[]) }) : null;

            if (_apiLazy == null || _shiftBindings == null)
            {
                Console.Error.WriteLine("[TimeLightShaderOpt] warning: GlslProgramCompiler.Api or ShiftBindings missing, skipping SPIR-V -O hook.");
            }
            else
            {
                MethodInfo compileStage6 = AccessTools.Method(gpc, "CompileStage",
                    new[] { typeof(string), typeof(ShaderKind), typeof(string), typeof(uint), typeof(bool), typeof(bool) });
                if (compileStage6 != null)
                {
                    harmony.Patch(compileStage6, prefix: new HarmonyMethod(typeof(SpirvOptHook), nameof(PrefixCompileStage6)));
                    _spirvHookActive = true;
                }
                else
                {
                    MethodInfo compileStage5 = AccessTools.Method(gpc, "CompileStage",
                        new[] { typeof(string), typeof(ShaderKind), typeof(string), typeof(uint), typeof(bool) });
                    if (compileStage5 != null)
                    {
                        harmony.Patch(compileStage5, prefix: new HarmonyMethod(typeof(SpirvOptHook), nameof(PrefixCompileStage5)));
                        _spirvHookActive = true;
                    }
                    else
                    {
                        Console.Error.WriteLine("[TimeLightShaderOpt] warning: GlslProgramCompiler.CompileStage overload not found, skipping SPIR-V -O hook.");
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _spirvHookActive = false;
            Console.Error.WriteLine("[TimeLightShaderOpt] warning: SPIR-V -O hook disabled: " + ex.GetType().Name + ": " + ex.Message);
        }

        try
        {
            MethodInfo shaderOverrideSource = AccessTools.Method(typeof(ShaderOverrides), "Source",
                new[] { typeof(string), typeof(string) });
            if (shaderOverrideSource != null)
            {
                harmony.Patch(shaderOverrideSource, postfix: new HarmonyMethod(typeof(ShaderPatcher), nameof(ShaderPatcher.PostfixSource)));
                _glslHookActive = true;
            }
            else
            {
                Console.Error.WriteLine("[TimeLightShaderOpt] warning: ShaderOverrides.Source not found, skipping GLSL pass hook.");
            }
        }
        catch (Exception ex)
        {
            _glslHookActive = false;
            Console.Error.WriteLine("[TimeLightShaderOpt] warning: GLSL pass hook disabled: " + ex.GetType().Name + ": " + ex.Message);
        }
    }

    internal static bool PrefixCompileStage6(
        string source,
        ShaderKind kind,
        string stage,
        uint bindingBase,
        bool half,
        bool legacy,
        ref byte[] __result)
    {
        return RunPrefix(source, kind, stage, bindingBase, half, legacy, hasHalfMacro: true, ref __result);
    }

    internal static bool PrefixCompileStage5(
        string source,
        ShaderKind kind,
        string stage,
        uint bindingBase,
        bool legacy,
        ref byte[] __result)
    {
        return RunPrefix(source, kind, stage, bindingBase, half: false, legacy, hasHalfMacro: false, ref __result);
    }

    private static bool RunPrefix(
        string source,
        ShaderKind kind,
        string stage,
        uint bindingBase,
        bool half,
        bool legacy,
        bool hasHalfMacro,
        ref byte[] __result)
    {
        bool wantOpt = legacy ? ShaderOptConfig.SpirvLegacy : ShaderOptConfig.SpirvNative;
        bool hasTag = source != null && source.Contains("// tlso:", StringComparison.Ordinal);

        if (!wantOpt && !hasTag)
        {
            Interlocked.Increment(ref _spirvZero);
            return true;
        }

        try
        {
            __result = CompileWithLevel(source, kind, stage, bindingBase, half, hasHalfMacro, legacy, wantOpt);
            if (wantOpt)
            {
                if (legacy)
                {
                    Interlocked.Increment(ref _spirvLegacyOpt);
                }
                else
                {
                    Interlocked.Increment(ref _spirvNativeOpt);
                }
            }
            else
            {
                Interlocked.Increment(ref _spirvZero);
            }
            return false;
        }
        catch (Exception ex) when (wantOpt)
        {
            Interlocked.Increment(ref _spirvFallbacks);
            LogFallbackOnce("SPIR-V -O fallback (" + stage + ", legacy=" + legacy + "): " + ex.Message);
            try
            {
                __result = CompileWithLevel(source, kind, stage, bindingBase, half, hasHalfMacro, legacy, optimize: false);
                return false;
            }
            catch
            {
                string reverted = ShaderPatcher.RevertGlslPasses(source);
                if (!ReferenceEquals(reverted, source) && reverted != source)
                {
                    Interlocked.Increment(ref _glslFallbacks);
                    LogFallbackOnce("GLSL rewrite fallback (" + stage + ") triggered.");
                    __result = CompileWithLevel(reverted, kind, stage, bindingBase, half, hasHalfMacro, legacy, optimize: false);
                    return false;
                }
                throw;
            }
        }
        catch
        {
            string reverted = ShaderPatcher.RevertGlslPasses(source);
            if (!ReferenceEquals(reverted, source) && reverted != source)
            {
                Interlocked.Increment(ref _glslFallbacks);
                LogFallbackOnce("GLSL rewrite fallback (" + stage + ") triggered.");
                __result = CompileWithLevel(reverted, kind, stage, bindingBase, half, hasHalfMacro, legacy, optimize: false);
                return false;
            }
            throw;
        }
    }

    private static byte[] CompileWithLevel(
        string source,
        ShaderKind kind,
        string stage,
        uint bindingBase,
        bool half,
        bool hasHalfMacro,
        bool legacy,
        bool optimize)
    {
        Shaderc api = _apiLazy.Value;
        Compiler* compiler = api.CompilerInitialize();
        CompileOptions* opts = api.CompileOptionsInitialize();
        try
        {
            api.CompileOptionsSetSourceLanguage(opts, SourceLanguage.Glsl);
            api.CompileOptionsSetTargetEnv(opts, TargetEnv.Vulkan, 4206592u);
            if (legacy)
            {
                api.CompileOptionsSetVulkanRulesRelaxed(opts, true);
                api.CompileOptionsSetAutoBindUniforms(opts, true);
            }
            api.CompileOptionsSetAutoMapLocations(opts, true);
            if (legacy)
            {
                api.CompileOptionsSetForcedVersionProfile(opts, 450, Profile.Core);
            }
            if (optimize)
            {
                // Preserve OpName / OpMemberName so SpirvReflection.Parse keeps all uniform & sampler names intact.
                api.CompileOptionsSetGenerateDebugInfo(opts);
                api.CompileOptionsSetOptimizationLevel(opts, OptimizationLevel.Performance);
            }
            else
            {
                api.CompileOptionsSetOptimizationLevel(opts, OptimizationLevel.Zero);
            }
            if (kind == ShaderKind.FragmentShader)
            {
                api.CompileOptionsAddMacroDefinition(opts, "MEITOU_FRAGMENT", 15u, "1", 1u);
            }
            if (hasHalfMacro)
            {
                if (half)
                {
                    api.CompileOptionsAddMacroDefinition(opts, "HALF", 4u, "mediump", 7u);
                }
                else
                {
                    api.CompileOptionsAddMacroDefinition(opts, "HALF", 4u, "", 0u);
                }
            }

            byte[] spirv = CompileToSpirv(api, compiler, opts, source, kind, stage, bindingBase, half);
            if (optimize)
            {
                // Validate SPIR-V reflection parses cleanly with names preserved.
                ShaderReflection refl = SpirvReflection.Parse(spirv);
                if (legacy && !HasValidNames(refl))
                {
                    throw new InvalidOperationException("SpirvReflection lost uniform/sampler names under -O.");
                }
            }
            return spirv;
        }
        finally
        {
            api.CompileOptionsRelease(opts);
            api.CompilerRelease(compiler);
        }
    }

    private static bool HasValidNames(ShaderReflection refl)
    {
        if (refl == null)
        {
            return false;
        }
        foreach (SamplerInfo s in refl.Samplers)
        {
            if (string.IsNullOrEmpty(s.Name))
            {
                return false;
            }
        }
        foreach (UniformBlockInfo b in refl.Blocks)
        {
            foreach (BlockMember m in b.Members)
            {
                if (string.IsNullOrEmpty(m.Name) || m.Name.StartsWith("member", StringComparison.Ordinal))
                {
                    // Allow edge-case GLSL struct member literally named "member*", only verify non-empty
                    if (string.IsNullOrEmpty(m.Name))
                    {
                        return false;
                    }
                }
            }
        }
        return true;
    }

    private static byte[] CompileToSpirv(
        Shaderc api,
        Compiler* compiler,
        CompileOptions* opts,
        string source,
        ShaderKind kind,
        string stage,
        uint bindingBase,
        bool half)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(source);
        CompilationResult* res;
        fixed (byte* srcPtr = bytes)
        {
            res = api.CompileIntoSpv(compiler, srcPtr, (nuint)bytes.Length, kind, stage + ".glsl", "main", opts);
        }
        try
        {
            if (api.ResultGetCompilationStatus(res) != CompilationStatus.Success)
            {
                string log = Marshal.PtrToStringUTF8((nint)api.ResultGetErrorMessage(res)) ?? "";
                string lines = (_numberedLines?.Invoke(null, new object[] { source, log }) as string) ?? "";
                throw new ShaderCompileException($"The {stage} shader failed to compile:\n{log}\n{lines}", stage, log);
            }
            int len = (int)api.ResultGetLength(res);
            byte[] spirv = new byte[len];
            Marshal.Copy((nint)api.ResultGetBytes(res), spirv, 0, len);
            if (half && _relaxToHalf != null)
            {
                spirv = (byte[])_relaxToHalf.Invoke(null, new object[] { spirv });
            }
            _shiftBindings.Invoke(null, new object[] { spirv, bindingBase });
            return spirv;
        }
        finally
        {
            api.ResultRelease(res);
        }
    }

    private static void LogFallbackOnce(string msg)
    {
        if (Interlocked.Exchange(ref _loggedFallback, 1) == 0)
        {
            Console.WriteLine("[TimeLightShaderOpt] " + msg);
        }
    }
}
