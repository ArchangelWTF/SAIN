using System.Numerics;

internal partial class EnemyProbe
{
    internal enum EBotState { Active, Stopped }
    internal enum BotStandByType { active, pause }
    internal sealed class BotOwner
    {
        public EBotState BotState;
        public BotStandByType StandByType;
        public BotOwner StandBy => this;
        public string ProfileId="enemy";
    }
    internal sealed class PlayerComponent
    {
        public bool IsAI=true, IsAlive=true, IsActive=true;
        public PlayerComponent Player=>this;
        public PlayerComponent HealthController=>this;
        public BotOwner BotOwner=new();
    }
    internal sealed class Actor
    {
        public bool Owned=true;
        public Actor Transform=>this;
        public Actor NavData=>this;
        public Actor LastValidHit=>this;
        public Vector3 position;
        public bool OffSampleEdge;
    }
    internal Actor Bot=new();
    internal sealed class Enemy
    {
        public Actor Bot=new();
        public PlayerComponent EnemyPlayerComponent=new(),PlayerComponent=new();
        public bool IsAI=>EnemyPlayerComponent?.IsAI==true;
    }
    private static class TacticalRoleScope { public static bool OwnsNativeCorrections(Actor b)=>b?.Owned==true; }
    private static class SAINEnableClass
    {
        internal static Actor Current;
        internal static bool GetSAIN(string id,out Actor bot){bot=Current;return id=="owner" && bot!=null;}
    }

    internal static void Verify(Action<bool,string> check)
    {
        for(int world=0;world<2;world++)
        {
            var probe=new EnemyProbe();
            SAINEnableClass.Current=probe.Bot;
            var target=new Enemy { Bot=probe.Bot };
            var p=target.EnemyPlayerComponent;
            foreach(bool ours in new[]{false,true})
            foreach(bool ownActive in new[]{false,true})
            foreach(bool otherActive in new[]{false,true})
            {
                probe.Bot.Owned=ours;
                target.PlayerComponent.IsActive=ownActive;
                p.IsActive=otherActive;
                check(IsEnemyActive(target)==(ours?otherActive:ownActive),"target activity for owned actors");
                p.BotOwner.ProfileId="owner"; check(IsEnemyValid("owner",p)==!ours,"a managed owner cannot target itself");
                p.BotOwner.ProfileId="enemy"; check(IsEnemyValid("owner",p),"distinct living enemy");
            }
            p.BotOwner.StandByType=BotStandByType.pause;check(!IsEnemyActive(target),"standby target excluded");
            p.BotOwner.StandByType=BotStandByType.active;p.BotOwner.BotState=EBotState.Stopped;
            check(!IsEnemyActive(target),"inactive owner excluded");
            p.IsAlive=false;check(!IsEnemyValid("owner",p),"dead target excluded");
            var physical=new Vector3(10,world,10);var sample=physical+Vector3.UnitX;
            probe.Bot.position=sample;
            foreach(bool owned in new[]{false,true})
            foreach(bool edge in new[]{false,true})
            {
                probe.Bot.Owned=owned;probe.Bot.OffSampleEdge=edge;
                check(probe.PathOrigin(physical)==(owned&&edge?sample:physical) && physical.X==10,"sample applies only to route origins");
            }
            SAINEnableClass.Current=null;
        }
    }
}
