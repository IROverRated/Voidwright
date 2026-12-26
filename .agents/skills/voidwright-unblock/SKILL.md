---
name: voidwright-unblock
description: Use when Voidwright builds, generation, validation, rendering or integration repeatedly fail without new evidence.
---

# Recover from a stalled task

Record the expected result, exact command, checkout, failing input, first relevant error and what the last attempt ruled out. Stop repeating an unchanged command unless testing an intermittent failure.

## Isolate the failing layer

- Tool discovery or restore — inspect the launcher and resolved tools directory from this checkout. Verify the local SDK, Godot .NET edition and configured NuGet feed. Check path depth for nested worktrees before changing dependencies.
- Generation — reproduce with the reported seed, shape, count, spacing and arms. Run validate with that seed and --seeds 1. Reduce one dimension at a time while retaining the original failing case. Compare the first changed star or lane with a known-good revision.
- Viewer — reproduce with identical CLI settings, then run smoke. Separate a missing assembly or scene failure from camera, picking or input behaviour. A headless pass cannot validate the displayed map.
- Integration — compare base, current HEAD and worker changes. Identify the specific overlapping contract and notify its assigned owner. Keep independent work moving.
- Repository access — verify the selected remote and account without printing tokens. Distinguish network failure, missing permission and branch policy. Preserve local work.

Test one different cause at a time. When a fix works, add the smallest regression case and rerun the original command. If a decision or capability is missing, report the blocker, evidence, preserved work and precise action needed. Do not disable checks or replace expected outputs to hide a failure.
