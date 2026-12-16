using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using SAIN.Preset.Shared.Attributes;
using SAIN.Preset.Shared.GlobalSettings;

namespace SAIN.Preset.Shared.Tactics;

public sealed class TacticalProfile
{
    public string Format { get; set; } = "SAIN.Tactics";
    public int Version { get; set; } = 1;
    public string Name { get; set; } = "Hard";
    public string Base { get; set; } = "Hard";
    public Dictionary<string, string> Values { get; set; } = new(StringComparer.Ordinal);

    // Keep original JSON literals for settings that do not yet have a native equivalent.
    // They survive export and never participate in Apply.
    public Dictionary<string, string> LegacyValues { get; set; } = new(StringComparer.Ordinal);

    public TacticalProfile Copy()
    {
        return new()
        {
            Format = Format,
            Version = Version,
            Name = Name,
            Base = Base,
            Values = new Dictionary<string, string>(Values, StringComparer.Ordinal),
            LegacyValues = new Dictionary<string, string>(LegacyValues, StringComparer.Ordinal),
        };
    }
}

public sealed class TacticalSetting
{
    public string Path { get; }
    public string Title { get; }
    public string Description { get; }
    public string LegacyPath { get; }
    internal DifficultyScale? Scale { get; }
    public string HardValue { get; }

    public bool IsBoolean
    {
        get { return _kind == typeof(bool); }
    }

    public double? Min { get; }
    public double? Max { get; }

    private readonly FieldInfo[] _chain;
    private readonly object _key;
    private readonly Type _kind;
    private static readonly CultureInfo _culture = CultureInfo.InvariantCulture;

    internal TacticalSetting(List<FieldInfo> fields, object dictionaryKey, object defaultValue, double? min, double? max)
    {
        _chain = fields.ToArray();
        _key = dictionaryKey;
        _kind = defaultValue.GetType();
        var field = _chain[_chain.Length - 1];
        Path = string.Join(".", fields.ConvertAll(f => f.Name)) + (_key == null ? "" : "." + _key);
        var combined = field.GetCustomAttribute<NameAndDescriptionAttribute>();
        var difficulty = field.GetCustomAttribute<DifficultyValueAttribute>();
        LegacyPath = difficulty == null ? null : difficulty.LegacyPath + (_key == null ? "" : "." + _key);
        Scale = difficulty?.Scale;
        Title =
            (field.GetCustomAttribute<NameAttribute>()?.Value ?? combined?.Name ?? Regex.Replace(field.Name, "(?<=[a-z0-9])(?=[A-Z])", " "))
            + (_key == null ? "" : " (" + _key + ")");
        Description = field.GetCustomAttribute<DescriptionAttribute>()?.Value ?? combined?.Description ?? "";
        HardValue = Convert.ToString(defaultValue, _culture);
        // Attributes store single precision. Parse their displayed decimal so typed boundary
        // values such as 0.1 are also legal for settings declared as double.
        Min = min.HasValue ? double.Parse(((float)min.Value).ToString("R", _culture), _culture) : null;
        Max = max.HasValue ? double.Parse(((float)max.Value).ToString("R", _culture), _culture) : null;
    }

    public object Parse(string value)
    {
        if (IsBoolean && bool.TryParse(value, out bool flag))
        {
            return flag;
        }

        if (
            !IsBoolean
            && double.TryParse(value, NumberStyles.Float, _culture, out var number)
            && double.IsFinite(number)
            && (!Min.HasValue || number >= Min.Value)
            && (!Max.HasValue || number <= Max.Value)
        )
        {
            if (_kind == typeof(double))
            {
                return number;
            }

            if (_kind == typeof(float) && float.IsFinite((float)number))
            {
                return (float)number;
            }

            if (_kind == typeof(int) && number == Math.Truncate(number) && number >= int.MinValue && number <= int.MaxValue)
            {
                return (int)number;
            }
        }

        throw new ArgumentException("Invalid value for " + Path + ": " + value);
    }

    internal object Read(GlobalSettingsClass root)
    {
        object value = root;
        foreach (var field in _chain)
        {
            value = field.GetValue(value);
        }

        return _key == null ? value : ((IDictionary)value)[_key];
    }

