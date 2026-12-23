using AAS.TwinEngine.ExportService.ApplicationLogic.Exceptions;
using AAS.TwinEngine.ExportService.ApplicationLogic.Observability;
using AAS.TwinEngine.ExportService.DomainModel;
using AAS.TwinEngine.ExportService.ServiceConfiguration.Config;

using Microsoft.Extensions.Options;

namespace AAS.TwinEngine.ExportService.ApplicationLogic.Services.Export;

public sealed class ExportRunner(IPhaseExecutor phaseExecutor, IOptions<ExportServiceConfig> config, ILogger<ExportRunner> logger, ExportRunProgress progress) : IExportRunner
{
    private static readonly EntityKind[] PhaseOrder =
    [
        EntityKind.ConceptDescription,
        EntityKind.Submodel,
        EntityKind.SubmodelDescriptor,
        EntityKind.Shell,
        EntityKind.ShellDescriptor
    ];

    private readonly IPhaseExecutor _phaseExecutor = phaseExecutor;
    private readonly IOptions<ExportServiceConfig> _config = config;
    private readonly ILogger<ExportRunner> _logger = logger;
    private readonly ExportRunProgress _progress = progress;

    public async Task<ExportRunResult> RunAsync(CancellationToken cancellationToken)
    {
        _progress.StartRun();
        using var runScope = _logger.BeginScope(new Dictionary<string, object> { ["RunId"] = _progress.RunId });
        using var runSpan = ExportServiceTracing.StartSpan(ExportServiceTracing.Spans.ExportRun);

        var startedAt = DateTimeOffset.UtcNow;
        _logger.LogInformation("Export run started at {StartedAt:O}", startedAt);

        var phases = new Dictionary<EntityKind, PhaseResult>(PhaseOrder.Length);
        var enabledPhases = new List<EntityKind>(PhaseOrder.Length);

        RunStatus status;
        try
        {
            status = await ExecuteForwardPassAsync(phases, enabledPhases, cancellationToken).ConfigureAwait(false);

            if (status != RunStatus.Aborted)
            {
                status = await ExecuteDeletionPassAsync(phases, enabledPhases, status, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            LogRunSummary("Cancelled", phases.Values, includeActivePhase: true);
            throw;
        }

        status = ResolveFinalStatus(status, phases.Values);

        var finishedAt = DateTimeOffset.UtcNow;
        LogRunSummary(status, phases.Values, includeActivePhase: status == RunStatus.Aborted);

        return new ExportRunResult(startedAt, finishedAt, status, enabledPhases.Where(phases.ContainsKey).Select(kind => phases[kind]).ToList());
    }

    private void LogRunSummary(object status, IEnumerable<PhaseResult> completed, bool includeActivePhase)
    {
        var results = completed.ToList();
        if (includeActivePhase && _progress.GetActivePhaseResult() is { } active)
        {
            results.Add(active);
        }

        _logger.LogInformation(
            "Export run finished with status {Status}. Created={Created} Updated={Updated} Deleted={Deleted} Skipped={Skipped} Failed={Failed} CountsScope={CountsScope} DurationSeconds={DurationSeconds:F2}s.",
            status, results.Sum(result => result.Created), results.Sum(result => result.Updated),
            results.Sum(result => result.Deleted), results.Sum(result => result.Skipped),
            results.Sum(result => result.Failed), "ConfirmedOperations", _progress.ElapsedSeconds);
    }

    private async Task<RunStatus> ExecuteForwardPassAsync(Dictionary<EntityKind, PhaseResult> phases, List<EntityKind> enabledPhases, CancellationToken cancellationToken)
    {
        var status = RunStatus.Success;

        foreach (var kind in PhaseOrder)
        {
            if (!IsPhaseEnabled(kind))
            {
                _logger.LogInformation("Phase {EntityKind} is disabled by configuration. Skipping.", kind);
                continue;
            }

            enabledPhases.Add(kind);
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var result = await _phaseExecutor.ExecuteAsync(kind, cancellationToken).ConfigureAwait(false);
                phases.Add(kind, result);
                status = EscalateOnFailures(status, result);
            }
            catch (SourceUnavailableException ex)
            {
                _logger.LogCritical(ex, "Phase {EntityKind} aborted: source unavailable. Cancelling remaining phases to preserve referential integrity.", kind);
                return RunStatus.Aborted;
            }
            catch (OperationCanceledException ex)
            {
                throw new OperationCanceledException($"Export run was cancelled during phase {kind}.", ex, ex.CancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogCritical(ex, "Unexpected failure in phase {EntityKind}. Cancelling remaining phases.", kind);
                return RunStatus.Aborted;
            }
        }

        return status;
    }

    private async Task<RunStatus> ExecuteDeletionPassAsync(
        Dictionary<EntityKind, PhaseResult> phases,
        List<EntityKind> enabledPhases,
        RunStatus status,
        CancellationToken cancellationToken)
    {
        foreach (var kind in enabledPhases.AsEnumerable().Reverse())
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var deletionResult = await _phaseExecutor.ExecuteDeletionsAsync(kind, cancellationToken).ConfigureAwait(false);
                phases[kind] = Merge(phases[kind], deletionResult);
                status = EscalateOnFailures(status, deletionResult);
            }
            catch (SourceUnavailableException ex)
            {
                _logger.LogCritical(ex, "Deletion phase {EntityKind} aborted: source unavailable. Cancelling remaining deletions.", kind);
                return RunStatus.Aborted;
            }
            catch (OperationCanceledException ex)
            {
                throw new OperationCanceledException($"Export run was cancelled during deletion phase {kind}.", ex, ex.CancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogCritical(ex, "Unexpected failure in deletion phase {EntityKind}. Cancelling remaining deletions.", kind);
                return RunStatus.Aborted;
            }
        }

        return status;
    }

    private static RunStatus EscalateOnFailures(RunStatus status, PhaseResult result) => result.HasFailures && status == RunStatus.Success ? RunStatus.PartialFailure : status;

    private static RunStatus ResolveFinalStatus(RunStatus status, IEnumerable<PhaseResult> phases)
    {
        if (status == RunStatus.Aborted)
        {
            return status;
        }

        var results = phases.ToList();
        var failed = results.Sum(phase => phase.Failed);
        if (failed == 0)
        {
            return RunStatus.Success;
        }

        var succeeded = results.Sum(phase => phase.Created + phase.Updated + phase.Deleted);
        return succeeded == 0 ? RunStatus.FullFailure : RunStatus.PartialFailure;
    }

    private static PhaseResult Merge(PhaseResult forward, PhaseResult deletions) => new(
        forward.Kind,
        forward.Created + deletions.Created,
        forward.Updated + deletions.Updated,
        forward.Deleted + deletions.Deleted,
        forward.Skipped + deletions.Skipped,
        forward.Failed + deletions.Failed);

    private bool IsPhaseEnabled(EntityKind kind)
    {
        var sources = _config.Value.Sources;

        return kind switch
        {
            EntityKind.ConceptDescription => sources.ConceptDescriptions.Enabled,
            EntityKind.Submodel => sources.Submodels.Enabled,
            EntityKind.SubmodelDescriptor => sources.SubmodelDescriptors.Enabled,
            EntityKind.Shell => sources.Shells.Enabled,
            EntityKind.ShellDescriptor => sources.ShellDescriptors.Enabled,
            _ => false
        };
    }
}
