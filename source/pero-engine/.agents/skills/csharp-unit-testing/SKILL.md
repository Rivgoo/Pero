---
name: csharp-unit-testing
description: >-
  Standardized unit testing guide for modern C# and web applications using .NET 11, xUnit 2.9.3, Moq (Strict), and FluentAssertions 8. Use whenever creating, organizing, naming, or maintaining unit test projects, test classes, mocks, test data builders, or assertions. Enforces strict unit vs integration test separation and the MethodUnderTest_Scenario_ExpectedBehavior convention. Do NOT use for Unity game development or Unity Test Framework (a dedicated Unity plugin will be used for games).
---

> [!IMPORTANT]
> **Scope & Target Platform:** This skill is strictly intended for modern .NET applications (ASP.NET Core, backend APIs, web services) using xUnit 2.9.3, Moq Strict, and FluentAssertions 8.
> **DO NOT USE FOR UNITY:** Do not apply these guidelines to Unity game projects or Unity Test Framework / NUnit. A dedicated Unity plugin will be provided separately for game code.
# Unit Testing Instruction Set for AI Agents
### C# / ASP.NET 11 / xUnit (2.9.3) / Moq / FluentAssertions 8

**Status:** Final, standardized. This document is the binding instruction set the agent must follow when writing, organizing, naming, and maintaining unit tests in this codebase. Where the research phase identified multiple valid options, a single option has been selected below — the agent must not improvise alternatives unless this document is explicitly updated.

---

## 0. Locked-In Project Decisions

These decisions are final and apply to every test the agent writes:

| # | Topic | Decision |
|---|-------|----------|
| 1 | Assertion library | **FluentAssertions 8.x** |
| 2 | Test naming convention | **`MethodUnderTest_Scenario_ExpectedBehavior`** |
| 3 | Mock strictness | **`MockBehavior.Strict`** by default |
| 4 | Coverage thresholds | **None mandated** — coverage is informational only, never gated |
| 5 | Test runner / project scaffolding | **Use the Visual Studio default xUnit test project template as-is** — do not modify `OutputType`, target framework, runner packages (MTP vs VSTest), or other scaffold settings |
| 6 | Unit vs. integration separation | **Separated at the project level.** Every test project has one declared purpose (unit or integration); a single project never mixes bot

---

## 1. Scope and Toolchain

- **Test framework:** xUnit (`xunit` `2.9.3`, `xunit.runner.visualstudio` `4.0.1`, `Microsoft.NET.Test.Sdk` `18.12.0`), centrally managed in `Directory.Packages.props`.
- **Mocking:** Moq, `MockBehavior.Strict` by default (see Section 6).
- **Assertions:** FluentAssertions 8.x exclusively. Do not use `Assert.*` from xUnit's own assertion library except where FluentAssertions has no equivalent (rare — flag it in a PR comment rather than silently mixing styles).
- **Target framework:** `.NET 11` (`net11.0`).
- **Async lifecycle:** Under xUnit `2.9.3`, `IAsyncLifetime.InitializeAsync()` and `DisposeAsync()` return `Task`.

---

## 2. Project & Solution Structure

### 2.1 One test project = one test type

Every test project has a single, declared purpose. Never mix unit and integration tests in the same project.

```
✅ DO
MyApp.Orders.UnitTests/          <- only unit tests
MyApp.Orders.IntegrationTests/   <- only integration tests (WebApplicationFactory, real/containerized DB, etc.)

❌ DON'T
MyApp.Orders.Tests/
  ├── OrderServiceTests.cs        (unit)
  └── OrderApiIntegrationTests.cs (integration, uses WebApplicationFactory)
```

If a test exercises the database, the filesystem, network, the HTTP pipeline (`WebApplicationFactory`), or any out-of-process dependency in real (or containerized) form, it is an **integration test** and belongs in the `*.IntegrationTests` project — never in a unit test project, regardless of how the test happens to be written. This instruction set governs **unit tests only**; if asked to write something that exercises real infrastructure, the agent places it in the corresponding `*.IntegrationTests` project and may still apply the naming/AAA/assertion conventions from this document, but mocking rules (Section 6) do not apply there.

