# Spec: Summaries

## 1. Scope

A Summary is an AI narrative of one User over one period: a Day, a Week, a Month, a Quarter, or a Year (see [CONTEXT.md](../../CONTEXT.md#summaries)). This spec covers the run of a Summary and what a person sees after it. It starts with the rule of issue #196, and the other rules of Summaries come in when a change touches them.

## 2. Entities and states

| Entity | Root of | Fields that a user sets | States |
|---|---|---|---|
| `Summary` | | None. A run writes it. | Generating, Ready, Failed (stored) |

| From | To | Method | Who |
|---|---|---|---|
| none, Ready, Failed | Generating | `Summary.WithFirstRun`, `Summary.BeginRun` | An open of the period, or the nightly job |
| Generating | Ready | `Summary.Complete` | The run of the same `RunId` |
| Generating | Failed | `Summary.Fail` | The run of the same `RunId`, or the watch of its job |

A person sees a status that `Summary.StatusFor` derives from the stored state and the sources of the period now. `Missing` and `Stale` are never stored.

| Stored state | Sources now | Status |
|---|---|---|
| any | none | Missing |
| Generating | some | Generating |
| Failed, no words | some | Failed |
| Ready, or Failed with words | the fingerprint that the words read | Ready |
| Ready, or Failed with words | another fingerprint | Stale |

## 3. Rules

| ID | Rule | Enforced by | Backstop |
|---|---|---|---|
| SUM-1 | A failed run keeps the words of the last run that ended Ready. When the sources changed after those words, the Summary shows as Stale with the words, the time they were written, and the reason of the failure, and the person can retry. So a person does not lose a readable Summary only because they opened it with no model provider. | `Summary.Fail`, `Summary.StatusFor`, `SummaryMapper.ToSummaryDto`, `SummaryPanel` | |

## 4. Permissions

None. A Summary is part of the journal of its User, so SES-14 and SES-15 of [sessions.md](sessions.md) decide who reads it.

## 5. Endpoints and tools

| Feature | HTTP | MCP tool | Permission |
|---|---|---|---|
| `GenerateSummary` | `POST /api/v1/summaries/{period}/{date}/generate` | | None |
| `GetSummary` | `GET /api/v1/summaries/{period}/{date}` | | None |
| `GetSummaryById` | `GET /api/v1/summaries/{id}` | | None |

## 6. Messages

| Rule | Status | Message |
|---|---|---|
| SUM-1 | Stale with a failure | Out of date. Something in this period changed after the Summary was written. |
| SUM-1 | Stale with the failure `NoModelProvider`, in the alert with Retry | An Admin must connect a model provider, pick a model, and make it active first. |

## 7. Time zones

| Value | Stored as | Shown in the zone of |
|---|---|---|
| Start of the period | `date`, a Journaling day | The zone of each Session (SES-3) |
| Time the words were written | `GeneratedAt`, UTC | The browser |

## 8. Open decisions

None.
