using EFT.InventoryLogic;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.GlobalSettings.Categories.General;

namespace UnityEngine
{
    internal static class Time { public static float time { get; set; } }
    internal struct Vector3 { public float magnitude { get; set; } }
}

namespace EFT.InventoryLogic
{
    internal sealed class LightComponent(Mod item, bool active, int mode)
    {
        public Mod Item => item;
        public bool IsActive { get; set; } = active;
        public int SelectedMode => mode;
    }

    internal sealed class Mod(string id)
    {
        public string Id => id;
        public LightComponent Light { get; set; }
        public T GetItemComponent<T>() where T : class => Light as T;
    }

    internal sealed class Weapon
    {
        public string Id => "weapon";
        private readonly List<Mod> mods = [];
        internal int Scans;
        public List<Mod> Mods { get { Scans++; return mods; } }
        public LightComponent Add(string id, bool active, int mode)
        {
            var mod = new Mod(id);
            mod.Light = new LightComponent(mod, active, mode);
            Mods.Add(mod);
            return mod.Light;
        }
    }

    internal struct LightsState
    {
        public string Id;
        public bool IsActive;
        public int LightMode;
    }
}

namespace EFT
{
    internal sealed class Player
    {
        public object HandsController { get; set; }
        public UnityEngine.Vector3 Velocity { get; set; }
        internal sealed class FirearmController(Weapon weapon)
        {
            public object Item => weapon;
            public List<LightsState[]> Sent { get; } = [];
            public string Ignores { get; set; }
            public bool Busy { get; set; }
            public bool IsInRemoveOperation() => false;
            public bool IsInSpawnOperation() => false;
            public bool IsInReloadOperation() => false;
            public bool IsInInteractionStrictCheck() => false;
            public bool IsInventoryOpen() => false;
            public bool IsHandsProcessing() => Busy;
            public void SetLightsState(LightsState[] changes)
            {
                Sent.Add(changes);
                foreach (var change in changes)
                    if (change.Id != Ignores)
                        weapon.Mods.Single(m => m.Id == change.Id).Light.IsActive = change.IsActive;
            }
        }
    }
}

namespace SAIN.Components
{
    internal sealed class BotComponent
    {
        internal DiagnosticJournalStub DiagnosticJournal { get; set; }
        internal void ReplayExecution(string feature, string stage) => ReplayReceipts.Add((feature, stage));
        internal readonly List<(string, string)> ReplayReceipts = new();
        public bool Supported { get; set; } = true;
        public bool Owned { get; set; } = true;
        public string ProfileId => "test";
        public EFT.Player Player { get; } = new();
        public Owner BotOwner { get; } = new();
        public Door DoorOpener { get; } = new();
        public Contact GoalEnemy { get; set; }
        public bool SAINLayersActive { get; set; } = true;
        public bool HasEnemy { get; set; } = true;
        public Decisions Decision { get; } = new();
        public Info Info { get; } = new();
    }
    internal sealed class Info { public Profile Profile { get; } = new(); }
    internal sealed class Profile { public bool IsPlayerScav { get; set; } }
    internal sealed class Decisions { public ECombatDecision CurrentCombatDecision { get; set; } }
    internal sealed class Contact
    {
        public string EnemyProfileId => "enemy";
        public bool Seen { get; set; }
        public bool Heard { get; set; }
        public bool IsVisible { get; set; }
        public float TimeSinceLastKnownUpdated { get; set; }
        public float RealDistance { get; set; }
    }
    internal sealed class Owner
    {
        public Weapons WeaponManager { get; } = new();
        public Medicine Medecine { get; } = new();
        public Door DoorOpener { get; } = new();
        public NativeLight BotLight { get; } = new();
        public Memory Memory { get; } = new();
    }
    internal sealed class Weapons
    {
        public Weapon CurrentWeapon { get; set; }
        public Selector Selector { get; } = new();
        public Reload Reload { get; } = new();
    }
    internal sealed class NativeLight
    {
        public bool _isInDarkPlace { get; set; }
        public bool CanUseBySettings { get; set; } = true;
    }
    internal sealed class Memory { public object GoalEnemy { get; set; } = new(); }
    internal sealed class Selector { public bool IsWeaponReady { get; set; } = true; }
    internal sealed class Reload { public bool Reloading { get; set; } }
    internal sealed class Door { public bool Interacting { get; set; } }
    internal sealed class Medicine { public bool Using { get; set; } }
}

namespace SAIN.SAINComponent.Classes
{
    internal static class TacticalIntegration { public static bool Allows(Components.BotComponent bot) => bot.Owned; }
    internal static class TacticalRoleScope { public static bool Supports(Components.BotComponent bot) => bot.Supported; }
}

namespace SAIN
{
    internal sealed class FixturePreset { public Settings GlobalSettings { get; } = new(); }
    internal sealed class Settings { public GeneralSettings General { get; } = new(); }
    internal static class SAINPlugin { public static FixturePreset LoadedPreset { get; } = new(); }
    internal static class Logger { public static void LogWarning(string message) => throw new Exception(message); }
}
