# Voidwright agent instructions

## Start each task

- Confirm the checkout with `git rev-parse --show-toplevel`, `git status --short --branch`, `git rev-parse HEAD` and `git worktree list`. Check the remote before any GitHub operation. The upstream is `IROverRated/Voidwright`.
- Read the relevant code, tests and README commands. Consult the matching sections of `docs/GDD.md` for design intent. Keep proposals and deferred features outside implementation unless the task calls for them.
- Preserve unrelated changes. If another worker edits an assigned file, compare the changes and coordinate ownership before continuing in that file.

## Coordinate parallel changes

- For a multi-agent assignment, designate one integrator. Record the base commit, deliverable, file ownership, shared contracts and acceptance checks in the task handoff. Assign each writable path to one worker at a time.
- Use a separate branch and checkout for each concurrent writer. From the main checkout, a sibling such as `git worktree add -b task/<slug> ../Voidwright-<slug> <base-sha>` preserves the launcher's relative tools path. Substitute real values and check for existing branches and directories first. Reuse an assigned checkout.
- Agree on changes to `Settings`, `Star`, `Lane`, `Map`, CLI JSON and generator version before splitting dependent work. Assign one owner for shared files such as `tests/Tests/Program.cs`, `voidwright.cmd` and design documents. Reviewers inspect the specified commit without editing it.
- Keep build directories isolated. Use unique temporary report names outside tracked baselines. Run timing comparisons without concurrent benchmarks or heavy builds.
- Return branch, base and resulting commit or uncommitted state, touched paths, commands, outcomes and unresolved dependencies. The integrator checks the combined diff and reruns affected checks after integration. Follow the task's authority for commits, pushes, PRs, merges and cleanup.

## Preserve project boundaries

- Keep `src/Galaxy/` pure C# on .NET 10. Use double-precision X/Y world coordinates. Keep Godot types, camera transforms and display precision in `src/Viewer/` (Godot 4.8 .NET).
- Use the shared generator from `src/Cli/` and `src/Viewer/`. Keep CLI JSON on stdout when no output path is supplied and diagnostics on stderr. Return nonzero on invalid input.
- Preserve deterministic random streams, stable IDs, canonical lane order, minimum separation and connected routes. Bound retries and explain infeasible settings. For intentional output changes, review the version in `src/Galaxy/Generator.cs`, validation in `src/Galaxy/Checks.cs`, known-seed fixtures and documentation together. Investigate fixture drift before updating expectations.
- Keep SDKs, editor binaries, caches, local profiles and credentials outside the public repository. Use `voidwright.cmd` from the checkout root. The Windows layout resolves tools under `../../../Tools` (or `../../Tools`). Keep `Reports/` as reference data unless refreshing baselines is in scope.

## Verify changes

- For C# changes run `.\voidwright.cmd test`. Cover regressions in the dependency-free executable under `tests/Tests/`.
- For generation changes run both `.\voidwright.cmd validate --shape spiral --systems 100 --seeds 1000` and `.\voidwright.cmd validate --shape ellipse --systems 100 --seeds 1000`. Report failing settings and seed. Check CLI changes with valid and invalid commands and inspect their output and exit codes.
- For viewer or shared generator changes run `.\voidwright.cmd smoke` and confirm the `Atlas OK` line. For viewer UI, HUD, or visual changes, capture real rendered screenshots with `.\voidwright.cmd capture <scratch-path.png> [title|campaign|combat|intel|fleet|dock]` and visually inspect the PNGs with `read_file` to verify alignment and zero overlaps (headless `.\voidwright.cmd smoke` only checks compilation and leaks, not visual layout).
- For performance claims compare `.\voidwright.cmd benchmark --module galaxy --systems 1000 --seed 42 --runs 25` before and after on the same host. Report median, p95 and allocations. Distinguish generation time from validation, rendering and startup.
- For documentation or skill changes verify references, commands and frontmatter. Keep both GDD formats aligned when changing design content. Inspect the final diff and run `git diff --check` and `git diff --cached --check` where applicable.

## Load the relevant local skill

- Architecture or interface review — [.agents/skills/voidwright-architecture/SKILL.md](.agents/skills/voidwright-architecture/SKILL.md)
- Stalled investigation — [.agents/skills/voidwright-unblock/SKILL.md](.agents/skills/voidwright-unblock/SKILL.md)
- Explicit unattended issue batch — [.agents/skills/voidwright-overnight/SKILL.md](.agents/skills/voidwright-overnight/SKILL.md)
- Requested worktree audit or retirement — [.agents/skills/voidwright-retire-worktrees/SKILL.md](.agents/skills/voidwright-retire-worktrees/SKILL.md)
