const el = (tag, text, className) => {
  const node = document.createElement(tag);
  if (text !== undefined && text !== null) node.textContent = text;
  if (className) node.className = className;
  return node;
};

const sev = s => el("span", s, `sev ${s.toLowerCase()}`);

function issueNode(issue) {
  const p = el("p", null, "issue");
  p.append(sev(issue.severity), " ", issue.message);
  p.append(el("span", issue.suggestion, "hint"));
  return p;
}

function medCell(entries) {
  const td = document.createElement("td");
  if (entries.length === 0) {
    td.append(el("span", "Not listed", "missing"));
    return td;
  }
  for (const e of entries) {
    const box = el("div", null, `med${e.active ? "" : " inactive"}`);
    box.append(el("div", e.display, "name"));
    const dose = [e.instructions, e.dailyDoseMg ? `${e.dailyDoseMg} mg/day` : e.asNeeded ? "as needed" : null].filter(Boolean).join(" · ");
    box.append(el("div", dose, "dose"));
    const label = e.resourceType === "MedicationDispense" ? `filled ${e.date ?? ""}` : e.status;
    box.append(el("span", e.active ? label : `${label}, not current`, "tag"));
    td.append(box);
  }
  return td;
}

async function load() {
  const report = await (await fetch("api/report/sample")).json();

  const counts = document.getElementById("counts");
  for (const s of ["High", "Medium", "Low", "Info"]) {
    const box = el("span", null);
    box.append(sev(s), ` ${report.issueCounts[s] ?? 0}`);
    counts.append(box);
  }
  document.getElementById("cross").replaceChildren(...report.crossIssues.map(issueNode));
  document.getElementById("asof").textContent = `As of ${report.asOf}. Pharmacy fills count as current until their days supply plus 30 days has passed.`;

  const table = document.createElement("table");
  const head = document.createElement("tr");
  head.append(el("th", "Medication"));
  for (const s of report.sources) head.append(el("th", `${s.label} (${s.role === "Plan" ? "plan" : "history"})`));
  head.append(el("th", "Differences"));
  const thead = document.createElement("thead");
  thead.append(head);
  const tbody = document.createElement("tbody");

  for (const row of report.rows) {
    const tr = document.createElement("tr");
    const ing = el("td", row.ingredient, "ing");
    ing.append(el("span", row.drugClass ?? "", "cls"));
    tr.append(ing);
    for (const s of report.sources) tr.append(medCell(row.entries.filter(e => e.source === s.label)));
    const issues = document.createElement("td");
    if (row.issues.length === 0) issues.append(el("span", row.status, "row-status"));
    else issues.append(...row.issues.map(issueNode));
    tr.append(issues);
    tbody.append(tr);
  }

  table.append(thead, tbody);
  document.getElementById("grid").replaceChildren(table);
}

load();
