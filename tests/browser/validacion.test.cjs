const { test } = require('node:test');
const assert = require('node:assert/strict');
const vm = require('node:vm');
const fs = require('node:fs');
const source = fs.readFileSync(require('node:path').join(__dirname, '../../wwwroot/js/validacion-es.js'), 'utf8');

// Resumen y campos simulados: sólo lo que usa depurar().
function ejecutar(resumenTextos, camposTextos) {
    const items = resumenTextos.map(t => ({ textContent: t, hidden: false }));
    const campos = camposTextos.map(t => ({ textContent: t }));
    const form = { querySelectorAll: () => campos };
    const resumen = { hidden: false, closest: () => form, querySelectorAll: () => items };
    vm.runInNewContext(source, {
        window: {}, CSS: { escape: x => x }, MutationObserver: class { observe() {} },
        document: { readyState: 'complete', querySelectorAll: () => [resumen] }
    });
    return { items, resumen };
}

test('un error del resumen con su campo visible se oculta', () => {
    const { items, resumen } = ejecutar(['El campo Motivo es obligatorio.'], ['El campo Motivo es obligatorio.']);
    assert.equal(items[0].hidden, true);
    assert.equal(resumen.hidden, true);
});

test('dos errores con el mismo texto y un solo campo: se conserva el que no tiene campo', () => {
    const t = 'Este campo es obligatorio.';
    const { items, resumen } = ejecutar([t, t], [t]);
    assert.deepEqual(items.map(i => i.hidden), [true, false]);
    assert.equal(resumen.hidden, false);
});

test('dos errores iguales con dos campos se ocultan ambos', () => {
    const t = 'Este campo es obligatorio.';
    const { items, resumen } = ejecutar([t, t], [t, t]);
    assert.deepEqual(items.map(i => i.hidden), [true, true]);
    assert.equal(resumen.hidden, true);
});

test('errores sin campo asociado permanecen en el resumen', () => {
    const { items, resumen } = ejecutar(['No se pudo guardar.'], ['El campo Motivo es obligatorio.']);
    assert.equal(items[0].hidden, false);
    assert.equal(resumen.hidden, false);
});
