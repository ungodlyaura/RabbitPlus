namespace RabbitSteel.ShopReroll;

// A request applies only to this pause button and this room. Expire it
// quickly if the game blocks pause or the scene changes during the fade.
internal sealed class NativeMenuRequest {
    private long deadline;
    private int button,scene;
    public bool Armed {get;private set;}
    public bool Waiting {get;private set;}
    public void Clear() { Armed=Waiting=false; }
    public void Arm(int id,int notch,long now) {
        button=id; scene=notch; deadline=now+150; Armed=true; Waiting=false;
    }
    public bool Press(int id,long action,long mode,long now) {
        if(now>deadline) Clear();
        if(!Armed || id!=button || action!=18 || mode!=0) return false;
        Armed=false; Waiting=true; deadline=now+1500;
        return true;
    }
    public bool Consume(int notch,long now) {
        bool valid=Waiting && notch==scene && now<=deadline;
        Clear();
        return valid;
    }
}

internal static class HeldSkill {
    // Native can_use checks cdData[4] against stock for charge modes 3-5.
    internal static bool Ready(bool crossed,double remaining,long mode,double stock,double required) =>
        !crossed && remaining<=0 && (mode is not (3 or 4 or 5) || stock>=required);
}

internal static class EndlessRules {
    internal static bool DeadlineAttack(string name) => name is "bp_enrage" or "bp_enrage_star" ||
        name.StartsWith("bp_",StringComparison.Ordinal) && name.EndsWith("_enrage",StringComparison.Ordinal);
    internal static bool NeedsReplay(string attack,bool ended) =>
        ended || attack is not ("bp_enrage" or "bp_enrage_star");
    internal static double ReplayStart(double afterHeal,double end) =>
        afterHeal>0 && afterHeal+1000<end ? afterHeal : -1;

    internal static bool CanTestVictory(bool online,int players,bool free,bool starting,bool safeRoom,bool transition) =>
        !online && players==1 && free && (starting || safeRoom) && !transition;

    internal static double Health(int loop)=>loop<=0?1:Math.Pow(4,loop);
    internal static double Speed(int loop)=>1+.1*loop;
    internal static int SharedClaims(int[] votes,int eligible,int limit) {
        int extra=ExtraCopies(votes,eligible,limit);
        if(extra==0) return 0;
        int claims=extra;
        for(int i=0;i<votes.Length;i++) if((extra & (1<<i))!=0)
            for(int j=0;j<i;j++) if((eligible & (1<<j))!=0 && votes[j]==votes[i]) claims|=1<<j;
        return claims;
    }
    internal static int ExtraCopies(int[] votes,int eligible,int limit) {
        int copies=0,seen=0;
        for(int p=0;p<votes.Length;p++) {
            int slot=votes[p];
            if((eligible & (1<<p))==0 || slot<0 || slot>=limit) continue;
            if((seen & (1<<slot))!=0) copies|=1<<p;
            seen|=1<<slot;
        }
        return copies;
    }
    internal static bool CanStart(IEnumerable<ulong> peers,Dictionary<ulong,bool> votes,int local) =>
        local==1 && peers.All(votes.ContainsKey);
}
internal sealed class FatigueWindow {
    private readonly Queue<(long Start,long End)> spans=new();
    private long start=-1,last=-1,covered,recovery;
    public long Until {get;private set;}
    public void Reset() { spans.Clear(); covered=Until=recovery=0; start=last=-1; }
    public bool Vulnerable(long now)=>now>=last && now<Until;
    // Damage recovery supersedes fatigue. Do not strip the native grace period
    // or count recovery frames toward a second fatigue window.
    public void Hit(long now) { Reset(); last=now; recovery=now+3000; }
    public bool Update(long now,bool immune) {
        if(now<last) Reset();
        last=now;
        if(now<recovery && immune) return false;
        recovery=0;
        if(now<Until) return true;
        Until=0;
        long cutoff=now-7000;
        if(!immune && start>=0) {
            spans.Enqueue((start,now));
            covered+=now-start;
            start=-1;
        }
        while(spans.TryPeek(out var old) && old.End<=cutoff) {
            spans.Dequeue();
            covered-=old.End-old.Start;
        }
        if(immune && start<0) start=now;
        if(start<0 && covered==0) return false;
        long clipped=spans.TryPeek(out var first)?Math.Max(0,cutoff-first.Start):0;
        if(covered-clipped+(start<0?0:now-Math.Max(start,cutoff))<5000) return false;
        // Spend the window once. A fresh five seconds is required to proc again.
        Reset();
        last=now;
        Until=now+1000;
        return true;
    }
}

