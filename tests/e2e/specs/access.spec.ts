import { test, expect, profiles } from '../fixtures/profiles';
const destinations = { ADMIN:'/Dashboard/Index', CAJA:'/Inicio/Caja', MECANICO:'/Inicio/Mecanico', STOCK:'/Inicio/Stock', CLIENTE_A:'/PortalCliente/Index', CLIENTE_B:'/PortalCliente/Index' };
for (const profile of profiles) test.describe(profile,()=>{
  test.use({profile});
  test(`inicio ${profile} @rapido`,async({page})=>{
    const response=await page.goto(destinations[profile]);
    expect(response?.status()).toBe(200);
    await expect(page).not.toHaveURL(/Account\/Login/);
    await expect(page.getByRole('heading',{name:'Mis notificaciones'})).toBeVisible();
  });
});
