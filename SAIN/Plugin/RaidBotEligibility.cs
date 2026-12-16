using System.Collections.Generic;
using EFT;

namespace SAIN;

internal sealed class RaidBotEligibility
{
    private readonly Dictionary<string, (IPlayer Player, bool Excluded)> _bots = new();

    internal bool TryGet(IPlayer player, out bool excluded)
    {
        excluded = false;
        if (!_bots.TryGetValue(player.ProfileId, out var current) || !ReferenceEquals(current.Player, player))
        {
            return false;
        }

        excluded = current.Excluded;
        return true;
    }

    internal void Remember(IPlayer player, bool excluded)
    {
        string id = player.ProfileId;
        if (_bots.TryGetValue(id, out var previous))
        {
            previous.Player.OnIPlayerDeadOrUnspawn -= Forget;
        }

        _bots[id] = (player, excluded);
        player.OnIPlayerDeadOrUnspawn += Forget;
    }

    internal bool IsEnabled(string profileId)
    {
        return !string.IsNullOrEmpty(profileId) && _bots.TryGetValue(profileId, out var current) && !current.Excluded;
    }

    private void Forget(IPlayer player)
    {
        if (player == null || string.IsNullOrEmpty(player.ProfileId) || !TryGet(player, out _))
        {
            return;
        }

        player.OnIPlayerDeadOrUnspawn -= Forget;
        _bots.Remove(player.ProfileId);
    }

    internal void Clear()
    {
        foreach (var entry in _bots.Values)
        {
            entry.Player.OnIPlayerDeadOrUnspawn -= Forget;
        }

        _bots.Clear();
    }
}