    internal void Write(GlobalSettingsClass root, object value)
    {
        object parent = root;
        for (int i = 0; i < _chain.Length - 1; i++)
        {
            parent = _chain[i].GetValue(parent);
        }

        var field = _chain[_chain.Length - 1];
        if (_key == null)
        {
            field.SetValue(parent, value);
        }
        else
        {
            ((IDictionary)field.GetValue(parent))[_key] = value;
        }
    }
}

public static class TacticalCatalog
{
    private static readonly HashSet<FieldInfo> _ownedRoots = new();
    private static readonly Dictionary<string, TacticalSetting> _byPath = Build();

    public static IEnumerable<TacticalSetting> Settings
    {
        get { return _byPath.Values; }
    }

    public static bool OwnsField(FieldInfo field)
    {
        return _ownedRoots.Contains(field);
    }

    public const string Off = "Off";

    public static IReadOnlyList<string> Difficulties { get; } = Array.AsReadOnly(new[] { "Easy", "Normal", "Hard" });
    public static IReadOnlyList<string> BuiltInNames { get; } = Array.AsReadOnly(new[] { Off, "Easy", "Normal", "Hard" });

    public static bool IsBuiltIn(string name)
    {
        foreach (string builtIn in BuiltInNames)
        {
            if (builtIn == name)
            {
                return true;
            }
        }

        return false;
    }

