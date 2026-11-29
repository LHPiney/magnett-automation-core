using System;
using System.Threading.Tasks;
using Magnett.Automation.Core.Contexts;
using Magnett.Automation.Core.Events;
using Magnett.Automation.Core.IntegrationTest.WorkFlows.SagaPattern.Definitions.States;

namespace Magnett.Automation.Core.IntegrationTest.WorkFlows.SagaPattern.Definitions.Entities;

public class Payment
{
    private IEventBus? _eventBus;

    public Guid Id { get; private set; }
    public double Amount { get; private set; }
    public PaymentState State { get; private set; } = null!;

    private Payment()
    {
    }

    private Payment(double amount, IEventBus eventBus)
    {
        Id = Guid.NewGuid();
        Amount = amount;
        
        _eventBus = eventBus ?? throw new ArgumentNullException(nameof(eventBus));
    }

    private async Task<Payment> InitStateMachineAsync()
    {
        if (_eventBus != null)
        {
            State = await PaymentState.CreateAsync(_eventBus);
        }

        return this;
    }
     
    public bool IsPreAuthorized()
    {
        return State?.Current.Equals(PaymentDefinition.Status.PreAuthorized) ?? false;
    }
    
    public async Task<Payment> Confirm()
    {
        if (State != null)
        {
            await State.DispatchAsync(PaymentDefinition.Action.Confirm);
        }

        return this;
    }
    
    public async Task<Payment> Rollback()
    {
        if (State != null)
        {
            await State.DispatchAsync(PaymentDefinition.Action.Cancel);
        }
        
        return this;
    }
    
    public async Task<Payment> Cancel()
    {
        if (State != null)
        {
            await State.DispatchAsync(PaymentDefinition.Action.Cancel);
        }

        return this;
    }

    public async Task<Payment> PreAuthorize()
    {
        if (State != null)
        {
            await State.DispatchAsync(PaymentDefinition.Action.PreAuthorize);
        }

        return this;
    }
    
    public static async Task<Payment> CreateAsync(double amount, IEventBus eventBus)
    {
        return await new Payment(amount, eventBus)
            .InitStateMachineAsync();
    }

}