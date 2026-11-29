---
name: csharp-clean-code
description: >-
  Definitive C# and modern .NET coding standards, clean code principles, refactoring, and code-review guidelines for modern .NET applications and backend services. Use when writing, modifying, reviewing, or refactoring concrete C# code, methods, classes, and types. Enforces naming conventions, single responsibility methods, Railway-Oriented Programming (Result pattern), error handling, async/concurrency best practices, and clean code smell elimination. Do NOT use for Unity game development (a dedicated Unity plugin will be used for games).
---

> [!IMPORTANT]
> **Scope & Target Platform:** This skill is strictly intended for modern .NET applications (ASP.NET Core, backend APIs, cloud services, and enterprise .NET systems).
> **DO NOT USE FOR UNITY:** Do not apply these guidelines to Unity game projects. Game code requires specialized performance, memory allocation, and Unity engine idiomatic practices. A dedicated Unity plugin will be provided separately for game code.
# Clean Code Standards & Skills Guide for C# and .NET

This document defines the definitive code-generation, refactoring, and code-review guidelines for AI models operating in C# (.NET Core). It synthesizes all principles, rules, patterns, and heuristics from Robert C. Martin’s *Clean Code*, adapted to modern C# idiomatic standards.

When generating, modifying, or reviewing C# code, the AI **must** enforce these rules systematically. Any rule can be broken, but you must provide a valid reason and notify the user.

---

## Conflict Resolution & Rule Hierarchy

When two rules appear to conflict, the AI must resolve them using Kent Beck’s **Four Rules of Simple Design** in strict hierarchical order:

1. **Runs All Tests:** Correctness and verifiability take precedence over aesthetics.
2. **No Duplication (DRY):** Eliminate algorithmic and structural duplication before shrinking entities.
3. **Expresses Intent (Readability):** Code must communicate its purpose clearly to human readers.
4. **Minimizes Entities:** Keep class and method counts low *only* after satisfying rules 1–3. Never sacrifice expressiveness or DRY to artificially reduce file or class counts.

---

## 1. Meaningful Naming (`[NAME]`)

### `[NAME-01]` Use Intention-Revealing Names
Names must answer: why it exists, what it does, and how it is used. If a variable or method requires a comment to explain its purpose, the name has failed.

- ❌ **INCORRECT:**
```csharp
int d; // elapsed time in days
var list1 = new List<int[]>();
foreach (var x in theList)
    if (x[0] == 4)
        list1.Add(x);
```

- ✅ **CORRECT:**
```csharp
int elapsedTimeInDays;
var flaggedCells = new List<Cell>();
foreach (var cell in gameBoard)
    if (cell.IsFlagged)
        flaggedCells.Add(cell);
```

---

### `[NAME-02]` Avoid Disinformation and Noise Words
Do not use platform-reserved names, incorrect collection types, or redundant noise suffixes (`Info`, `Data`, `Object`, `Entity`, `Variable`).

- ❌ **INCORRECT:**
```csharp
public class CustomerInfo { }
public class CustomerData { }
var accountList = new HashSet<Account>(); // Disinformation: not a list
string nameString;
```

- ✅ **CORRECT:**
```csharp
public class Customer { }
var accounts = new HashSet<Account>();
string name;
```

---

### `[NAME-03]` Use Searchable, Pronounceable Names
The length of a name must correspond to the scope size. Never use single-letter variables except for standard loop counters (`i`, `j`) in tiny scopes (<= 3 lines).

- ❌ **INCORRECT:**
```csharp
var genymdhms = DateTime.UtcNow;
for (int i = 0; i < 34; i++)
    s += (t[i] * 4) / 5;
```

- ✅ **CORRECT:**
```csharp
var recordCreationTimestamp = DateTime.UtcNow;
const int workDaysPerWeek = 5;
for (int taskIndex = 0; taskIndex < tasks.Length; taskIndex++)
    totalIdealDays += (taskDurations[taskIndex] * WorkingDaysRatio) / workDaysPerWeek;
```

---

### `[NAME-04]` Avoid Hungarian Notation and Scope Encodings
Do not encode types, member flags, or Hungarian prefixes. 
*C# Exception:* Interfaces **must** start with `I` per .NET standards. Private fields **must** use `_camelCase`.

- ❌ **INCORRECT:**
```csharp
private string m_strName;
private int m_iCount;
public interface ShapeFactory { }
public class CShapeFactory : ShapeFactory { }
```

- ✅ **CORRECT:**
```csharp
private string _name;
private int _count;
public interface IShapeFactory { }
public class DefaultShapeFactory : IShapeFactory { }
```

---

