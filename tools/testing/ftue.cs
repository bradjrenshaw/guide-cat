var sb = new System.Text.StringBuilder();
var gl = GuideCat.Game.Table.Context.GameLogic.TryCast<EK.Logic.FTUEGameLogic>();
var input = GuideCat.Game.Table.Input;
System.Func<System.IntPtr, string> nameOf = ptr =>
{
    foreach (var p in input.GetType().GetProperties())
    {
        var v = p.GetValue(input) as Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase;
        if (v != null && v.Pointer == ptr) return p.Name;
    }
    return "?";
};
sb.Append("state=").Append(GuideCat.Game.Table.MyState).Append(" completed=").Append(gl.m_ObjectivesCompleted);
var cur = gl.m_CurrentFTUEObjective;
sb.Append(" current=").Append(cur == null ? "null" : cur.FTUEStep.ToString() + " active=" + cur.IsActive);
for (int i = 0; i < gl.m_Objectives.Count; i++)
{
    var o = gl.m_Objectives[i];
    sb.Append("\n").Append(i).Append(" ").Append(o.FTUEStep).Append(": ");
    var ci = o.TryCast<EK.Logic.CardInputFTUEObjective>();
    if (ci != null) sb.Append("CardInput ").Append(nameOf(ci.m_InputEventDispatcher.Pointer)).Append(" card=").Append(ci.m_ExpectedCardType).Append(" got=").Append(ci.m_ExpectedInputReceived);
    var sc = o.TryCast<EK.Logic.SelectComboInputFTUEObjective>();
    if (sc != null) sb.Append("SelectCombo ").Append(nameOf(sc.m_InputEventDispatcher.Pointer)).Append(" card=").Append(sc.m_ExpectedCardType).Append(" count=").Append(sc.m_ExpectedComboCount);
    var pc = o.TryCast<EK.Logic.ActionPlayCardsFTUEObjective>();
    if (pc != null)
    {
        sb.Append("PlayCards player=").Append(pc.m_ExpectedPlayerId).Append(" combo=").Append(pc.m_ExpectedComboCount).Append(" types=");
        if (pc.m_ExpectedCardTypes != null) for (int k = 0; k < pc.m_ExpectedCardTypes.Count; k++) sb.Append(pc.m_ExpectedCardTypes[k]).Append(",");
        sb.Append(" ids=");
        if (pc.m_ExpectedCardIds != null) for (int k = 0; k < pc.m_ExpectedCardIds.Count; k++) sb.Append(pc.m_ExpectedCardIds[k]).Append(",");
    }
    var dc = o.TryCast<EK.Logic.ActionDrawCardFTUEObjective>();
    if (dc != null) sb.Append("DrawCard player=").Append(dc.m_PlayerId).Append(" card=").Append(dc.m_ExpectedCardType);
    var pk = o.TryCast<EK.Logic.ActionPickCardFTUEObjective>();
    if (pk != null) sb.Append("PickCard player=").Append(pk.m_PickingPlayerId);
}
var steps = EK.AppController.Instance.FTUEController.m_FtueSteps;
foreach (var kv in steps.m_ActiveFTUEPopups)
{
    var m = kv.Value;
    sb.Append("\npopup ").Append(kv.Key.ToString()).Append(": ");
    if (m == null) { sb.Append("null"); continue; }
    sb.Append(m.gameObject.name).Append(" confirm=").Append(m.HasConfirmStep()).Append(" header=").Append(m.m_Header != null ? m.m_Header.text : "-").Append(" body=").Append(m.m_Body != null ? m.m_Body.text : "-");
    sb.Append(" button=").Append(m.m_ConfirmButton != null ? m.m_ConfirmButton.gameObject.name + "/" + m.m_ConfirmButton.isActiveAndEnabled : "-");
    sb.Append(" texts:");
    foreach (var t in m.GetComponentsInChildren<TMPro.TMP_Text>(false)) sb.Append(" [").Append(t.gameObject.name).Append("=").Append(t.text).Append("]");
}
return sb.ToString();
