namespace RabbitSteel.ShopReroll;

internal readonly record struct Contribution(double Damage=0,double Assist=0,double Reduced=0,int Saves=0,double Seconds=0,bool Haste=false,double Gcd=0) {
    public bool Valid => Damage is >=0 and <=1e12 && Assist is >=0 and <=1e12 && Reduced is >=0 and <=1e8 &&
        Gcd is >=0 and <=1e8 && Saves is >=0 and <=1000000 && Seconds is >=0 and <=1e8;
    public static Contribution operator +(Contribution a,Contribution b) =>
        new(a.Damage+b.Damage,a.Assist+b.Assist,a.Reduced+b.Reduced,a.Saves+b.Saves,a.Seconds+b.Seconds,a.Haste||b.Haste,a.Gcd+b.Gcd);
    public string AssistText=>$"{Assist:0}{(Haste?"+":"")}";
    public double Dps=>Seconds>0?Damage/Seconds:0;
}
internal sealed record SavedScore(RabbitId Id,Contribution Total);
internal sealed class SupportRound {
    private readonly int partySize;
    internal int Width=>Rows.Length;
    internal SupportRound(int partySize=PartyLayout.NativeSlots) {
        this.partySize=Math.Clamp(partySize,0,PartyLayout.MaxSlots);
        int width=Math.Max(PartyLayout.NativeSlots,this.partySize);
        Rows=Enumerable.Range(0,width).Select(_=>new Contribution[width]).ToArray();
        blockedBy=new (int,long)[width];
        immuneUntil=new long[width];
        nextContact=new long[width];
        protector=Enumerable.Repeat(-1,width).ToArray();
        lastGcd=Enumerable.Repeat(-1L,width).ToArray();
    }
    internal bool InParty(int p)=>p>=0 && p<partySize;
    // Each row belongs to the affected player's client. Columns are the contributors.
    internal readonly Contribution[][] Rows;
    private sealed record Effect(int Source,int Target,bool Enemy,string Key,double Flat,long Start,long Until);
    private readonly Dictionary<long,Effect> active=new();
    private readonly (int Source,long Tick)[] blockedBy;
    internal void Block(int source,int target,long now) {
        if (InParty(source) && InParty(target)) blockedBy[target]=(source,now+1);
    }
    private readonly long[] immuneUntil;
    private readonly long[] nextContact;
    private readonly int[] protector;
    internal static bool Player(int p)=>PartyLayout.Current.Contains(p);
    internal static string Normalize(string name) {
        var key=name.ToLowerInvariant().Replace("hbs_","").TrimEnd('0','1','2','3','4','5','6','7','8','9','_','-');
        return key.Replace("flash-","flash").Replace("flash_","flash").Replace("flow-","flow").Replace("flow_","flow") switch {
            "antihex"=>"hex_anti","superhex"=>"hex_super","poisonhex"=>"hex_poison","rabbitluck"=>"lucky",var normalized=>normalized
        };
    }
    // A projectile may outlive the status consumed on launch. Keep only recent
    // source windows. Enemy vulnerabilities are evaluated when damage lands.
    private readonly List<Effect> ended=[];
    private readonly long[] lastGcd;
    internal void Apply(long id,int source,int target,bool enemy,string key,double flat,long until,long now=0) {
        if (id<0 || !InParty(source) || target<0 || (!enemy && !InParty(target))) return;
        key=Normalize(key);
        flat=Math.Max(0,flat);
        if(active.TryGetValue(id,out var old)) {
            if(old.Source==source && old.Target==target && old.Enemy==enemy && old.Key==key &&
                old.Flat==flat && old.Until>=now) {
                active[id]=old with { Until=until };
                return;
            }
            Remove(id,now);
        }
        active[id]=new(source,target,enemy,key,flat,now,until);
    }
    internal void Remove(long id,long now=-1) {
        if(!active.Remove(id,out var e) || e.Enemy || now<e.Start) return;
        if(Rate(e.Key,0)==0 && Rate(e.Key,1)==0 && Rate(e.Key,2)==0) return;
        if(ended.Count>=256) ended.RemoveRange(0,64);
        ended.Add(e with { Until=Math.Min(e.Until,now) });
    }
    internal int Cast(int target,long now,double gcd) {
        if(!InParty(target) || gcd is not (>300 and <=60000) || lastGcd[target]==now) return 0;
        lastGcd[target]=now;
        int owners=0;
        foreach(var e in active.Values) {
            if(e.Enemy || e.Target!=target || e.Start>now || e.Until<=now || e.Key!="haste") continue;
            if(e.Source==target) return 0;
            owners|=1<<e.Source;
        }
        if(owners==0) return 0;
        // Haste multiplies the native lock by 0.8. Do not infer a saving
        // at the floor, or invent damage for time that might go unused.
        double saved=gcd*.25/1000/System.Numerics.BitOperations.PopCount((uint)owners);
        for(int p=0;p<partySize;p++) if((owners&(1<<p))!=0)
            Rows[target][p]+=new Contribution(Haste:true,Gcd:saved);
        return owners;
    }
    internal void Protect(int source,int target,long until) {
        if (!InParty(target) || !InParty(source) || until<=immuneUntil[target]) return;
        immuneUntil[target]=until; protector[target]=source;
    }
    internal void TookHit(int p,long until) {
        if (!InParty(p)) return;
        nextContact[p]=Math.Max(nextContact[p],until); protector[p]=-1; immuneUntil[p]=0;
    }
    internal static bool Evasion(string key)=>key is "vanish" or "ghost" or "super";
    internal bool HasEvasion {
        get {
            foreach(var e in active.Values)
                if(!e.Enemy && e.Source!=e.Target && Evasion(e.Key)) return true;
            return false;
        }
    }
    internal bool Evading(int target,long now) {
        foreach(var e in active.Values)
            if(e.Target==target && !e.Enemy && e.Source!=target && e.Until>=now && Evasion(e.Key)) return true;
        return false;
    }
    internal void Contact(int target,long now,long grace,bool invulnerable,bool shield,bool evaded) {
        if (!InParty(target) || now<nextContact[target]) return;
        int source=invulnerable && immuneUntil[target]>now?protector[target]:-1;
        if (shield && blockedBy[target].Tick==now+1) source=blockedBy[target].Source;
        if (source==target) return;
        if (source<0) foreach(var e in active.Values) {
            if (e.Enemy || e.Target!=target || e.Until<now) continue;
            if ((evaded && Evasion(e.Key)) || (shield && e.Key is "stoneskin" or "graniteskin" or "dragonskin" or "feathercoat" or "stillness")) {
                if (e.Source==target) return;
                source=e.Source;
            }
        }
        if (!InParty(source)) return;
        Rows[target][source]+=new Contribution(Saves:1);
        nextContact[target]=now+Math.Clamp(grace,100,10000);
    }
    internal void Reduction(int source,int target,double before,double after) {
        if (InParty(source) && InParty(target) && source!=target && before>after && after>=0 && before<=3600000)
            Rows[target][source]+=new Contribution(Reduced:(before-after)/1000);
    }
    internal bool Lucky(int target,long at) {
        foreach(var e in active.Values)
            if(!e.Enemy && e.Target==target && e.Source!=target && e.Key=="lucky" && e.Start<=at && e.Until>=at) return true;
        return false;
    }
    // Expected crit uplift only. The native roll cannot tell which chance-based
    // loot triggers would have happened without Rabbitluck.
    internal static double LuckGain(double luck,double ratio,double crit) {
        if(luck is not (>=1 and <1.6) || ratio is not (>0 and <=.60001) || crit is not (>1 and <=10)) return 0;
        double baseline=Math.Clamp(.30+.5*(luck-1),0,.60);
        return Math.Max(0,ratio-baseline)*(crit-1)/(1+baseline*(crit-1));
    }
    private static double Rate(string key,int slot) => key switch {
        "warcry" or "graniteskin" or "hex_super" or "hex_anti" or "abyssflame" or "shadowcurse"=>.2,
        "vanish" or "super" or "elegy" or "stillness"=>.3,
        "dragonskin"=>.4, "ghost"=>.6, "astra" or "shadowcry"=>.15,
        "counter" or "nova"=>.5, "blackstrike"=>2, "wavestrike"=>1,
        "smite" or "hex" or "hex_poison" or "curse"=>.1,
        "flowstr" when slot==0=>.7,"flowdex" when slot==1=>.7,"flowint" when slot==2=>.7,
        "flashstr" when slot==0=>1.5,"flashdex" when slot==1=>1.5,"flashint" when slot==2=>1.5,
        "flashchr"=>.7,
        "abyssrage"=>.2,_=>0
    };
    // Reuse buckets across hits. Each status has at most one entry per owner.
    private readonly Dictionary<(string Key,bool Enemy),(int Owners,double Flat,double Bonus)> groups=[];
    internal void Hit(int attacker,int enemy,double damage,int slot,long now,long created=-1,double luckBonus=0) {
        if (!InParty(attacker) || enemy<0 || !(damage>0 && damage<=1e9)) return;
        Rows[attacker][attacker]+=new Contribution(Damage:damage);
        if ((active.Count==0 && ended.Count==0) || partySize<2) return;
        // A refresh replaces the original instance. Separate concurrent copies
        // share one bonus. Include self effects in the baseline, never credit them.
        double flat=0,rate=0;
        Span<double> flats=stackalloc double[Width], rates=stackalloc double[Width];
        flats.Clear(); rates.Clear();
        groups.Clear();
        long cast=created>=0 && created<=now?created:now;
        void Collect(Effect e) {
            long at=e.Enemy?now:cast;
            if(at<e.Start || e.Until<at || e.Target!=(e.Enemy?enemy:attacker)) return;
            double bonus=e.Key=="lucky"?luckBonus:Rate(e.Key,slot);
            double extra=e.Key is "bleed" or "sap"?e.Flat:0;
            if(bonus==0 && extra==0) return;
            var key=(e.Key,e.Enemy);
            groups.TryGetValue(key,out var prior);
            groups[key]=(prior.Owners | (1<<e.Source),Math.Max(extra,prior.Flat),bonus);
        }
        foreach(var e in active.Values) Collect(e);
        for(int j=ended.Count-1;j>=0;j--) {
            var e=ended[j];
            if(e.Until<now-30000) { ended[j]=ended[^1]; ended.RemoveAt(ended.Count-1); }
            else if(e.Target==attacker) Collect(e);
        }
        foreach(var group in groups.Values) {
            int n=System.Numerics.BitOperations.PopCount((uint)group.Owners);
            rate+=group.Bonus; flat+=group.Flat;
            for(int p=0;p<partySize;p++) if((group.Owners & (1<<p))!=0) {
                rates[p]+=group.Bonus/n; flats[p]+=group.Flat/n;
            }
        }
        var baseDamage=Math.Max(0,damage-flat)/(1+rate);
        for(int p=0;p<partySize;p++) if (p!=attacker)
            Rows[attacker][p]+=new Contribution(Assist:baseDamage*rates[p]+flats[p]*Math.Min(1,damage/Math.Max(1,flat)));
    }
    internal Contribution Score(int p,double seconds) {
        if(p<0 || p>=Width) return default;
        var value=new Contribution(Seconds:seconds);
        for(int i=0;i<partySize;i++) value+=Rows[i][p];
        return value;
    }
}

