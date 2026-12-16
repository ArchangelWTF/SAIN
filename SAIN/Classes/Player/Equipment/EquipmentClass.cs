using System;
using System.Collections.Generic;
using EFT;
using EFT.InventoryLogic;
using SAIN.Extensions;
using SAIN.SAINComponent;
using SAIN.SAINComponent.Classes;
using SAIN.SAINComponent.Classes.Info;

namespace SAIN.Components.PlayerComponentSpace.Classes.Equipment;

public class SAINEquipmentClass : PlayerComponentBase
{
    public SAINEquipmentClass(PlayerComponent playerComponent)
        : base(playerComponent)
    {
        EquipmentClass = playerComponent.Player.Equipment;
        GearInfo = new GearInfo(this);
    }

    public InventoryEquipment EquipmentClass { get; private set; }
    public Action<float> OnPowerRecalced { get; set; }

    private bool _inventoryDirty;
    private float _nextSlotCheck;

    internal void OnInventoryChanged(Item item)
    {
        if (item is Weapon or Mod or Magazine)
        {
            _inventoryDirty = true;
        }
    }

    public void Init()
    {
        getAllWeapons();
        PlayerComponent.OnWeaponEquipped += OnWeaponEquiped;
    }

    public override void Dispose()
    {
        foreach (var WeaponInfo in WeaponInfos)
        {
            WeaponInfo.Value?.Dispose();
        }

        WeaponInfos.Clear();
        PlayerComponent.OnWeaponEquipped -= OnWeaponEquiped;
    }

    public void WeaponModified(Weapon Weapon)
    {
        foreach (var WeaponInfo in WeaponInfos)
        {
            if (WeaponInfo.Value.Weapon == Weapon)
            {
                WeaponInfo.Value.WeaponModified(Player);
                return;
            }
        }

        getAllWeapons();
        foreach (var WeaponInfo in WeaponInfos)
        {
            if (WeaponInfo.Value.Weapon == Weapon)
            {
                WeaponInfo.Value.WeaponModified(Player);
                return;
            }
        }
    }

    protected void OnWeaponEquiped(Weapon weapon, Weapon lastWeapon)
    {
        if (weapon == null)
        {
            CurrentWeaponInfo = null;
            return;
        }

        getAllWeapons();
        GetCurrentWeaponInfo(weapon);
    }

    private void ReCalcPowerOfEquipment()
    {
        if (SAINPlugin.LoadedPreset.GlobalSettings.PowerCalc.CalcPower(PlayerComponent, out float power))
        {
            OnPowerRecalced?.Invoke(power);
        }
    }

    public void Update()
    {
        float now = UnityEngine.Time.time;
        if (_inventoryDirty || now >= _nextSlotCheck)
        {
            var bot = PlayerComponent.BotComponent;
            if (bot != null && TacticalRoleScope.Supports(bot) && TacticalIntegration.Allows(bot))
            {
                getAllWeapons();
                foreach (var info in WeaponInfos.Values)
                {
                    if (_inventoryDirty)
                    {
                        info.WeaponModified(Player);
                    }
                    else
                    {
                        info.RefreshIfContentsChanged(Player);
                    }
                }

                _inventoryDirty = false;
            }
            else
            {
                _inventoryDirty = false;
            }

            _nextSlotCheck = now + 5f;
        }

        var weapon = Player.HandsController?.Item as Weapon;
        if (weapon != CurrentWeaponInfo?.Weapon)
        {
            OnWeaponEquiped(weapon, CurrentWeaponInfo?.Weapon);
        }
    }

    private void SetCurrentWeaponInfo(WeaponInfo WeaponInfo)
    {
        WeaponInfo.WeaponEquiped(Player);
        CurrentWeaponInfo = WeaponInfo;
        ReCalcPowerOfEquipment();
    }

    private void getAllWeapons()
    {
        foreach (EquipmentSlot slot in _weaponSlots)
        {
            Item item = EquipmentClass.GetSlot(slot)?.ContainedItem;
            if (WeaponInfos.TryGetValue(slot, out var previous) && previous.Weapon != item)
            {
                if (ReferenceEquals(previous, CurrentWeaponInfo))
                {
                    CurrentWeaponInfo = null;
                }

                previous.Dispose();
                WeaponInfos.Remove(slot);
            }

            if (item is Weapon weapon)
            {
                if (!WeaponInfos.ContainsKey(slot))
                {
                    var info = new WeaponInfo(weapon);
                    WeaponInfos.Add(slot, info);
                    if (!_inventoryDirty && weapon != Player.HandsController?.Item)
                    {
                        info.WeaponModified(Player);
                    }
                }
            }
        }
    }

    private static readonly EquipmentSlot[] _weaponSlots =
    [
        EquipmentSlot.FirstPrimaryWeapon,
        EquipmentSlot.SecondPrimaryWeapon,
        EquipmentSlot.Holster,
    ];

    public GearInfo GearInfo { get; private set; }

    public WeaponInfo CurrentWeaponInfo { get; private set; }

    public WeaponInfo WeaponInInventory
    {
        get { return PrimaryWeapon ?? SecondaryWeapon ?? HolsterWeapon; }
    }

    private void GetCurrentWeaponInfo(Weapon weapon)
    {
        foreach (WeaponInfo Info in WeaponInfos.Values)
        {
            if (weapon == Info.Weapon)
            {
                SetCurrentWeaponInfo(Info);
                return;
            }
        }

        CurrentWeaponInfo = null;
    }

    public WeaponInfo GetWeaponInfo(EquipmentSlot slot)
    {
        if (WeaponInfos.TryGetValue(slot, out WeaponInfo weaponInfo))
        {
            return weaponInfo;
        }

        return null;
    }

    public WeaponInfo PrimaryWeapon
    {
        get { return GetWeaponInfo(EquipmentSlot.FirstPrimaryWeapon); }
    }

    public WeaponInfo SecondaryWeapon
    {
        get { return GetWeaponInfo(EquipmentSlot.SecondPrimaryWeapon); }
    }

    public WeaponInfo HolsterWeapon
    {
        get { return GetWeaponInfo(EquipmentSlot.Holster); }
    }

    public Dictionary<EquipmentSlot, WeaponInfo> WeaponInfos { get; } = new Dictionary<EquipmentSlot, WeaponInfo>();
}
