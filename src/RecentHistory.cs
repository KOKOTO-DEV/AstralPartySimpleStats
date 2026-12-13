using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AstralPartySimpleStats;

internal sealed class RecentHistory
{
    public bool Public { get; }
    public IReadOnlyList<string> Rows { get; }
    public string Summary => !Public ? L.T("recent") + ": " + L.T("private") : Rows.Count == 0 ? L.T("recent") + ": " + L.T("no.records")
        : L.T("recent") + ": " + string.Concat(Rows.Select(x => L.Result(x.Split('\t')[1]=="승"?"승":"패",true))) + " (" + Rows.Count(x=>x.Split('\t')[1]=="승") + "/" + Rows.Count + ")";
    private RecentHistory(bool visible, string[] rows) { Public=visible; Rows=rows; }
    public RecentHistory ForMode(string mode) => new RecentHistory(Public,Rows.Where(r=>r.Split('\t')[0]==mode).Take(10).ToArray());
    public string ModeSummary(string mode) => mode+" "+ForMode(mode).Summary;
    public string Column(int start,bool useNames=false) => string.Join("\n", Rows.Skip(start).Take(5).Select((r,i) =>
    {
        var p=r.Split('\t');
        return (start+i+1).ToString("00",System.Globalization.CultureInfo.InvariantCulture)+". "+p[0]+" "+L.Result(p[1],false)+" "+L.Character(useNames && p.Length==4?p[3]:p[2]);
    }));
    public static RecentHistory? Parse(string visible, string encoded)
    {
        if (visible=="0") return new RecentHistory(false,Array.Empty<string>());
        if (visible!="1" || encoded.Length>32768) return null;
        try
        {
            var rows=Encoding.UTF8.GetString(Convert.FromBase64String(encoded)).Split('\n',StringSplitOptions.RemoveEmptyEntries).Take(20).ToArray();
            if (rows.Any(r=>
            {
                var p=r.Split('\t');
                return p.Length is not (3 or 4) || p[0] is not ("PvE" or "PvP")
                    || !(p[1] is "승" or "패" || p[0]=="PvP" && p[1] is "2위" or "3위" or "4위");
            })) return null;
            return new RecentHistory(true,rows);
        }
        catch (FormatException) { return null; }
    }
}
