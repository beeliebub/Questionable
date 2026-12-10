// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @eternalwaitt

using Questionable.Controller;
using Questionable.Controller.Steps;
using Questionable.Controller.Steps.Interactions;
using Questionable.Controller.Steps.Shared;
using Questionable.External;
using Questionable.Model.Questing;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class WaitAtEndTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WaitDelay_UsesConfiguredDamageInterruption(bool interruptOnDamage)
    {
        WaitAtEnd.WaitDelay task = new() { InterruptOnDamage = interruptOnDamage };
        WaitAtEnd.WaitDelayExecutor executor = new();

        Assert.True(executor.Start(task));
        Assert.Equal(interruptOnDamage, executor.ShouldInterruptOnDamage());
    }

    [Fact]
    public void QuestQueue_DefersDutyThatWouldOpenDutyFinder()
    {
        QuestStep step = new() { InteractionType = EInteractionType.Duty };
        ITask[] tasks = [new Duty.OpenDutyFinderTask(1), new WaitAtEnd.EndAutomation()];

        Assert.NotNull(QuestController.GetManualQueueStepReason(step, tasks));
    }

    [Fact]
    public void QuestQueue_DoesNotDeferAnAutomatedDuty()
    {
        QuestStep step = new() { InteractionType = EInteractionType.Duty };
        ITask[] tasks =
        [
            new Duty.StartAutoDutyTask(1, AutoDutyIpc.DutyMode.Support),
            new Duty.WaitAutoDutyTask(1),
            new WaitAtEnd.WaitNextStepOrSequence()
        ];

        Assert.Null(QuestController.GetManualQueueStepReason(step, tasks));
    }

    [Theory]
    [InlineData(EInteractionType.Instruction)]
    [InlineData(EInteractionType.Snipe)]
    [InlineData(EInteractionType.WaitForManualProgress)]
    public void QuestQueue_DefersManualStepsThatWouldWaitIndefinitely(EInteractionType interactionType)
    {
        QuestStep step = new() { InteractionType = interactionType };

        Assert.NotNull(QuestController.GetManualQueueStepReason(step, [new WaitAtEnd.WaitNextStepOrSequence()]));
        Assert.Null(QuestController.GetManualQueueStepReason(step, [new WaitAtEnd.WaitDelay()]));
    }
}