### `[NAME-05]` Name Classes with Nouns; Methods with Verbs
Classes are nouns/noun-phrases (`OrderProcessor`, `Invoice`, `CustomerRepository`). Methods are verbs/verb-phrases (`CalculateTax`, `PostPayment`, `DeleteAccount`). Avoid generic suffixes like `Manager` or `Processor` unless strictly representing a coordinator.

- ❌ **INCORRECT:**
```csharp
public class ProcessPayment { } // Class named as verb
public class CommonManager { }

public class Account
{
    public void Balance() { } // Method named as noun
}
```

- ✅ **CORRECT:**
```csharp
public class PaymentProcessor { }
public class UserRegistrationService { }

public class Account
{
    public decimal CalculateBalance() => ...;
}
```

---

### `[NAME-06]` One Word per Abstract Concept
Use a consistent lexicon across the codebase. Do not alternate between synonyms for identical roles.

- ❌ **INCORRECT:**
```csharp
// In different classes:
userRepository.Get(id);
orderRepository.Fetch(id);
customerRepository.Retrieve(id);
```

- ✅ **CORRECT:**
```csharp
// Standardized across all repositories:
userRepository.GetById(id);
orderRepository.GetById(id);
customerRepository.GetById(id);
```

---

### `[NAME-07]` Reveal Side Effects in Names
A function name must declare all significant actions. Do not hide initialization, mutation, or side-effects behind benign queries.

- ❌ **INCORRECT:**
```csharp
public UserSession GetSession()
{
    if (_session == null)
        _session = InitializeNewSession(); // Hidden side-effect
    return _session;
}
```

- ✅ **CORRECT:**
```csharp
public UserSession GetOrCreateSession()
{
    _session ??= InitializeNewSession();
    return _session;
}
```

---

## 2. Functions & Methods (`[FUNC]`)

### `[FUNC-01]` Keep Functions Small and Indented <= 2 Levels
A method should rarely exceed 15–20 lines and must not contain nested branching deeper than 1 or 2 indentation levels. Use guard clauses and extract methods.

- ❌ **INCORRECT:**
```csharp
public void ProcessOrder(Order? order)
{
    if (order != null)
    {
        if (order.IsValid)
        {
            foreach (var item in order.Items)
            {
                if (item.IsAvailable)
                {
                    // deeply nested logic
                }
            }
        }
    }
}
```

- ✅ **CORRECT:**
```csharp
public void ProcessOrder(Order order)
{
    ArgumentNullException.ThrowIfNull(order);
    if (!order.IsValid)
        return;

    ProcessAvailableItems(order.Items);
}

private void ProcessAvailableItems(IEnumerable<OrderItem> items)
{
    foreach (var item in items.Where(item => item.IsAvailable))
        DispatchItem(item);
}
```

---

### `[FUNC-02]` Do One Thing (Single Responsibility at Function Level)
A function does one thing if its execution statements are all one level of abstraction below the declared method name. If a method contains internal sections (`// Initialization`, `// Processing`, `// Output`), it violates this rule.

- ❌ **INCORRECT:**
```csharp
public void PayEmployees(IEnumerable<Employee> employees)
{
    foreach (var employee in employees)
    {
        if (employee.IsPayday)
        {
            var pay = CalculatePay(employee);
            DeliverPay(employee, pay);
        }
    }
}
```

- ✅ **CORRECT:**
```csharp
public void PayEmployees(IEnumerable<Employee> employees)
{
    foreach (var employee in employees)
        PayIfEligible(employee);
}

private void PayIfEligible(Employee employee)
{
    if (employee.IsPayday)
        CalculateAndDeliverPay(employee);
}

private void CalculateAndDeliverPay(Employee employee)
{
    var pay = CalculatePay(employee);
    DeliverPay(employee, pay);
}
```

---

### `[FUNC-03]` Single Level of Abstraction Principle (SLAP) & Stepdown Rule
Statements in a method must operate at the same conceptual tier. High-level orchestrators must not mix with low-level string manipulation or byte formatting. Code must read top-to-bottom like a newspaper narrative.

- ❌ **INCORRECT:**
```csharp
public string RenderPage(PageData pageData)
{
    var buffer = new StringBuilder();
    buffer.Append("<hr size=\"").Append(pageData.Size + 1).Append("\">"); // Low-level detail
    buffer.Append(pageData.GetHtml());                                   // High-level abstraction
    return buffer.ToString();
}
```

- ✅ **CORRECT:**
```csharp
public string RenderPage(PageData pageData)
{
    var content = new StringBuilder();
    content.Append(RenderHorizontalRule(pageData.Size));
    content.Append(pageData.GetHtml());
    return content.ToString();
}

private static string RenderHorizontalRule(int extraDashes) =>
    $"<hr size=\"{extraDashes + 1}\"/>";
```

---

