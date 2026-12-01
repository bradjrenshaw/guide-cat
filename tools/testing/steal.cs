var me = GuideCat.Game.Table.Me; string tower = null;
foreach (var p in GuideCat.Game.Table.Players) if (!GuideCat.Game.Table.IsMe(p.PlayerId) && !p.Out && p.PlayFieldHasTowerOfPower) tower = p.PlayerName;
if (tower == null) return "no tower";
var hand = GuideCat.Game.Table.Hand(me);
foreach (var c in hand) if (GuideCat.Game.Table.CardName(c) == "Favor") { GuideCat.Game.Table.Input.PlayCardDispatcher.Dispatch(c); return "stealing with Favor from:" + tower; }
foreach (var a in hand) foreach (var b in hand) if (a.UniqueId != b.UniqueId && a.CardContentId == b.CardContentId && GuideCat.Game.Table.CardName(a).Contains("Cat")) { var combo = new Il2CppSystem.Collections.Generic.List<EK.Data.GameCard>(); combo.Add(a); combo.Add(b); GuideCat.Game.Table.Input.PlayComboDispatcher.Dispatch(combo); return "stealing with a pair of " + GuideCat.Game.Table.CardName(a) + " from:" + tower; }
return "nothing to steal with";
