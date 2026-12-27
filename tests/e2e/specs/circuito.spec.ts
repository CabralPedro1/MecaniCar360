import { test, expect, type Profile } from '../fixtures/profiles';
import type { BrowserContext, Page } from '@playwright/test';
import path from 'node:path';
import { randomInt, randomUUID } from 'node:crypto';

// All writes use real MVC forms/antiforgery. No API fixtures or database access.
test('reserva a entrega, servicio manual y aislamiento de propietario @circuito', async ({ browser }, info) => {
  test.setTimeout(240_000);
  const label = `E2E_${randomUUID()}`;
  // Formato Mercosur válido (AA123BB): el alta rechaza otros formatos.
  const letra = () => String.fromCharCode(65 + randomInt(26));
  const plate = `ZE${randomInt(100, 1000)}${letra()}${letra()}`;
  const evidence: Record<string, string> = { label, plate };
  const contexts: { profile: Profile; context: BrowserContext; page: Page }[] = [];
  const browserErrors: string[] = [];
  async function actor(profile: Profile) {
    const auth = process.env.MC360_E2E_AUTH;
    if (!auth) throw Error('Missing private authentication directory');
    const context = await browser.newContext({ storageState: path.join(auth, `${profile}.json`),
      baseURL: process.env.MC360_E2E_URL, ignoreHTTPSErrors: true,
      locale: 'es-AR', timezoneId: 'America/Argentina/Buenos_Aires' });
    // Playwright Test owns tracing via retain-on-failure, including these contexts.
    const page = await context.newPage();
    contexts.push({ profile, context, page });
    page.on('pageerror', () => browserErrors.push(`${profile}:pageerror`));
    page.on('response', r => { if (r.status() >= 500) browserErrors.push(`${profile}:HTTP${r.status()}`); });
    return page;
  }
  async function open(page: Page, url: string) {
    const response = await page.goto(url);
    expect(response?.status()).toBe(200);
    await expect(page).not.toHaveURL(/Account\/Login/);
  }
  async function submit(page: Page, name: string) {
    const boton = page.getByRole('button', { name, exact: true });
    // Las acciones críticas abren la ventana de confirmación antes de enviar.
    const confirma = await boton.evaluate(b => Boolean(b.closest('form')?.dataset.confirmar));
    await Promise.all([page.waitForNavigation(), (async () => {
      await boton.click();
      if (confirma) await page.getByRole('alertdialog').locator('button').last().click();
    })()]);
  }
  async function state(page: Page, expected: string) {
    const status = page.locator('.mc-order-detail .mc-page-header [data-state]');
    await expect(status).toBeVisible();
    await expect(status).toHaveAttribute('data-state', expected);
  }
  function resourceId(href: string, key = 'id') {
    const url = new URL(href, process.env.MC360_E2E_URL);
    const value = url.searchParams.get(key) ?? url.pathname.match(/\/(\d+)$/)?.[1];
    if (!value || !/^\d+$/.test(value)) throw Error('Resource ID missing from MVC navigation');
    return value;
  }
  let completed = false;
  try {
    const admin = await actor('ADMIN'), client = await actor('CLIENTE_A');
    const caja = await actor('CAJA'), mechanic = await actor('MECANICO'), other = await actor('CLIENTE_B');
    let vehicle = '', turno = '', order = '';
    await test.step('ADMIN consulta cupos; CLIENTE registra vehículo propio sin altas de catálogo', async () => {
      await open(admin, '/ConfiguracionAgenda/Index');
      await expect(admin.getByRole('heading', { name: 'Cupos de recepción' })).toBeVisible();
      await expect(admin.getByLabel('Cupo diario predeterminado')).not.toHaveValue('0');
      await open(client, '/PortalCliente/NuevoVehiculo');
      await client.getByLabel('Patente', { exact: true }).fill(plate);
      await client.getByLabel('Marca', { exact: true }).selectOption('');
      await client.getByLabel('Otra marca', { exact: true }).fill('Marca E2E');
      await client.getByLabel('Otro modelo', { exact: true }).fill(label);
      await client.getByLabel('Año', { exact: true }).fill('2020');
      await submit(client, 'Registrar');
      await expect(client).toHaveURL(/PortalCliente\/MisVehiculos/);
      const row = client.getByRole('row').filter({ hasText: plate });
      await expect(row).toHaveCount(1);
      vehicle = resourceId((await row.getByRole('link', { name: 'Ver detalle' }).getAttribute('href'))!);
      evidence.vehicle = vehicle;
      const forbidden = await other.goto(`/PortalCliente/Vehiculo/${vehicle}`);
      expect(forbidden?.status()).toBe(404);
      await expect(other.getByText(plate, { exact: true })).toHaveCount(0);
    });
    await test.step('CLIENTE reserva una franja futura ofrecida y obtiene Confirmado', async () => {
      await open(client, `/PortalCliente/NuevoTurno?vehiculoId=${vehicle}`);
      await client.getByLabel('Vehículo', { exact: true }).selectOption(vehicle);
      // Search availability only, never retry a mutation or alter the clock/configuration.
      let selected = false;
      for (let offset = 2; offset <= 15 && !selected; offset++) {
        const date = new Date(); date.setUTCDate(date.getUTCDate() + offset);
        const day = new Intl.DateTimeFormat('sv-SE', { timeZone: 'America/Argentina/Buenos_Aires' }).format(date);
        await Promise.all([client.waitForResponse(r => r.url().includes('/Turno/HorariosDisponibles') && r.url().includes(day)),
          client.getByLabel('Fecha', { exact: true }).fill(day)]);
        await expect(client.getByLabel('Horario', { exact: true })).toBeEnabled();
        const values = await client.locator('#horario-turno option').evaluateAll(options => options.map(o => (o as HTMLOptionElement).value).filter(Boolean));
        if (values.length) { await client.getByLabel('Horario', { exact: true }).selectOption(values[0]); evidence.slot = values[0]; selected = true; }
      }
      expect(selected, 'No available slot in next 2-15 days; no configuration changed').toBe(true);
      await client.getByLabel('Motivo', { exact: true }).fill(label);
      await submit(client, 'Solicitar turno');
      await expect(client).toHaveURL(/PortalCliente\/MisTurnos/);
      const row = client.getByRole('row').filter({ hasText: label });
      await expect(row).toContainText('Confirmado');
      turno = resourceId((await row.getByRole('link', { name: 'Ver detalle' }).getAttribute('href'))!);
      evidence.turno = turno;
    });
    await test.step('CAJA recibe vehículo, crea OT y no dispone de asignación', async () => {
      await open(caja, `/IngresoVehiculo/Registrar?turnoId=${turno}`);
      await caja.getByLabel('Vehículo recibido', { exact: true }).selectOption(vehicle);
      await caja.getByLabel('Kilometraje al ingreso').fill('1000');
      await caja.getByLabel('Combustible', { exact: true }).selectOption('2');
      await caja.locator('input[name="EstadoExterior"][value="0"]').check();
      await caja.getByLabel('Los datos de recepción fueron verificados junto con el cliente.').check();
      await submit(caja, 'Confirmar ingreso y crear orden');
      await expect(caja).toHaveURL(/OrdenTrabajo\/Detalle/);
      order = resourceId(caja.url()); evidence.order = order;
      await state(caja, 'Pendiente');
      await expect(caja.locator('form[action*="AsignarMecanico"]')).toHaveCount(0);
      await open(client, '/PortalCliente/MisTurnos');
      await expect(client.getByRole('row').filter({ hasText: label })).toContainText('Recepcionado');
      const denied = await other.goto(`/PortalCliente/Orden/${order}`);
      expect(denied?.status()).toBe(404);
      await expect(other.getByText(plate, { exact: true })).toHaveCount(0);
    });
    await test.step('MECANICO toma OT y registra diagnóstico', async () => {
      await open(mechanic, `/OrdenTrabajo/Detalle/${order}`);
      await submit(mechanic, 'Tomar orden');
      await expect(mechanic.getByRole('button', { name: 'Iniciar diagnóstico', exact: true })).toBeVisible();
      await submit(mechanic, 'Iniciar diagnóstico'); await state(mechanic, 'Diagnostico');
      await mechanic.getByLabel('Descripción del diagnóstico').fill(`Diagnostico ${label}`);
      await submit(mechanic, 'Guardar diagnóstico');
      const diagnostic = mechanic.locator('[data-diagnostico-actual]');
      await expect(diagnostic).toBeVisible();
      await expect(diagnostic).toHaveText(`Diagnostico ${label}`);
      await submit(mechanic, 'Crear presupuesto');
      await expect(mechanic).toHaveURL(/Presupuesto\/Detalle/);
      await mechanic.getByLabel('Descripción', { exact: true }).fill(`Servicio ${label}`);
      await mechanic.getByLabel('Cantidad', { exact: true }).fill('1');
      await mechanic.getByLabel('Precio unitario', { exact: true }).fill('1000');
      await submit(mechanic, 'Agregar');
      await expect(mechanic.getByRole('row').filter({ hasText: `Servicio ${label}` })).toHaveCount(1);
      await submit(mechanic, 'Enviar versión al cliente');
      await open(mechanic, `/OrdenTrabajo/Detalle/${order}`); await state(mechanic, 'EsperandoAprobacion');
    });
    await test.step('ADMIN no decide; propietario aprueba la versión enviada', async () => {
      await open(admin, `/Presupuesto/Propio?ordenTrabajoId=${order}`);
      await expect(admin.getByRole('button', { name: 'Aprobar esta versión', exact: true })).toHaveCount(0);
      await open(client, `/Presupuesto/Propio?ordenTrabajoId=${order}`);
      await expect(client.getByRole('row').filter({ hasText: `Servicio ${label}` })).toHaveCount(1);
      await submit(client, 'Aprobar esta versión');
      await expect(client.getByText(/Decisión: Aprobado/)).toBeVisible();
    });
    await test.step('MECANICO inicia y finaliza reparación sin consumo de stock', async () => {
      await open(mechanic, `/OrdenTrabajo/Detalle/${order}`); await state(mechanic, 'Aprobado');
      await submit(mechanic, 'Iniciar reparación'); await state(mechanic, 'EnReparacion');
      await mechanic.getByLabel('Horas reales').fill('1');
      await submit(mechanic, 'Finalizar reparación'); await state(mechanic, 'Finalizado');
    });
    await test.step('CAJA factura, rechaza sobrepago y registra pago exacto', async () => {
      await open(caja, `/OrdenTrabajo/Detalle/${order}`);
      await expect(caja.getByRole('button', { name: 'Entregar vehículo', exact: true })).toHaveCount(0);
      await submit(caja, 'Emitir factura');
      await expect(caja).toHaveURL(/Factura\/PorId/);
      evidence.factura = resourceId(caja.url(), 'facturaId');
      await expect(caja.getByRole('row').filter({ hasText: `Servicio ${label}` })).toHaveCount(1);
      await caja.getByRole('link', { name: 'Registrar pago', exact: true }).click();
      await expect(caja.locator('#Monto')).toHaveValue(/1000([,.]0+)?/);
      await caja.locator('#Monto').fill('1001'); await submit(caja, 'Confirmar pago');
      await expect(caja.locator('[role="alert"]')).toContainText(/saldo|super/i);
      await caja.locator('#Monto').fill('1000');
      await caja.locator('#MetodoPago').selectOption({ label: 'Efectivo' });
      await submit(caja, 'Confirmar pago');
      await expect(caja.getByText('Esta factura no admite nuevos pagos.')).toBeVisible();
      await caja.getByRole('link', { name: 'Volver a factura', exact: true }).click();
      await expect(caja.getByText(/Estado: Pagada/)).toBeVisible();
    });
    await test.step('CAJA entrega y CLIENTE consulta el cierre', async () => {
      await submit(caja, 'Entregar vehículo');
      await open(caja, `/OrdenTrabajo/Detalle/${order}`); await state(caja, 'Entregado');
      await open(client, `/PortalCliente/Orden/${order}`);
      await expect(client.locator('p').filter({ hasText: /^Estado:/ })).toContainText('Entregado');
      await expect(client.locator('p').filter({ hasText: /^Entrega:/ })).toBeVisible();
      await expect(client.getByRole('link', { name: 'Ver factura', exact: true })).toBeVisible();
      expect(browserErrors).toEqual([]);
    });
    completed = true;
  } finally {
    await info.attach('recursos-creados', { body: JSON.stringify(evidence, null, 2), contentType: 'application/json' });
    const failed = !completed;
    const cleanupErrors: string[] = [];
    for (const { profile, context, page } of contexts) {
      try {
        if (failed) {
          const screenshot = info.outputPath(`${profile}.png`);
          await page.screenshot({ path: screenshot, fullPage: true });
          await info.attach(`${profile}-pantalla`, { path: screenshot, contentType: 'image/png' });
        }
      } catch { cleanupErrors.push(`${profile}:screenshot`); }
      try { await context.close(); } catch { cleanupErrors.push(`${profile}:close`); }
    }
    if (cleanupErrors.length) {
      await info.attach('cleanup-errors', { body: cleanupErrors.join('\n'), contentType: 'text/plain' });
      if (completed) throw Error('Evidence/context cleanup failed');
    }
    if (browserErrors.length) await info.attach('browser-errors', { body: browserErrors.join('\n'), contentType: 'text/plain' });
  }
});

for (const profile of ['CAJA', 'CLIENTE_B'] as const) test.describe(`autorizacion ${profile}`, () => {
  test.use({ profile });
  test('configuracion ADMIN rechazada por URL directa @circuito', async ({ page }) => {
    await page.goto('/ConfiguracionAgenda/Index');
    await expect(page).toHaveURL(/Account\/AccesoDenegado/);
    await expect(page.getByRole('heading', { name: 'Acceso denegado', exact: true })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Guardar configuración', exact: true })).toHaveCount(0);
  });
});
