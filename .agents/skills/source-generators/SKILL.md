---
name: source-generators
description: Picks a source generator before reflection. Use when you are about to call `GetProperties`, `GetCustomAttribute`, `Activator`, `MakeGenericType`, `new Regex`, or a `JsonSerializer` overload with no `JsonTypeInfo`, when you add a mapper, a regex, a value object, or a JSON payload, or when RS0030 names a reflection or regex API.
---

# Source generators

## Procedure

1. Name the job: a map, a match, a JSON payload, a value object, test data, or a type scan.
2. Find the job in the table "The generators of the template" of `docs/backend/source-generators.md`. If a generator does the job, use it, and stop here.
   - **A map.** Write a Mapperly mapper. See `docs/backend/dtos-and-mappings.md`.
   - **Test data.** Use the `test-entity-graph` skill.
3. If the code is a startup scan, an OpenAPI transformer, a per-type cache, or a test, reflection is allowed. On a request path, cache the result for each type.
   - If the API is not banned, put a comment above the call that names the kind.
4. If neither step fits, stop. Name the case in the pull request.

## Review the result

Before you call the change done, make sure that each item is true:

- [ ] Each reflection call in the diff outside `tests/` has a kind comment or an RS0030 suppression. The justification names the kind.
- [ ] Each reflection call on a request path reads each type one time, then keeps the result.
