using System.Text.RegularExpressions;
namespace RabbitSteel.ShopReroll;

internal static class PotionDescription {
    private static readonly Regex expiry=new(
        @"[\s#]*Lasts[\s#]+until[\s#]+(?:the[\s#]+)?next[\s#]+stage(?:[.,]?[\s#]+or\b|[.!]?)",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    internal static string TrimExpiry(string text) {
        var match=expiry.Match(text);
        if(match.Success) {
            // Healing retains its charge limit.
            if(match.Value.EndsWith("or",StringComparison.OrdinalIgnoreCase))
                return text[..match.Index]+"  Lasts"+text[(match.Index+match.Length)..];
            return text.Remove(match.Index,match.Length);
        }
        foreach(var clause in stageClauses) {
            int index=text.IndexOf(clause,StringComparison.Ordinal);
            if(index<0)continue;
            int start=index;
            while(start>0 && (char.IsWhiteSpace(text[start-1]) || text[start-1]=='#'))start--;
            return text.Remove(start,index+clause.Length-start);
        }
        return text;
    }
    private static readonly string[] stageClauses=[
        "次のステージまで、もしくは","次のステージまで持続する。","持续到本区域结束。",
        " 또는 이번 지역이 끝날 때까지", "이번 지역이 끝날 때까지 지속된다.",
        " до наступної зони, або","Триває до наступної зони.",
        ", ou jusqu'à la prochaine étape","L'effet dure jusqu'à la prochaine étape."
    ];
}

internal static class PotionRules {
    internal static double Next(int held)=>Math.ScaleB(1,-Math.Max(0,held));
    internal static double Total(int copies)=>2*(1-Next(copies));
    internal static double Fire(int copies)=>copies switch { <=0=>0,1=>.1,2=>.2,3=>.25,4=>.3,5=>.325,_=>.35 };
    internal static double Night(int copies)=>copies switch { <=0=>0,1=>.4,2=>.7,3=>.9,4=>1,_=>1.05 };
    internal static string Description(string key,int held,bool shop) {
        double Effect(Func<int,double> sum)=>shop?sum(held+1)-sum(held):sum(held);
        string F(double x)=>x.ToString("0.########",System.Globalization.CultureInfo.InvariantCulture);
        string amount=shop?$"Copy {held+1}":$"Total x{held}";
        return key switch {
            "pt_time"=>$"{amount}: Special and Defensive cooldowns -{F(1.5*Effect(Total))}s.",
            "pt_luck"=>$"{amount}: +{F(10*Effect(Total))}% luck, +{F(5*Effect(Total))}% crit chance before caps.",
            "pt_shield"=>$"{amount}: invulnerability lasts {F(.5*(shop?1:held))}s longer.",
            "pt_regen"=>$"Restore { (shop?1:held) } extra HP when opening a chest.",
            "pt_fire"=>$"After 2s, deal {F(100*Effect(Fire))}% of enemy max HP. Party total {F(100*Fire(held+(shop?1:0)))}%.",
            "pt_night"=>$"{amount}: after 40s, deal +{F(100*Effect(Night))}% damage for the rest of the fight.",
            _=>""
        };
    }
}
