export async function submitLogin(page, credential) {
  await page.getByLabel('Usuario o email',{exact:true}).fill(credential.Username);
  await page.getByLabel('Contraseña',{exact:true}).fill(credential.Password);
  await page.getByRole('button',{name:'Iniciar sesión',exact:true}).click();
}