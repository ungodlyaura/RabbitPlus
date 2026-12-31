using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;
using Reloaded.Hooks.Definitions;

namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private JoinFrame? displayedPage;
    private long nextPick,closedPage,dismissedPage;
    private IHook<ScriptDelegate>? skipPageHook;
    private bool changingPage;

    // Do not let a spectator skip on behalf of the guest, or turn a held
    // cancel button into a native award while the host is validating a pick.
    private RValue* SkipPage(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        if (displayedPage==null) return skipPageHook!.OriginalFunction(s,o,r,n,a);
        if(gameRef?.TryGetTarget(out var runtime)==true && runInventory!=null &&
            !IsPlayerOwnedByClient(runtime!,runInventory,Number(runtime!,"clientOwnId"),displayedPage.Player)) {
            dismissedPage=displayedPage.Ticket;
            JoinLog($"observer dismissed catch-up ticket={dismissedPage}");
        }
        *r=new RValue();
        return r;
    }

    private void PickPage(IRNSReloaded g,long player,long slot) {
        if (displayedPage is not {} page || player!=page.Player || menu?.Ticket!=page.Ticket ||
            !JoinRules.CanChoose(page,(int)player,(int)slot) || !clientController ||
            Environment.TickCount64<nextPick || !IsPlayerOwnedByClient(g,chestInventory,Number(g,"clientOwnId"),page.Player)) return;
        var index=slot==page.Items!.Length?-1:(int)slot;
        nextPick=Environment.TickCount64+450;
        var ok=coopLobby.SendJoin(new("pick",page.Notch,page.Ticket,Choice:index));
        JoinLog($"native catch-up pick={index} ticket={page.Ticket} sent={ok}");
    }

    private void RestrictPage(IRNSReloaded g,CInstance* roller) {
        if (displayedPage is not {} page) return;
        var votes=g.FindValue(roller,"rolledSlot");
        var finished=g.FindValue(roller,"lootFinished");
        if (votes==null || finished==null || votes->Type!=RValueType.Array || finished->Type!=RValueType.Array) return;
        var count=Math.Min(g.utils.GetNumPlayers(),Math.Min(votes->ArrayLength(),finished->ArrayLength()));
        for (int p=0;p<count;p++) {
            *votes->Get(p)=new RValue(p==page.Player?-1.0:-10.0);
            *finished->Get(p)=new RValue(p!=page.Player);
        }
    }

    private void DisplayCatchup(IRNSReloaded g,CInstance* inv) {
        if (changingPage || inv==null) return;
        if (!coopLobby.IsReady || !inRun) menu=null;
        // Keep the store and inventory usable while another player catches up.
        // Only the recipient needs the native loot UI in a shop.
        var visible=menu;
        if(visible!=null && !JoinRules.ShowPage(storeRoom,visible.Ticket,dismissedPage,
            !storeRoom || IsPlayerOwnedByClient(g,inv,Number(g,"clientOwnId"),visible.Player))) visible=null;
        if (displayedPage?.Ticket==visible?.Ticket) return;
        changingPage=true;
        try {
            if (displayedPage is {} old) {
                displayedPage=null;
                g.ExecuteScript("scr_itemsys_close_loot_table",inv,inv,[]);
                g.ExecuteScript("scr_itemsys_erase_loot_table",inv,inv,[]);
                var flag=g.FindGlobalValue("itemIsLoot");
                if (flag!=null) *flag=new RValue(false);
                if (Number(g,"uiState")==1) g.ExecuteScript("scr_invsys_set_uistate",inv,inv,[new RValue(3.0)]);
                JoinLog($"closed native catch-up ticket={old.Ticket}");
            }
            if (visible is not {} page || page.Player>=g.utils.GetNumPlayers() || shopOpen ||
                Number(g,"uiState")!=3 || chestInventory!=null) return;
            var data=g.FindGlobalValue("itemData");
            if (data==null || data->Type!=RValueType.Array || page.Items!.Any(i=>i<0 || i>=data->ArrayLength())) return;
            displayedPage=page;
            nextPick=Environment.TickCount64+350;
            ClearChestReroll();
            chestInventory=inv;
            chestInventoryId=inv->ID;
            coopChestPlayer=LocalShopPlayer(g,inv);
            chestPlaceholder=page.Items![0];
            // LayoutLoot uses the length to reserve the native reroll square.
            // The actual alternate pool stays on the host until requested.
            freshChestItems=page.CanReroll?page.Items:[];
            ReplaceChestRow(g,inv,page.Items);
            var loot=g.FindGlobalValue("itemIsLoot");
            if (loot!=null) *loot=new RValue(true);
            g.ExecuteScript("scr_invsys_set_uistate",inv,inv,[new RValue(1.0)]);
            g.ExecuteScript("scr_itemsys_open_loot_table",inv,inv,[]);
            RefreshChestDescriptions(g,inv);
            JoinLog($"opened native chest={page.Notch} viewer={coopChestPlayer} eligible={page.Player} offers={page.Items.Length} reroll={page.CanReroll} ticket={page.Ticket}");
        } finally { changingPage=false; }
    }

    private void EndPage() {
        if (sentPage==null && displayedPage==null && menu==null) return;
        var done=new JoinFrame("done",0,++serial);
        coopLobby.SendJoin(done);
        closedPage=done.Ticket;
        menu=sentPage=choice=null;
    }
}