### 2.2 Naming the test project

```
<ProductionProjectName>.UnitTests
<ProductionProjectName>.IntegrationTests
```

Example: production project `MyApp.Application` → `MyApp.Application.UnitTests`.

### 2.3 Folder structure mirrors production code

The test project's folder structure mirrors the corresponding production project 1:1.

```
✅ DO
Production:  MyApp.Application/Services/OrderService.cs
Test:        MyApp.Application.UnitTests/Services/OrderServiceTests.cs

❌ DON'T
Test:        MyApp.Application.UnitTests/AllServiceTests/OrderServiceTests.cs
             (flattened or reorganized structure that no longer maps 1:1)
```

### 2.4 Shared test infrastructure

Reusable test builders, fakes, and custom assertion extensions live in a dedicated shared project (e.g., `MyApp.TestCommon`), referenced by the unit and integration test projects. Never duplicate a builder or fake implementation across multiple test projects.

---

## 3. Test Class Naming

One test class per production class under test, suffixed `Tests`.

```
✅ DO
public class OrderService { ... }
public class OrderServiceTests { ... }

❌ DON'T
public class OrderServiceTest { ... }      // missing 's'
public class TestOrderService { ... }      // wrong order/prefix style
public class OrderServiceUnitTests { ... } // redundant "Unit" — the project name already says so
```

If a production class is large enough that one test class becomes unwieldy (rule of thumb: routinely scrolling past ~600–800 lines, or the class under test itself has clearly separable responsibility groups), split by method-under-test using nested classes inside the same file, not separate top-level classes:

```csharp
public class OrderServiceTests
{
    public class CreateOrder
    {
        [Fact]
        public void CreateOrder_WithValidInput_ReturnsCreatedOrder() { ... }
    }

    public class CancelOrder
    {
        [Fact]
        public void CancelOrder_WhenAlreadyShipped_ThrowsInvalidOperationException() { ... }
    }
}
```

---

## 4. Test Method Naming — `MethodUnderTest_Scenario_ExpectedBehavior`

This is the **only** naming convention to use. Every part is mandatory.

```
<MethodUnderTest>_<Scenario>_<ExpectedBehavior>
```

- **MethodUnderTest** — exact name of the public method/operation being tested.
- **Scenario** — the specific condition/input/state that distinguishes this test from siblings testing the same method.
- **ExpectedBehavior** — the observable outcome: a return value, a thrown exception, a state change, or an interaction with a collaborator.

```
✅ DO
Withdraw_WhenBalanceInsufficient_ThrowsInsufficientFundsException
Withdraw_WhenBalanceSufficient_DecreasesBalanceByAmount
CreateOrder_WithValidInput_ReturnsCreatedOrderWithGeneratedId
CreateOrder_WithEmptyLineItems_ThrowsArgumentException
GetUserById_WhenUserDoesNotExist_ReturnsNull
GetUserById_WhenUserExists_ReturnsMatchingUser

❌ DON'T
Test1
OrderServiceTest_Works
CreateOrder_Test
Should_Throw_When_Balance_Is_Insufficient        // wrong template
WithdrawTest_NegativeAmount                      // missing expected-behavior segment, vague scenario
```

Rules:
- Use `PascalCase` for each readable word inside the three segments; segments themselves are separated by single underscores (exactly two underscores total per name — three segments).
- The name must make the test's intent fully understandable **without reading the test body**.
- Never reuse the same full name twice in one class, even across nested classes with different scope (names must stay unambiguous when read in a flat test-explorer list).
- For `[Theory]` methods, name the method after the category of scenario being varied; xUnit displays the actual parameter values per-case automatically — do not try to enumerate all input values in the method name.

