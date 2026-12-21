using AAS.TwinEngine.ExportService.ApplicationLogic.Exceptions;
using AAS.TwinEngine.ExportService.ApplicationLogic.Services.Export;
using AAS.TwinEngine.ExportService.DomainModel;
using AAS.TwinEngine.ExportService.ServiceConfiguration.Config;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using NSubstitute;

namespace AAS.TwinEngine.ExportService.UnitTests.ApplicationLogic.Services.Export;

public class ExportRunnerTests
{
    private readonly IPhaseExecutor _phaseExecutor = Substitute.For<IPhaseExecutor>();
    private readonly ILogger<ExportRunner> _logger = Substitute.For<ILogger<ExportRunner>>();
    private readonly ExportServiceConfig _configValue = new();
    private readonly IOptions<ExportServiceConfig> _config;

    public ExportRunnerTests()
    {
        _config = Options.Create(_configValue);

        // Default: all phases succeed with 0 failures
        _phaseExecutor.ExecuteAsync(Arg.Any<EntityKind>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var kind = callInfo.Arg<EntityKind>();
                return Task.FromResult(new PhaseResult(kind, 1, 0, 0, 0, 0));
            });
        _phaseExecutor.ExecuteDeletionsAsync(Arg.Any<EntityKind>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => Task.FromResult(PhaseResult.Empty(callInfo.Arg<EntityKind>())));
    }

    private ExportRunner CreateSut() => new(_phaseExecutor, _config, _logger, new ExportRunProgress());

    [Fact]
    public async Task RunAsync_WhenPhasesFinish_LogsCombinedForwardAndDeletionCounts()
    {
        _phaseExecutor.ExecuteAsync(Arg.Any<EntityKind>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(new PhaseResult(call.Arg<EntityKind>(), 1, 2, 0, 3, 1)));
        _phaseExecutor.ExecuteDeletionsAsync(Arg.Any<EntityKind>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(new PhaseResult(call.Arg<EntityKind>(), 0, 0, 4, 1, 0)));

        await CreateSut().RunAsync(CancellationToken.None);

        var summary = Assert.Single(_logger.ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name == nameof(ILogger.Log))
            .Select(call => call.GetArguments()[2])
            .OfType<IReadOnlyList<KeyValuePair<string, object?>>>(),
            state => state.Any(item => item.Key == "Created"));
        Assert.Contains(summary, item => item.Key == "Created" && Equals(item.Value, 5));
        Assert.Contains(summary, item => item.Key == "Updated" && Equals(item.Value, 10));
        Assert.Contains(summary, item => item.Key == "Deleted" && Equals(item.Value, 20));
        Assert.Contains(summary, item => item.Key == "Skipped" && Equals(item.Value, 20));
        Assert.Contains(summary, item => item.Key == "Failed" && Equals(item.Value, 5));
        Assert.Contains(summary, item => item.Key == "Status" && Equals(item.Value, RunStatus.PartialFailure));
        Assert.Contains(summary, item => item.Key == "DurationSeconds");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunAsync_WhenInterrupted_LogsCompletedAndActivePhaseCounts(bool cancelled)
    {
        var progress = new ExportRunProgress();
        _phaseExecutor.ExecuteAsync(EntityKind.Submodel, Arg.Any<CancellationToken>()).Returns<Task<PhaseResult>>(_ =>
        {
            progress.StartPhase(EntityKind.Submodel, "Forward", () => new PhaseResult(EntityKind.Submodel, 3, 2, 0, 0, 1));
            if (cancelled)
            {
                throw new OperationCanceledException();
            }

            throw new SourceUnavailableException("source unavailable");
        });
        var sut = new ExportRunner(_phaseExecutor, _config, _logger, progress);

        if (cancelled)
        {
            await Assert.ThrowsAsync<OperationCanceledException>(() => sut.RunAsync(CancellationToken.None));
        }
        else
        {
            var result = await sut.RunAsync(CancellationToken.None);
            Assert.Equal(RunStatus.Aborted, result.Status);
        }

        var summary = Assert.Single(_logger.ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name == nameof(ILogger.Log))
            .Select(call => call.GetArguments()[2])
            .OfType<IReadOnlyList<KeyValuePair<string, object?>>>(),
            state => state.Any(item => item.Key == "Created"));
        Assert.Contains(summary, item => item.Key == "Created" && Equals(item.Value, 4));
        Assert.Contains(summary, item => item.Key == "Updated" && Equals(item.Value, 2));
        Assert.Contains(summary, item => item.Key == "Failed" && Equals(item.Value, 1));
        Assert.Contains(summary, item => item.Key == "Status" &&
            Equals(item.Value, cancelled ? "Cancelled" : RunStatus.Aborted));
        Assert.Contains(summary, item => item.Key == "CountsScope" && Equals(item.Value, "ConfirmedOperations"));
    }

    [Fact]
    public async Task RunAsync_UsesDifferentRunIdScopesForSuccessiveRuns()
    {
        var sut = CreateSut();

        await sut.RunAsync(CancellationToken.None);
        await sut.RunAsync(CancellationToken.None);

        var ids = _logger.ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name == nameof(ILogger.BeginScope))
            .Select(call => call.GetArguments()[0])
            .OfType<IEnumerable<KeyValuePair<string, object>>>()
            .SelectMany(scope => scope.Where(property => property.Key == "RunId"))
            .Select(property => property.Value.ToString())
            .ToArray();
        Assert.Equal(2, ids.Length);
        Assert.All(ids, id => Assert.False(string.IsNullOrWhiteSpace(id)));
        Assert.NotEqual(ids[0], ids[1]);
    }

    [Fact]
    public async Task RunAsync_WhenAllPhasesEnabledAndSucceed_ReturnsSuccessResultWithAllPhases()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var result = await sut.RunAsync(CancellationToken.None);

        // Assert
        Assert.Equal(RunStatus.Success, result.Status);
        Assert.Equal(5, result.Phases.Count);
        Assert.True(result.FinishedAt >= result.StartedAt);

        await _phaseExecutor.Received(1).ExecuteAsync(EntityKind.ConceptDescription, Arg.Any<CancellationToken>());
        await _phaseExecutor.Received(1).ExecuteAsync(EntityKind.Submodel, Arg.Any<CancellationToken>());
        await _phaseExecutor.Received(1).ExecuteAsync(EntityKind.SubmodelDescriptor, Arg.Any<CancellationToken>());
        await _phaseExecutor.Received(1).ExecuteAsync(EntityKind.Shell, Arg.Any<CancellationToken>());
        await _phaseExecutor.Received(1).ExecuteAsync(EntityKind.ShellDescriptor, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunAsync_ExecutesPhasesInStrictDependencyOrder()
    {
        // Arrange
        var sut = CreateSut();
        var executedKinds = new List<EntityKind>();

        _phaseExecutor.ExecuteAsync(Arg.Any<EntityKind>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var kind = callInfo.Arg<EntityKind>();
                executedKinds.Add(kind);
                return Task.FromResult(new PhaseResult(kind, 1, 0, 0, 0, 0));
            });

        // Act
        var result = await sut.RunAsync(CancellationToken.None);

        // Assert
        Assert.Equal(
            new[]
            {
                EntityKind.ConceptDescription,
                EntityKind.Submodel,
                EntityKind.SubmodelDescriptor,
                EntityKind.Shell,
                EntityKind.ShellDescriptor
            },
            executedKinds);
    }

    [Fact]
    public async Task RunAsync_ExecutesDeletionPassInReverseDependencyOrder()
    {
        // Arrange
        var sut = CreateSut();
        var deletedKinds = new List<EntityKind>();
        _phaseExecutor.ExecuteDeletionsAsync(Arg.Any<EntityKind>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var kind = callInfo.Arg<EntityKind>();
                deletedKinds.Add(kind);
                return Task.FromResult(PhaseResult.Empty(kind));
            });

        // Act
        await sut.RunAsync(CancellationToken.None);

        // Assert
        Assert.Equal(
            new[]
            {
                EntityKind.ShellDescriptor,
                EntityKind.Shell,
                EntityKind.SubmodelDescriptor,
                EntityKind.Submodel,
                EntityKind.ConceptDescription
            },
            deletedKinds);
    }

    [Fact]
    public async Task RunAsync_CompletesForwardPassBeforeStartingDeletionPass()
    {
        // Arrange
        var sut = CreateSut();
        var executions = new List<string>();
        _phaseExecutor.ExecuteAsync(Arg.Any<EntityKind>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var kind = callInfo.Arg<EntityKind>();
                executions.Add($"forward:{kind}");
                return Task.FromResult(PhaseResult.Empty(kind));
            });
        _phaseExecutor.ExecuteDeletionsAsync(Arg.Any<EntityKind>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var kind = callInfo.Arg<EntityKind>();
                executions.Add($"delete:{kind}");
                return Task.FromResult(PhaseResult.Empty(kind));
            });

        // Act
        await sut.RunAsync(CancellationToken.None);

        // Assert
        Assert.All(executions.Take(5), execution => Assert.StartsWith("forward:", execution));
        Assert.All(executions.Skip(5), execution => Assert.StartsWith("delete:", execution));
    }

    [Fact]
    public async Task RunAsync_WhenPhaseHasFailures_SetsStatusToPartialFailureAndContinuesRemainingPhases()
    {
        // Arrange
        var sut = CreateSut();
        _phaseExecutor.ExecuteAsync(EntityKind.Submodel, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new PhaseResult(EntityKind.Submodel, 1, 0, 0, 0, 1))); // failed = 1

        // Act
        var result = await sut.RunAsync(CancellationToken.None);

        // Assert
        Assert.Equal(RunStatus.PartialFailure, result.Status);
        Assert.Equal(5, result.Phases.Count);
        await _phaseExecutor.Received(1).ExecuteAsync(EntityKind.Shell, Arg.Any<CancellationToken>());
        await _phaseExecutor.Received(1).ExecuteAsync(EntityKind.ShellDescriptor, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunAsync_WhenAllEntityOperationsFail_ReturnsFullFailure()
    {
        // Arrange
        _phaseExecutor.ExecuteAsync(Arg.Any<EntityKind>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var kind = callInfo.Arg<EntityKind>();
                return Task.FromResult(new PhaseResult(kind, 0, 0, 0, 0, 1));
            });
        var sut = CreateSut();

        // Act
        var result = await sut.RunAsync(CancellationToken.None);

        // Assert
        Assert.Equal(RunStatus.FullFailure, result.Status);
        Assert.Equal(5, result.Phases.Sum(phase => phase.Failed));
        Assert.Equal(0, result.Phases.Sum(phase => phase.Created + phase.Updated + phase.Deleted));
    }

    [Fact]
    public async Task RunAsync_WhenOnlyDeletionOperationsFail_ReturnsPartialFailure()
    {
        // Arrange
        _phaseExecutor.ExecuteDeletionsAsync(Arg.Any<EntityKind>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var kind = callInfo.Arg<EntityKind>();
                return Task.FromResult(new PhaseResult(kind, 0, 0, 0, 0, 1));
            });
        var sut = CreateSut();

        // Act
        var result = await sut.RunAsync(CancellationToken.None);

        // Assert
        Assert.Equal(RunStatus.PartialFailure, result.Status);
        Assert.Equal(5, result.Phases.Sum(phase => phase.Created));
        Assert.Equal(5, result.Phases.Sum(phase => phase.Failed));
    }

    [Fact]
    public async Task RunAsync_WhenSourceUnavailableExceptionThrown_AbortsRemainingPhases()
    {
        // Arrange
        var sut = CreateSut();
        _phaseExecutor.ExecuteAsync(EntityKind.Submodel, Arg.Any<CancellationToken>())
            .Returns<Task<PhaseResult>>(_ => throw new SourceUnavailableException("Source down"));

        // Act
        var result = await sut.RunAsync(CancellationToken.None);

        // Assert
        Assert.Equal(RunStatus.Aborted, result.Status);
        Assert.Single(result.Phases); // Only ConceptDescription executed
        Assert.Equal(EntityKind.ConceptDescription, result.Phases[0].Kind);

        await _phaseExecutor.DidNotReceive().ExecuteAsync(EntityKind.SubmodelDescriptor, Arg.Any<CancellationToken>());
        await _phaseExecutor.DidNotReceive().ExecuteAsync(EntityKind.Shell, Arg.Any<CancellationToken>());
        await _phaseExecutor.DidNotReceive().ExecuteAsync(EntityKind.ShellDescriptor, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunAsync_WhenUnexpectedExceptionThrown_AbortsRemainingPhases()
    {
        // Arrange
        var sut = CreateSut();
        _phaseExecutor.ExecuteAsync(EntityKind.ConceptDescription, Arg.Any<CancellationToken>())
            .Returns<Task<PhaseResult>>(_ => throw new InvalidOperationException("Unexpected error"));

        // Act
        var result = await sut.RunAsync(CancellationToken.None);

        // Assert
        Assert.Equal(RunStatus.Aborted, result.Status);
        Assert.Empty(result.Phases);

        await _phaseExecutor.DidNotReceive().ExecuteAsync(EntityKind.Submodel, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunAsync_WhenOperationCanceledExceptionThrown_RethrowsWithPhaseInfo()
    {
        // Arrange
        var sut = CreateSut();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        _phaseExecutor.ExecuteAsync(EntityKind.Submodel, Arg.Any<CancellationToken>())
            .Returns<Task<PhaseResult>>(_ => throw new OperationCanceledException(cts.Token));

        // Act & Assert
        var ex = await Assert.ThrowsAsync<OperationCanceledException>(() => sut.RunAsync(CancellationToken.None));
        Assert.Contains("Submodel", ex.Message);
    }

    [Fact]
    public async Task RunAsync_WhenPreCancelled_ThrowsOperationCanceledException()
    {
        // Arrange
        var sut = CreateSut();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        // Act & Assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sut.RunAsync(cts.Token));
        await _phaseExecutor.DidNotReceive().ExecuteAsync(Arg.Any<EntityKind>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(EntityKind.ConceptDescription, false, true)]
    [InlineData(EntityKind.ConceptDescription, true, false)]
    [InlineData(EntityKind.Submodel, false, true)]
    [InlineData(EntityKind.Submodel, true, false)]
    [InlineData(EntityKind.SubmodelDescriptor, false, true)]
    [InlineData(EntityKind.SubmodelDescriptor, true, false)]
    [InlineData(EntityKind.Shell, false, true)]
    [InlineData(EntityKind.Shell, true, false)]
    [InlineData(EntityKind.ShellDescriptor, false, true)]
    [InlineData(EntityKind.ShellDescriptor, true, false)]
    public async Task RunAsync_WhenSourceEnablementChanges_ControlsBothPassesRegardlessOfTargetFlag(
        EntityKind kindToDisable, bool sourceEnabled, bool targetEnabled)
    {
        // Arrange
        SetPhaseEnabled(kindToDisable, sourceEnabled, targetEnabled);
        var sut = CreateSut();

        // Act
        var result = await sut.RunAsync(CancellationToken.None);

        // Assert
        Assert.Equal(RunStatus.Success, result.Status);
        Assert.Equal(sourceEnabled ? 5 : 4, result.Phases.Count);
        Assert.Equal(sourceEnabled, result.Phases.Any(phase => phase.Kind == kindToDisable));
        await _phaseExecutor.Received(sourceEnabled ? 1 : 0).ExecuteAsync(kindToDisable, Arg.Any<CancellationToken>());
        await _phaseExecutor.Received(sourceEnabled ? 1 : 0).ExecuteDeletionsAsync(kindToDisable, Arg.Any<CancellationToken>());
    }

    private void SetPhaseEnabled(EntityKind kind, bool sourceEnabled, bool targetEnabled)
    {
        switch (kind)
        {
            case EntityKind.ConceptDescription:
                _configValue.Sources.ConceptDescriptions.Enabled = sourceEnabled;
                _configValue.Targets.ConceptDescriptions.Enabled = targetEnabled;
                break;
            case EntityKind.Submodel:
                _configValue.Sources.Submodels.Enabled = sourceEnabled;
                _configValue.Targets.Submodels.Enabled = targetEnabled;
                break;
            case EntityKind.SubmodelDescriptor:
                _configValue.Sources.SubmodelDescriptors.Enabled = sourceEnabled;
                _configValue.Targets.SubmodelDescriptors.Enabled = targetEnabled;
                break;
            case EntityKind.Shell:
                _configValue.Sources.Shells.Enabled = sourceEnabled;
                _configValue.Targets.Shells.Enabled = targetEnabled;
                break;
            case EntityKind.ShellDescriptor:
                _configValue.Sources.ShellDescriptors.Enabled = sourceEnabled;
                _configValue.Targets.ShellDescriptors.Enabled = targetEnabled;
                break;
        }
    }
}
