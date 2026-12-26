---
name: voidwright-retire-worktrees
description: Use to audit or retire explicitly identified completed Voidwright Git worktrees. Default to inspection for audit requests.
---

# Retire a completed checkout

1. From the primary checkout run `git worktree list --porcelain`. Match the requested path, branch and HEAD. Resolve the absolute path. Exclude the primary checkout, active assignments, locked worktrees and ambiguous matches.
2. Inspect `git -C "<path>" status --short --untracked-files=all`, `git -C "<path>" status --short --ignored` and `git -C "<path>" stash list`. Stashes are shared. Identify unique reports, assets, work records and local configuration even if ignored. Preserve anything needed before removal.
3. Verify integration against the intended target with `git merge-base --is-ancestor <head> <target>`. For squash or rebase merges, check the exact merged PR and compare changes. If the target is stale or unique work remains uncertain, leave the checkout in place.
4. Report eligibility and blockers per path. For a dry run, finish here. For an authorised removal, recheck path, HEAD, ownership and status immediately before running `git worktree remove "<path>"` from the primary checkout. Stop on refusal. Never force removal or discard edits.
5. Verify the result with `git worktree list --porcelain` and primary checkout status. Report retained branches and outstanding work. Branch deletion and shared tool or cache removal are separate operations.
