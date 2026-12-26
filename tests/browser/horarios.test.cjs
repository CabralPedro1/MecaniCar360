// Presentación compartida del portal y recepción interna; sin HTTP real ni SQL.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const vm = require('node:vm');
const fs = require('node:fs');
const path = require('node:path');
const source = fs.readFileSync(path.join(__dirname, '../../Views/Turno/_HorariosScript.cshtml'), 'utf8')
    .replace('<script>', '').replace('</script>', '');
async function ejecutar(horarios, mensaje) {
    const fecha = { value: '2026-12-01', addEventListener() {} };
    const horario = { dataset: {}, options: [], form: { addEventListener() {} },
        replaceChildren(...items) { this.options = items; }, add(option) { this.options.push(option); } };
    const aviso = {};
    vm.runInNewContext(source, {
        document: { getElementById: id => ({ 'fecha-turno': fecha, 'horario-turno': horario, 'aviso-horarios': aviso })[id] },
        window: { location: { origin: 'https://localhost:7175' } }, URL, AbortController,
        Option: class { constructor(text, value) { this.text = text; this.value = value; } },
        fetch: async () => ({ ok: true, redirected: false, json: async () => ({ exitoso: true, horarios, mensaje }) })
    });
    await new Promise(resolve => setImmediate(resolve));
    return { horario, aviso };
}
test('muestra hora y cupos restantes sin modificar el valor enviado', async () => {
    const { horario } = await ejecutar([{ hora: '08:30', valor: '2026-12-01T08:30', cuposRestantes: 2 },
        { hora: '16:45', valor: '2026-12-01T16:45', cuposRestantes: 1 }]);
    assert.equal(horario.options[1].text, '08:30 — 2 cupo(s) disponible(s)');
    assert.equal(horario.options[2].text, '16:45 — 1 cupo(s) disponible(s)');
    assert.equal(horario.options[1].value, '2026-12-01T08:30');
    assert.equal(horario.disabled, false);
});
test('sin cupos no inventa horarios seleccionables', async () => {
    const { horario, aviso } = await ejecutar([]);
    assert.equal(horario.options.length, 1);
    assert.equal(horario.options[0].value, '');
    assert.equal(aviso.textContent, 'No hay horarios disponibles.');
});
test('fuera del plazo de reserva informa el último día disponible', async () => {
    const { aviso } = await ejecutar([], 'Se puede reservar hasta el 24/01/2027.');
    assert.equal(aviso.textContent, 'Se puede reservar hasta el 24/01/2027.');
});
