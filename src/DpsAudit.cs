using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;
namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    // Keep counters in memory. Emit one line after combat, through the local log only.
    private readonly int[] previewCasts=new int[4*PartyLayout.MaxSlots];
    private readonly double[] previewDamage=new double[5*PartyLayout.MaxSlots];
    private readonly HashSet<long>[] previewTargets=Enumerable.Range(0,PartyLayout.MaxSlots).Select(_=>new HashSet<long>()).ToArray();
    private readonly long[] lastHit=new long[PartyLayout.MaxSlots], longestGap=new long[PartyLayout.MaxSlots];
    private readonly List<string> previewSequence=[];
    private void ResetAudit() {
        Array.Clear(previewCasts);
        Array.Clear(previewDamage);
        foreach(var targets in previewTargets) targets.Clear();
        Array.Clear(lastHit); Array.Clear(longestGap);
        previewSequence.Clear();
    }
    private void AuditCast(int p,int slot,long now) {
        if(!previewEnabled) return;
        previewCasts[4*p+slot]++;
        if(previewSequence.Count<48)
            previewSequence.Add($"{now-roundStart}:{p}{"PSXD"[slot]}");
    }
    private void AuditDamage(int p,int slot,long target,double amount,long now) {
        if(!previewEnabled) return;
        if(amount<=0) return;
        previewTargets[p].Add(target);
        if(lastHit[p]!=0) longestGap[p]=Math.Max(longestGap[p],now-lastHit[p]);
        lastHit[p]=now;
        previewDamage[5*p+(slot<0?4:slot)]+=amount;
    }
    private void AuditResult(IRNSReloaded g,int p,double actual) {
        if(!previewEnabled || runInventory==null) return;
        try {
            if(g.ExecuteCodeFunction("instance_exists",[new RValue((double)runInventoryId)])?.ToBool()!=true ||
               Snapshot(g,runInventory,p) is not {Ranks:not null} snap || snap.Rows[1].Length!=4) return;
            if(!LoadKit(g,snap,out var kit,out var keys)) return;
            var level=g.ExecuteScript("scr_player_levelmult_calc",runInventory,runInventory,[new RValue((double)p)])?.ToDouble()??1;
            var answer=predictions.Get(string.Join(',',keys),kit,previewOptions,party:PartyForPreview(g,p));
            string dps=answer==null?"pending":(answer.Dps*level).ToString("F1");
            var dealt=previewDamage.Skip(p*5).Take(5).Select(x=>Math.Round(x));
            JoinLog($"dps audit p={p} actual={actual:F1} sustained={dps} duration={previewOptions.Seconds} allies={previewOptions.Allies} targetsSetting={previewOptions.Targets} defensive={previewOptions.Defensive} targets={previewTargets[p].Count} roundSec={roundSeconds:F2} maxHitGapMs={longestGap[p]} outgoing={answer?.AllyDps:F1} levelMult={level} "+
                $"kit={string.Join(',',kit.Select(x=>x.Key))} casts(PSXD)={string.Join(',',previewCasts.Skip(4*p).Take(4))} "+
                $"damage(PSXD,other)={string.Join(',',dealt)} first48(ms:playerSlot)={string.Join(',',previewSequence)}");
        } catch(Exception e) { StatWarning("dps audit",e); }
    }
}
