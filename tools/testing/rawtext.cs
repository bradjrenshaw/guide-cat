var steps = EK.AppController.Instance.FTUEController.m_FtueSteps;
foreach (var kv in steps.m_ActiveFTUEPopups)
{
    var t = kv.Value.m_Body.text;
    var sb = new System.Text.StringBuilder();
    foreach (char c in t)
    {
        if (c < 32 || c > 126) sb.Append("{").Append(((int)c).ToString("x4")).Append("}");
        else sb.Append(c);
    }
    return sb.ToString();
}
return "none";
