import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import assert from 'node:assert/strict';
import { chromium } from '@playwright/test';

// Interactividad de wwwroot/js/reportes-graficos.js en Chromium real, sobre un marcado mínimo
// equivalente al de _Torta/_Barras, con la hoja de estilos real. Sin host, SQL ni red.
const script = fileURLToPath(new URL('../../../wwwroot/js/reportes-graficos.js', import.meta.url));
const estilos = fileURLToPath(new URL('../../../wwwroot/css/taller.css', import.meta.url));
const grafico = id => `
<div class="mc-grafico" id="${id}">
  <svg width="300" height="120" viewBox="0 0 300 120">
    <rect class="mc-graf-item" data-indice="0" data-etiqueta="${id} A" data-valor="1" x="0" y="0" width="90" height="120"/>
    <rect class="mc-graf-item" data-indice="1" data-etiqueta="${id} B" data-valor="2" x="100" y="0" width="90" height="120"/>
    <rect class="mc-graf-item" data-indice="2" data-etiqueta="${id} C" data-valor="3" x="200" y="0" width="90" height="120"/>
  </svg>
  <table><tbody>
    <tr data-indice="0" tabindex="0"><td>A</td></tr><tr data-indice="1" tabindex="0"><td>B</td></tr><tr data-indice="2" tabindex="0"><td>C</td></tr>
  </tbody></table>
</div>`;
const html = `<main><button id="antes">antes</button>${grafico('g1')}<div style="height:1500px"></div>${grafico('g2')}<p id="fuera" style="height:50px">fuera</p></main>`;

async function abrir(opciones = {}) {
  const browser = await chromium.launch();
  const context = await browser.newContext({ viewport: { width: 800, height: 600 }, ...opciones });
  const page = await context.newPage();
  await page.route('**/*', route => route.abort());
  await page.setContent(html);
  await page.addStyleTag({ path: estilos });
  await page.addScriptTag({ path: script });
  return { browser, page };
}
const estado = page => page.evaluate(() => ({
  tip: document.querySelector('.mc-grafico-tip').hidden ? null : document.querySelector('.mc-grafico-tip').textContent,
  sel: [...document.querySelectorAll('.mc-graf-item.mc-graf-sel')].map(e => e.closest('.mc-grafico').id + ':' + e.dataset.indice),
  filas: [...document.querySelectorAll('tr.mc-graf-sel')].map(e => e.closest('.mc-grafico').id + ':' + e.dataset.indice),
  activos: [...document.querySelectorAll('.mc-grafico-activo')].map(e => e.id)
}));
const cuadro = async (page, selector) => { await page.locator(selector).scrollIntoViewIfNeeded(); return page.locator(selector).boundingBox(); };
const centro = b => [b.x + b.width / 2, b.y + b.height / 2];

test('mouse: el hover muestra tooltip y resalta; al salir se limpia', async () => {
  const { browser, page } = await abrir();
  try {
    const b = await cuadro(page, '#g1 rect[data-indice="1"]');
    await page.mouse.move(...centro(b));
    assert.deepEqual(await estado(page), { tip: 'g1 B2', sel: ['g1:1'], filas: ['g1:1'], activos: ['g1'] });
    await page.mouse.move(5, 590);
    assert.deepEqual(await estado(page), { tip: null, sel: [], filas: [], activos: [] });
  } finally { await browser.close(); }
});

test('toque: la selección se conserva al levantar el dedo y se cierra al tocar la misma, otra o fuera', async () => {
  const { browser, page } = await abrir({ hasTouch: true, isMobile: true });
  try {
    await page.locator('#g1 rect[data-indice="0"]').tap();
    assert.deepEqual(await estado(page), { tip: 'g1 A1', sel: ['g1:0'], filas: ['g1:0'], activos: ['g1'] });
    await page.locator('#g1 rect[data-indice="2"]').tap();
    assert.deepEqual((await estado(page)).sel, ['g1:2']);
    await page.locator('#g1 rect[data-indice="2"]').tap();
    assert.deepEqual(await estado(page), { tip: null, sel: [], filas: [], activos: [] });
    await page.locator('#g1 rect[data-indice="1"]').tap();
    await page.locator('#antes').tap();
    assert.deepEqual(await estado(page), { tip: null, sel: [], filas: [], activos: [] });
  } finally { await browser.close(); }
});

test('teclado: Tab sobre una fila y scroll mantienen tooltip y resaltado sincronizados; Escape cierra', async () => {
  const { browser, page } = await abrir();
  try {
    await page.locator('#g2 tr[data-indice="1"]').focus();
    await page.waitForTimeout(100);
    assert.deepEqual(await estado(page), { tip: 'g2 B2', sel: ['g2:1'], filas: ['g2:1'], activos: ['g2'] });
    const tipCerca = () => page.evaluate(() => {
      const t = document.querySelector('.mc-grafico-tip').getBoundingClientRect();
      const r = document.querySelector('#g2 rect[data-indice="1"]').getBoundingClientRect();
      return Math.abs((t.top + t.bottom) / 2 - (r.top + r.bottom) / 2) < r.height;
    });
    assert.equal(await tipCerca(), true);
    await page.mouse.wheel(0, 120); await page.waitForTimeout(150);
    assert.deepEqual((await estado(page)).sel, ['g2:1']);
    assert.equal((await estado(page)).tip, 'g2 B2');
    assert.equal(await tipCerca(), true);
    // Fuera de la vista: el resaltado sigue con el foco y el tooltip se oculta (no queda flotando en otro lugar).
    await page.evaluate(() => window.scrollTo(0, 0)); await page.waitForTimeout(150);
    assert.deepEqual(await estado(page), { tip: null, sel: ['g2:1'], filas: ['g2:1'], activos: ['g2'] });
    await page.locator('#g2 tr[data-indice="1"]').scrollIntoViewIfNeeded(); await page.waitForTimeout(150);
    await page.keyboard.press('Escape');
    assert.deepEqual(await estado(page), { tip: null, sel: [], filas: [], activos: [] });
  } finally { await browser.close(); }
});

test('teclado y mouse: salir con el puntero de otra fila vuelve a la fila enfocada', async () => {
  const { browser, page } = await abrir();
  try {
    await page.locator('#g1 tr[data-indice="0"]').focus();
    const b = await cuadro(page, '#g1 tr[data-indice="2"]');
    await page.mouse.move(...centro(b));
    assert.deepEqual((await estado(page)).sel, ['g1:2']);
    await page.mouse.move(700, b.y - 300 > 0 ? b.y - 300 : 5);
    assert.deepEqual(await estado(page), { tip: 'g1 A1', sel: ['g1:0'], filas: ['g1:0'], activos: ['g1'] });
    // Salir de la propia fila enfocada tampoco borra el resaltado.
    const f = await cuadro(page, '#g1 tr[data-indice="0"]');
    await page.mouse.move(...centro(f)); await page.mouse.move(700, 5);
    assert.deepEqual((await estado(page)).sel, ['g1:0']);
    await page.keyboard.press('Tab');
    assert.deepEqual((await estado(page)).sel, ['g1:1']);
  } finally { await browser.close(); }
});
