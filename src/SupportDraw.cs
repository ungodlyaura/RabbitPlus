using Reloaded.Hooks.Definitions;
using RNSReloaded.Interfaces;
using RNSReloaded.Interfaces.Structs;
namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    private readonly HashSet<int> reportIds=[];
    private readonly HashSet<int> endingReports=[];

    private void EndReports() {
        endingReports.UnionWith(reportIds);
        reportIds.Clear();
    }

    private void UpdateReportLifetime(IRNSReloaded g,CInstance* effect) {
        var life=g.FindValue(effect,"lifetime");
        if (life==null || life->Type==RValueType.Undefined) return;
        var previous=life->ToDouble();
        var next=SupportText.ReportLifetime(Metric(g,effect,"time"),previous,endingReports.Remove(effect->ID));
        if (next!=1) reportIds.Add(effect->ID);
        if (next!=previous) *life=new RValue(next);
    }
    private IHook<ScriptDelegate>? resultCardHook,reportTextHook,resultTextHook;
    private int drawingResult=-1;
    private readonly Dictionary<string,RValue> scoreLabels=new();

    private static string DamageLabel(IRNSReloaded game,CInstance* effect) {
        var label=game.ExecuteScript("scr_lang_string",effect,effect,[new RValue("eff_dps_report_0")])??new RValue();
        return label.Type==RValueType.String?game.GetString(&label):"damage dealt:";
    }

    private void InitSupportDraw(IRNSReloaded g) {
        InstallCardTimer(g);
        if (!g.addScriptHook("scr_stringsprite_load",LoadReportText,out reportTextHook) ||
            !g.addScriptHook("scr_victorydefeat_draw_char",DrawResults,out resultCardHook) ||
            !g.addScriptHook("scr_lang_draw_string",DrawResultText,out resultTextHook))
            JoinLog("native support report hooks unavailable");
    }

    // Keep the game's original text sprite, font, alignment, outline and animation.
    // Only substitute the text argument for this call. Never edit a native string.
    private RValue* LoadReportText(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        if (n==9 && scoreRoom>=0 && reportIds.Contains(s->ID) && gameRef?.TryGetTarget(out var g)==true) {
            int player=FieldInt(g!,s,"playerId");
            if (SupportRound.Player(player))
                return AppendReport(g!,reportTextHook!,s,o,r,a,1,player,false);
        }
        return reportTextHook!.OriginalFunction(s,o,r,n,a);
    }

    private RValue* DrawResults(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        drawingResult=n==3?(int)a[0]->ToLong(-1):-1;
        try { return drawingResult>=0 && gameRef?.TryGetTarget(out var game)==true?RenderCard(game!,s,o,r,n,a):resultCardHook!.OriginalFunction(s,o,r,n,a); }
        finally { drawingResult=-1; }
    }

    private RValue* DrawResultText(CInstance* s,CInstance* o,RValue* r,int n,RValue** a) {
        if (n==9 && SupportRound.Player(drawingResult) && a[2]->Type==RValueType.String &&
            gameRef?.TryGetTarget(out var g)==true) {
            var dps=Cell(g!.FindValue(s,"maxDpsStr"),drawingResult);
            if (dps!=null && dps->Type==RValueType.String && g.GetString(dps)==g.GetString(a[2]))
                return AppendReport(g,resultTextHook!,s,o,r,a,2,drawingResult,true);
        }
        return resultTextHook!.OriginalFunction(s,o,r,n,a);
    }

    private RValue* AppendReport(IRNSReloaded g,IHook<ScriptDelegate> hook,CInstance* s,CInstance* o,
        RValue* r,RValue** args,int index,int p,bool end) {
        RValue** copy=stackalloc RValue*[9];
        for(int i=0;i<9;i++) copy[i]=args[i];
        RValue label=new(),y=new(),scale=new();
        try {
            var current=CurrentScore(p);
            if (current.Seconds<=0 && tracking) {
                double elapsed=Number(g,"elapsedTime");
                if (elapsed<=0) elapsed=Tick(g)-roundStart;
                current=current with {Seconds=elapsed/1000};
            }
            if (args[index]->Type==RValueType.String) {
                var original=g.GetString(args[index]);
                var text=end?original.TrimEnd('\r','\n')+(scoreRoom>=0?"\n"+SupportText.Lines(current,RunScore(p)):"")
                    :SupportText.Overhead(original,current,DamageLabel(g,s));
                if(end) {
                    text=System.Text.RegularExpressions.Regex.Replace(text,@"\b[0-9]{7,}\b",m=>SupportText.Compact(double.Parse(m.Value)));
                    int lines=text.TrimEnd().Count(c=>c=='\n')+1;
                    double size=Math.Min(.34,105.0/(lines*76));
                    y=new RValue(args[1]->ToDouble()+14-lines*size*76);
                    scale=new RValue(size);
                    copy[1]=&y; copy[3]=copy[4]=&scale;
                }
                if (!scoreLabels.TryGetValue(text,out label)) scoreLabels[text]=label=new RValue(text);
                copy[index]=&label;
            }
        } catch(Exception ex) { StatWarning("report text",ex); }
        return hook.OriginalFunction(s,o,r,9,copy);
    }
}
