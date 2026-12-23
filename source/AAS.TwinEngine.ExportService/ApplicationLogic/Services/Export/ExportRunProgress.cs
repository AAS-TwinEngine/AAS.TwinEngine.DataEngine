using System.Diagnostics;

using AAS.TwinEngine.ExportService.DomainModel;

namespace AAS.TwinEngine.ExportService.ApplicationLogic.Services.Export;

public sealed class ExportRunProgress
{
    private readonly Stopwatch _elapsed = new();
    private Func<PhaseResult>? _activePhaseResult;

    public ExportRunProgress() => StartRun();

    public string RunId { get; private set; } = string.Empty;
    public EntityKind? EntityKind { get; private set; }
    public string? Phase { get; private set; }
    public int? BatchNumber { get; private set; }
    public double ElapsedSeconds => _elapsed.Elapsed.TotalSeconds;

    public void StartRun()
    {
        RunId = Guid.NewGuid().ToString("N");
        CompletePhase();
        _elapsed.Restart();
    }

    public void StartPhase(EntityKind kind, string phase, Func<PhaseResult> activePhaseResult)
    {
        EntityKind = kind;
        Phase = phase;
        BatchNumber = null;
        _activePhaseResult = activePhaseResult;
    }

    public void SetBatch(int? batchNumber) => BatchNumber = batchNumber;

    public PhaseResult? GetActivePhaseResult() => _activePhaseResult?.Invoke();

    public void CompletePhase()
    {
        EntityKind = null;
        Phase = null;
        BatchNumber = null;
        _activePhaseResult = null;
    }
}
