---
title: "Aggregates and invariants"
description: "Why the catalog model builds values that cannot be invalid, groups its changes behind two aggregate roots, and leaves the rules that no single object can guarantee to the database, and which tests prove each rule."
type: explanation
audience: [learners, contributors]
tools: [cscheck, stryker-net, efcore]
last-verified: 2026-12-01
owner: "@RostomOhannessian"
---

# Aggregates and invariants

A rule such as "a discontinued product cannot get a new price" is easy to state and hard to keep. If it lives in the endpoint, a background job that calls the same code skips it. If it lives in a validator, a second validator forgets it. And a rule that was true when a request read the data can be false when the request writes it, because another request changed the data in between. This page explains the two ideas that the catalog uses against that: objects that cannot hold an invalid state, and a clear answer to who owns each rule.

## The idea

An **invariant** is a rule that must hold whenever the data is at rest. An **aggregate** is a small group of objects that change together, reached through one object, the **root**. The root is the only door in, so it can refuse any change that would break an invariant of the group.

| Term | Meaning in the catalog |
| --- | --- |
| Value object | An immutable value that is valid when it exists, such as `Sku` or `Money`. Two values with the same content are equal |
| Aggregate root | `Product` or `Category`, both derived from [`AggregateRoot<TId>`](../../src/Catalog.Domain/Common/AggregateRoot.cs) |
| Invariant | A rule that one aggregate can guarantee alone, such as "a discontinued product keeps its price" |
| Cross-aggregate rule | A rule that needs a second aggregate or the whole table, such as "a product goes only into an active category" or "a SKU is unique" |
| Result value | A refused rule returned as a `DomainResult`, not thrown. A null argument is a bug and throws |

Not every rule can live in an object. An object sees only itself, so the rules fall into three groups, and each group has a different owner.

```mermaid
flowchart LR
  accTitle: Where each kind of rule is enforced in the catalog
  accDescr: A field of a request is checked by a value object factory such as Sku.Create. A rule of one product is checked by an operation of the Product aggregate. A rule that needs a category is checked by the same operation, which takes the Category as an argument. A rule that needs the whole table, the unique SKU, and a change made by another request at the same time are checked by the database index and the row version.
  Field[Field of a request] --> Value[Value object<br/>Sku.Create, Money.Create]
  Value --> Root[Aggregate operation<br/>Product.Update]
  Category[Category loaded by the use case] --> Root
  Root --> Save[Unit of work save]
  Save --> Database[Unique SKU index<br/>and row version]
```

## How this repository applies it

The table shows who owns each kind of rule and what proves it. The paragraphs below explain the four owners.

| Rule | Owner | Proof |
| --- | --- | --- |
| A name is trimmed and has 1 to 200 characters | The `ProductName` value object | [`NameTests`](../../tests/Catalog.Domain.Tests/NameTests.cs) (REQ-DOM-002) |
| An amount has the decimal places of its currency and is never rounded | The `Money` value object | [`MoneyPropertyTests`](../../tests/Catalog.Domain.Tests/MoneyPropertyTests.cs) (REQ-DOM-002) |
| A discontinued product keeps its price and its category | `Product.Update` | [`ProductLifecyclePropertyTests`](../../tests/Catalog.Domain.Tests/ProductLifecyclePropertyTests.cs) (REQ-DOM-003) |
| A product goes only into an active category | `Product.Create` and `Product.Update`, which take the `Category` | [`ProductTests`](../../tests/Catalog.Domain.Tests/ProductTests.cs) (REQ-DOM-005) |
| A SKU is unique across the catalog | The pre-check of the use case, then the unique index | [`UnitOfWorkTests`](../../tests/Catalog.Infrastructure.Tests/UnitOfWorkTests.cs) (REQ-DATA-001) |
| A stale writer cannot overwrite a newer change | The `rowversion` column | `UnitOfWorkTests` (REQ-DATA-001) |

**Values that cannot be wrong.** Each value object has a private constructor and a static `Create` that returns a result, so no code downstream needs to check again ([ADR-0029](../adr/0029-domain-model-and-mutation-baseline.md)). [`Sku`](../../src/Catalog.Domain/Products/Sku.cs) is upper-cased, and white space is refused and never trimmed, because the contract's pattern refuses it. [`Money`](../../src/Catalog.Domain/Pricing/Money.cs) has exactly the decimal places of its currency, and an amount that would need rounding is refused and never rounded. The rules are in [the domain model reference](../reference/domain-model.md#value-objects).