internal sealed class FightLimits {
    private readonly int[] shields=new int[PartyLayout.MaxSlots];
    private readonly int[] remainder=new int[PartyLayout.MaxSlots];
    internal void StartFight()=>Array.Clear(shields);
    internal void NewLoop(){ StartFight(); Array.Clear(remainder); }
    internal bool Protected(int p)=>shields[p]<3;
    internal int Block(int p)=>++shields[p];
    internal long Gold(int p,long amount) {
        if(amount<=0) return amount;
        long total=amount+remainder[p];
        remainder[p]=(int)(total%2);
        return total/2;
    }
}

internal static class EnemyTiming {
    internal static double Extra(double current,double previous,int loop) =>
        current>previous && loop>0 ? (current-previous)*(EndlessRules.Speed(loop)-1) : 0;
    internal static double Deadline(double start,double end,int loop) =>
        loop>0 && end>start && double.IsFinite(end) ? start+(end-start)/EndlessRules.Speed(loop) : end;
    internal static bool Warning(string name) =>
        name.Contains("_warning",StringComparison.Ordinal) &&
        name is not ("gml_Object_eff_sniper_shot_warning_Create_0" or "gml_Object_eff_dimi_life_warning_Create_0") ||
        name is "gml_Object_eff_ally_enrage_countdown_Create_0" or "gml_Object_eff_enemy_hitbox_display_Create_0";
    internal static bool BossCue(ReadOnlySpan<char> cue) =>
        cue is "movecheck" or "movecheck_under" or "ropecheck" or "ropecheck_fixed" or "target_tether" or
        "thorncheck" or "thorncheck_enemy" or "thorncheck_fixed" or "thorncheck_overlay" or "thorntransfer" or
        "enrage" or "generic_enrage_timer" or "mouse_enrage_timer" or "rabbit_enrage_timer" or "wolf_enrage_timer" or
        "deathwall" or "deathwall_over" or "fieldwall" or "fieldwall_over" or "gravity_fall" or "gravity_fall_temp" or
        "gravity_pull" or "gravity_pull_temp" or "playermirror" or "playermirror_bg" or "playermirror_bg_over" or
        "magnus_attack" or "magnus_steel" or "spelllock" or "spelllock_bg" or "flower_vines" or "witch_frill" or "witch_ribbon";
}

// rowSize counts occupied items. It does not constrain capacity.
internal static class LootCapacity {
    internal static int Target(int capacity,int needed) =>
        needed<=capacity ? capacity : Math.Max(capacity+8,needed);
    internal static int Initial(int capacity,int saved) => saved<=0 ? capacity : Math.Max(capacity,Math.Max(24,saved+12));
    internal static int[]? Padding(int[] allocated,int[] occupied,int target) {
        if(allocated.Length is <4 or >PartyLayout.MaxSlots || occupied.Length!=allocated.Length || target<0) return null;
        var extra=new int[allocated.Length];
        for(int p=0;p<allocated.Length;p++) {
            if(allocated[p]<0 || occupied[p]<0 || occupied[p]>allocated[p]) return null;
            extra[p]=Math.Max(0,target-allocated[p]);
        }
        return extra;
    }
}
