using System;
using System.Collections;
using System.Diagnostics;
using System.Reflection;

namespace SAIN.Plugin;

// Mono compiles a method on first use. Resolve its entry point without invoking it,
// building dummy bots, consuming random draws or touching a live raid.
internal static class ClientWarmup
{
    private const BindingFlags Declared =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    internal static IEnumerator Prepare(Type[] types, Action<Exception> onFailure)
    {
        // Let other plugins finish their Start hooks before resolving patched methods.
        yield return null;
        long budget = Math.Max(1L, Stopwatch.Frequency / 1000);
        long start = Stopwatch.GetTimestamp();
        foreach (Type type in types)
        {
            MemberInfo[] members;
            try
            {
                members = type.GetMembers(Declared);
            }
            catch (Exception ex)
            {
                onFailure(ex);
                yield break;
            }

            foreach (var member in members)
            {
                if (member is Type nested && typeof(IEnumerator).IsAssignableFrom(nested))
                {
                    // The work of an iterator lives in the generated MoveNext method.
                    var iterator = Prepare([nested], onFailure);
                    while (iterator.MoveNext())
                    {
                        yield return iterator.Current;
                    }

                    continue;
                }

                try
                {
                    if (member is not MethodBase method || !IsCandidate(method))
                    {
                        continue;
                    }

                    _ = method.MethodHandle.GetFunctionPointer();
                }
                catch (Exception ex)
                {
                    onFailure(ex);
                    yield break;
                }

                if (Stopwatch.GetTimestamp() - start < budget)
                {
                    continue;
                }

                yield return null;
                start = Stopwatch.GetTimestamp();
            }
        }
    }

    internal static bool IsCandidate(MethodBase method)
    {
        return !method.IsAbstract
            && !method.ContainsGenericParameters
            && (!method.IsSpecialName || (method.IsConstructor && !method.IsStatic))
            && method.GetMethodImplementationFlags() == MethodImplAttributes.IL;
    }
}
