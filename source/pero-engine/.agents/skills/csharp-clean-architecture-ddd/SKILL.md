---
name: csharp-clean-architecture-ddd
description: >-
  Architectural design and domain modeling guidance for modern C# (.NET Core+) applications and web services. Use when designing software architecture, choosing architectural patterns (Vertical Slice, Clean Architecture Onion, Modular Monolith), structuring solutions, defining Strategic or Tactical DDD elements (Aggregates, Entities, Value Objects, Domain Events), organizing CQRS handlers, or configuring architecture tests (NetArchTest). Do NOT use for Unity game development (a dedicated Unity plugin will be used for games).
---

> [!IMPORTANT]
> **Scope & Target Platform:** This skill is strictly intended for modern .NET applications (ASP.NET Core, cloud/web services, backend APIs, and enterprise .NET systems).
> **DO NOT USE FOR UNITY:** Do not apply these guidelines to Unity game projects. Unity has fundamentally different constraints (Mono/IL2CPP, garbage collection sensitivity, GameObject/Component lifecycle, and game loop architecture). A dedicated Unity plugin will be provided separately for game code.
# Clean Architecture & Domain-Driven Design (DDD) Skills Guide for C# (.NET Core+)

This document defines the definitive, non-negotiable architectural and domain-modeling standards for AI models generating, refactoring, and reviewing C# code. It synthesizes Robert C. Martin’s *Clean Architecture* and Eric Evans’s *Domain-Driven Design*, fully adapted to modern C# (.NET Core). Any rule can be broken, but you must provide a valid reason and notify the user.

---

## Architectural Decision Framework: Context Over Dogma

> **CRITICAL ARCHITECTURAL DIRECTIVE:**
> Do **NOT** blindly impose a monolithic 4-layer template (`Domain`, `Application`, `Infrastructure`, `Api`) on every solution. Architecture is **context-dependent**. The shape of the software must be dictated by the problem's scale, domain complexity, team topology, and operational characteristics.

### Architecture Style Selection Matrix

```
                          Domain Complexity
                                ▲
                                │
    Clean Architecture          │   Modular Monolith / Microservices
    (Vertical Slices inside     │   (Strict Strategic & Tactical DDD,
     Layered / Onion boundaries)│    Isolated Contexts, Event-Driven)
                                │
  ──────────────────────────────┼─────────────────────────────────► System Scale /
                                │                                   Team Size
    Minimal APIs + Simple CRUD  │   Vertical Slice Architecture
    (Transaction Script,        │   (CQRS via MediatR/Wolverine,
     Data-centric, No DDD)      │    Feature Folders, Pragmatic Slicing)
                                │
```

1. **Simple CRUD / Low Complexity Subdomains:**
   - Use **Transaction Script** or minimal vertical endpoints. Do not create Aggregate Roots, Repositories, or Domain Events for trivial record-shuffling.
2. **Medium-to-High Domain Complexity (Single Team):**
   - Use **Vertical Slice Architecture** or **Clean Architecture (Onion)** with feature folders. Organize code by Use Cases (Commands/Queries), keeping business logic insulated from frameworks.
3. **Enterprise-Scale / Multi-Context Systems (Multiple Teams):**
   - Use a **Modular Monolith** or **Microservices** aligned strictly with **Bounded Contexts**. Each Bounded Context manages its own domain model, persistence store, and internal architectural style.

---

## 1. Strategic Domain-Driven Design (`[STRAT]`)

### `[STRAT-01]` Bounded Contexts & Explicit Boundaries
A domain model is valid only within its specific **Bounded Context**. Never create a single, unified enterprise-wide model. Terms have precise meanings within their context.

- ❌ **INCORRECT (Unified Megamodel / False Cognate):**
```csharp
// Monolithic entity forced to serve Billing, Shipping, and Catalog contexts simultaneously
public class Product
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal Price { get; set; }                 // Billing concern
    public double WeightInKg { get; set; }              // Shipping concern
    public string SeoDescription { get; set; } = "";    // Catalog concern
    public int InventoryCount { get; set; }             // Warehouse concern
}
```

