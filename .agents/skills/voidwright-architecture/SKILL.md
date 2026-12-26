---
name: voidwright-architecture
description: Use for Voidwright architecture reviews, shared model changes, dependency boundaries and refactoring proposals.
---

# Review a Voidwright change

1. Identify the behaviour being changed and its observable acceptance test. Read the relevant GDD section, then trace the current code from the caller to the implementation. For a review, inspect the requested diff against its base.
2. Follow one concrete example through the system. For galaxy generation, trace CLI options and viewer controls through Settings, Generator.Create, Map, validation and presentation. Record where defaults, errors or assumptions diverge.
3. Inspect each proposed boundary. List what callers must know about units, ordering, identity, replay, failure modes and cost. If removing an abstraction would merely move a forwarding call, consider simplifying it. If multiple callers reproduce a rule, put that rule behind one testable interface.
4. Compare the smallest viable change with keeping the current design. Check dependency direction, compatibility with saved snapshots and effects on reproducibility. Require measurements for performance claims.
5. Report findings in impact order with file locations, failure examples, proposed ownership and the smallest regression test. Distinguish observed defects from future risks. When implementation is requested, change one boundary at a time and use the root verification instructions.
