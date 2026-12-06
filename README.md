# Medication Reconciliation

[![CI](https://github.com/FarooqTahir/medication-reconciliation/actions/workflows/ci.yml/badge.svg)](https://github.com/FarooqTahir/medication-reconciliation/actions/workflows/ci.yml)

Compares a patient's admission or discharge orders with what they were actually taking, read from FHIR, and flags every difference for a clinician to resolve. It catches medications left out of the plan, dose changes, drugs stopped in the plan but still being filled, two active drugs from the same class, and risky combinations across sources. The result can also come back as a FHIR `List`.

All data is synthetic. It supports a clinician's review and does not make clinical decisions.

![Discharge orders, pharmacy fills and patient-reported medications side by side with the differences flagged](docs/viewer.png)

## The problem

At every transition of care (admission, transfer, discharge), the medication list has to be checked against what the patient really takes. The Joint Commission has long made this a National Patient Safety Goal (NPSG.03.06.01), and its [Quick Safety issue on transitions of care](https://jointcommission.org/resources/news-and-multimedia/newsletters/Newsletters/quick-safety/quick-safety-issue-26-transitions-of-care-managing-medications) cites studies where 25 to 80 percent of patients had at least one medication discrepancy at discharge.

The information usually exists, but it is spread across sources that disagree. Orders come from the EHR as `MedicationRequest`, fills from the pharmacy as `MedicationDispense`, and the patient's own account as `MedicationStatement`, often typed as free text. Lining them up by hand is slow and easy to get wrong.

## What it checks

| Finding | Severity | Example from the sample data |
| --- | --- | --- |
| `NotInPlan` | High for blood thinners and insulin, Low for as-needed drugs, otherwise Medium | Warfarin is filled and reported, but missing from the discharge orders |
| `DoseChanged` | Medium, High for high-alert drugs | Lisinopril 10 mg/day in the plan, 20 mg/day reported by the patient |
| `StoppedButStillTaken` | Medium | Omeprazole stopped in the plan but filled last week |
| `SameDoseDifferentStrength` | Low | Metformin 2 × 500 mg in the plan, 1 × 1000 mg at the pharmacy |
| `NewInPlan` | Info | Apixaban started at discharge |
| `HistoryDisagrees` | Medium | Two history sources report different doses |
| `RouteMismatch` | Medium | Oral in one source, intravenous in another |
| `TherapeuticDuplication` | High for blood thinners, otherwise Medium | Warfarin and apixaban both active |
| `ClassCombination` | Set per rule, both sample rules are High | ACE inhibitor with ARB, NSAID with an anticoagulant |

Doses are compared as mg per day. A pharmacy fill counts as current until its days supply plus 30 days has passed.

## Run it

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet run --project src/MedRec.Api --urls http://localhost:5083
```

Open http://localhost:5083 to see the sample patient. Or with Docker:

```bash
docker compose up --build
```

The viewer is then at http://localhost:8080.

## API

| Method | Path | What it does |
| --- | --- | --- |
| GET | `/api/report/sample` | Reconciles the three sample bundles |
| POST | `/api/reconcile` | Reconciles your bundles and returns rows, findings and counts |
| POST | `/api/reconcile/fhir-list` | Same input, returns a FHIR `List` with one flagged entry per medication |

Request body:

```json
{
  "asOf": "2026-12-05",
  "sources": [
    { "label": "Discharge orders", "role": "Plan", "bundle": { "resourceType": "Bundle", "entry": [] } },
    { "label": "Pharmacy fills", "role": "History", "bundle": { "resourceType": "Bundle", "entry": [] } }
  ]
}
```

Send exactly one `Plan` source and at least one `History` source. Bundles can hold `MedicationRequest`, `MedicationStatement` and `MedicationDispense`. Other resource types are skipped.

## Tests

```bash
dotnet test
```

22 tests cover name parsing (salts, mcg and g, extended release, free text), every finding type, daily dose against tablet count, old fills dropping out, severity for high-alert and as-needed drugs, and the API, including the FHIR `List` output. One test checks the full sample patient against the planted problems.

## Design decisions

- [0001: Compare a plan against history instead of comparing every source equally](docs/decisions/0001-plan-versus-history.md)
- [0002: Match medications with deterministic rules, not a model](docs/decisions/0002-deterministic-matching.md)

## Limits

- The drug class table and the two combination rules are examples, not a clinical knowledge base.
- Matching uses ingredient names parsed from text. RxNorm codes are read but not looked up.
- Combination products, liquids and weight-based doses are not handled.
- No authentication, and nothing is stored.

## License

[MIT](LICENSE)