- ✅ **CORRECT (Context-Segregated Models):**
```csharp
// In Shipping Context
namespace Shipping.Domain.Shipments;
public sealed class ShippableItem(ItemId id, Weight weight) : Entity<ItemId>(id)
{
    public Weight Weight { get; } = weight;
}

// In Billing Context
namespace Billing.Domain.Invoices;
public sealed class BillableItem(ItemId id, Money unitPrice) : Entity<ItemId>(id)
{
    public Money UnitPrice { get; } = unitPrice;
}
```

---

### `[STRAT-02]` Ubiquitous Language
The language used in discussions with domain experts must be reflected **identically** in code. Do not use generic technical jargon (`Manager`, `Data`, `Processor`, `Row`) where a domain concept exists.

- ❌ **INCORRECT (CRUD / Technical Slang):**
```csharp
public class OrderManager
{
    public void UpdateStatus(OrderTable order, int statusCode)
    {
        order.Status = statusCode;
        order.ModifiedAt = DateTime.UtcNow;
    }
}
```

- ✅ **CORRECT (Ubiquitous Language):**
```csharp
public sealed class Order : AggregateRoot<OrderId>
{
    public Result Cancel(CancellationReason reason, DateTimeOffset utcNow)
    {
        if (Status is OrderStatus.Dispatched)
            return Result.Failure(OrderErrors.CannotCancelDispatchedOrder);

        Status = OrderStatus.Cancelled;
        CancelledAt = utcNow;
        CancellationReason = reason;

        AddDomainEvent(new OrderCancelledDomainEvent(Id, reason, utcNow));
        return Result.Success();
    }
}
```

---

### `[STRAT-03]` Context Mapping & Anti-Corruption Layer (ACL)
When consuming data or contracts from a legacy, external, or untrusted Bounded Context, **never** allow external models to leak into your internal domain. Translate at the boundary using an **Anti-Corruption Layer (ACL)**.

- ❌ **INCORRECT (External Model Leaking into Domain):**
```csharp
public class OrderService
{
    // Directly passing raw third-party SAP/ERP DTO deep into the core domain
    public void ProcessOrder(ExternalSapPayload payload)
    {
        var total = payload.DOC_NUM_TOTAL_VAL; // Foreign terminology contaminates domain
    }
}
```

- ✅ **CORRECT (Anti-Corruption Layer via Adapter & Translator):**
```csharp
// 1. Domain Concept
namespace Ordering.Domain.Orders;
public readonly record struct ExternalReference(string Value);

// 2. Infrastructure ACL Adapter
namespace Ordering.Infrastructure.ExternalServices.Sap;

internal sealed class SapOrderAdapter(SapServiceClient sapClient, ISapTranslator translator) 
    : IExternalOrderGateway
{
    public async Task<Result<OrderDetails>> FetchOrderAsync(ExternalReference reference, CancellationToken ct)
    {
        try
        {
            SapResponse response = await sapClient.GetOrderRawAsync(reference.Value, ct);
            OrderDetails domainOrder = translator.ToDomain(response);
            return Result.Success(domainOrder);
        }
        catch (SapCommunicationException ex)
        {
            return Result.Failure<OrderDetails>(ExternalErrors.Unavailable(ex.Message));
        }
    }
}
```

---

### `[STRAT-04]` Subdomain Distillation (Core vs. Generic vs. Supporting)
- **Core Domain:** The unique business differentiator. Build with maximum architectural rigor, high test coverage, and pure domain modeling.
- **Generic Subdomains:** Standard industry problems (Identity, Billing, Notifications). Use off-the-shelf packages, SaaS, or separate them cleanly into libraries.
- **Supporting Subdomains:** Complementary custom logic. Keep simple and cost-effective.

---

## 2. Tactical Domain-Driven Design (`[TACT]`)

### `[TACT-01]` Aggregate Roots as Invariant Gatekeepers
Aggregates enforce **transactional consistency** and business invariants. 
- External objects can hold references **only** to the Aggregate Root, never to child entities.
- Child entities must have local identity and cannot be queried directly from Repositories.
- State changes to children must pass through the Root.