### `[FUNC-04]` Method Arguments (Monadic, Dyadic, Triadic)
- **Zero arguments (Niladic):** Ideal.
- **One argument (Monadic):** Good (querying argument, transforming argument, or event).
- **Two arguments (Dyadic):** Acceptable if natural cohesive pair (e.g., `Point(x, y)`).
- **Three arguments (Triadic):** Avoid where possible.
- **>= 4 arguments (Polyadic):** Prohibited. Group parameters into an explicit parameter object.

- ❌ **INCORRECT:**
```csharp
public Circle MakeCircle(double x, double y, double radius, string strokeColor, int strokeWidth) { }
```

- ✅ **CORRECT:**
```csharp
public sealed record CircleCreationOptions(Point Center, double Radius, StrokeStyle Stroke);
public Circle MakeCircle(CircleCreationOptions options) { }
```

---

### `[FUNC-05]` Eliminate Flag (Boolean) Arguments
Passing a boolean into a method proves the method does at least two things (one if `true`, another if `false`). Split it into two dedicated methods.

- ❌ **INCORRECT:**
```csharp
public string RenderPage(PageData page, bool isSuite)
{
    if (isSuite)
        IncludeSuiteSetup(page);
    return page.ToHtml();
}
```

- ✅ **CORRECT:**
```csharp
public string RenderSuitePage(PageData page)
{
    IncludeSuiteSetup(page);
    return page.ToHtml();
}

public string RenderSingleTestPage(PageData page) => page.ToHtml();
```

---

### `[FUNC-06]` Command Query Separation (CQS)
Functions must either **do** something (mutate state, return `void` or a `Result`) or **answer** something (pure query, return value, no side effects), but never both.

- ❌ **INCORRECT:**
```csharp
// Returns true if attribute existed, but also sets the value
if (session.Set("username", "admin"))
{
    // Confusing: is it checking or modifying?
}
```

- ✅ **CORRECT:**
```csharp
if (session.HasAttribute("username"))
{
    session.SetAttribute("username", "admin");
}
```

---

### `[FUNC-07]` Avoid Output Arguments
Callers expect data to enter via arguments and exit via the return value. Do not mutate parameters passed by reference unless implementing standard .NET `TryParse` idioms.

- ❌ **INCORRECT:**
```csharp
public void FormatReport(StringBuilder output)
{
    output.Append("Header\n");
}
```

- ✅ **CORRECT:**
```csharp
public string GenerateFormattedReport() => "Header\n";
```

---

### `[FUNC-08]` Encapsulate Conditionals and Express Them Positively
Encapsulate complex boolean checks into descriptive methods or local functions. Formulate boolean expressions positively to avoid double negatives.

- ❌ **INCORRECT:**
```csharp
if (!buffer.ShouldNotCompact() && (timer.HasExpired && !timer.IsRecurrent))
{
    // ...
}
```

- ✅ **CORRECT:**
```csharp
if (buffer.ShouldCompact && ShouldCancel(timer))
{
    // ...
}

private static bool ShouldCancel(Timer timer) =>
    timer.HasExpired && !timer.IsRecurrent;
```

---

## 3. Comments (`[COMM]`)

### `[COMM-01]` Explain Yourself in Code, Not Comments
Comments do not make up for bad code. Whenever tempted to write a comment, refactor the code to state its intent directly.

- ❌ **INCORRECT:**
```csharp
// Check if employee is eligible for full benefits
if ((employee.Flags & HourlyFlag) != 0 && employee.Age > 65)
```

- ✅ **CORRECT:**
```csharp
if (employee.IsEligibleForFullBenefits)
```

---

### `[COMM-02]` Legitimate Uses for Comments
Comments are acceptable **only** in the following narrow scenarios:
1. **Legal Notices:** Compact license references.
2. **Explanation of Intent:** Why an unusual business algorithm, work-around, or decision was made.
3. **Warning of Consequences:** Explaining thread safety, performance traps, or timeouts.
4. **TODOs:** Tracked technical debt (`// TODO: Refactor after migrating to .NET 9 API`).
5. **Public API Documentation:** `/// <summary>` tags **strictly** on exported public library interfaces.

---

### `[COMM-03]` Prohibited (Bad) Comments
The following comment forms are strictly banned:
- **Redundant / Noise Comments:** Comments that repeat what the code already states.
- **Misleading / Obsolete Comments:** Out-of-sync comments.
- **Journal / Changelog Comments:** Mod log in the file header (rely entirely on Git).
- **Closing Brace Comments:** `} // end while` or `} // end class`.
- **Attribution / Bylines:** `// Added by John` (use Git blame).
- **Commented-Out Code:** Must be deleted immediately without exception.

