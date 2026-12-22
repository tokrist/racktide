const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

for (const [file, type, category] of [['bug', 'Bug', 'bug'], ['feature', 'Feature', 'enhancement']]) {
  test(file + ' issue form sets its type, triage labels and required mod selector', () => {
    const form = fs.readFileSync(path.join(__dirname, '../../.github/ISSUE_TEMPLATE', file + '.yml'), 'utf8');
    // Check the forms' inline lists without adding an npm install to the portable suite.
    const [header, body] = form.split(/^body:\s*$/m);
    assert.ok(body, 'Missing form body');
    assert.equal(header.match(/^type:\s*(\w+)\s*$/m)?.[1], type);
    const labels = header.match(/^labels:\s*\[([^\]]+)\]/m)?.[1].split(',').map(s => s.trim()) ?? [];
    for (const label of [category, 'needs-triage']) assert.ok(labels.includes(label), 'Missing label ' + label);

    // A required version or description field must not satisfy the mod check.
    const fields = body.split(/^  - type:/m).filter(field => /^\s*id:\s*mod\s*$/m.test(field));
    assert.equal(fields.length, 1, 'Expected one mod field');
    const [mod] = fields;
    assert.match(mod, /^\s*dropdown\s*$/m);
    assert.match(mod, /^\s*validations:\s*\{?\s*required:\s*true\s*\}?\s*$/m);
    const options = mod.match(/\boptions:\s*\[([^\]]+)\]/)?.[1].split(',').map(s => s.trim()) ?? [];
    for (const name of ['Console', 'CableFlow', 'Swap']) assert.ok(options.includes(name), 'Missing option ' + name);
  });
}
