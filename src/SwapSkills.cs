using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;
namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private readonly Dictionary<int,(int Actor,int Class,long Due,int Pass)> skillChecks=[];
    private long nextSkillCheck;

    // Reselecting can reuse a player number before the old hotbar is removed.
    // Wait for removal to settle, then bind the replacement actor to its own row.
    private void CheckLobbySkills(IRNSReloaded g,CInstance* inv) {
        long now=Environment.TickCount64;
        if(now<nextSkillCheck || CurrentShop(g)!=1 || resume!=null || remoteRoute!=null ||
            carryParty!=null || entering!=null || pendingLoadouts.Count>0 || Number(g,"uiState")!=3)return;
        nextSkillCheck=now+150;
        int count=g.utils.GetNumPlayers();
        if(RemovalMask(g)!=0 || count==0) {skillChecks.Clear();return;}
        for(int p=0;p<Math.Min(count,PartyLayout.Current.Slots);p++) {
            var actor=Ally(g,p);
            if(actor==null)continue;
            int id=actor->ID,kind=FieldInt(g,actor,"allyId");
            if(!ValidClass(g,kind))continue;
            if(!skillChecks.TryGetValue(p,out var prior) || prior.Actor!=id || prior.Class!=kind) {
                skillChecks[p]=(id,kind,now+240,0);continue;
            }
            if(prior.Pass>=4 || now<prior.Due)continue;
            int row=PartyLayout.Current.Weapon(p);
            var slots=Cell(g.FindValue(inv,"slots"),row);
            var size=Cell(g.FindValue(inv,"rowSize"),row);
            if(size==null || slots==null || slots->Type!=RValueType.Array || slots->ArrayLength()<4)continue;
            if(size->ToLong()!=4) *size=new RValue(4.0);
            var skills=ReadOfferRow(g,inv,row);
            bool missing=skills is {Length:4} && skills.All(x=>x<0);
            if(missing && prior.Pass<4) {
                // Use the native creator's original four-wide input. The row
                // adapter translates it exactly once for the expanded layout.
                g.ExecuteScript("scr_itemsys_create_defweapon",inv,inv,[(double)kind,7.0+p]);
                skills=ReadOfferRow(g,inv,row);
            }
            if(prior.Pass==0 || missing && prior.Pass<4) {
                JoinLog($"lobby skills p={p} actor={id} class={kind} row={row} repair={missing} ids={string.Join(",",skills??[])}");
                if(missing && skills is {Length:4} && skills.All(x=>x>=0)) {
                    UpdateHeld(g,inv,p);
                    refreshStats=true;
                }
            }
            skillChecks[p]=(id,kind,now+750,Math.Min(4,prior.Pass+1));
        }
    }
}
