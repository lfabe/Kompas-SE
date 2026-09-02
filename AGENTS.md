# Testing Policy

## Default Development Mode

The default mode is `DEVELOPMENT_FAST`.

Optimize the normal development loop for fast, targeted feedback while preserving correctness.

Do not run the complete regression suite, E2E suite, cross-browser suite, or full platform/version matrix during ordinary implementation unless a Full Test Trigger applies.

Do not run tests after every individual edit.

First make a coherent implementation batch, then validate the changed scope.

---

## Test Commands

When the repository provides these commands, prefer:

* `make test-fast` — fast tests for the current development loop;
* `make test-affected` — tests affected by the changed code;
* `make test-full` — complete validation suite.

If these commands do not exist, do not automatically substitute them with the complete test suite.

Instead:

1. inspect the repository's existing test scripts, CI configuration, and package/build configuration;
2. select the narrowest equivalent command that validates the changed behavior;
3. prefer test selection by package, module, file, test name, dependency graph, or changed scope;
4. never run the full suite merely because a fast or affected-test command is unavailable.

Do not create new test infrastructure unless the task requires it.

---

## Development Validation Loop

During ordinary development, validate in this order when applicable:

1. lint or format-check the changed scope;
2. typecheck or compile the changed scope;
3. run new or modified tests;
4. run tests directly related to the changed behavior;
5. run affected tests;
6. run critical smoke tests for the touched component.

Stop expanding the test scope once there is sufficient evidence that the changed behavior is correct.

Do not repeatedly rerun unchanged passing tests unless new code changes could affect them.

---

## Test Generation Policy

Before creating a new test:

1. inspect existing tests covering the changed behavior;
2. identify the distinct behavioral obligations introduced by the change;
3. prefer extending, parameterizing, or improving an existing test;
4. avoid creating separate tests for semantically equivalent input values;
5. verify that the proposed test adds information not already covered.

Default test budget per task:

* at most 2 new test cases per distinct changed behavior;
* at most 6 new test cases total;
* at most 2 new test files.

The budget is a default, not an absolute limit.

Exceed it only when required by a distinct:

* behavioral branch;
* public contract;
* security or permission invariant;
* reproduced regression;
* compatibility requirement;
* previously uncovered failure mode.

Before exceeding the budget, briefly explain why additional tests provide distinct coverage.

---

## Quality Requirement for New Tests

Every new test must provide at least one meaningful new signal.

A valid new test should do at least one of the following:

* cover an uncovered changed branch;
* reproduce a reported regression;
* validate a new public contract;
* validate an important boundary or failure condition;
* protect a critical invariant;
* detect a realistic failure that existing tests would miss;
* kill a surviving relevant mutant, when mutation testing is available.

Do not keep semantically duplicate tests.

Do not add tests solely to increase test counts or coverage percentages.

Do not rewrite correct production behavior merely to satisfy an incorrect or obsolete test.

If an existing test conflicts with the intended behavior, determine whether the implementation or the test is wrong before changing either.

---

## Test Scope Discipline

Prefer the smallest test scope capable of disproving the implementation.

For example, prefer:

specific test
→ test file
→ module/package tests
→ affected tests
→ subsystem tests
→ full suite

Move to a broader scope only when the narrower scope cannot provide sufficient confidence.

Avoid expensive E2E tests when the same behavior can be validated reliably at a lower level.

Avoid testing implementation details when observable behavior or public contracts can be tested instead.

---

## Full Test Triggers

Run the complete validation suite only when at least one of the following applies:

* production or release validation;
* migrations or schema changes;
* authentication, authorization, permissions, cryptography, or security-sensitive changes;
* dependency, compiler, language runtime, framework, or platform upgrades;
* shared core, framework, infrastructure, or foundational library changes with broad impact;
* build system or CI/CD changes that can affect the whole repository;
* public API or compatibility changes with broad consumers;
* impact analysis is unavailable or unreliable;
* targeted tests reveal unexpected cross-component failures;
* the user explicitly requests complete testing.

When a Full Test Trigger applies, use `make test-full` if available.

Otherwise use the repository's documented complete validation workflow.

---

## Failure Handling

When a test fails:

1. identify the failing test;
2. capture the first relevant error;
3. determine whether the failure is caused by:

   * the current change;
   * an existing repository failure;
   * environment or infrastructure;
   * flaky behavior;
   * an obsolete or incorrect test;
4. fix or investigate the root cause before broadening the test scope.

Do not repeatedly rerun a failing test without a concrete reason to expect a different result.

Do not hide, skip, disable, weaken, or delete a legitimate failing test merely to make validation pass.

If a failure is clearly unrelated to the current task, report it separately and continue with the narrowest validation that can still establish confidence in the current change.

---

## Output Policy

For successful validation, report only:

* the command that was run;
* the concise result summary.

Do not paste complete successful test, build, lint, or compiler logs.

For failures, report:

* failing test or command;
* first relevant error;
* concise root-cause evidence;
* relevant next action.

Avoid dumping large logs unless they are specifically needed for diagnosis.

---

## General Principle

Testing should maximize useful confidence per unit of execution time and context.

Prefer targeted evidence over exhaustive repetition during development.

Use exhaustive validation when the risk or scope of the change justifies it, not as the default implementation loop.
