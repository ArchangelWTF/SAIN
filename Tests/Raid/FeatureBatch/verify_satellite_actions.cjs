// Run with the path to the matching Satellite checkout when validating a migration batch.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const satellite = process.argv[2];
assert.ok(satellite, 'Pass the Satellite repository path');
const sain = path.resolve(__dirname, '../../../SAIN');
const source = fs.readdirSync(sain, { recursive: true })
  .filter(name => name.endsWith('.cs') && !name.split(path.sep).includes('obj'))
  .map(name => fs.readFileSync(path.join(sain, name), 'utf8')).join('\n');
const tokens = new Set(Array.from(source.matchAll(/"(SAIN:Action:[^":\n]+:[^":\n]+)"/g), match => match[1]));
assert.ok(tokens.size > 0, 'No native action tokens found');
const web = name => fs.readFileSync(path.join(satellite, 'web', name), 'utf8');
const map = web('livemap.js');
const first = map.indexOf('  const nativeActionFilters =');
const last = map.indexOf('  const doorLabels =', first);
assert.ok(first >= 0 && last > first, 'Cannot locate the map action formatter');
let fr;
vm.runInNewContext(web('lang/fr.js'), { fumsLang: data => { fr = data; } });
let enabled = true;
const format = vm.runInNewContext(map.slice(first, last) + '\nnativeAction', {
  T: key => { assert.ok(Object.hasOwn(fr, key), 'Missing translation for ' + key); return fr[key]; },
  cometActionEnabled: () => enabled
});
const actions = new Set();
for (const token of tokens) {
  const [, , name, phase] = token.split(':');
  actions.add(name);
  enabled = true;
  assert.equal(format(token), fr[name] + ' · ' + fr[phase], token);
  enabled = false;
  assert.equal(format(token), '', 'Filter must hide ' + token);
}
console.log(tokens.size + ' native action/phase pairs checked across ' + actions.size + ' actions.');