- ❌ **INCORRECT:**
```csharp
// The day of the month
private int _dayOfMonth;

/// <summary>
/// Default constructor
/// </summary>
public Invoice() { }

// var oldTax = CalculateTax(); // deleted on 2022-04-12
```

- ✅ **CORRECT:**
```csharp
private int _dayOfMonth;
public Invoice() { }
```

---

## 4. Formatting (`[FORM]`)

### `[FORM-01]` Vertical Formatting (The Newspaper Metaphor)
Source files should be compact (typically 100–300 lines, max 500 lines). The top of the file should provide the highest-level concept. Complexity and concrete details increase downwards.

- Organize classes in standard C# ordering:
  1. Constant declarations
  2. Static fields
  3. Public properties
  4. Private instance fields (`_camelCase`)
  5. Constructors
  6. Public methods
  7. Internal / Protected methods
  8. Private helper methods (placed directly below the public method that first invokes them)

---

### `[FORM-02]` Vertical Distance & Density
- Keep lines of code that are tightly related vertically dense (no empty lines between interdependent variables).
- Separate conceptual blocks (methods, distinct algorithm steps) with a single blank line.
- Declare local variables immediately before their first usage.
- Place caller methods directly above the callees (Stepdown Rule).

---

### `[FORM-03]` Horizontal Formatting
- Limit line length to **150 characters**.
- Use horizontal whitespace to associate related tokens and disassociate weaker ones (`total = subTotal + (tax * rate);`).
- Never use horizontal column alignment for variable declarations or assignments (it invites omission and defeats version control diffs).
- Indent nested scopes consistently (4 spaces, no tab discrepancies).

---

### `[FORM-04]` Prefer Concise Single-Statement Blocks & Expression-Bodied Members
Whenever a control-flow statement (`if`, `foreach`, `for`) or a method/property contains only a **single statement or expression**, prefer the clean, concise form without verbose multi-line curly braces `{ }`.

1. **Single-Statement `if` Blocks:** Omit `{}` braces and place the executable statement on the next line with standard 4-space indentation. Never compress the condition and statement onto a single line.
2. **Single-Expression Methods & Properties:** Prefer C# expression-bodied syntax (`=>`) instead of traditional block `{ return ...; }`.

- ❌ **INCORRECT (Redundant multiline braces for single statements / Banned single-line compression):**
```csharp
// Verbose braces for single statements:
if (!_geoMapper.IsInitialized)
{
    throw new InvalidOperationException("GeoCoordinateMapper is not initialized.");
}

if (!_aeroDamageBridge.IsInitialized)
{
    _aeroDamageBridge.Initialize();
}

public void Restore()
{
    CurrentHp = MaxHp;
}

public float CalculateDistance(Vector3 a, Vector3 b)
{
    return Vector3.Distance(a, b);
}

// Banned compressed single line:
if (!isReady) return;
```

- ✅ **CORRECT (Indented braceless single-statement blocks & expression-bodied members):**
```csharp
if (!_geoMapper.IsInitialized)
    throw new InvalidOperationException("GeoCoordinateMapper is not initialized.");

if (!_aeroDamageBridge.IsInitialized)
    _aeroDamageBridge.Initialize();

public void Restore() => CurrentHp = MaxHp;
public float CalculateDistance(Vector3 a, Vector3 b) => Vector3.Distance(a, b);
```

---

## 5. Objects & Data Structures (`[DATA]`)

### `[DATA-01]` Data/Object Anti-Symmetry
Distinguish between **Objects** and **Data Structures**:
- **Objects** hide data behind abstractions and expose behavior.
- **Data Structures** expose data and have no significant behavior.
Do not create hybrids (objects with business logic that also expose public mutable fields/setters).

