const { test } = require('node:test');
const assert = require('node:assert/strict');
const vm = require('node:vm');
const fs = require('node:fs');
const source = fs.readFileSync(require('node:path').join(__dirname, '../../wwwroot/js/servicio-turno.js'), 'utf8');

// DOM simulado: sólo lo que usa el script.
function ejecutar({ tipo = '0', conServicios = true } = {}) {
    const control = extra => ({ eventos: {}, addEventListener(n, f) { this.eventos[n] = f; }, ...extra });
    const elementos = {
        Tipo: control({ value: tipo }),
        'bloque-servicio': { hidden: false, dataset: { tipo: '1' } }
    };
    if (conServicios) {
        elementos.ServicioId = control({ disabled: false, required: false, selectedOptions: [{ dataset: {} }] });
        elementos['descripcion-servicio'] = { textContent: '' };
    }
    vm.runInNewContext(source, { document: { getElementById: id => elementos[id] ?? null } });
    return elementos;
}

test('en diagnóstico el desplegable se oculta y no se envía', () => {
    const e = ejecutar();
    assert.equal(e['bloque-servicio'].hidden, true);
    assert.equal(e.ServicioId.disabled, true);
    assert.equal(e.ServicioId.required, false);
});

test('al elegir Servicio aparece y es obligatorio', () => {
    const e = ejecutar();
    e.Tipo.value = '1'; e.Tipo.eventos.change();
    assert.equal(e['bloque-servicio'].hidden, false);
    assert.equal(e.ServicioId.disabled, false);
    assert.equal(e.ServicioId.required, true);
});

test('al volver a Diagnóstico deja de ser obligatorio', () => {
    const e = ejecutar({ tipo: '1' });
    assert.equal(e.ServicioId.required, true);
    e.Tipo.value = '0'; e.Tipo.eventos.change();
    assert.equal(e.ServicioId.disabled, true);
    assert.equal(e.ServicioId.required, false);
});

test('muestra la descripción del servicio elegido', () => {
    const e = ejecutar({ tipo: '1' });
    e.ServicioId.selectedOptions = [{ dataset: { descripcion: 'Incluye filtro' } }];
    e.ServicioId.eventos.change();
    assert.equal(e['descripcion-servicio'].textContent, 'Incluye filtro');
});

test('sin servicios publicados sólo alterna el aviso', () => {
    const e = ejecutar({ tipo: '1', conServicios: false });
    assert.equal(e['bloque-servicio'].hidden, false);
    e.Tipo.value = '0'; e.Tipo.eventos.change();
    assert.equal(e['bloque-servicio'].hidden, true);
});
