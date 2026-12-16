using System;
using System.Collections.Generic;
using BepInEx.Logging;
using EFT.Interactive;
using Fika.Core.Main.Players;
using Fika.Core.Modding;
using Fika.Core.Modding.Events;
using Fika.Core.Networking;
using Fika.Core.Networking.LiteNetLib;
using HarmonyLib;
using SAIN.Interop;
using UnityEngine;

namespace SAIN.FikaInterop;

public sealed class DoorBridge : IFikaBridge
{
    private static DoorBridge? _instance;
    private IFikaNetworkManager? _network;
    private bool _host;
    private bool _raidStarted;
    private string _session = "";
    private long _revision;
    private float _helloAt;
    private float _applyAt;
    private readonly HashSet<NetPeer> _peers = new();
    private readonly HashSet<NetPeer> _ready = new();
    private readonly Dictionary<string, DoorPacket> _latest = new();
    private readonly Dictionary<string, DoorPacket> _queued = new();
    private readonly Dictionary<string, long> _received = new();
    private readonly Dictionary<string, float> _expires = new();
    private readonly List<string> _consumed = new();
    private Harmony? _harmony;
    private long _generation;
    private Func<bool>? _readyCallback;
    private Func<EFT.Player, Vector3, bool>? _teleportCallback;
    private ManualLogSource _logger = null!;
    private bool _initialized;

    public void Initialize(ManualLogSource logger)
    {
        if (_initialized)
        {
            return;
        }
        _initialized = true;
        _logger = logger;
        _instance = this;
        FikaEventDispatcher.OnFikaEvent += OnEvent;
        MovementRecoveryNetwork.Teleport = _teleportCallback = Relocate;
        DoorMotionNetwork.Changed += Changed;
        DoorMotionNetwork.RaidEnded += EndRaid;
        DoorMotionNetwork.Ready = _readyCallback = () => _network != null && _host && _peers.SetEquals(_ready);
        _harmony = new Harmony("me.sol.sain.fika.doors");
        _harmony.Patch(
            AccessTools.DeclaredMethod(typeof(FikaPlayer), nameof(FikaPlayer.ExecuteInteraction)),
            postfix: new HarmonyMethod(typeof(DoorBridge), nameof(AfterInteraction))
        );
        // Incoming human interactions execute on ObservedPlayer without calling the base override.
        _harmony.Patch(
            AccessTools.DeclaredMethod(typeof(ObservedPlayer), nameof(ObservedPlayer.ExecuteInteraction)),
            postfix: new HarmonyMethod(typeof(DoorBridge), nameof(AfterRemoteInteraction))
        );
    }

    private void OnEvent(FikaEvent e)
    {
        switch (e)
        {
            case FikaNetworkManagerCreatedEvent created:
                Reset();
                _network = created.Manager;
                _host = _network is FikaServer;
                _session = _host ? Guid.NewGuid().ToString("N") : "";
                var epoch = _generation;
                _network.RegisterPacket<DoorPacket, NetPeer>(
                    (packet, peer) =>
                    {
                        if (epoch == _generation)
                        {
                            Receive(packet, peer);
                        }
                    }
                );
                break;
            case FikaNetworkManagerDestroyedEvent destroyed when destroyed.Manager == _network:
                Reset();
                break;
            case FikaRaidStartedEvent when _network != null:
                _raidStarted = true;
                break;
            case PeerConnectedEvent connected when connected.NetworkManager == _network:
                _peers.Add(connected.Peer);
                _helloAt = 0;
                break;
            case PeerDisconnectedEvent disconnected when disconnected.NetworkManager == _network:
                _peers.Remove(disconnected.Peer);
                _ready.Remove(disconnected.Peer);
                if (!_host)
                {
                    _session = "";
                    _received.Clear();
                    _queued.Clear();
                    _expires.Clear();
                }
                break;
        }
    }

    private void Reset()
    {
        var previous = _network;
        _network = null;
        _generation++;
        _session = "";
        _revision = 0;
        _helloAt = 0;
        _host = false;
        _raidStarted = false;
        _peers.Clear();
        _ready.Clear();
        _latest.Clear();
        _queued.Clear();
        _received.Clear();
        _expires.Clear();
        _consumed.Clear();
        _applyAt = 0;
        previous?.UnregisterPacket<DoorPacket>();
    }

    private bool Relocate(EFT.Player player, Vector3 target)
    {
        if (
            !_host
            || _network == null
            || !_peers.SetEquals(_ready)
            || player is not FikaBot bot
            || bot.BotPacketSender == null
            || !bot.BotPacketSender.SendState
            || !bot.BotPacketSender.isActiveAndEnabled
            || bot.HealthController?.IsAlive != true
            || !float.IsFinite(target.x)
            || !float.IsFinite(target.y)
            || !float.IsFinite(target.z)
            || Vector3.Distance(bot.Position, target) > 2
        )
        {
            return false;
        }
        bot.Teleport(target);
        // Fika's authoritative bot snapshot serializes Player.Position. Observed clients apply it through
        // their normal snapshot/interpolation pipeline; never issue a second recovery decision there.
        // Do not use ClearSnapshotterPacket: it also clears the remote health bar's effects.
        bot.BotPacketSender.SendPlayerState();
        return true;
    }

    private void EndRaid()
    {
        Reset();
    }

    private void Changed(string door, int state, float angle)
    {
        if (!_host || _network == null)
        {
            return;
        }
        if (_latest.Count >= 512 && !_latest.ContainsKey(door))
        {
            return;
        }
        var packet = new DoorPacket
        {
            Kind = 2,
            Session = _session,
            Door = door,
            Revision = ++_revision,
            State = state,
            Angle = angle,
        };
        _latest[door] = _queued[door] = packet;
    }