```
✅ DO
[Theory]
[InlineData(0)]
[InlineData(-1)]
[InlineData(-1000)]
public void Withdraw_WithNonPositiveAmount_ThrowsArgumentOutOfRangeException(decimal amount) { ... }
```

---

## 5. Test Structure — Arrange-Act-Assert (AAA)

Every test body is split into three explicitly commented sections, in this exact order. No setup/configuration code after `// Act`, no further actions after `// Assert` begins.

```csharp
[Fact]
public void Withdraw_WhenBalanceInsufficient_ThrowsInsufficientFundsException()
{
    // Arrange
    var account = new AccountBuilder()
        .WithBalance(50m)
        .Build();

    // Act
    var act = () => account.Withdraw(100m);

    // Assert
    act.Should().Throw<InsufficientFundsException>()
        .WithMessage("*insufficient funds*");
}
```

```
✅ DO
- Exactly one "Act" statement/expression wherever feasible.
- Comments present even when sections are visually separated by blank lines —
  this is mandatory for consistency across an AI-generated suite, not optional polish.

❌ DON'T
[Fact]
public void Withdraw_WhenBalanceInsufficient_ThrowsInsufficientFundsException()
{
    var account = new AccountBuilder().WithBalance(50m).Build();
    Action act = () => account.Withdraw(100m);
    act.Should().Throw<InsufficientFundsException>();
    account.Balance.Should().Be(50m); // unrelated second concern bolted onto the same test
}
```

If a second concern genuinely needs verifying (e.g., balance remained unchanged after a failed withdrawal), it becomes its own test:

```csharp
[Fact]
public void Withdraw_WhenBalanceInsufficient_DoesNotChangeBalance()
{
    // Arrange
    var account = new AccountBuilder().WithBalance(50m).Build();

    // Act
    var act = () => account.Withdraw(100m);
    act();
    try { } catch { /* exception already covered by a dedicated test */ }

    // Assert
    account.Balance.Should().Be(50m);
}
```

(In practice, prefer restructuring the Act so the exception is caught cleanly — the point illustrated is **test separation by concern**, not the exact catch mechanics; see Section 7.4 for the correct exception-testing pattern.)

### 5.1 One reason to fail

Multiple FluentAssertions calls in the Assert section are acceptable **only** when they describe one logical outcome (e.g., several properties of one resulting object). They are not acceptable when they describe two unrelated behaviors — split into two tests instead.

```
✅ DO  — multiple assertions, one outcome
result.Should().NotBeNull();
result!.Status.Should().Be(OrderStatus.Created);
result.Id.Should().NotBeEmpty();

❌ DON'T — multiple assertions, two outcomes that belong in separate tests
result.Status.Should().Be(OrderStatus.Created);
_emailServiceMock.Verify(s => s.SendAsync(It.IsAny<Email>()), Times.Once);
// "order creation result" and "email was sent" are two different behaviors —
// write CreateOrder_..._ReturnsCreatedOrder and CreateOrder_..._SendsConfirmationEmail separately
```

---

## 6. Mocking with Moq — Strict by Default

### 6.1 Default behavior: `MockBehavior.Strict`

All mocks are created with `MockBehavior.Strict` unless a specific, documented exception is justified inline with a comment. Strict mode throws if any member is invoked without a matching `Setup`, which forces every interaction the SUT actually performs to be explicit and intentional.

```csharp
✅ DO
var repositoryMock = new Mock<IOrderRepository>(MockBehavior.Strict);
repositoryMock
    .Setup(r => r.GetByIdAsync(orderId))
    .ReturnsAsync(existingOrder);

❌ DON'T
var repositoryMock = new Mock<IOrderRepository>(); // defaults to Loose — not allowed without justification
```

If a project-wide base class/fixture creates mocks for you, ensure it passes `MockBehavior.Strict` explicitly rather than relying on Moq's default.

### 6.2 What to mock

Mock only direct collaborators that cross a boundary: repositories/data access, external HTTP clients, message buses, clock/time providers, file system abstractions, and other injected interfaces. Never mock:

