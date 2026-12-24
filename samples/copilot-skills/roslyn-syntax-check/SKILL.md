---
name: roslyn-syntax-check
description: Enforce project-specific C# policies with the Roslyn Syntax API. Use for PropertyOnly-class and NoReflectionSyntaxPolicy checks; do not use for ordinary build errors.
license: ISC
---

# Roslyn project policy check

Use the single C# file-based app in this skill to check one C# source file.

1. From the directory that contains this `SKILL.md`, run:

   ```pwsh
   dotnet run --file .\CheckPolicies.cs -- <path-to-source.cs>
   ```

2. The checker enforces two compile-valid, project-specific policies:
   - `PROPERTY-ONLY`: a normal `class` declaration directly written with
     `[PropertyOnly]` or `[PropertyOnlyAttribute]` may contain only property declarations.
   - `NO-REFLECTION`: a deliberately named `NoReflectionSyntaxPolicy` rejects recognizable
     `System.Reflection` namespace imports, `Activator.CreateInstance`,
     `Type.GetType`, and the `MemberInfo` identifier name.
3. Interpret the exit code:
   - `0`: no policy violation was found. This does not prove that the source parses,
     compiles, or passes semantic analysis.
   - `1`: one or more policy violations were found.
   - `2`: the command was invalid, or the input file could not be read.
4. Report the exact diagnostics and exit code.

This is a Syntax API check, not a replacement for compilation or semantic analysis.
The `PROPERTY-ONLY` check recognizes only `class` declarations carrying the exact
attribute name directly. It does not cover `record class`, attribute aliases, or
attribute application inherited across `partial` declarations.
The reflection checks are conservative text-and-shape matching: they can
miss indirect or aliased calls and can flag coincidental type/member names. They are not
an exhaustive reflection ban.
