# 0001: Compare a plan against history instead of comparing every source equally

Status: accepted

## Context

A naive comparison treats every list the same and reports anything that is not in all of them. That buries the important cases. A new drug started at discharge is not a discrepancy. A blood thinner the patient takes at home that is missing from the discharge orders is one of the most dangerous.

## Decision

Each source has a role. Exactly one is the **plan**: the admission or discharge orders being checked. The rest are **history**: pharmacy fills, what the patient reports, prior records. The rules follow from the roles: in history but not in the plan is `NotInPlan`, in the plan only is `NewInPlan` (info), stopped in the plan but still filled is `StoppedButStillTaken`, and a dose difference between plan and history is `DoseChanged`.

## Consequences

- The findings match the questions a clinician asks at a transition of care.
- Two history sources that disagree with each other are still reported, as `HistoryDisagrees`.
- The tool never decides which source is right. Every finding comes with a suggested next step for a person to take.