**Rules of one aggregate.** [`Product.Update`](../../src/Catalog.Domain/Products/Product.cs) replaces the name, the description, the price, and the category in one step, and either every change is accepted or none is. A discontinued product refuses a new price and a new category and still changes its name. A value equal to the current one records nothing, so a repeated `PUT` is harmless. The example tests in [`ProductTests`](../../tests/Catalog.Domain.Tests/ProductTests.cs) cover each case, and [`ProductLifecyclePropertyTests`](../../tests/Catalog.Domain.Tests/ProductLifecyclePropertyTests.cs) runs random sequences of operations and compares the product with a snapshot taken before each call, so it proves that a refused call changes nothing (REQ-DOM-003).

**A rule that needs another aggregate.** A product is created in, or moved to, an active category. `Product.Create` and `Product.Update` take the `Category` as an argument and not only its identifier, so the compiler stops code that skips the check (REQ-DOM-005). The rule applies to the assignment: `A_product_keeps_a_category_that_was_discontinued_after_it_was_assigned_and_can_still_change` shows that a product that stays in a category that was discontinued later can still change, so a repeated `PUT` does not start to fail because someone else discontinued the category.

**Rules that no object can guarantee.** The model does not pretend to own these two.

- **A unique SKU.** The application checks first, to give a friendly error. The rule that cannot be raced is the filtered unique index of the database ([`SchemaTests`](../../tests/Catalog.Infrastructure.Tests/SchemaTests.cs)), and [`UnitOfWorkTests`](../../tests/Catalog.Infrastructure.Tests/UnitOfWorkTests.cs) show that a second product with a taken SKU comes back as `Conflict` with the reason `SkuAlreadyExists` and nothing is stored (REQ-DATA-001).
- **Two writers at once.** Each aggregate table has a `rowversion` column. A writer that loaded an old version gets `PreconditionFailed`, and the table keeps the first writer's change (`A_writer_that_loaded_an_old_version_gets_precondition_failed_and_changes_nothing`). The version reaches HTTP as the `ETag` ([HTTP correctness](http-correctness.md)).

**Time and identity come from outside.** Every operation that changes state takes a `TimeProvider`, and the aggregates take an identifier and never make one, so a test controls both. The model has no framework, no clock, and no database in it, which [Clean Architecture boundaries](clean-architecture-boundaries.md) explains.

## Trade-offs and what would break

- **More types and more unwrapping.** `Create` returns a result, so every call site unwraps one. ADR-0029 accepts this because the alternative is primitives that every code path must remember to validate.
- **A category can change between the load and the save.** The rule is the state at the time of the command. The foreign key keeps the category present, and the exposure is one request wide (ADR-0029).
- **The storage shape leaks a little.** EF Core must call a constructor to load an aggregate, so the private constructors take every stored value by the name of its property. No rule changed, and the Domain still references the base class library only (the update of 2026-11-02 in ADR-0029, [ADR-0033](../adr/0033-ef-core-mapping-read-model-and-migrations.md)).
- **A rule that is weakly tested is a rule that may not hold.** Coverage says that a line ran, not that a test would notice a change. The mutation run changes the code and asks whether a test fails. The baseline of 2026-10-12 scored the Domain tests at 94.62 percent, and when the two product test files were moved out of the project, the score fell to 81.61 percent and the report listed the surviving mutants in `Product.cs` ([the evidence record](../testing/evidence/2026-10-12-domain-mutation-baseline.md)). The score is a report and does not gate a merge ([Testing pyramid and determinism](testing-pyramid-and-determinism.md)).
- **The model and the contract are two documents written by hand.** [`DomainAgreementTests`](../../tests/Catalog.Contract.Tests/DomainAgreementTests.cs) compares the bounds, the currencies, and the error fields, so a change to one fails until the other agrees.

## Where to go next

- [The domain model](../reference/domain-model.md): every value object, operation, error, and event.
- [ADR-0029](../adr/0029-domain-model-and-mutation-baseline.md): the decisions and the rejected option.
- [Domain events and the outbox](domain-events-and-the-outbox.md): what the aggregates record when a rule accepts a change.
- [CQRS with decorators](cqrs-with-decorators.md): how a use case maps a refused rule to an application error.
- [Clean Architecture boundaries](clean-architecture-boundaries.md): why the model references nothing.