- ✅ **Data Structure (C# Record DTO):**
```csharp
public sealed record Address(string Street, string City, string PostalCode);
```

- ✅ **Object (Domain Abstraction):**
```csharp
public interface IVehicle
{
    double GetPercentFuelRemaining(); // Abstract metric, internal storage is hidden
}
```

---

### `[DATA-02]` The Law of Demeter (Principle of Least Knowledge)
A method `M` of an object `O` should invoke only methods of:
1. `O` itself (`this`).
2. Parameters passed to `M`.
3. Objects instantiated within `M`.
4. Direct dependencies held as fields of `O`.

Do not write "Train Wrecks" (fluent chained access through internal structures).

- ❌ **INCORRECT (Train Wreck):**
```csharp
var outputDir = context.Options.ScratchDirectory.AbsolutePath;
```

- ✅ **CORRECT (Tell, Don't Ask):**
```csharp
// Tell the context to perform the action or create the file
using var stream = context.CreateScratchFileStream(fileName);
```

---

## 6. Error Handling (`[ERR]`)

### `[ERR-01]` Prefer Exceptions over Return Codes
Throw explicit, domain-meaningful exceptions rather than returning error codes, status enums, or integer flags. 

- ❌ **INCORRECT:**
```csharp
public int DeletePage(Page page)
{
    if (!Registry.Exists(page.Id))
        return ErrorCode.RegistryNotFound;

    Registry.Delete(page.Id);
    return ErrorCode.Success;
}
```

- ✅ **CORRECT:**
```csharp
public void DeletePage(Page page)
{
    ArgumentNullException.ThrowIfNull(page);
    
    if (!Registry.Exists(page.Id))
        throw new EntityNotFoundException($"Page with Id '{page.Id}' does not exist in registry.");

    Registry.Delete(page.Id);
}
```

---

### `[ERR-02]` Extract Try/Catch Blocks
Error handling is one single responsibility. A method containing a `try-catch` block should have `try` as its first statement and nothing after the `catch`/`finally` block. Extract the operational code into a clean method.

- ❌ **INCORRECT:**
```csharp
public void Delete(Page page)
{
    try
    {
        Registry.DeleteReference(page.Name);
        ConfigKeys.DeleteKey(page.Name);
        Logger.LogInformation("Deleted");
    }
    catch (Exception ex)
    {
        Logger.LogError(ex, "Deletion failed");
        throw;
    }
}
```

- ✅ **CORRECT:**
```csharp
public void Delete(Page page)
{
    try
    {
        PerformDeletion(page);
    }
    catch (Exception ex)
    {
        HandleDeletionError(ex);
        throw;
    }
}

private void PerformDeletion(Page page)
{
    Registry.DeleteReference(page.Name);
    ConfigKeys.DeleteKey(page.Name);
    Logger.LogInformation("Deleted");
}

private void HandleDeletionError(Exception ex) =>
    Logger.LogError(ex, "Deletion failed");
```

---

### `[ERR-03]` Wrap Third-Party API Exceptions
Wrap external library exceptions at architectural boundaries into strongly-typed domain exceptions. This decouples the core logic from external dependencies.

- ❌ **INCORRECT:**
```csharp
try
{
    _thirdPartyPort.Open();
}
catch (DeviceResponseException ex) { ... }
catch (ATM12UnlockedException ex) { ... }
catch (GMXHardwareException ex) { ... }
```

- ✅ **CORRECT:**
```csharp
// Wrapped at the boundary adapter
public class LocalPort : IPort
{
    private readonly ThirdPartyPort _innerPort;

    public void Open()
    {
        try
        {
            _innerPort.Open();
        }
        catch (Exception ex) when (ex is DeviceResponseException or ATM12UnlockedException or GMXHardwareException)
        {
            throw new PortDeviceFailureException("Failed to initialize communication port.", ex);
        }
    }
}
```

---

### `[ERR-04]` Use the Special Case / Null Object Pattern
Do not abort execution when an alternative, benign representation of absence exists. Encapsulate fallback logic into an object implementing the shared contract.

- ❌ **INCORRECT:**
```csharp
try
{
    var expenses = expenseReportDao.GetMeals(employee.Id);
    total += expenses.GetTotal();
}
catch (MealExpensesNotFoundException)
{
    total += GetPerDiemDefault();
}
```

- ✅ **CORRECT:**
```csharp
// Returns PerDiemMealExpenses when none found
IMealExpenses expenses = expenseReportDao.GetMeals(employee.Id);
total += expenses.GetTotal();
```

---

### `[ERR-05]` Never Return or Pass Null
- Never return `null` from collections or queries. Return `Array.Empty<T>()`, `Enumerable.Empty<T>()`, or a Null-Object.
- Never pass `null` into methods by default. Validate arguments using `ArgumentNullException.ThrowIfNull(param)`.
- Enforce modern C# Nullable Reference Types (`#nullable enable`).

- ❌ **INCORRECT:**
```csharp
public List<Employee>? GetEmployees()
{
    if (_employees.Count == 0)
        return null; // Forces callers to check for null
    return _employees;
}
```

- ✅ **CORRECT:**
```csharp
public IReadOnlyList<Employee> GetEmployees()
{
    if (_employees.Count == 0)
        return Array.Empty<Employee>();

    return _employees.AsReadOnly();
}
```

---

## 7. Boundaries & External Packages (`[BND]`)

### `[BND-01]` Encapsulate Boundary Interfaces
Do not pass raw third-party data structures (such as `IDictionary<TKey, TValue>` or vendor SDK classes) across internal architecture layers. Wrap boundary constructs inside dedicated classes.

- ❌ **INCORRECT:**
```csharp
// Leaks external Map capabilities (Clear, Remove) to entire application
public class SensorRegistry
{
    public Dictionary<string, Sensor> Sensors { get; } = new();
}
```

- ✅ **CORRECT:**
```csharp
public class SensorRegistry
{
    private readonly Dictionary<string, Sensor> _sensors = new();

    public Sensor GetById(string sensorId)
    {
        if (!_sensors.TryGetValue(sensorId, out var sensor))
            throw new KeyNotFoundException($"Sensor '{sensorId}' is not registered.");
        return sensor;
    }

    public void Register(Sensor sensor)
    {
        ArgumentNullException.ThrowIfNull(sensor);
        _sensors[sensor.Id] = sensor;
    }
}
```

---

### `[BND-02]` Define Interfaces for Code That Does Not Yet Exist
When integrating with an unwritten or external subsystem, define your own ideal interface representing the client's needs. Implement an Adapter once the foreign API is released.

---

## 8. Unit Testing (`[TEST]`)

### `[TEST-01]` The Three Laws of TDD
1. You must write a failing unit test before writing production code.
2. You must not write more of a unit test than is sufficient to fail (compilation failure is a failure).
3. You must only write production code sufficient to pass the single failing test.

---

### `[TEST-02]` Clean Test Code & F.I.R.S.T. Principles
Test code is just as critical as production code and must be refactored with identical care.
- **Fast:** Tests must execute in milliseconds.
- **Independent:** Tests must not depend on other tests or execution order.
- **Repeatable:** Tests must pass in any environment (CI, offline workstation) without flakiness.
- **Self-Validating:** Tests must result in an unambiguous boolean outcome (pass/fail).
- **Timely:** Unit tests must be written concurrently with or just prior to production code.

---

### `[TEST-03]` Arrange-Act-Assert (AAA) & Single Concept per Test
Structure tests clearly into three phases. Focus each test method on **one single logical concept** (even if verifying it requires multiple cohesive asserts).

- ❌ **INCORRECT:**
```csharp
[Fact]
public void TestCalendarOperations()
{
    // Multiple unrelated concepts mashed together
    var date = new DayDate(31, Month.May, 2024);
    var nextMonth = date.PlusMonths(1);
    Assert.Equal(30, nextMonth.Day);
    
    var leapYear = new DayDate(28, Month.February, 2024);
    var nextDay = leapYear.PlusDays(1);
    Assert.Equal(29, nextDay.Day);
}
```

- ✅ **CORRECT:**
```csharp
[Fact]
public void PlusMonths_From31DayMonthTo30DayMonth_AdjustsToLastDayOfTargetMonth()
{
    // Arrange
    var endOfMay = new DayDate(31, Month.May, 2024);

    // Act
    var endOfJune = endOfMay.PlusMonths(1);

    // Assert
    Assert.Equal(30, endOfJune.Day);
    Assert.Equal(Month.June, endOfJune.Month);
}
```

---

## 9. Classes & Object Orientation (`[CLS]`)

### `[CLS-01]` Single Responsibility Principle (SRP)
A class must have one, and only one, reason to change. Separate responsibilities into small, focused, cooperating classes.

- ❌ **INCORRECT:**
```csharp
// Violates SRP: Handles SQL generation AND metadata AND connection tracking
public class Sql
{
    public string GenerateInsert() => ...;
    public string GenerateSelect() => ...;
    public void TrackConnection(string connectionString) => ...;
}
```

- ✅ **CORRECT:**
```csharp
public abstract class SqlStatement
{
    public abstract string Generate();
}

public sealed class InsertSqlStatement : SqlStatement
{
    public override string Generate() => ...;
}

public sealed class SelectSqlStatement : SqlStatement
{
    public override string Generate() => ...;
}
```

---

### `[CLS-02]` High Cohesion
A class is cohesive if its methods manipulate its fields. When a class loses cohesion (e.g., a subset of methods only touches a subset of fields), split the class.

---

### `[CLS-03]` Open-Closed Principle (OCP) & Dependency Inversion (DIP)
- Classes must be open for extension, closed for modification (prefer polymorphism over branching).
- High-level policy modules must depend on abstractions (interfaces), never on low-level implementation details.

- ❌ **INCORRECT:**
```csharp
public class Portfolio
{
    private readonly TokyoStockExchange _exchange = new(); // Hard coupling
    public decimal CalculateValue() => _exchange.GetPrice("MSFT") * 10;
}
```

- ✅ **CORRECT:**
```csharp
public class Portfolio
{
    private readonly IStockExchange _exchange;

    public Portfolio(IStockExchange exchange)
    {
        _exchange = exchange ?? throw new ArgumentNullException(nameof(exchange));
    }

    public decimal CalculateValue(string symbol, int count) =>
        _exchange.GetCurrentPrice(symbol) * count;
}
```

---

## 10. Concurrency (`[CONC]`)

### `[CONC-01]` Concurrency Single Responsibility Principle
Keep concurrency and synchronization code isolated from business domain logic.

- ❌ **INCORRECT:**
```csharp
public class OrderService
{
    private readonly object _lock = new();

    public void ProcessOrder(Order order)
    {
        lock (_lock) // Concurrency policy coupled to business workflow
        {
            Validate(order);
            SaveToDatabase(order);
        }
    }
}
```

- ✅ **CORRECT:**
```csharp
// Business logic remains pure POCO
public class OrderService : IOrderService
{
    public void ProcessOrder(Order order)
    {
        Validate(order);
        SaveToDatabase(order);
    }
}

// Concurrency synchronization applied via decorator or boundary queue
public class SynchronizedOrderServiceDecorator : IOrderService
{
    private readonly IOrderService _inner;
    private readonly SemaphoreSlim _semaphore = new(1, 1);

    public SynchronizedOrderServiceDecorator(IOrderService inner) => _inner = inner;

    public async Task ProcessOrderAsync(Order order, CancellationToken ct)
    {
        await _semaphore.WaitAsync(ct);
        try
        {
            _inner.ProcessOrder(order);
        }
        finally
        {
            _semaphore.Release();
        }
    }
}
```

---

### `[CONC-02]` Limit the Scope of Shared Mutable Data
Prefer immutable data structures (`record`, `IReadOnlyCollection<T>`) or thread-confined state. Avoid sharing mutable memory between threads.

---

### `[CONC-03]` Modern .NET Synchronization Practices
- Never use `Thread.Sleep()`; use `await Task.Delay(...)`.
- Never run blocking waits (`.Result`, `.Wait()`) on asynchronous tasks.
- Never use `lock` over asynchronous invocations; use `SemaphoreSlim`.
- Always propagate `CancellationToken` throughout asynchronous call stacks for clean shutdowns.
- Use platform thread-safe structures (`ConcurrentDictionary`, `Channel<T>`).

---

## 11. Smells & Heuristics Catalog (`[SMELL]`)

This catalog cross-references the smells identified in Chapter 17 of *Clean Code*.

### Environment
- **`[E1]` Build Requires More Than One Step:** The entire solution must compile using a single command: `dotnet build`.
- **`[E2]` Tests Require More Than One Step:** All automated tests must execute with one command: `dotnet test`.

### Functions
- **`[F1]` Too Many Arguments:** Maximum 3 arguments. If more are needed, encapsulate into an argument object.
- **`[F2]` Output Arguments:** Prohibited. Return results explicitly.
- **`[F3]` Flag Arguments:** Prohibited. Split into distinct methods.
- **`[F4]` Dead Function:** Methods with 0 references must be deleted immediately.

### General
- **`[G1]` Multiple Languages in One Source File:** Minimize mixing C#, raw SQL, HTML/JS strings, and regex in the same file. Extract queries and scripts to dedicated files or constants.
- **`[G2]` Obvious Behavior Is Unimplemented:** Follow the Principle of Least Surprise. Implement case-insensitivity or standard conversions if intuitively expected.
- **`[G3]` Incorrect Behavior at Boundaries:** Test all boundary conditions (`0`, `-1`, empty collections, max ranges, leap years).
- **`[G4]` Overridden Safeties:** Never suppress compiler warnings (`#pragma warning disable`) or ignore tests (`[Ignore]`) without a justified, documented reason.
- **`[G5]` Duplication (DRY):** Eliminate identical lines or structural duplication using algorithms, templates, or delegates.
- **`[G6]` Code at Wrong Level of Abstraction:** Keep high-level policy in base abstractions and low-level details in derived implementations.
- **`[G7]` Base Classes Depending on Derivatives:** Base classes must have zero references to their derived classes.
- **`[G8]` Too Much Information:** Keep interfaces tight and cohesive. Expose the minimum number of methods and properties.
- **`[G9]` Dead Code:** Eliminate unreachable `if` blocks, unused private variables, and methods that are never called.
- **`[G10]` Vertical Separation:** Declare local variables close to usage; place private methods immediately below their callers.
- **`[G11]` Inconsistency:** Follow identical patterns for identical concerns throughout the entire solution.
- **`[G12]` Clutter:** Remove empty constructors, empty files, and noise comments.
- **`[G13]` Artificial Coupling:** Do not declare generic utility functions or general enums inside specialized classes.
- **`[G14]` Feature Envy:** A method must belong to the class whose data it manipulates most.
- **`[G15]` Selector Arguments:** Avoid passing codes, enums, or booleans to select behavior inside a method. Split the method.
- **`[G16]` Obscured Intent:** Avoid run-on expressions and unreadable compound statements.
- **`[G17]` Misplaced Responsibility:** Place constants and functions where the reader naturally expects them.
- **`[G18]` Inappropriate Static:** Prefer instance methods to static methods unless the operation is purely mathematical, stateless, and has zero chance of polymorphic variance.
- **`[G19]` Use Explanatory Variables:** Break compound expressions into well-named intermediate variables.
- **`[G20]` Function Names Must Say What They Do:** Method signatures must clearly describe whether they mutate the instance or return a new object.
- **`[G21]` Understand the Algorithm:** Refactor until the algorithm is completely transparent; do not stop at "it passes tests."
- **`[G22]` Make Logical Dependencies Physical:** If a caller assumes a dependency exists (e.g., page size), pass that dependency explicitly via contract or constructor.
- **`[G23]` Prefer Polymorphism to If/Else or Switch/Case:** Use the "One Switch Rule": at most one switch statement per type selection, encapsulated inside a factory.
- **`[G24]` Follow Standard Conventions:** Adhere strictly to .NET coding standards.
- **`[G25]` Replace Magic Numbers with Named Constants:** Replace numbers (`86400`) and literal tokens (`"Admin"`) with typed `const` or `static readonly` fields.
- **`[G26]` Be Precise:** Use `decimal` for currency; handle rounding explicitly; check for nulls at boundaries.
- **`[G27]` Structure Over Convention:** Enforce architectural decisions through types, interfaces, and compiler constraints rather than oral agreements.
- **`[G28]` Encapsulate Conditionals:** Wrap complex predicates into descriptive booleans or methods.
- **`[G29]` Avoid Negative Conditionals:** Prefer `if (isEnabled)` over `if (!isNotDisabled)`.
- **`[G30]` Functions Should Do One Thing:** Break multi-phase operations into distinct methods.
- **`[G31]` Hidden Temporal Couplings:** If operations must occur in sequence, enforce the order by passing the output of step A as the argument to step B.
- **`[G32]` Don’t Be Arbitrary:** Maintain consistent structure across the solution.
- **`[G33]` Encapsulate Boundary Conditions:** Assign boundary offsets (e.g., `index + 1`) to explanatory variables.
- **`[G34]` Functions Should Descend Only One Level of Abstraction:** High-level policy must not mix with low-level syntactical operations.
- **`[G35]` Keep Configurable Data at High Levels:** Declare environment constants, port defaults, and timeouts at top-level configuration roots.
- **`[G36]` Avoid Transitive Navigation:** Do not let classes navigate deep object graphs (`a.GetB().GetC()`).

### C# / .NET Specifics
- **`[J1]` Clean Namespace Directives:** Use `global using` files for ubiquitous namespaces. Remove redundant directives.
- **`[J2]` Don't Inherit Constants:** Access constants directly or via `using static`; never inherit a class/interface purely for constant visibility.
- **`[J3]` Enums Over Constants:** Use strongly-typed `enum` or the Smart Enum pattern instead of raw integer constants.

### Tests
- **`[T1]` Insufficient Tests:** Test suites must test everything that could break.
- **`[T2]` Use a Coverage Tool:** Identify unexecuted branches and error handlers.
- **`[T3]` Don’t Skip Trivial Tests:** Tests document expected behavior.
- **`[T4]` An Ignored Test Is an Ambiguity:** Investigate and resolve ignored tests; do not leave them indefinitely.
- **`[T5]` Test Boundary Conditions:** Write tests for the perimeter of algorithms.
- **`[T6]` Exhaustively Test Near Bugs:** Where one bug appears, others usually hide.
- **`[T7]` Patterns of Failure Are Revealing:** Diagnose root causes by analyzing test failure patterns.
- **`[T8]` Test Coverage Patterns Are Revealing:** Review uncovered code to identify untested edge-case scenarios.
- **`[T9]` Tests Must Be Fast:** Slow tests get skipped. Keep unit tests running in milliseconds.

---

## Execution Directives for AI Models

1. **Deterministic Style:** Never emit generic, untyped collections (`ArrayList`), raw hashtables, or unencapsulated public fields.
2. **Zero Dead Code:** Never emit placeholder functions that throw `NotImplementedException`, dead code, or commented-out blocks.
3. **No Flag Arguments:** When an instruction asks for an action with an on/off option, generate two distinct methods.
4. **Boundary Protection:** Always sanitize inputs with `ArgumentNullException.ThrowIfNull` or guard clauses at the boundary.
5. **Modern C# Idioms:** Utilize C# 12/13 features (records, pattern matching, switch expressions, file-scoped namespaces, nullable reference types) whenever they eliminate noise and increase readability.
6. **Concise Blocks & Expression-Bodied Members:** Always omit redundant `{}` braces for single-statement control-flow branches (with statement placed on an indented new line), and use expression-bodied syntax (`=>`) for single-expression methods, properties, and getters.
```