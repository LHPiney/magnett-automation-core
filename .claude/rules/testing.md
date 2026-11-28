# Testing

Scope: `test/**`.

## Structure
- Unit tests in `test/Magnett.Automation.Core.UnitTest` and `test/Magnett.Automation.Server.UnitTest`, mirroring the source folder.
- Integration tests in `test/Magnett.Automation.Core.IntegrationTest`, for behaviour that crosses modules.
- Framework: xUnit with Moq. Reuse the fakes in `Events/Fakes/` and `Fakes/` before creating new ones.

## Naming
- Test class: `<ClassUnderTest>Test`.
- Test method: `Method_Scenario_ExpectedResult`, for example `Start_WhenFlowAlreadyFinished_ThrowsInvalidOperationException`.
- A test name must read as the requirement it proves. Reference the AC ID in a comment when the link is not obvious.

## Coverage of behaviour
- Every acceptance criterion has at least one test.
- Every public method that can fail has a test for the failure path.
- Tests are deterministic: no sleeps, no wall-clock assertions, no shared static state.

## Quality
- One behaviour per test. Arrange, act and assert are visibly separate.
- Do not test private members directly. Test through the public contract.
- Do not weaken or delete an existing test to make a change pass. Explain the change in the pull request if a test is genuinely wrong.

## Targets
- Tests run on net10.0 and net11.0.
- Maintain coverage above 80%. A drop must be justified in the pull request.