```
❌ DON'T mock these
- The SUT itself
- DTOs / value objects / simple POCOs
- Concrete framework types you don't own without a wrapping abstraction
  (wrap them in an interface first, then mock the interface)
```

```
✅ DO
public interface IClock { DateTimeOffset UtcNow { get; } }
var clockMock = new Mock<IClock>(MockBehavior.Strict);
clockMock.Setup(c => c.UtcNow).Returns(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));

❌ DON'T
// SUT directly calls DateTimeOffset.UtcNow with no abstraction — untestable without faking the clock
```

### 6.3 Setup discipline

Set up only what the scenario needs. Prefer `It.IsAny<T>()` for arguments that are irrelevant to the scenario, and exact values/`It.Is<T>(predicate)` only when the specific argument is the point of the test.

```csharp
✅ DO
repositoryMock
    .Setup(r => r.SaveAsync(It.Is<Order>(o => o.Status == OrderStatus.Cancelled)))
    .ReturnsAsync(true);

❌ DON'T
repositoryMock
    .Setup(r => r.SaveAsync(It.Is<Order>(o =>
        o.Id == specificId &&
        o.CreatedAt == specificTimestamp &&
        o.CustomerName == "John Doe" &&
        o.Status == OrderStatus.Cancelled)))   // over-specified; most of these fields are irrelevant
    .ReturnsAsync(true);
```

### 6.4 Verifying interactions

`Verify` is reserved for asserting a **meaningful, contractual side effect** — not for re-confirming something already covered by a return-value assertion.

```csharp
✅ DO
// The point of this test IS that cancellation persists the new status.
repositoryMock.Verify(r => r.SaveAsync(It.Is<Order>(o => o.Status == OrderStatus.Cancelled)), Times.Once);

❌ DON'T
// Verifying every call "just in case" couples the test to implementation detail
// without adding meaningful coverage.
repositoryMock.Verify(r => r.GetByIdAsync(It.IsAny<Guid>()), Times.Once);
repositoryMock.Verify(r => r.SaveAsync(It.IsAny<Order>()), Times.Once);
clockMock.Verify(c => c.UtcNow, Times.AtLeastOnce);
```

Always use an explicit `Times` value (`Times.Once()`, `Times.Never()`, `Times.AtLeastOnce()`, etc.) — never rely on the implicit default.

### 6.5 Async members

```csharp
✅ DO
repositoryMock.Setup(r => r.GetByIdAsync(orderId)).ReturnsAsync(order);
repositoryMock.Setup(r => r.DeleteAsync(orderId)).ThrowsAsync(new NotFoundException());

❌ DON'T
repositoryMock.Setup(r => r.GetByIdAsync(orderId)).Returns(Task.FromResult(order));
```

### 6.6 Over-mocking is a design signal, not just a style issue

If a single test class routinely sets up more than ~3–4 mocks, flag it in a code comment or PR note rather than silently proceeding — it usually means the SUT has too many responsibilities. The agent should still write the test as required, but should surface this observation rather than treating heavy mocking as normal.

---

## 7. Assertions with FluentAssertions 8

### 7.1 General rule

Use FluentAssertions for every assertion in a unit test. Do not mix in xUnit's `Assert.*`.

```
✅ DO
result.Should().Be(expected);

❌ DON'T
Assert.Equal(expected, result);
```

### 7.2 Prefer semantic, purpose-built assertions

```csharp
✅ DO
actionResult.Should().BeOfType<NotFoundResult>();
orders.Should().ContainSingle(o => o.Status == OrderStatus.Pending);
total.Should().BeApproximately(19.99m, precision: 0.001m);

❌ DON'T
actionResult.GetType().Name.Should().Be("NotFoundResult");
orders.Count(o => o.Status == OrderStatus.Pending).Should().Be(1);
total.Should().Be(19.99m); // exact equality on a value derived from floating arithmetic
```

### 7.3 Object-graph comparisons