internal static class SupportText {
    internal static double ReportLifetime(double age,double lifetime,bool ended) {
        if (ended || lifetime==1) return 1;
        return lifetime-age<4500?age+9000:lifetime;
    }

    public static string Overhead(string native,Contribution current,string damageLabel="damage dealt:") {
        // Remove only the game's localized damage total. Preserve the round DPS
        // exactly as received, including any game-specific rounding or styling.
        var text=native.TrimEnd('\r','\n');
        var prefix=damageLabel.Trim();
        if (prefix.Length>0) {
            var rows=text.Replace("\r\n","\n").Replace('\r','\n').Split('\n');
            var keep=rows.Where(line=>!line.TrimStart().StartsWith(prefix,StringComparison.OrdinalIgnoreCase)).ToArray();
            if (keep.Length<rows.Length && keep.Any(line=>!string.IsNullOrWhiteSpace(line)))
                text=string.Join("\n",keep);
        }
        var extra=Lines(current);
        return extra.Length==0?text:text+"\n"+extra;
    }

    internal static string Compact(double x) {
        var (scale,suffix)=x switch { >=1e12=>(1e12," trillion"),>=1e9=>(1e9," billion"),>=1e6=>(1e6," million"),_=>(1d,"") };
        return (x/scale).ToString(scale==1?"0":"0.##",System.Globalization.CultureInfo.InvariantCulture)+suffix;
    }
    public static string Lines(Contribution current,Contribution? run=null) {
        var lines=new List<string>();
        void Add(Contribution stats,string prefix) {
            var dps=stats.Seconds>0?Math.Round(stats.Assist/stats.Seconds,MidpointRounding.AwayFromZero):0;
            if (dps>0) lines.Add($"{prefix}assist dps {Compact(dps)}{(stats.Haste?"+":"")}");
            var seconds=Math.Round(stats.Reduced,2,MidpointRounding.AwayFromZero);
            if (seconds>0) lines.Add(FormattableString.Invariant($"{prefix}cooldown reduction {seconds:0.##}s"));
            if (stats.Gcd>=.005) lines.Add(FormattableString.Invariant($"{prefix}gcd reduction ~{stats.Gcd:0.##}s"));
            if (stats.Saves>0) lines.Add($"{prefix}hits blocked {stats.Saves}");
        }
        Add(current,"");
        if (run is {} total) {
            if (total.Damage>=.5) lines.Add($"total damage {Compact(total.Damage)}");
            if (total.Dps>=.5) lines.Add($"average dps {Compact(total.Dps)}");
            Add(total,"run ");
        }
        return string.Join("\n",lines);
    }
}
