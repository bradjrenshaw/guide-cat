// Put a wanted card on top of the draw pile, the way the tutorial does (FTUEGameLogic._RigNextDraw: swap it
// with the top entry of GameData.DrawPile, then lay the deck view out again). Test games only: a game this
// has touched is always resigned, never won. __WANT__ = card names, '|' separated, first one found wins.
var want = "__WANT__".Split('|');
var d = GuideCat.Game.Table.Data;
var pile = d.DrawPile;
if (pile == null || pile.Count == 0) return "no pile";
foreach (var w in want)
{
    if (w.Length == 0) continue;
    for (int i = 0; i < pile.Count; i++)
    {
        if (!string.Equals(GuideCat.Game.Table.CardName(pile[i]), w, System.StringComparison.OrdinalIgnoreCase)) continue;
        int top = pile.Count - 1;
        if (i != top)
        {
            var a = pile[i];
            var b = pile[top];
            pile[top] = a;
            pile[i] = b;
            var deck = UnityEngine.Object.FindObjectOfType<EK.View.DeckView>();
            if (deck != null) deck._LayoutDeck();
        }
        return "rigged:" + w;
    }
}
return "none in pile";
