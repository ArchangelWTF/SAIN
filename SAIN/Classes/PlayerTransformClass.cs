using EFT;
using SAIN.Extensions;
using SAIN.Models.PlayerData;
using UnityEngine;

namespace SAIN.Classes;

public sealed class PlayerTransformClass
{
    public Vector3 Position { get; private set; }
    public Vector3 EyePosition { get; private set; }
    public Vector3 BodyPosition { get; private set; }
    public Vector3 LookDirection { get; private set; }

    public PlayerHeadData HeadData { get; private set; } = new();
    public PlayerNavData NavData { get; private set; } = new();
    public PlayerVelocityData VelocityData { get; private set; } = new();
    public PlayerWeaponData WeaponData { get; private set; } = new();

    public Vector3 WeaponRoot
    {
        get { return WeaponData.WeaponRoot; }
    }

    public Vector3 Right()
    {
        return AngledLookDirection(0f, 90f, 0f);
    }

    public Vector3 Left()
    {
        return AngledLookDirection(0f, -90f, 0f);
    }

    public Vector3 AngledLookDirection(float x, float y, float z)
    {
        return Quaternion.Euler(x, y, z) * LookDirection;
    }

    private PlayerBones _eyeBones;
    private BodyPartCollider _eyeCollider;

    public void ManualUpdate(Player player, bool isAI)
    {
        Vector3 playerPosition = player.Position;
        Vector3 playerLookDir = player.LookDirection;
        PlayerBones bones = player.PlayerBones;
        BifacialTransform headTransform = bones.Head;
        BifacialTransform bodyTransform = bones.Ribcage;

        Position = playerPosition;
        LookDirection = playerLookDir;
        EyePosition = GetEyePosition(bones);
        BodyPosition = bodyTransform.position;

        WeaponData = WeaponData.Update(playerPosition, player);
        NavData = NavData.Update(playerPosition, isAI);
        VelocityData = VelocityData.Update(player.MovementContext.Velocity);
        HeadData = HeadData.Update(headTransform.position, headTransform.up);
    }

    private Vector3 GetEyePosition(PlayerBones bones)
    {
        if (ReferenceEquals(_eyeBones, bones) && _eyeCollider != null)
        {
            return _eyeCollider.Center;
        }

        _eyeBones = bones;
        var colliders = bones.BodyPartCollidersDictionary;
        if (colliders.TryGetValue(EBodyPartColliderType.Eyes, out _eyeCollider) && _eyeCollider != null)
        {
            return _eyeCollider.Center;
        }

        // Zombies have no eye collider. Retry on later frames in case the skeleton is still loading.
        return colliders.TryGetValue(EBodyPartColliderType.HeadCommon, out var head) && head != null
            ? head.Center
            : bones.Head.position;
    }
}
