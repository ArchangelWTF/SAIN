using System;
using System.Collections.Generic;

namespace SAIN.Helpers;

internal static class EnumNames
{
    // Enum.ToString uses reflection and allocates on every call
    internal static string CachedName<T>(this T value)
        where T : struct, Enum
    {
        return Names<T>.Values.TryGetValue(value, out string name) ? name : value.ToString();
    }

    private static class Names<T>
        where T : struct, Enum
    {
        internal static readonly Dictionary<T, string> Values = Create();

        private static Dictionary<T, string> Create()
        {
            var names = new Dictionary<T, string>();
            foreach (T value in Enum.GetValues(typeof(T)))
            {
                names[value] = value.ToString();
            }

            return names;
        }
    }
}
