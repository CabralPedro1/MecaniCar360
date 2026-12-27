const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs'), path = require('node:path'), vm = require('node:vm');

test('la caja muestra cuánto sobra o falta con las reglas de importe del servidor', () => {
    const campo = value => ({ value, addEventListener(_, f) { this.f = f; } });
    const salida = { textContent: 'Inicial', dataset: { efectivo: '1500.50' } };
    const fondo = campo('1000,00'), contado = campo('');
    vm.runInNewContext(fs.readFileSync(path.join(__dirname, '../../wwwroot/js/caja.js'), 'utf8'),
        { document: { getElementById: id => ({ 'caja-diferencia': salida, fondo, contado })[id] } });
    const contar = v => { contado.value = v; contado.f(); return salida.textContent; };
    assert.match(contar('2500,50'), /Coincide/);
    assert.match(contar('2400.50'), /Faltan .*100,00/);
    assert.match(contar('2501'), /Sobran .*0,50/);
    assert.equal(contar('2.500,50'), 'Inicial'); // El servidor tampoco admite separador de miles.
});
