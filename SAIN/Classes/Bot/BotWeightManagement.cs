using System.Collections.Generic;
using EFT.InventoryLogic;
using HarmonyLib;
using SAIN.Components;
using SAIN.Preset.Shared.GlobalSettings;

namespace SAIN.SAINComponent.Classes;

public class BotWeightManagement : BotComponentClassBase
{
    public BotWeightManagement(BotComponent sain)
        : base(sain)
    {
        CanEverTick = false;
    }

    public override void Init()
    {
        if (GlobalSettingsClass.Instance.General.BOT_INERTIA_TOGGLE)
        {
#if !SPT5_IL2CPP
            GetSlots();
            Traverse.Create(Player.InventoryController.Inventory).Field<Deferred<float>>("TotalWeight").Value = new Deferred<float>(
                GetBotTotalWeight
            );
#endif
            // The current player owns its inventory weight provider and invalidates it
            // on equipment changes. Enabling bot inertia does not require replacing it.
            Player.Physical.EncumberDisabled = false;
        }
        base.Init();
    }

#if !SPT5_IL2CPP
    private void GetSlots()
    {
        _slots.Clear();
        foreach (var slot in _botEquipmentSlots)
        {
            _slots.Add(Player.Equipment.GetSlot(slot));
        }
    }

    private float GetBotTotalWeight()
    {
        // Keep the slot references for subsequent invalidations of Deferred.Value.
        // Clearing them here made every recalculation after the first report zero.
        return InventoryEquipment.GetTotalWeight(_slots);
    }

    private readonly List<Slot> _slots = [];

#endif

    public static readonly EquipmentSlot[] _botEquipmentSlots =
    [
        EquipmentSlot.Backpack,
        EquipmentSlot.TacticalVest,
        EquipmentSlot.ArmorVest,
        EquipmentSlot.Eyewear,
        EquipmentSlot.FaceCover,
        EquipmentSlot.Headwear,
        EquipmentSlot.Earpiece,
        EquipmentSlot.FirstPrimaryWeapon,
        EquipmentSlot.SecondPrimaryWeapon,
        EquipmentSlot.Holster,
        EquipmentSlot.Pockets,
    ];
}