    private static void AfterRemoteInteraction(ObservedPlayer __instance, WorldInteractiveObject door)
    {
        if (!__instance.IsAI)
        {
            AfterInteraction(door);
        }
    }

    private static void AfterInteraction(WorldInteractiveObject door)
    {
        var p = _instance;
        if (p == null || door == null || p._network == null)
        {
            return;
        }
        if (p._host)
        {
            // Only a published SAIN correction can become stale. Ordinary containers and doors
            // have their own Fika interaction stream.
            if (string.IsNullOrEmpty(door.Id) || !p._latest.Remove(door.Id))
            {
                return;
            }
            p._queued[door.Id] = new()
            {
                Kind = 3,
                Session = p._session,
                Door = door.Id,
                Revision = ++p._revision,
            };
        }
        else
        {
            p._queued.Remove(door.Id);
            p._expires.Remove(door.Id);
        }
    }

    private void Receive(DoorPacket packet, NetPeer peer)
    {
        if (_network == null)
        {
            return;
        }
        if (_host)
        {
            // Clients can request a snapshot, never author a door state.
            if (packet.Kind != 0 || !_peers.Contains(peer))
            {
                return;
            }
            _ready.Add(peer);
            var welcome = new DoorPacket { Kind = 1, Session = _session };
            _network.SendDataToPeer(ref welcome, DeliveryMethod.ReliableOrdered, peer);
            foreach (var state in _latest.Values)
            {
                var copy = state;
                _network.SendDataToPeer(ref copy, DeliveryMethod.ReliableOrdered, peer);
            }
            return;
        }
        if (_network is not FikaClient client || peer != client.ServerConnection)
        {
            return;
        }
        if (packet.Kind == 1)
        {
            if (packet.Session.Length != 32 || _session.Length > 0 && packet.Session != _session)
            {
                return;
            }
            if (packet.Session != _session)
            {
                _session = packet.Session;
                _received.Clear();
                _queued.Clear();
                _expires.Clear();
            }
            return;
        }
        if (
            packet.Session != _session
            || _session.Length == 0
            || packet.Kind is not (2 or 3)
            || string.IsNullOrEmpty(packet.Door)
            || packet.Revision <= 0
            || _received.TryGetValue(packet.Door, out var previous) && packet.Revision <= previous
        )
        {
            return;
        }
        if (_received.Count >= 512 && !_received.ContainsKey(packet.Door))
        {
            return;
        }
        _received[packet.Door] = packet.Revision;
        if (packet.Kind == 3)
        {
            _queued.Remove(packet.Door);
            _expires.Remove(packet.Door);
            return;
        }
        _queued[packet.Door] = packet;
        _expires[packet.Door] = Time.unscaledTime + 120;
        _applyAt = 0;
    }

    public void Update()
    {
        if (_network == null)
        {
            return;
        }
        try
        {
            if (!_host && _session.Length == 0 && Time.unscaledTime >= _helloAt)
            {
                var hello = new DoorPacket { Kind = 0 };
                _network.SendData(ref hello, DeliveryMethod.ReliableOrdered);
                _helloAt = Time.unscaledTime + 1;
            }
            // Fika applies its ordinary object snapshot during deployment. Apply our door angles afterwards.
            if (_queued.Count == 0 || !_host && !_raidStarted)
            {
                return;
            }
            if (!_host && Time.unscaledTime < _applyAt)
            {
                return;
            }
            _consumed.Clear();
            // Defer host sends until after Fika's native ExecuteInteraction packet on the same ordered channel.
            foreach (var value in _queued.Values)
            {
                if (_host)
                {
                    foreach (var peer in _ready)
                    {
                        var copy = value;
                        _network.SendDataToPeer(ref copy, DeliveryMethod.ReliableOrdered, peer);
                    }
                }
                else
                {
                    if (!DoorMotionNetwork.DoorAvailable(value.Door) && Time.unscaledTime < _expires[value.Door])
                    {
                        continue;
                    }
                    // Once a door exists, a rejected local interaction wins; do not retry over the player.
                    DoorMotionNetwork.Apply(value.Door, value.State, value.Angle);
                }
                _consumed.Add(value.Door);
            }
            foreach (var door in _consumed)
            {
                _queued.Remove(door);
                _expires.Remove(door);
            }
            _consumed.Clear();
            _applyAt = Time.unscaledTime + .1f;
        }
        catch (Exception ex)
        {
            _queued.Clear();
            _expires.Clear();
            _logger.LogWarning("SAIN door sync: " + ex.Message);
        }
    }

    public void Dispose()
    {
        if (!_initialized)
        {
            return;
        }
        _initialized = false;
        FikaEventDispatcher.OnFikaEvent -= OnEvent;
        DoorMotionNetwork.Changed -= Changed;
        DoorMotionNetwork.RaidEnded -= EndRaid;
        if (ReferenceEquals(DoorMotionNetwork.Ready, _readyCallback))
        {
            DoorMotionNetwork.Ready = null;
        }
        _readyCallback = null;
        if (ReferenceEquals(MovementRecoveryNetwork.Teleport, _teleportCallback))
        {
            MovementRecoveryNetwork.Teleport = null;
        }
        _teleportCallback = null;
        try
        {
            Reset();
        }
        finally
        {
            try
            {
                _harmony?.UnpatchSelf();
            }
            finally
            {
                if (_instance == this)
                {
                    _instance = null;
                }
            }
        }
    }
}
