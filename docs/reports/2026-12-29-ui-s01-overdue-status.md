# UI/UX rollout S01 — overdue status and the Top 5 KPI

**Date:** 2026-12-29 · **Author:** Claude Code (cloud session) · **Base:** `origin/dev` `83f2d3a` ·
**Branch:** `feat-ui-s01-overdue-status` · **Plan:** [Phase 0](../plans/2026-12-29-wpf-ui-ux-rollout.md)

Labels: **OBSERVED** means a command or test ran and printed it. **NOT RUN** means it was not executed.

## 1. Result

- Mock sample, fixed date 2026-12-29: 9 Quá hạn, 1 Chú ý, 4 Đã xong, 0 Khẩn cấp, 0 An toàn. Top 5 is 4 Quá hạn and 1 Chú ý,
  so the safe share is 0 %, not 80 % (OBSERVED).
- Priority scores, sort order, the Risk Engine and the schema are unchanged. `MucDoCanhBao` stays a Derived column.

## 2. What was built

| Piece | Role |
|---|---|
| `SmartStudyPlanner.Core/Services/TaskStatusEvaluator.cs` | Pure classifier: Done, Overdue, Urgent, Warn, Safe, first match wins |
| `Services/TaskStatusPresentation.cs` | Status to label and to `SeverityXxx` key. An unknown key is neutral, no longer green |
| `Services/LocalDayWatcher.cs`, `Services/PageDayRefresh.cs` | One refresh per local-day change: a one-minute timer, window activation and return through history. Detached on unload and window close |

## 3. Decisions made while implementing

- When the day changes, the Dashboard recomputes today's schedule too, so scores and labels share one date. The optimizer may
  record an `OptimizerRunLog` telemetry row for the new schedule. User data and `Rev` are not written.
- The background toast in `MainWindow` still counts by score ≥ 80, so a task 1–3 days late is announced as "KHẨN CẤP". It is
  outside this slice's file list.
- `DerivedOnlySaveDriftObservationTests.E2_QuanLyTaskViewModelOpen_ThenAnySave_DoesNotDriftHeldRow` now passes a clock before
  its staged deadline (2026-02-02). With the real clock that task is overdue. Its assertions are unchanged.

## 4. Verification

The session ran the Windows test assembly under Wine on Linux, because no Windows machine was available.

- Suite: **1264 passed / 6 failed / 1 skipped**. Baseline at `83f2d3a` in the same setup: 1215 / 6 / 1 (OBSERVED). The same 6
  fail in both runs: 1 needs `git` on the path, 3 `CoreAssemblyPurityTests` need a framework-dependent runtime, and 2
  `AppStartupFileBasedTests` find no backup file under Wine. The Windows CI run on the PR decides these.
- Dashboard and task list rendered in both themes from sample data and checked by eye (OBSERVED, Wine).
- NOT RUN: the app on real Windows; a real sleep and resume; a real midnight.
