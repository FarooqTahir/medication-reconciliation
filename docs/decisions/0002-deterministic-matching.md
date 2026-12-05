# 0002: Match medications with deterministic rules, not a model

Status: accepted

## Context

The same drug shows up as "Losartan Potassium 50 MG Oral Tablet" with an RxNorm code from the EHR, as a plain pharmacy name, and as "losartan 50mg" typed by a patient. Matching them is the core of reconciliation, and a clinician has to be able to see why two entries matched.

## Decision

`DrugText` reads the ingredient, strength and form from the name with fixed rules: salt words such as potassium or hydrochloride are dropped, mcg and g are converted to mg, and extended release is detected in its common spellings. Entries are grouped by ingredient, and doses are compared as mg per day (strength × dose × doses per day), so two 500 mg tablets match one 1000 mg tablet.

## Consequences

- The same input always gives the same result, and each rule has a test.
- Combination products, brand-only names and liquids measured per mL are not parsed yet. A production version would map RxNorm codes to ingredients with RxNav or a licensed drug database and use text parsing only as a fallback.
- The drug class table in `drug-classes.json` is a small example for the demo. It is not a clinical knowledge base.
