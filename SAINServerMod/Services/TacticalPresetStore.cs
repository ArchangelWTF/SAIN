using System.Text.Json;
using SAIN.Preset.Shared.Tactics;

namespace SAINServerMod.Services;

public sealed class TacticalLibrary
{
    public int Version { get; set; } = 1;
    public long Revision { get; set; }
    public bool HumanOpponentsOnly { get; set; }
    public string Active { get; set; } = "Hard";
    public List<TacticalProfile> Profiles { get; set; } = [];
}

public sealed class TacticalPresetStore(string path)
{
    private readonly object _gate = new();
    private static readonly JsonSerializerOptions _json = new() { WriteIndented = true };
    private TacticalLibrary? _cached;
    internal const int LibraryLimit = 100;
    public const long MaxImportBytes = 2L * 1024 * 1024;

    private static TacticalProfile Select(TacticalLibrary data, string name)
    {
        return TacticalCatalog.IsBuiltIn(name)
            ? TacticalCatalog.BuiltIn(name)
            : data.Profiles.Single(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Copy();
    }

    private TacticalLibrary Load()
    {
        if (_cached != null)
        {
            return _cached;
        }

        if (!File.Exists(path))
        {
            return _cached = new TacticalLibrary();
        }

        using var input = File.OpenRead(path);
        var state = JsonSerializer.Deserialize<TacticalLibrary>(input, _json) ?? throw new InvalidDataException("Empty tactics library.");
        if (state.Version != 1 || state.Revision < 0 || state.Profiles == null)
        {
            throw new InvalidDataException("Unsupported tactics library.");
        }

        // A personal profile could be named "Off" before the fixed mode existed.
        var oldOff = state.Profiles.FirstOrDefault(p => string.Equals(p.Name, TacticalCatalog.Off, StringComparison.OrdinalIgnoreCase));
        if (oldOff != null)
        {
            string renamed = "Off (custom)";
            for (int n = 2; state.Profiles.Any(p => string.Equals(p.Name, renamed, StringComparison.OrdinalIgnoreCase)); n++)
            {
                renamed = $"Off (custom) {n}";
            }

            if (string.Equals(state.Active, oldOff.Name, StringComparison.OrdinalIgnoreCase))
            {
                state.Active = renamed;
            }

            oldOff.Name = renamed;
        }

        var names = new HashSet<string>(TacticalCatalog.BuiltInNames, StringComparer.OrdinalIgnoreCase);
        foreach (var item in state.Profiles)
        {
            TacticalCatalog.Validate(item);
            if (!names.Add(item.Name))
            {
                throw new InvalidDataException("Duplicate tactics profile: " + item.Name);
            }
        }

        state.Active = Select(state, state.Active).Name;
        return _cached = state;
    }

    private static TacticalLibrary Copy(TacticalLibrary current)
    {
        return new()
        {
            Version = current.Version,
            Revision = current.Revision,
            Active = current.Active,
            HumanOpponentsOnly = current.HumanOpponentsOnly,
            Profiles = current.Profiles.Select(p => p.Copy()).ToList(),
        };
    }

    public TacticalLibrary Read()
    {
        lock (_gate)
        {
            return Copy(Load());
        }
    }

    public TacticalProfile Active()
    {
        return Active(out _);
    }

    public TacticalProfile Active(out bool humanOpponentsOnly)
    {
        lock (_gate)
        {
            var current = Load();
            humanOpponentsOnly = current.HumanOpponentsOnly;
            return Select(current, current.Active);
        }
    }

    public void SetHumanOpponentsOnly(bool enabled, long revision)
    {
        Change(revision, state => state.HumanOpponentsOnly = enabled);
    }

    public void Save(TacticalProfile draft, long revision, string? originalName = null)
    {
        TacticalCatalog.Validate(draft);
        if (TacticalCatalog.BuiltInNames.Contains(draft.Name, StringComparer.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Save a personal copy using a different name.");
        }

        Change(
            revision,
            state =>
            {
                string key = originalName ?? draft.Name;
                int index = state.Profiles.FindIndex(p => p.Name.Equals(key, StringComparison.OrdinalIgnoreCase));
                if (originalName != null && index < 0)
                {
                    throw new ArgumentException("The selected profile no longer exists.");
                }

                if (
                    !key.Equals(draft.Name, StringComparison.OrdinalIgnoreCase)
                    && state.Profiles.Any(p => p.Name.Equals(draft.Name, StringComparison.OrdinalIgnoreCase))
                )
                {
                    throw new ArgumentException("A profile with that name already exists.");
                }

                if (index >= 0)
                {
                    state.Profiles[index] = draft.Copy();
                    if (state.Active.Equals(key, StringComparison.OrdinalIgnoreCase))
                    {
                        state.Active = draft.Name;
                    }
                }
                else if (state.Profiles.Count < LibraryLimit)
                {
                    state.Profiles.Add(draft.Copy());
                }
                else
                {
                    throw new ArgumentException("The tactical profile library is full.");
                }
            }
        );
    }

    public void Delete(string name, long revision)
    {
        Change(
            revision,
            state =>
            {
                int index = state.Profiles.FindIndex(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (index < 0)
                {
                    throw new ArgumentException("Select a personal profile to delete.");
                }

                var removed = state.Profiles[index];
                state.Profiles.RemoveAt(index);
                if (state.Active.Equals(removed.Name, StringComparison.OrdinalIgnoreCase))
                {
                    state.Active = removed.Base;
                }
            }
        );
    }

    public void Activate(string name, long revision)
    {
        Change(revision, state => state.Active = Select(state, name).Name);
    }

    private void Change(long revision, Action<TacticalLibrary> edit)
    {
        lock (_gate)
        {
            var previous = Load();
            if (previous.Revision != revision)
            {
                throw new InvalidOperationException("The tactics library changed. Reload your draft before saving.");
            }

            var next = Copy(previous);
            edit(next);
            next.Revision = checked(previous.Revision + 1);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string staged = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var output = File.Open(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    JsonSerializer.Serialize(output, next, _json);
                    output.Flush(true);
                }

                File.Move(staged, path, true);
                _cached = next;
            }
            finally
            {
                if (File.Exists(staged))
                {
                    File.Delete(staged);
                }
            }
        }
    }
}