Use `BeEquivalentTo` for comparing whole objects/collections, and explicitly exclude non-deterministic members (timestamps, generated IDs) instead of avoiding the comparison altogether.

```csharp
✅ DO
result.Should().BeEquivalentTo(expectedOrder, options => options
    .Excluding(o => o.Id)
    .Excluding(o => o.CreatedAt));

❌ DON'T
result.Id.Should().NotBeEmpty();
result.CustomerName.Should().Be(expectedOrder.CustomerName);
result.Status.Should().Be(expectedOrder.Status);
result.Total.Should().Be(expectedOrder.Total);
// ... five more lines manually re-deriving what BeEquivalentTo already does, with worse failure messages
```

### 7.4 Exception testing

Always use FluentAssertions' dedicated exception API — never a manual try/catch with a flag.

```csharp
✅ DO
[Fact]
public void Withdraw_WhenBalanceInsufficient_ThrowsInsufficientFundsException()
{
    // Arrange
    var account = new AccountBuilder().WithBalance(50m).Build();

    // Act
    var act = () => account.Withdraw(100m);

    // Assert
    act.Should().Throw<InsufficientFundsException>()
        .WithMessage("*insufficient funds*");
}

✅ DO (async)
[Fact]
public async Task DeleteAsync_WhenOrderNotFound_ThrowsNotFoundException()
{
    // Arrange
    var repositoryMock = new Mock<IOrderRepository>(MockBehavior.Strict);
    repositoryMock.Setup(r => r.GetByIdAsync(_missingId)).ReturnsAsync((Order?)null);
    var sut = new OrderService(repositoryMock.Object);

    // Act
    var act = async () => await sut.DeleteAsync(_missingId);

    // Assert
    await act.Should().ThrowAsync<NotFoundException>();
}

❌ DON'T
[Fact]
public void Withdraw_WhenBalanceInsufficient_ThrowsInsufficientFundsException()
{
    var account = new AccountBuilder().WithBalance(50m).Build();
    var threw = false;
    try
    {
        account.Withdraw(100m);
    }
    catch (InsufficientFundsException)
    {
        threw = true;
    }
    threw.Should().BeTrue();
}
```

### 7.5 Avoid asserting third-party exception message text verbatim

```
✅ DO
act.Should().Throw<DbUpdateException>();

⚠️ Acceptable only when the message is owned by your own code
act.Should().Throw<InsufficientFundsException>().WithMessage("*insufficient funds*");

❌ DON'T
act.Should().Throw<DbUpdateException>().WithMessage("An error occurred while saving the entity changes...");
// brittle: breaks on every EF Core upgrade
```

### 7.6 No control-flow logic inside assertions or test bodies

```
✅ DO
[Theory]
[InlineData(-1)]
[InlineData(0)]
public void Withdraw_WithNonPositiveAmount_ThrowsArgumentOutOfRangeException(decimal amount)
{
    // Arrange
    var account = new AccountBuilder().WithBalance(100m).Build();

    // Act
    var act = () => account.Withdraw(amount);

    // Assert
    act.Should().Throw<ArgumentOutOfRangeException>();
}

❌ DON'T
[Fact]
public void Withdraw_WithNonPositiveAmount_ThrowsArgumentOutOfRangeException()
{
    var account = new AccountBuilder().WithBalance(100m).Build();
    foreach (var amount in new[] { -1m, 0m })
    {
        var act = () => account.Withdraw(amount);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
```

---

## 8. Test Data Strategy

### 8.1 Use builders, not ad-hoc object literals scattered with magic values

Every test entity that has more than a couple of constructor/init parameters gets a fluent builder in the shared test project (Section 2.4).

