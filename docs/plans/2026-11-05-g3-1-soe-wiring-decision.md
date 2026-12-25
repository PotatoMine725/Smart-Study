# G3-1 — Wire the SOE into production: decision record

**Ruled:** 2026-11-05, by the owner · **Recorded:** 2026-12-25 (follow-up **F-1** of the Phase 0 report)
**Status:** ratified. Do not reopen without a new owner ruling.
**Answers:** Q-1..Q-5 of the [Phase 0 recon](../reports/2026-11-05-g3-1-soe-wiring-recon.md) §4.
**Implementation:** [report](../reports/2026-12-25-g3-1-soe-wiring.md).

## Context

Epic 3 shipped the optimizer (`IScheduleOptimizer.Optimize`) with no production caller. Phase 0 measured what
wiring it would change: about one schedule in six, objective +2.8% (corpus) / +8.1% (generated family), no
effect on feasibility, and today's planned minutes never go up. It then put five questions to the owner.

## Rulings (verbatim from the Phase 1 brief)

- **Q-1:** wire it.
- **Q-2:** the optimizer may move work out of today. Accepted as the composition of CP-3 (earliest-feasible) and
  T3.9 §8 (`LoadRebalanceStage`). Feasibility is still guarded by `ConstraintValidator`. No stage change.
- **Q-3:** option **C**. `OptimizingWorkloadService : IWorkloadService` decorates `WorkloadServiceImpl` and is registered
  in its place. A **code-level kill switch** (one place, default ON) chooses between the decorator and the plain impl.
  There is **no user-visible toggle**.
- **Q-4:** telemetry is **deduped** by an input hash (skip `Persist` when the input equals the last persisted one),
  persisted **fire-and-forget** off the UI thread, with **no retention cap** for now. A failed persist never reaches
  the caller. Log it through the existing crash/diagnostic logger.
- **Q-5:** projection **merges** same-day chunks of one task into one row (minutes summed), then **renumbers** each
  task's remaining rows "(Phần 1..k)" by date. If k = 1 the row gets the plain task name.

## Amendment to Q-2 (owner, 2026-12-25, after the PR #118 review)

- **Work already past its deadline is never moved to a later day.** Q-2 otherwise stands: other work may leave today.
- **Why.** `ConstraintValidator` counts late tasks and late minutes, not days late, so postponing an overdue chunk
  looked admissible. Q-2 and the Phase 0 metrics did not cover this case.
- **How.** When `Optimize` postpones overdue work, `OptimizingWorkloadService` shows the allocator's schedule instead.
  Restoring only that chunk could exceed the day's capacity. No stage or validator change.
- **Effect.** 7 of the 57 changed Phase 0 scenarios keep the allocator's schedule; 50 of 350 (one in seven) still change.
- **Telemetry.** `OptimizerRunLogs` still records the optimizer's run, including when its schedule is not shown.

## Where each question was raised

| Ruling | Phase 0 evidence |
|---|---|
| Q-1 | §3a effect size, §3f cost |
| Q-2 | §3c what the user sees, §3g.1 tension with CP-3 |
| Q-3 | §3b options A–D |
| Q-4 | §3d telemetry, §3f persist cost |
| Q-5 | §3a projection hazards, §3g.2 |

## Consequences accepted with the rulings

- On roughly one schedule in seven (one in six before the Q-2 amendment), the Dashboard's "today" plan gets shorter.
- The Workload Balancer and the Dashboard agree, because both resolve the same `IWorkloadService`.
- `OptimizerRunLogs` is no longer expected to be empty, and it grows without a cap.
- Allocator behaviour and its characterization tests are unchanged.

## Not decided here

User-visible toggle, a retention cap, `MaTask` on `ScheduledTask` (mobile spec C-6), what the stage optimizes, and
making the deadline tier live.
