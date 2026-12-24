---
name: dotnet-conventions
description: >
  Coding conventions for C#/.NET code.
  Trigger when writing or reviewing C#/.NET code.
---

## Conventions

- Use `== null` / `!= null` instead of `is null` / `is not null`
- Use primary constructors for DI injection
- Use file-scoped namespaces
- Use positional records for commands, queries, and internal value objects (constructed in code)
- Use `required` + `init` property records for API contracts — requests, responses, DTOs (deserialized from JSON)
- Prefer sealed classes unless inheritance is intended
- Do not add comments to code unless the logic is truly non-obvious
- Avoid `#region` / `#endregion` — prefer small, well-structured classes
- Use collection expression syntax `[]` instead of `new List<T>()`, `new Dictionary<T,V>()`, `Array.Empty<T>()`, etc. when the target type is known and it's possible to use [] WITHOUT explicit conversion like `(List<T>) [propertyName]`
- No trailing empty lines at end of files
