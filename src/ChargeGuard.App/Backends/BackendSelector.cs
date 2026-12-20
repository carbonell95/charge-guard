using ChargeGuard.Core;

namespace ChargeGuard.App.Backends;

internal sealed record BackendReport(IChargeBackend Backend, ProbeResult Result);

internal static class BackendSelector
{
    /// <summary>All backends in priority order. The manual one is always last and always works.</summary>
    public static List<IChargeBackend> CreateAll(ChargeSettings s) =>
        [new AppleSmcBackend(s), new AsusBackend(), new DellBackend(), new LenovoBackend(), new HpBackend(), new NotifyOnlyBackend()];

    /// <summary>Probes everything (read-only) and picks the preferred or first working backend.</summary>
    public static (IChargeBackend chosen, List<BackendReport> reports) Select(ChargeSettings s)
    {
        var reports = new List<BackendReport>();
        foreach (var b in CreateAll(s))
        {
            ProbeResult r;
            try { r = b.Probe(); }
            catch (Exception e) { r = ProbeResult.No("Probe crashed: " + e.Message); }
            reports.Add(new BackendReport(b, r));
            Platform.Log.Write($"probe {b.Id}: {(r.Available ? "OK" : "no")} - {r.Summary}");
        }

        var chosen =
            reports.FirstOrDefault(x => x.Result.Available && x.Backend.Id == s.PreferredBackend)?.Backend
            ?? reports.First(x => x.Result.Available).Backend;

        foreach (var r in reports.Where(r => r.Backend != chosen)) r.Backend.Dispose();
        return (chosen, reports);
    }
}
