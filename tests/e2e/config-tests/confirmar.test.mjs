// Script real de confirmación junto con forms.js, en Chromium y sobre un marcado mínimo. Sin host, SQL ni red.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { chromium } from '@playwright/test';
import { fileURLToPath } from 'node:url';
const js = nombre => fileURLToPath(new URL(`../../../wwwroot/js/${nombre}`, import.meta.url));
const html = `<main><form id="r" method="post" action="http://prueba.invalid/Reprogramar" data-confirmar="¿Reprogramar el turno?" data-confirmar-detalle="Estaba previsto para hoy."
    data-confirmar-campos="f h" data-confirmar-tipo="principal"><label for="f">Nueva fecha</label><input id="f" name="f" type="date" required>
  <label for="h">Nuevo horario</label><select id="h" name="h"><option value="1">10:00 — 3 cupo(s)</option></select><button name="accion" value="si">Reprogramar</button></form>
  <form id="a" method="post" action="http://prueba.invalid/Activar" data-confirmar=""><button>Activar</button></form></main>`;

test('pide confirmación, repite lo elegido y envía una sola vez', async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage();
    const envios = [];
    await page.route('http://prueba.invalid/**', r => {
      if (r.request().method() === 'POST') { envios.push(r.request().url() + '?' + r.request().postData()); return r.fulfill({ status: 204 }); }
      return r.fulfill({ contentType: 'text/html; charset=utf-8', body: html });
    });
    await page.goto('http://prueba.invalid/');
    await page.addScriptTag({ path: js('confirmar.js') });
    await page.addScriptTag({ path: js('forms.js') });
    const dialogo = page.getByRole('alertdialog'), enviar = page.locator('#r button');

    // Horarios sin cargar o sin cupo: lo explica la pantalla, no se pregunta sobre un campo vacío.
    await page.fill('#f', '2026-12-28');
    await page.evaluate(() => { document.getElementById('h').disabled = true; document.getElementById('r').addEventListener('submit', e => { if (document.getElementById('h').disabled) e.preventDefault(); }); });
    await enviar.click();
    assert.equal(await dialogo.count(), 0);
    await page.evaluate(() => { document.getElementById('h').disabled = false; });
    await page.fill('#f', '');

    await enviar.click(); // falta la fecha: primero los errores
    assert.equal(await dialogo.count(), 0);
    await page.fill('#f', '2026-12-28');
    await enviar.click();
    assert.equal(await dialogo.getByRole('heading').textContent(), '¿Reprogramar el turno?');
    assert.deepEqual(await dialogo.locator('dd').allTextContents(), ['28/12/2026', '10:00']);
    assert.equal(await page.evaluate(() => document.activeElement.textContent), 'Volver');
    await page.keyboard.press('Enter'); // Enter no confirma por accidente
    assert.equal(await dialogo.isVisible(), false);
    await enviar.click();
    await page.keyboard.press('Escape');
    assert.equal(envios.length, 0);

    await enviar.click();
    await dialogo.getByRole('button', { name: 'Reprogramar' }).dblclick();
    await page.waitForTimeout(200);
    assert.deepEqual(envios, ['http://prueba.invalid/Reprogramar?f=2026-12-28&h=1&accion=si']);

    await page.locator('#a button').click(); // sin pregunta (Activar) no interrumpe
    await page.waitForTimeout(200);
    assert.equal(envios.length, 2);
  } finally { await browser.close(); }
});
