using System.Reflection;
using System.Runtime.ExceptionServices;

namespace Asos.Customer.BackInStock.Sit.StepDefinitions;

internal static class XunitSkipHelper
{
    private static Type? _cachedSkipExceptionType;

    // Controls what happens when a scenario would otherwise be skipped.
    // Values:
    // - (unset) / "skip" : behave normally and skip
    // - "run"           : do not skip; continue executing the scenario
    // - "fail"          : throw an exception (fail fast) instead of skipping
    private const string SkipModeEnvVarName = "BIS_SKIP_MODE";

    public static void Skip(string reason)
    {
        var mode = GetSkipMode();
        if (mode == SkipMode.Run)
        {
            Console.WriteLine($"[BIS_SKIP_MODE=run] Skip suppressed: {reason}");
            return;
        }

        if (mode == SkipMode.Fail)
        {
            throw new InvalidOperationException($"[BIS_SKIP_MODE=fail] Would have skipped: {reason}");
        }

        // Prefer xUnit's public skip APIs when available (SkippableFact/SkippableTheory).
        if (TryInvokeXunitSkipApis(reason))
        {
            return;
        }

        throw CreateSkipException(reason);
    }

    private static bool TryInvokeXunitSkipApis(string reason)
    {
        try
        {
            // Xunit.Skip.If(true, "reason") is provided by some xUnit/SkippableFact setups.
            var skipType = ResolveTypeFromLoadedAssemblies("Xunit.Skip");
            var ifMethod = skipType?.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .FirstOrDefault(m =>
                {
                    if (!string.Equals(m.Name, "If", StringComparison.Ordinal))
                    {
                        return false;
                    }

                    var parameters = m.GetParameters();
                    return parameters.Length >= 2
                           && parameters[0].ParameterType == typeof(bool)
                           && parameters[1].ParameterType == typeof(string);
                });

            if (ifMethod is not null)
            {
                ifMethod.Invoke(null, new object?[] { true, reason });
                return true;
            }

            // Xunit.Assert.Skip("reason") exists in some xUnit versions.
            var assertType = ResolveTypeFromLoadedAssemblies("Xunit.Assert");
            var assertSkipMethod = assertType?.GetMethod("Skip", BindingFlags.Public | BindingFlags.Static, new[] { typeof(string) });
            if (assertSkipMethod is not null)
            {
                assertSkipMethod.Invoke(null, new object?[] { reason });
                return true;
            }

            return false;
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            // Re-throw the inner exception so the test runner sees the real skip exception type.
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            return true;
        }
    }

    private static SkipMode GetSkipMode()
    {
        var raw = Environment.GetEnvironmentVariable(SkipModeEnvVarName);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return SkipMode.Skip;
        }

        raw = raw.Trim();

        if (string.Equals(raw, "run", StringComparison.OrdinalIgnoreCase)
            || string.Equals(raw, "noskip", StringComparison.OrdinalIgnoreCase)
            || string.Equals(raw, "disable", StringComparison.OrdinalIgnoreCase)
            || string.Equals(raw, "1", StringComparison.OrdinalIgnoreCase)
            || string.Equals(raw, "true", StringComparison.OrdinalIgnoreCase))
        {
            return SkipMode.Run;
        }

        if (string.Equals(raw, "fail", StringComparison.OrdinalIgnoreCase)
            || string.Equals(raw, "error", StringComparison.OrdinalIgnoreCase))
        {
            return SkipMode.Fail;
        }

        return SkipMode.Skip;
    }

    private enum SkipMode
    {
        Skip,
        Run,
        Fail,
    }

    private static Type? ResolveTypeFromLoadedAssemblies(string fullName)
    {
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            var type = assembly.GetType(fullName, throwOnError: false);
            if (type is not null)
            {
                return type;
            }
        }

        return null;
    }

    private static Exception CreateSkipException(string reason)
    {
        var skipExceptionType = _cachedSkipExceptionType ??= ResolveSkipExceptionType();
        if (skipExceptionType is null)
        {
            return new InvalidOperationException($"Skipped: {reason}");
        }

        // Try common constructor shapes.
        try
        {
            var ex = Activator.CreateInstance(skipExceptionType, reason) as Exception;
            if (ex is not null)
            {
                return ex;
            }
        }
        catch
        {
            // ignore and try other constructors
        }

        try
        {
            var ex = Activator.CreateInstance(skipExceptionType) as Exception;
            if (ex is not null)
            {
                return ex;
            }
        }
        catch
        {
            // ignore
        }

        // Last resort: best-effort instantiate and attach message.
        return new InvalidOperationException($"Skipped: {reason}");
    }

    private static Type? ResolveSkipExceptionType()
    {
        // First, try known type/assembly names.
        var candidates = new[]
        {
            "Xunit.Sdk.SkipException, xunit.core",
            "Xunit.Sdk.SkipException, xunit.assert",
            "Xunit.SkipException, xunit.core",
            "Xunit.SkipException, xunit.assert",
            "Xunit.Sdk.SkipException, Xunit.SkippableFact",
            "Xunit.SkipException, Xunit.SkippableFact",
        };

        foreach (var candidate in candidates)
        {
            var type = Type.GetType(candidate, throwOnError: false);
            if (type is not null && typeof(Exception).IsAssignableFrom(type))
            {
                return type;
            }
        }

        // Fallback: scan loaded assemblies.
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            var type = assembly.GetType("Xunit.Sdk.SkipException", throwOnError: false)
                       ?? assembly.GetType("Xunit.SkipException", throwOnError: false);

            if (type is not null && typeof(Exception).IsAssignableFrom(type))
            {
                return type;
            }
        }

        // Deeper fallback: locate any *SkipException* type from xUnit/Reqnroll-related assemblies.
        // Some runners/plugins ship their own skip exception type.
        var relevantAssemblies = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a =>
            {
                var name = a.GetName().Name;
                return name != null
                       && (name.Contains("xunit", StringComparison.OrdinalIgnoreCase)
                           || name.Contains("reqnroll", StringComparison.OrdinalIgnoreCase)
                           || name.Contains("skippable", StringComparison.OrdinalIgnoreCase));
            })
            .ToArray();

        foreach (var assembly in relevantAssemblies)
        {
            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                types = ex.Types.Where(t => t is not null).Cast<Type>().ToArray();
            }
            catch
            {
                continue;
            }

            var skipType = types.FirstOrDefault(t =>
                typeof(Exception).IsAssignableFrom(t)
                && string.Equals(t.Name, "SkipException", StringComparison.Ordinal));

            if (skipType is not null)
            {
                return skipType;
            }
        }

        return null;
    }
}