```csharp
✅ DO
public class OrderBuilder
{
    private OrderStatus _status = OrderStatus.Pending;
    private List<OrderLine> _lines = new() { new OrderLine("SKU-1", 1) };

    public OrderBuilder WithStatus(OrderStatus status) { _status = status; return this; }
    public OrderBuilder WithLines(params OrderLine[] lines) { _lines = lines.ToList(); return this; }

    public Order Build() => new(_status, _lines);
}

// In the test:
var order = new OrderBuilder().WithStatus(OrderStatus.Cancelled).Build();

❌ DON'T
var order = new Order(OrderStatus.Cancelled, new List<OrderLine>
{
    new OrderLine("SKU-1", 1),
    new OrderLine("SKU-2", 3),
    new OrderLine("SKU-3", 7) // irrelevant to the scenario, copy-pasted from another test, obscures intent
});
```

### 8.2 Only specify what the scenario cares about

Builder defaults supply everything irrelevant; the test overrides only what matters to that specific scenario.

### 8.3 No shared mutable test data across tests

Never use a `static` field or class-level mutable instance reused (and potentially mutated) across multiple test methods.

```
❌ DON'T
private static readonly Order _sharedOrder = new OrderBuilder().Build(); // mutated by one test, breaks another
```

Each test builds its own data from a builder, or a fixture provides a **fresh** instance per test via constructor injection (`IClassFixture<T>` instances are still shared per class — be deliberate; default to per-test construction unless the cost of setup genuinely requires sharing).

### 8.4 Theory data

`[InlineData]` for small primitive sets; `[MemberData]` for complex objects, defined as a `static` member colocated with the test class.

```csharp
✅ DO
public static TheoryData<decimal, decimal> WithdrawalScenarios => new()
{
    { 100m, 50m },
    { 200m, 199.99m },
};

[Theory]
[MemberData(nameof(WithdrawalScenarios))]
public void Withdraw_WhenAmountExceedsBalance_ThrowsInsufficientFundsException(decimal balance, decimal amount)
{
    // Arrange
    var account = new AccountBuilder().WithBalance(balance).Build();

    // Act
    var act = () => account.Withdraw(amount);

    // Assert
    act.Should().Throw<InsufficientFundsException>();
}
```

---

## 9. Async Testing & xUnit 2.9.3 Mechanics

### 9.1 Async test methods

Test methods exercising async SUT members are themselves `async Task` (or `async ValueTask`). `async void` is never used — xUnit 2.9.3 fast-fails such tests at runtime.

```
✅ DO
public async Task GetByIdAsync_WhenFound_ReturnsOrder() { ... }

❌ DON'T
public async void GetByIdAsync_WhenFound_ReturnsOrder() { ... }
```

Never use `.Result` or `.Wait()` on a `Task` inside a test — always `await`.

### 9.2 Fixtures and shared context

- `IClassFixture<T>` — shared instance across all tests in one class.
- `ICollectionFixture<T>` + `[CollectionDefinition]` — shared instance across multiple classes; deliberately serializes those classes.
- Assembly-level fixtures (`[assembly: AssemblyFixture(typeof(MyFixture))]`) — used only when one expensive piece of context must be shared assembly-wide; this is rare in pure unit tests and far more common in integration test projects.
- Use `IAsyncLifetime` (`InitializeAsync` / `DisposeAsync`) for any async setup/teardown — constructors cannot be async.

```
✅ DO
public class OrderServiceTests : IAsyncLifetime
{
    private OrderService _sut = null!;

    public Task InitializeAsync()
    {
        _sut = new OrderService(/* strict mocks */);
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;
}
```

- Fixture classes are `public`, with either a public parameterless constructor or `IAsyncLifetime`. A non-public fixture class is a hard error to avoid — it fails silently.
- If a fixture implements both `IAsyncDisposable` and `IDisposable`, remember xUnit 2.9.3 calls only `DisposeAsync` — do not put required cleanup logic in `Dispose()` expecting it to also run.

### 9.3 Output and diagnostics

Use constructor-injected `ITestOutputHelper` for any diagnostic output a test needs to emit — never a static field, never bare `Console.WriteLine` (uncaptured by default in xUnit 2.9.3 unless `[assembly: CaptureConsole]` is set, which this project does not set per Section 0, decision 5).

