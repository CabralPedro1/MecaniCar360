const { test } = require('node:test');
const assert = require('node:assert/strict');
const vm = require('node:vm');
const fs = require('node:fs');
const path = require('node:path');
const source = fs.readFileSync(path.join(__dirname, '../../wwwroot/js/referencia-vehiculo.js'), 'utf8');
function preparar(marcaValor, modeloValor, respuesta = []) {
    const control = value => ({ value, listeners: {}, addEventListener(e, fn) { this.listeners[e] = fn; } });
    const marca = control(marcaValor), modelo = control(modeloValor), marcaManual = {}, modeloManual = {}, aviso = {};
    modelo.options = []; modelo.replaceChildren = (...items) => { modelo.options = items; modelo.value = ''; };
    modelo.add = option => modelo.options.push(option);
    const panel = { dataset: { modelosUrl: '/Vehiculo/ObtenerModelos' }, querySelector: k => ({ '[data-marca]': marca, '[data-modelo]': modelo, '[data-marca-manual]': marcaManual, '[data-modelo-manual]': modeloManual, '[data-aviso-modelos]': aviso })[k] };
    let consultas = 0;
    vm.runInNewContext(source, { document: { querySelectorAll: () => [panel] }, URL, AbortController,
        window: { location: { origin: 'https://localhost' } }, Option: class { constructor(text, value) { this.text = text; this.value = value; } },
        fetch: async () => { consultas++; return { ok: respuesta !== null, redirected: false, json: async () => respuesta }; } });
    return { marca, modelo, marcaManual, modeloManual, aviso, consultas: () => consultas };
}
test('catálogo deshabilita textos manuales sin borrar el valor de edición', () => {
    const r = preparar('1', '2'); assert.equal(r.marcaManual.disabled, true); assert.equal(r.modeloManual.disabled, true);
});
test('marca de catálogo y otro modelo exige sólo modelo manual', () => {
    const r = preparar('1', ''); assert.equal(r.marcaManual.disabled, true); assert.equal(r.modeloManual.required, true);
});
test('otra marca exige ambas referencias manuales', () => {
    const r = preparar('', ''); assert.equal(r.marcaManual.required, true); assert.equal(r.modeloManual.required, true);
});
test('cambiar a otra marca limpia modelo anterior sin consultar endpoint', async () => {
    const r = preparar('1', '2'); r.marca.value = ''; await r.marca.listeners.change();
    assert.equal(r.modelo.value, ''); assert.equal(r.consultas(), 0); assert.equal(r.modeloManual.required, true);
});
test('catálogo vacío o error permite indicar otro modelo y muestra aviso', async () => {
    for (const respuesta of [[], null]) {
        const r = preparar('1', '2', respuesta); await r.marca.listeners.change();
        assert.equal(r.modelo.disabled, false); assert.equal(r.modeloManual.required, true); assert.ok(r.aviso.textContent);
    }
});
test('opciones dependientes no eliminan la alternativa manual', async () => {
    const r = preparar('1', '', [{ id: 2, nombre: 'Modelo' }]); await r.marca.listeners.change();
    assert.equal(r.modelo.options.length, 2); assert.equal(r.modelo.options[0].value, ''); assert.equal(r.modelo.options[1].value, 2);
});
test('buscador compatible conserva opción manual y selección actual', () => {
    const opciones = [{ value: '', text: 'Sin repuesto' }, { value: '1', text: 'SKU-A Filtro' }, { value: '2', text: 'SKU-B Correa', selected: true }, { value: '3', text: 'Otro' }];
    let ejecutar; const input = { value: 'filtro', dataset: { buscarOpciones: 'items' }, addEventListener: (_, f) => ejecutar = f };
    vm.runInNewContext(fs.readFileSync(path.join(__dirname, '../../wwwroot/js/buscar-compatibles.js'), 'utf8'), { document: { querySelectorAll: () => [input], getElementById: () => ({ options: opciones }) } });
    ejecutar(); assert.equal(opciones[0].hidden, false); assert.equal(opciones[1].hidden, false); assert.equal(opciones[2].hidden, false); assert.equal(opciones[3].hidden, true);
    input.value = ''; ejecutar(); assert.ok(opciones.every(o => !o.hidden));
});
