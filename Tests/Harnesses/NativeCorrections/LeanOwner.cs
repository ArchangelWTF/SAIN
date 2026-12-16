internal partial class LeanOwner
{
    private enum LeanSetting { None, Left, Right }
    private sealed class Motor
    {
        public Motor Mover=>this;
        public Motor Lean=>this;
        public LeanSetting LeanDirection;
        public void FastLean(LeanSetting value) => LeanDirection=value;
    }
    private readonly Motor bot=new();
    private LeanSetting _appliedLean;
    internal static void Verify(Action<bool,string> check)
    {
        var owned=new LeanOwner();
        owned.SetLean(-1);
        owned.SetLean(0);
        check(owned.bot.LeanDirection==LeanSetting.None,"Owner may clear its lean");
        owned.SetLean(-1);
        owned.bot.LeanDirection=LeanSetting.Right;
        owned.SetLean(0);
        check(owned.bot.LeanDirection==LeanSetting.Right,"Releasing an old action preserves the new owner's lean");
    }
}
