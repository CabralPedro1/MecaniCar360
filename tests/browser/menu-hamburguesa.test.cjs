const { test } = require('node:test');
const assert = require('node:assert/strict');
const vm = require('node:vm');
const fs = require('node:fs');
const source = fs.readFileSync(require('node:path').join(__dirname, '../../wwwroot/js/navigation.js'), 'utf8');
function setup(grande, oculto = false) {
    const on = {}, attrs = { 'data-bs-toggle': 'offcanvas' }, clases = new Set(oculto ? ['mc-menu-oculto'] : []);
    const toggle = { parentElement: {}, setAttribute: (k, v) => attrs[k] = v, removeAttribute: k => delete attrs[k], addEventListener: (k, f) => on[k] = f };
    const sidebar = { querySelectorAll: () => [], addEventListener() {} };
    const body = { classList: { contains: c => clases.has(c), toggle: c => clases.delete(c) ? false : (clases.add(c), true) } };
    const document = { body, cookie: '', getElementById: id => id === 'navigationSidebar' ? sidebar : id === 'navigationToggle' ? toggle : null };
    const media = { matches: grande, addEventListener: (k, f) => on.media = f };
    vm.runInNewContext(source, { document, window: { location: { pathname: '/' }, matchMedia: () => media }, URL, bootstrap: {} });
    return { on, attrs, clases, document, media };
}
test('en pantalla grande el botón oculta y muestra el menú, y recuerda la elección', () => {
    const h = setup(true);
    assert.equal(h.attrs['data-bs-toggle'], undefined);
    assert.equal(h.attrs['aria-expanded'], 'true');
    h.on.click();
    assert.ok(h.clases.has('mc-menu-oculto'));
    assert.equal(h.attrs['aria-expanded'], 'false');
    assert.match(h.document.cookie, /^mc-menu=oculto; path=\//);
    h.on.click();
    assert.equal(h.clases.size, 0);
    assert.match(h.document.cookie, /^mc-menu=visible/);
});
test('en pantalla chica lo abre Bootstrap, aunque esté oculto en la grande', () => {
    const h = setup(false, true);
    assert.equal(h.attrs['data-bs-toggle'], 'offcanvas');
    h.on.click();
    assert.ok(h.clases.has('mc-menu-oculto'));
    assert.equal(h.document.cookie, '');
});
test('al cambiar de tamaño el botón cambia de comportamiento', () => {
    const h = setup(true); h.media.matches = false; h.on.media();
    assert.equal(h.attrs['data-bs-toggle'], 'offcanvas');
});