- ❌ **INCORRECT (Bypassing Aggregate Root):**
```csharp
// Child entity modified directly from the outside
public class InvoiceLineItem
{
    public decimal Price { get; set; }
    public int Quantity { get; set; }
}

// Client code directly changes a child without notifying the Aggregate Root
invoice.LineItems.First().Quantity = 10; // Breaks invoice TotalAmount invariant!
```

- ✅ **CORRECT (Invariants Protected by the Root):**
```csharp
namespace Invoicing.Domain.Invoices;

public sealed class Invoice : AggregateRoot<InvoiceId>
{
    private readonly List<InvoiceLineItem> _lineItems = [];

    public IReadOnlyCollection<InvoiceLineItem> LineItems => _lineItems.AsReadOnly();
    public Money TotalAmount { get; private set; } = Money.Zero;

    public Result AddLineItem(Product product, Quantity quantity)
    {
        ArgumentNullException.ThrowIfNull(product);

        if (_lineItems.Count >= 100)
            return Result.Failure(InvoiceErrors.MaxLineItemsExceeded);

        var existing = _lineItems.Find(i => i.ProductId == product.Id);
        if (existing is not null)
        {
            existing.AddQuantity(quantity);
        }
        else
        {
            _lineItems.Add(new InvoiceLineItem(InvoiceLineItemId.New(), product.Id, product.UnitPrice, quantity));
        }

        RecalculateTotal();
        return Result.Success();
    }

    private void RecalculateTotal()
    {
        TotalAmount = _lineItems.Aggregate(Money.Zero, (current, item) => current + item.Subtotal);
    }
}
```

---

### `[TACT-02]` Entities vs. Value Objects
- **Entity:** Defined by its thread of continuity and identity (`Id`). Mutable, but mutations are strictly constrained by business methods.
- **Value Object:** Defined by its attributes. Must be **immutable** (`readonly record struct` or positional `record`). Has no identity. Supports value equality.

- ❌ **INCORRECT (Value Object Treated as Mutable Entity):**
```csharp
public class Address
{
    public Guid Id { get; set; } // Meaningless artificial ID for a value object
    public string Street { get; set; } = "";
    public string City { get; set; } = "";
    public string ZipCode { get; set; } = "";
}
```

