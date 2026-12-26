// Script real de Permisos individuales en Chromium, sobre un marcado mínimo. Sin host, SQL ni red.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { chromium } from '@playwright/test';
import { fileURLToPath } from 'node:url';
const script = fileURLToPath(new URL('../../../wwwroot/js/permisos.js', import.meta.url));
const fila = (i, nombre) => `<div class="mc-permiso" role="radiogroup" aria-labelledby="permiso-${i}"><strong id="permiso-${i}">${nombre}</strong>
  <label><input type="radio" name="cambios[${i}].Accion" value="Heredar" checked>Permitido</label>
  <label class="mc-opcion-no"><input type="radio" name="cambios[${i}].Accion" value="Denegar">Bloqueado</label></div>`;
const sinEfecto = `<div class="mc-permiso" role="radiogroup" aria-labelledby="permiso-8" data-sin-efecto="si"><strong id="permiso-8">Consultar stock</strong>
  <label><input type="radio" name="cambios[8].Accion" value="Permitir" checked>Permitido</label>
  <label class="mc-opcion-no"><input type="radio" name="cambios[8].Accion" value="Heredar">Sin acceso</label></div>`;
const area = (nombre, filas) => `<section><div class="mc-permisos-titulo"><h2>${nombre}</h2><small></small></div>${filas}</section>`;
const html = `<form id="mc-permisos"><div class="mc-permisos-filtro" hidden><input type="search"><output></output></div>
  ${area('Órdenes', fila(0, 'Entregar vehículos'))}${area('Turnos', fila(1, 'Crear turnos') + fila(2, 'Cancelar turnos'))}
  <p id="mc-permisos-vacio" hidden>Nada</p><span id="mc-permisos-cambios"></span><button type="submit">Revisar</button></form>`;

test('cuenta cambios, actualiza el área y filtra sin perder lo elegido', async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage();
    await page.setContent(html);
    await page.addScriptTag({ path: script });
    const boton = page.getByRole('button'), aviso = page.locator('#mc-permisos-cambios');
    assert.equal(await boton.isDisabled(), true);
    await page.getByRole('radiogroup', { name: 'Crear turnos' }).getByLabel('Bloqueado').check();
    assert.equal(await aviso.textContent(), '1 cambio sin guardar.');
    assert.equal(await boton.isDisabled(), false);
    assert.equal(await page.locator('section').nth(1).locator('small').textContent(), '1 de 2 permitidos');
    await page.getByRole('searchbox').fill('ordenes');
    assert.equal(await page.locator('section:visible').count(), 1);
    assert.equal(await aviso.textContent(), '1 cambio sin guardar.');
    await page.getByRole('searchbox').fill('inexistente');
    assert.equal(await page.locator('#mc-permisos-vacio').isVisible(), true);
    await page.getByRole('searchbox').fill('');
    await page.getByRole('radiogroup', { name: 'Crear turnos' }).getByLabel('Permitido').check();
    assert.equal(await boton.isDisabled(), true);
  } finally { await browser.close(); }
});

test('una concesión sin efecto no cuenta como permitida, ni al cargar ni al cambiar otra fila', async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage();
    await page.setContent(`<form id="mc-permisos"><div class="mc-permisos-filtro" hidden><input type="search"><output></output></div>
      ${area('Stock', sinEfecto + fila(9, 'Ver movimientos'))}
      <p id="mc-permisos-vacio" hidden>Nada</p><span id="mc-permisos-cambios"></span><button type="submit">Revisar</button></form>`);
    await page.addScriptTag({ path: script });
    const resumen = page.locator('section small');
    assert.equal(await resumen.textContent(), '1 de 2 permitidos · 1 sin efecto');
    await page.getByRole('radiogroup', { name: 'Ver movimientos' }).getByLabel('Bloqueado').check();
    assert.equal(await resumen.textContent(), '0 de 2 permitidos · 1 sin efecto');
    await page.getByRole('radiogroup', { name: 'Consultar stock' }).getByLabel('Sin acceso').check();
    assert.equal(await resumen.textContent(), '0 de 2 permitidos');
  } finally { await browser.close(); }
});
