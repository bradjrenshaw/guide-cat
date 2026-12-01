var skip = "__SKIP__";
var hand = GuideCat.Game.Table.Hand(GuideCat.Game.Table.Me);
EK.Data.GameCard feral = null;
var cats = new System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<EK.Data.GameCard>>();
foreach (var c in hand)
{
    string t = c.CardType.ToString();
    if (t == "CatWildcard") { if (feral == null) feral = c; continue; }
    if (!t.StartsWith("Cat0")) continue;
    if (!cats.ContainsKey(t)) cats[t] = new System.Collections.Generic.List<EK.Data.GameCard>();
    cats[t].Add(c);
}
var combo = new Il2CppSystem.Collections.Generic.List<EK.Data.GameCard>();
string tag = null;
if (!skip.Contains("three-of-a-kind"))
    foreach (var kv in cats)
    {
        if (kv.Value.Count >= 3) { combo.Add(kv.Value[0]); combo.Add(kv.Value[1]); combo.Add(kv.Value[2]); tag = "three-of-a-kind"; break; }
        if (kv.Value.Count == 2 && feral != null && !skip.Contains("feral-trio")) { combo.Add(kv.Value[0]); combo.Add(kv.Value[1]); combo.Add(feral); tag = "feral-trio"; break; }
    }
if (tag == null && feral != null && !skip.Contains("feral-pair"))
    foreach (var kv in cats) { combo.Add(feral); combo.Add(kv.Value[0]); tag = "feral-pair"; break; }
if (tag == null) return "none";
GuideCat.Game.Table.Input.PlayComboDispatcher.Dispatch(combo);
return "did:" + tag;