- ✅ **CORRECT (Immutable C# Record Struct with Self-Validation):**
```csharp
public readonly record struct Address
{
    public string Street { get; }
    public string City { get; }
    public string PostalCode { get; }

    private Address(string street, string city, string postalCode)
    {
        Street = street;
        City = city;
        PostalCode = postalCode;
    }

    public static Result<Address> Create(string street, string city, string postalCode)
    {
        if (string.IsNullOrWhiteSpace(street) || string.IsNullOrWhiteSpace(city))
            return Result.Failure<Address>(AddressErrors.EmptyFields);

        if (!PostalCodeRegex().IsMatch(postalCode))
            return Result.Failure<Address>(AddressErrors.InvalidPostalCode);

        return Result.Success(new Address(street.Trim(), city.Trim(), postalCode.Trim()));
    }

    [GeneratedRegex(@"^\d{5}(-\d{4})?$")]
    private static partial Regex PostalCodeRegex();
}
```

---

### `[TACT-03]` Strongly-Typed Identifiers (Primitive Obsession Elimination)
Avoid using raw `Guid`, `int`, or `string` for entity IDs. Strongly-typed IDs eliminate accidental parameter swapping and communicate domain semantics.

- ❌ **INCORRECT (Primitive Obsession Bug Waiting to Happen):**
```csharp
// Easy to pass customerId into orderId by mistake
public void AssignOrder(Guid orderId, Guid customerId, Guid shipperId) { }
```

- ✅ **CORRECT (Strongly-Typed IDs via Readonly Record Structs):**
```csharp
public readonly record struct OrderId(Guid Value)
{
    public static OrderId New() => new(Guid.NewGuid());
    public static OrderId Empty => new(Guid.Empty);
}

public readonly record struct CustomerId(Guid Value)
{
    public static CustomerId New() => new(Guid.NewGuid());
}

// Compile error if parameters are swapped:
public void AssignOrder(OrderId orderId, CustomerId customerId) { }
```

---

### `[TACT-04]` Encapsulate Collections with Backing Fields
Never expose mutable collections (`List<T>`, `HashSet<T>`) via public getters or setters. Expose only `IReadOnlyCollection<T>` backed by a private field.

- ❌ **INCORRECT (Direct Collection Exposure):**
```csharp
public class Order
{
    public List<OrderItem> Items { get; set; } = new(); // Callers can invoke .Clear() or .Add() directly!
}
```

- ✅ **CORRECT (Private Backing Field + Read-Only Public Property):**
```csharp
public sealed class Order : Entity<OrderId>
{
    private readonly List<OrderItem> _items = [];

    public IReadOnlyCollection<OrderItem> Items => _items.AsReadOnly();
}
```

---

### `[TACT-05]` Domain Events & The Outbox Pattern
Domain Events record business occurrences within the domain.
- Aggregates collect events internally (`AddDomainEvent`).
- Events are raised only when business state changes successfully.
- Persist events atomically with Aggregate state using the **Transactional Outbox Pattern** to prevent split-brain states between DB and Message Brokers.

- ❌ **INCORRECT (Immediate Side-Effects / Premature Dispatch inside Entity):**
```csharp
public class Order
{
    public void Cancel()
    {
        Status = OrderStatus.Cancelled;
        // Direct call to external infrastructure inside domain entity!
        new SmtpClient().Send("Order cancelled"); 
    }
}
```

- ✅ **CORRECT (Domain Event Collection + Transactional Outbox Handler):**
```csharp
// 1. Domain Event (Core.Domain)
public sealed record OrderCancelledDomainEvent(OrderId OrderId, DateTimeOffset OccurredOn) : IDomainEvent;

// 2. Aggregate Root (Core.Domain)
public abstract class AggregateRoot<TId> : Entity<TId> where TId : struct
{
    private readonly List<IDomainEvent> _domainEvents = [];
    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();

    protected void AddDomainEvent(IDomainEvent domainEvent) => _domainEvents.Add(domainEvent);
    public void ClearDomainEvents() => _domainEvents.Clear();
}

// 3. EF Core DbContext Interceptor (Infrastructure)
public sealed class OutboxInterceptor : SaveChangesInterceptor
{
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, 
        InterceptionResult<int> result, 
        CancellationToken cancellationToken = default)
    {
        var dbContext = eventData.Context;
        if (dbContext is null) return base.SavingChangesAsync(eventData, result, cancellationToken);

        var aggregates = dbContext.ChangeTracker
            .Entries<AggregateRoot<OrderId>>()
            .Where(e => e.Entity.DomainEvents.Count > 0)
            .Select(e => e.Entity)
            .ToList();

        var outboxMessages = aggregates
            .SelectMany(a => a.DomainEvents)
            .Select(e => new OutboxMessage(Guid.NewGuid(), DateTimeOffset.UtcNow, e.GetType().Name, JsonSerializer.Serialize(e)))
            .ToList();

        dbContext.Set<OutboxMessage>().AddRange(outboxMessages);
        aggregates.ForEach(a => a.ClearDomainEvents());

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }
}
```

---

### `[TACT-06]` Domain Services vs. Application Services
- **Domain Service:** Pure, stateless domain logic that involves multiple Aggregates or external domain calculations. Lives in `Domain`. Does **not** touch UI, DB connections, or external infrastructure.
- **Application Service (Use Case Handler):** Orchestrator. Loads Aggregates via Repositories, executes Domain actions, invokes Domain Services, and persists state changes. Lives in `Application`.

- ❌ **INCORRECT (Domain Service doing Application Orchestration):**
```csharp
// Domain service is loading data, saving data, and managing transactions
public class TransferDomainService(IRepository<Account> repo)
{
    public async Task ExecuteAsync(Guid fromId, Guid toId, decimal amount)
    {
        var from = await repo.GetByIdAsync(fromId);
        // ...
        await repo.SaveChangesAsync();
    }
}
```

- ✅ **CORRECT (Strict Separation of Roles):**
```csharp
// 1. Pure Domain Service (Core.Domain)
namespace Banking.Domain.Services;

public sealed class FundsTransferDomainService
{
    public Result Transfer(Account source, Account destination, Money amount)
    {
        if (!source.CanWithdraw(amount))
            return Result.Failure(AccountErrors.InsufficientFunds);

        source.Withdraw(amount);
        destination.Deposit(amount);

        return Result.Success();
    }
}

// 2. Application Service / Use Case Handler (Core.Application)
namespace Banking.Application.Transfers;

public sealed class TransferFundsCommandHandler(
    IAccountRepository accountRepository,
    FundsTransferDomainService transferService,
    IUnitOfWork unitOfWork) : IRequestHandler<TransferFundsCommand, Result>
{
    public async Task<Result> Handle(TransferFundsCommand cmd, CancellationToken ct)
    {
        var source = await accountRepository.GetByIdAsync(cmd.SourceAccountId, ct);
        var dest = await accountRepository.GetByIdAsync(cmd.DestinationAccountId, ct);

        if (source is null || dest is null)
            return Result.Failure(AccountErrors.NotFound);

        var result = transferService.Transfer(source, dest, cmd.Amount);
        if (result.IsFailure)
            return result;

        await unitOfWork.SaveChangesAsync(ct);
        return Result.Success();
    }
}
```

---

## 3. Clean Architecture & The Dependency Rule (`[ARCH]`)

### `[ARCH-01]` The Inward Dependency Rule
Dependencies in source code **must point only inward**, toward higher-level policies.
- `Domain` knows **nothing** about `Application`, `Infrastructure`, or `Presentation`.
- `Application` knows **only** about `Domain`.
- `Infrastructure` and `Presentation` depend inward on `Application` and `Domain`.

```
[ Presentation / WebApi ] ──┐
                            ▼
[ Infrastructure ] ───► [ Application ] ───► [ Domain ]
```

- ❌ **INCORRECT (Domain depending on external layers):**
```csharp
// Core.Domain/Entities/Order.cs
using Microsoft.AspNetCore.Mvc; // VIOLATION: Presentation leaking into Domain
using Microsoft.EntityFrameworkCore; // VIOLATION: Infrastructure leaking into Domain

public class Order { }
```

- ✅ **CORRECT (Explicit Compiler Boundaries via .csproj):**
```xml
<!-- Core.Domain.csproj: Zero dependencies -->
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <Nullable>enable</Nullable>
  </PropertyGroup>
</Project>

<!-- Core.Application.csproj: References Domain ONLY -->
<ItemGroup>
  <ProjectReference Include="..\Core.Domain\Core.Domain.csproj" />
</ItemGroup>
```

---

### `[ARCH-02]` Screaming Architecture: Structure by Feature/Use Case
The architecture must **scream** the domain's purpose, not the frameworks used. Organize files by cohesive business capabilities (Vertical Slices or Feature Folders), not by technical layers (`Controllers`, `Models`, `Views`).

- ❌ **INCORRECT (Technical Packaging Archetype):**
```
MySolution/
├── Controllers/
│   ├── OrderController.cs
│   └── CustomerController.cs
├── Services/
│   ├── OrderService.cs
│   └── CustomerService.cs
└── Repositories/
    ├── OrderRepository.cs
    └── CustomerRepository.cs
```

- ✅ **CORRECT (Feature-Driven / Screaming Architecture):**
```
Ordering.Application/
├── Orders/
│   ├── PlaceOrder/
│   │   ├── PlaceOrderCommand.cs
│   │   ├── PlaceOrderCommandHandler.cs
│   │   ├── PlaceOrderValidator.cs
│   │   └── PlaceOrderResponse.cs
│   ├── CancelOrder/
│   │   ├── CancelOrderCommand.cs
│   │   └── CancelOrderCommandHandler.cs
│   └── GetOrderDetails/
│       ├── GetOrderDetailsQuery.cs
│       └── GetOrderDetailsHandler.cs
```

---

### `[ARCH-03]` Request and Response Models
Use Cases must accept clean Request DTOs and return clean Response DTOs.
- Never pass an `AggregateRoot` or `Entity` directly to the Presentation layer.
- Never accept presentation objects (`HttpRequest`, form collections) in Application Use Cases.

- ❌ **INCORRECT (Entity Leaking to UI API):**
```csharp
[ApiController]
public class OrdersController : ControllerBase
{
    [HttpGet("{id}")]
    public async Task<ActionResult<Order>> GetOrder(Guid id) 
    {
        Order order = await _orderRepository.GetByIdAsync(id);
        return Ok(order); // Exposes internal state, navigation properties, breaks encapsulation!
    }
}
```

- ✅ **CORRECT (Decoupled Request / Response DTOs):**
```csharp
// Response DTO is a pure, immutable representation tailored for the caller
public sealed record OrderResponse(
    Guid OrderId, 
    string Status, 
    decimal TotalAmount, 
    IReadOnlyList<OrderItemResponse> Items);

public sealed record OrderItemResponse(Guid ProductId, string ProductName, int Quantity, decimal Subtotal);
```

---

### `[ARCH-04]` Flow of Control vs. Dependency Inversion
Use cases coordinate with infrastructure (e.g., repositories, email, bus) strictly through **abstract interfaces (Ports)** declared in `Domain` or `Application`. Concrete adapters live in `Infrastructure`.

```
[ Application Layer ]                    [ Infrastructure Layer ]
┌───────────────────────────────┐        ┌───────────────────────────────┐
│ PlaceOrderCommandHandler      │        │ SqlOrderRepository            │
│       │                       │        │       ▲                       │
│       ▼                       │        │       │ (implements)          │
│ IOrderRepository (Interface)  │◄───────┼───────┘                       │
└───────────────────────────────┘        └───────────────────────────────┘
```

---

### `[ARCH-05]` Domain Results vs. Flow Control Exceptions
Exceptions must be reserved for **exceptional, unrecoverable system failures** (disk down, network crash). Business rule rejections, invalid inputs, and expected domain conflicts must return explicit **Result objects** (`Result<T>`).

- ❌ **INCORRECT (Exceptions for Business Control Flow):**
```csharp
public void AddItem(Product product)
{
    if (_items.Count >= 10)
        throw new Exception("Limit reached"); // Horrible for performance and readability
}
```

- ✅ **CORRECT (Typed Domain Result Pattern):**
```csharp
public sealed record Error(string Code, string Description)
{
    public static readonly Error None = new(string.Empty, string.Empty);
}

public class Result
{
    public bool IsSuccess { get; }
    public bool IsFailure => !IsSuccess;
    public Error Error { get; }

    protected Result(bool isSuccess, Error error)
    {
        if (isSuccess && error != Error.None || !isSuccess && error == Error.None)
            throw new InvalidOperationException();
        IsSuccess = isSuccess;
        Error = error;
    }

    public static Result Success() => new(true, Error.None);
    public static Result Failure(Error error) => new(false, error);
}

public class Result<TValue> : Result
{
    private readonly TValue? _value;

    protected Result(TValue? value, bool isSuccess, Error error) : base(isSuccess, error)
    {
        _value = value;
    }

    public TValue Value => IsSuccess ? _value! : throw new InvalidOperationException("Failure has no value.");
    public static Result<TValue> Success(TValue value) => new(value, true, Error.None);
    public static new Result<TValue> Failure(Error error) => new(default, false, error);
}
```

---

## 4. Infrastructure as a Detail (`[INFRA]`)

### `[INFRA-01]` Persistence Ignorance: Pure Entities
Domain entities must remain pristine POCOs. Never annotate domain entities with database or ORM attributes (`[Table]`, `[Key]`, `[Column]`, `[ForeignKey]`). 

- ❌ **INCORRECT (EF Core Annotations Poisoning the Domain):**
```csharp
// Core.Domain/Entities/Customer.cs
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

[Table("tbl_customers")]
public class Customer
{
    [Key]
    public Guid CustomerId { get; set; }

    [Required, MaxLength(200)]
    public string Name { get; set; }
}
```

- ✅ **CORRECT (Pristine Domain Entity + Fluent EntityTypeConfiguration in Infrastructure):**
```csharp
// 1. Core.Domain/Entities/Customer.cs (Zero Framework Dependencies)
namespace Ordering.Domain.Customers;

public sealed class Customer : Entity<CustomerId>
{
    public CustomerName Name { get; private set; }

    public Customer(CustomerId id, CustomerName name) : base(id)
    {
        Name = name;
    }

    // Parameterless constructor for EF Core hydration
    private Customer() : base(default!) { }
}

// 2. Infrastructure/Persistence/Configurations/CustomerConfiguration.cs
namespace Ordering.Infrastructure.Persistence.Configurations;

internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("Customers");

        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id)
            .HasConversion(id => id.Value, val => new CustomerId(val));

        builder.ComplexProperty(c => c.Name, nameBuilder =>
        {
            nameBuilder.Property(n => n.Value)
                .HasColumnName("FullName")
                .HasMaxLength(200)
                .IsRequired();
        });
    }
}
```

---

### `[INFRA-02]` Repositories: In-Memory Illusion for Aggregate Roots ONLY
- Repositories exist **only** for Aggregate Roots.
- A Repository represents a collection of aggregates in memory. Do **not** create a generic `IRepository<T>` that exposes arbitrary SQL, sorting, or projection methods to the application layer.
- Never inject `DbContext` into Controllers or Use Case Interactors.

- ❌ **INCORRECT (Generic God Repository exposing IQueryable):**
```csharp
public interface IRepository<T> where T : class
{
    // Leaks EF Core query capabilities into application/domain layer!
    IQueryable<T> Query(); 
    void Delete(T entity);
}
```

- ✅ **CORRECT (Specific Aggregate Repository with Domain Semantics):**
```csharp
// Core.Domain/Orders/IOrderRepository.cs
namespace Ordering.Domain.Orders;

public interface IOrderRepository
{
    Task<Order?> GetByIdAsync(OrderId id, CancellationToken ct = default);
    Task<bool> ExistsWithNumberAsync(OrderNumber orderNumber, CancellationToken ct = default);
    Task AddAsync(Order order, CancellationToken ct = default);
    void Remove(Order order);
}
```

---

### `[INFRA-03]` The Web/UI is an I/O Detail
The presentation layer (ASP.NET Core Minimal APIs / Controllers) is merely an input/output adapter:
- It receives HTTP requests, parses headers/tokens, passes Request models to Use Cases.
- It translates Use Case `Result` objects into HTTP responses (`200 OK`, `400 BadRequest`, `404 NotFound`).
- It contains **zero** business rules.

- ❌ **INCORRECT (Fat Controller with Business Logic):**
```csharp
[HttpPost("/orders")]
public async Task<IActionResult> CreateOrder(CreateOrderRequest req)
{
    // Business logic executed directly in ASP.NET Controller!
    if (req.Items.Count == 0) return BadRequest("No items");
    var total = req.Items.Sum(i => i.Price * i.Quantity);
    if (total > 1000) ApplyDiscount(req);
    // ...
}
```

- ✅ **CORRECT (Humble Minimal API Endpoint / Controller):**
```csharp
// Presentation/Endpoints/Orders/CreateOrderEndpoint.cs
public static class CreateOrderEndpoint
{
    public static void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/orders", async (
            CreateOrderRequest request, 
            ISender mediator, 
            CancellationToken ct) =>
        {
            var command = new CreateOrderCommand(request.CustomerId, request.Items);
            Result<OrderId> result = await mediator.Send(command, ct);

            return result.Match(
                orderId => Results.CreatedAtRoute("GetOrderById", new { id = orderId.Value }, orderId),
                error => Results.BadRequest(new ProblemDetails
                {
                    Title = error.Code,
                    Detail = error.Description,
                    Status = StatusCodes.Status400BadRequest
                }));
        })
        .WithName("CreateOrder")
        .WithTags("Orders");
    }
}
```

---

### `[INFRA-04]` Keep Frameworks at Arm's Length (Asymmetric Marriage)
Never allow third-party utility frameworks (MediatR, FluentValidation, AutoMapper, EF Core) to dictate your domain model structure. Keep dependencies strictly on the boundary.

---

## 5. Architectural Testing Boundary (`[TEST]`)

### `[TEST-01]` Architectural Boundary Fitness Tests
Enforce Clean Architecture and the Dependency Rule using automated architectural unit tests in the test suite. If an engineer or AI model adds an infrastructure reference to Domain, the build must fail.

- ✅ **CORRECT (Architectural Rule Fitness Test in C#):**
```csharp
public class ArchitectureTests
{
    private static readonly Assembly DomainAssembly = typeof(Entity<>).Assembly;
    private static readonly Assembly ApplicationAssembly = typeof(ICommand).Assembly;
    private static readonly Assembly InfrastructureAssembly = typeof(AppDbContext).Assembly;

    [Fact]
    public void Domain_MustNotHaveDependenciesOnOtherProjects()
    {
        var result = Types.InAssembly(DomainAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                ApplicationAssembly.GetName().Name,
                InfrastructureAssembly.GetName().Name,
                "Microsoft.EntityFrameworkCore",
                "Microsoft.AspNetCore")
            .GetResult();

        Assert.True(result.IsSuccessful, "Domain layer contains forbidden dependencies!");
    }

    [Fact]
    public void Handlers_ShouldHaveDependencyOnDomain()
    {
        var result = Types.InAssembly(ApplicationAssembly)
            .That()
            .HaveNameEndingWith("Handler")
            .Should()
            .HaveDependencyOn(DomainAssembly.GetName().Name)
            .GetResult();

        Assert.True(result.IsSuccessful);
    }
}
```

---

### `[TEST-02]` In-Situ Use Case Testing via Testing API
Write unit tests against the **Use Case boundary** (Commands/Queries) using in-memory substitutes or test containers, rather than testing through the HTTP pipeline.

- ❌ **INCORRECT (Fragile Test Coupled to UI/HTTP):**
```csharp
[Fact]
public async Task CancelOrder_Returns200()
{
    // Fragile: Depends on HTTP server, routes, middleware, authorization tokens
    var response = await _client.PostAsync("/api/v1/orders/123/cancel", null);
    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
}
```

- ✅ **CORRECT (Decoupled Use Case Testing API):**
```csharp
[Fact]
public async Task CancelOrder_WhenOrderIsPlaced_ShouldSucceedAndPublishEvent()
{
    // Arrange: Given an existing order in the domain
    var orderId = OrderId.New();
    var order = Order.Create(orderId, CustomerId.New()).Value;
    await _orderRepository.AddAsync(order);

    var command = new CancelOrderCommand(orderId, CancellationReason.CustomerRequested);
    var handler = new CancelOrderCommandHandler(_orderRepository, _unitOfWork);

    // Act
    var result = await handler.Handle(command, CancellationToken.None);

    // Assert
    Assert.True(result.IsSuccess);
    var updatedOrder = await _orderRepository.GetByIdAsync(orderId);
    Assert.Equal(OrderStatus.Cancelled, updatedOrder!.Status);
}
```

---

## 6. Comprehensive Heuristic Checklist for AI Code Generation

Before outputting code, verify that every item on this checklist passes:

1. **Pragmatic Context Evaluation:** Is the architectural complexity proportional to the problem? (Do not create a full DDD Aggregate Root for trivial lookups).
2. **The Dependency Rule:** Do all project references and namespaces point inward? Are there zero infrastructure or Web API references in `Domain`?
3. **Aggregate Boundaries:** Is there exactly one Aggregate Root controlling this business concept? Are all collection mutations private and accessed via methods on the root?
4. **Immutability of Values:** Are Value Objects declared as `readonly record struct` or positional `record` with no identity properties (`Id`)?
5. **Type Safety:** Are IDs strongly-typed structs rather than raw `Guid`/`int`?
6. **Persistence Ignorance:** Is the domain entity completely free of database attributes (`[Table]`, `[Key]`)? Are fluent configurations implemented in `Infrastructure`?
7. **Explicit Invariants:** Are business failures handled with `Result` objects rather than throwing exceptions for flow control?
8. **Decoupled API:** Do endpoints map incoming HTTP data to clean command records, passing them to application handlers, and returning DTOs rather than domain entities?