```csharp
✅ DO
public class OrderServiceTests
{
    private readonly ITestOutputHelper _output;
    public OrderServiceTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void CreateOrder_WithValidInput_ReturnsCreatedOrder()
    {
        // Arrange ...
        _output.WriteLine($"Created order id: {result.Id}");
    }
}
```

Only emit output that helps explain a failure — do not log routine, non-diagnostic noise.

---

## 10. ASP.NET-Specific Unit Testing Boundaries

| Component | Unit-test approach |
|---|---|
| Controllers / minimal API handlers | Invoke the action/handler delegate directly with strict mocks for injected services; assert on the returned `IActionResult` / `Results<...>` type and payload. **Never** use `WebApplicationFactory` here — that belongs in `*.IntegrationTests`. |
| Application services / handlers (e.g., MediatR handlers) | Primary, highest-value unit-test target — pure logic, all dependencies injected and mocked. |
| Validators (FluentValidation / DataAnnotations) | Test directly against the validator and a constructed model; no HTTP layer involved. |
| Middleware | Invoke the middleware delegate directly with a fabricated `HttpContext` and a stub "next" delegate. |
| Repositories / EF Core data access | **Do not unit-test EF Core query translation by mocking `DbContext`/`DbSet`.** This belongs in `*.IntegrationTests` against a real or containerized provider. A repository's unit tests (if any) are limited to logic that does not depend on query translation. |

```
✅ DO — controller unit test
[Fact]
public async Task GetOrder_WhenNotFound_ReturnsNotFound()
{
    // Arrange
    var serviceMock = new Mock<IOrderService>(MockBehavior.Strict);
    serviceMock.Setup(s => s.GetByIdAsync(_missingId)).ReturnsAsync((OrderDto?)null);
    var sut = new OrdersController(serviceMock.Object);

    // Act
    var result = await sut.GetOrder(_missingId);

    // Assert
    result.Result.Should().BeOfType<NotFoundResult>();
}

❌ DON'T — this is an integration test mislabeled as a unit test
[Fact]
public async Task GetOrder_WhenNotFound_ReturnsNotFound()
{
    var factory = new WebApplicationFactory<Program>();
    var client = factory.CreateClient();
    var response = await client.GetAsync($"/orders/{_missingId}");
    response.StatusCode.Should().Be(HttpStatusCode.NotFound);
}
// belongs in MyApp.Orders.IntegrationTests, not in a unit test project
```

---

## 11. Anti-Patterns — Checklist

The agent actively avoids the following. Each row pairs the smell with the corrective pattern already defined above.

| Anti-pattern | Why it's wrong | Corrective pattern |
|---|---|---|
| Mystery Guest (test depends on invisible external state) | Hidden dependency makes failures unreproducible | Build all state explicitly in Arrange (Section 8) |
| Eager Test (one test, many unrelated assertions) | Failure doesn't pinpoint the broken behavior | One reason to fail (Section 5.1) |
| Assertion Roulette (many assertions, no way to tell which failed) | Slow debugging | Semantic FluentAssertions calls with clear failure output (Section 7) |
| Conditional logic / loops inside a test | The test itself is then untested code | Convert to `[Theory]` (Sections 4, 7.6, 8.4) |
| `Thread.Sleep` for timing | Flaky, slow | Inject a clock abstraction and mock it (Section 6.2) |
| Mocking concrete types, DTOs, or the SUT itself | Tests wiring, not behavior | Mock only boundary interfaces (Section 6.2) |
| Testing private members via reflection | Brittle to safe refactors | Test only through the public contract (Section 2.1, 10) |
| Copy-pasted test bodies differing only in literals | Duplication, maintenance burden | Convert to `[Theory]` with `[InlineData]`/`[MemberData]` (Sections 4, 8.4) |
| Hard-coded `DateTime.Now`/`DateTime.UtcNow` in SUT or test | Breaks repeatability | Inject and mock a clock abstraction (Section 6.2) |
| Order-dependent tests / shared mutable static fixtures | Breaks parallel/independent execution | No shared mutable test data (Section 8.3) |
| Unexplained `[Fact(Skip = "...")]` | Silent technical debt | Always provide the reason; track removal |
| Loose mocks by default | Hides unintended interactions | `MockBehavior.Strict` by default (Section 6.1) |
| Mixing unit and integration tests in one project | Slows down the fast feedback loop, blurs CI gating | One test type per project (Section 2.1) |

