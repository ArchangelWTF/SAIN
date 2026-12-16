using EFT;
using SAIN.Components;
using SAIN.Extensions;
using SAIN.Layers.Combat.Solo;
using SAIN.Layers.Combat.Solo.Cover;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;

namespace SAIN.Layers;

internal class SAINAvoidThreatLayer(BotOwner bot, int priority) : SAINLayer(bot, priority, Name, ESAINLayer.AvoidThreat)
{
    public static readonly string Name = BuildLayerName("Avoid Threat");

    public override Action GetNextAction()
    {
        _lastActionDecision = CurrentDecision;
        switch (_lastActionDecision)
        {
            case ECombatDecision.DogFight:
                if (Bot.Decision.DogFightDecision.DogFightActive)
                {
                    return new Action(typeof(DogFightAction), $"Dog Fight - Enemy Close!");
                }
                else if (Bot.Cover.CoverInUse?.Spotted == true)
                {
                    return new Action(typeof(DogFightAction), $"Dog Fight - My Cover is Spotted!");
                }
                else if (Bot.Cover.SpottedInCover)
                {
                    return new Action(typeof(DogFightAction), $"Dog Fight - Shot while in cover!");
                }
                else
                {
                    return new Action(typeof(DogFightAction), $"Dog Fight - No Reason");
                }

            case ECombatDecision.AvoidGrenade:
                return new Action(typeof(AvoidGrenadeAction), $"Grenade - {Bot.Grenade.GrenadeReactionClass.Reaction}");

            default:
                return new Action(typeof(DogFightAction), $"NO DECISION - ERROR IN LOGIC");
        }
    }

    public override bool IsActive()
    {
        if (!BotOwner.IsBotActive())
        {
            CheckActiveChanged(false);
            return false;
        }

        bool active = GetBotComponent() && CheckDecisionsForBot(Bot);
        CheckActiveChanged(active);
        return active;
    }

    private static bool CheckDecisionsForBot(BotComponent bot)
    {
        if (bot == null || !bot.BotActive)
        {
            return false;
        }

        var decision = bot.Decision.CurrentCombatDecision;
        return decision == ECombatDecision.DogFight || decision == ECombatDecision.AvoidGrenade;
    }

    public override bool IsCurrentActionEnding()
    {
        if (base.IsCurrentActionEnding())
        {
            return true;
        }

        return Bot?.BotActive == true && _lastActionDecision != CurrentDecision;
    }

    private ECombatDecision _lastActionDecision;

    public ECombatDecision CurrentDecision
    {
        get { return Bot.Decision.CurrentCombatDecision; }
    }
}
