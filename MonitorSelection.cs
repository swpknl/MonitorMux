namespace MonitorMux;

public static class MonitorSelection
{
    /// <summary>
    /// The remembered monitor if connected; otherwise the first that answers DDC/CI (so a laptop
    /// panel isn't picked just for being listed first); otherwise the first.
    /// </summary>
    public static int Pick(IReadOnlyList<(string Key, bool Responds)> monitors, string? remembered)
    {
        int responding = -1;
        for (int i = 0; i < monitors.Count; i++)
        {
            if (monitors[i].Key == remembered)
                return i;
            if (responding < 0 && monitors[i].Responds)
                responding = i;
        }

        return Math.Max(responding, 0);
    }
}