---

## 12. Documentation Conventions

- **No XML doc comments on test methods.** The `MethodUnderTest_Scenario_ExpectedBehavior` name plus AAA structure is the documentation. Reserve comments for non-obvious setup rationale only.
- **AAA comments (`// Arrange`, `// Act`, `// Assert`) are mandatory** in every test method, regardless of how visually obvious the separation is.
- **Regression tests reference their cause.** If a test guards against a previously fixed bug, name or comment it accordingly:

```csharp
✅ DO
// Regression test for issue #482: negative refund amounts silently created a credit instead of failing.
[Fact]
public void RefundOrder_WithNegativeAmount_ThrowsArgumentOutOfRangeException() { ... }
```

- **Test code is held to the same quality bar as production code.** No duplicated setup beyond what builders/fixtures already centralize; refactor test code alongside the production code it covers.

---

## 13. Maintenance Practices

- **Coverage is informational only.** Per the locked-in decision (Section 0, #4), the agent never gates work on a coverage percentage and never writes assertion-free tests purely to inflate coverage numbers. Every test must contain at least one meaningful FluentAssertions assertion (or `Verify` call) tied to its stated `ExpectedBehavior`.
- **Update tests in the same change set as the behavior they cover.** When production behavior intentionally changes, the corresponding test(s) are updated in the same PR/commit — never left red, never left silently stale.
- **Flaky tests are bugs in the test suite**, prioritized for a fix (almost always hidden shared state, an unmocked time dependency, or improper async handling), never silenced with a retry wrapper or `[Fact(Skip=...)]` without a tracked reason.
- **Dependency hygiene:** version bumps to xUnit, Moq, or FluentAssertions are treated as changes requiring a changelog/license check before merging — never an unattended patch-bump, given this exact ecosystem's history of licensing and telemetry changes.

---

## 14. Quick-Reference Checklist (apply to every test written)

- [ ] Test lives in the correct `*.UnitTests` or `*.IntegrationTests` project (Section 2.1) — never both behaviors in one project.
- [ ] Test class named `<ProductionClass>Tests`, in the mirrored folder path (Section 3).
- [ ] Test method named `MethodUnderTest_Scenario_ExpectedBehavior` (Section 4).
- [ ] Body structured as Arrange / Act / Assert with explicit comments (Section 5).
- [ ] One reason to fail — multiple assertions only if they describe one outcome (Section 5.1).
- [ ] All mocks created with `MockBehavior.Strict` (Section 6.1).
- [ ] Only boundary collaborators mocked; no DTOs, no SUT, no unwrapped framework types (Section 6.2).
- [ ] Setups use the minimum necessary argument specificity (Section 6.3).
- [ ] `Verify` used only for meaningful contractual interactions, with explicit `Times` (Section 6.4).
- [ ] All assertions via FluentAssertions 8.x; no xUnit `Assert.*` (Section 7).
- [ ] Exceptions tested via `Should().Throw<T>()` / `ThrowAsync<T>()`, not try/catch flags (Section 7.4).
- [ ] Test data built via a builder, with only scenario-relevant fields overridden (Section 8.1–8.2).
- [ ] No shared mutable static test data (Section 8.3).
- [ ] Async tests are `async Task`/`async ValueTask`, never `async void` (Section 9.1).
- [ ] No `Console.WriteLine`; `ITestOutputHelper` used for diagnostics if needed (Section 9.3).
- [ ] No coverage-driven, assertion-free filler tests (Section 13).
- [ ] No anti-pattern from the Section 11 checklist is present.
