using System;
using EFT;
using SAIN.Classes;
using SAIN.Components.PlayerComponentSpace;
using UnityEngine;

namespace SAIN.Components;

public abstract class BotComponentBase : MonoBehaviour, IDisposable
{
#if SPT5_IL2CPP
    protected BotComponentBase(IntPtr pointer) : base(pointer) { }
#endif

    public event Action OnDispose;

    public string ProfileId { get; private set; }

    public PlayerComponent PlayerComponent { get; private set; }
    public BotOwner BotOwner { get; private set; }
    public Player Player { get; private set; }
    public PlayerTransformClass Transform { get; private set; }

    public Vector3 Position
    {
        get { return Transform.Position; }
    }

    public Vector3 LookDirection
    {
        get { return Transform.LookDirection; }
    }

    public virtual bool Init(PlayerComponent playerComponent, BotOwner botOwner)
    {
        PlayerComponent = playerComponent;
        Player = playerComponent.Player;
        BotOwner = botOwner;
        Transform = playerComponent.Transform;
        ProfileId = Player.ProfileId;
        Player.ActiveHealthController.SetDamageCoeff(1f);
        return true;
    }

    public virtual void Dispose()
    {
        OnDispose?.Invoke();
    }
}