    private static Dictionary<string, TacticalSetting> Build()
    {
        var defaults = new GlobalSettingsClass(false);
        var result = new Dictionary<string, TacticalSetting>(StringComparer.Ordinal);
        foreach (var group in TacticalOwnership.Roots)
        {
            var chain = new List<FieldInfo>();
            object parent = defaults;
            foreach (var part in group.Key.Split('.'))
            {
                var field = parent.GetType().GetField(part) ?? throw new MissingFieldException(parent.GetType().Name, part);
                chain.Add(field);
                parent = field.GetValue(parent);
            }

            foreach (var name in group.Value)
            {
                var field = parent.GetType().GetField(name) ?? throw new MissingFieldException(parent.GetType().Name, name);
                _ownedRoots.Add(field);
                Visit(chain, field, parent);
            }
        }

        return result;

        void Visit(List<FieldInfo> prefix, FieldInfo field, object parent)
        {
            if (
                field.GetCustomAttribute<DataMemberAttribute>() == null
                || field.IsStatic
                || field.GetCustomAttribute<HiddenAttribute>() != null
                || field.GetCustomAttribute<DeveloperOptionAttribute>() != null
                || field.Name is "TestModeAllPmcGigaChad" or "DiagnosticLogs" or "VerboseLogs"
            )
            {
                return;
            }

            var chain = new List<FieldInfo>(prefix) { field };
            var value = field.GetValue(parent);
            var bounds = field.GetCustomAttribute<GUIValuesAttribute>();
            if (value is IDictionary dict)
            {
                foreach (DictionaryEntry pair in dict)
                {
                    if (!(pair.Key is Enum) || !(pair.Value is float or double))
                    {
                        throw new InvalidOperationException("Unsupported tactical dictionary: " + field.Name);
                    }

                    Add(pair.Key, pair.Value, bounds?.Min ?? 0, bounds?.Max ?? (field.Name == "Sensitivity" ? 3 : 1));
                }
            }
            else if (value is bool or int or double or float)
            {
                Add(null, value, bounds?.Min, bounds?.Max);
            }
            else if (value != null)
            {
                foreach (var child in value.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public))
                {
                    Visit(chain, child, value);
                }
            }

            void Add(object key, object sample, double? min, double? max)
            {
                var setting = new TacticalSetting(chain, key, sample, min, max);
                result.Add(setting.Path, setting);
            }
        }
    }

    public static TacticalProfile BuiltIn(string name)
    {
        if (!IsBuiltIn(name))
        {
            throw new ArgumentException("Unknown tactical base: " + name);
        }

        return new TacticalProfile { Name = name, Base = name };
    }

    public static string DefaultValue(string profile, TacticalSetting field)
    {
        if (!IsBuiltIn(profile))
        {
            throw new ArgumentException("Unknown tactical base: " + profile);
        }

        if (profile == Off)
        {
            return field.IsBoolean ? "False" : field.HardValue;
        }

        if (profile == "Hard")
        {
            return field.HardValue;
        }

        double chance = profile == "Easy" ? .5 : .75;
        // Only scale COMET's admission roll. Leave the mix of individual door styles alone.
        double factor = field.Scale switch
        {
            DifficultyScale.Delay => profile == "Easy" ? 1.5 : 1.25,
            DifficultyScale.Chance => chance,
            _ when field.Path is "General.GrenadeJudgmentChance" or "General.DoorTactics.ChanceMultiplier" => chance,
            _ => 1,
        };
        if (factor != 1)
        {
            return (double.Parse(field.HardValue, CultureInfo.InvariantCulture) * factor).ToString("R", CultureInfo.InvariantCulture);
        }

        return field.HardValue;
    }

    private static bool HasControlCharacter(string text)
    {
        foreach (char character in text)
        {
            if (char.IsControl(character))
            {
                return true;
            }
        }

        return false;
    }

    private static bool LegacyValuesFit(Dictionary<string, string> values)
    {
        long length = 0;
        foreach (var pair in values)
        {
            if (string.IsNullOrEmpty(pair.Key) || pair.Key.Length > 512 || pair.Value == null)
            {
                return false;
            }

            length += pair.Key.Length + pair.Value.Length;
        }

        return length <= 512 * 1024;
    }

    public static void Validate(TacticalProfile profile)
    {
        if (
            profile == null
            || profile.Format != "SAIN.Tactics"
            || profile.Version != 1
            || !IsBuiltIn(profile.Base)
            || string.IsNullOrWhiteSpace(profile.Name)
            || profile.Name.Length > 80
            || profile.Name.Trim() != profile.Name
            || HasControlCharacter(profile.Name)
            || profile.Values == null
            || profile.Values.Count > _byPath.Count
        )
        {
            throw new ArgumentException("Invalid tactical profile name, format, version or base.");
        }

        if (profile.Base == Off && (profile.Name != Off || profile.Values.Count != 0))
        {
            throw new ArgumentException("Off is a fixed mode. Choose a difficulty to customize tactics.");
        }

        if (profile.LegacyValues == null || profile.LegacyValues.Count > 4096 || !LegacyValuesFit(profile.LegacyValues))
        {
            throw new ArgumentException("Invalid retained COMET settings.");
        }

        foreach (var pair in profile.Values)
        {
            if (!_byPath.TryGetValue(pair.Key, out var field))
            {
                throw new ArgumentException("Unrecognized tactical setting: " + pair.Key);
            }

            field.Parse(pair.Value);
        }

        string slow = "General.Doors.DoorTransitSlowDistance";
        string anticipation = "General.Doors.DoorTransitAnticipation";

        double Number(string key)
        {
            return Convert.ToDouble(
                _byPath[key].Parse(profile.Values.TryGetValue(key, out var v) ? v : DefaultValue(profile.Base, _byPath[key])),
                CultureInfo.InvariantCulture
            );
        }

        if (Number(slow) > Number(anticipation))
        {
            throw new ArgumentException("Door slowdown distance exceeds anticipation distance.");
        }

        foreach (var pair in new[] { "PeekCooldown", "LeanCooldown", "ThrowRetry" })
        {
            if (Number("General.TacticalDifficulty." + pair + "Min") > Number("General.TacticalDifficulty." + pair + "Max"))
            {
                throw new ArgumentException("The minimum exceeds the maximum for " + pair + ".");
            }
        }
    }

    public static void RestoreOwned(GlobalSettingsClass source, GlobalSettingsClass target)
    {
        foreach (var field in Settings)
        {
            field.Write(target, field.Read(source));
        }

        target.CombatTacticsEnabled = source.CombatTacticsEnabled;
    }

    public static void Apply(TacticalProfile profile, GlobalSettingsClass target)
    {
        Validate(profile);
        foreach (var field in Settings)
        {
            field.Write(
                target,
                field.Parse(profile.Values.TryGetValue(field.Path, out var value) ? value : DefaultValue(profile.Base, field))
            );
        }

        target.CombatTacticsEnabled = profile.Base != Off;
    }
}
