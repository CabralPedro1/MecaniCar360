// Búsqueda local y cuenta de cambios sin guardar en Permisos individuales.
(() => {
    'use strict';
    const form = document.getElementById('mc-permisos');
    if (!form) return;
    const barra = form.querySelector('.mc-permisos-filtro');
    const buscador = barra.querySelector('input');
    const contador = barra.querySelector('output');
    const vacio = document.getElementById('mc-permisos-vacio');
    const aviso = document.getElementById('mc-permisos-cambios');
    const boton = form.querySelector('button[type="submit"]');
    const normalizar = s => s.toLowerCase().normalize('NFD').replace(/[\u0300-\u036f]/g, '');
    const modulos = [...form.querySelectorAll('section')].map(seccion => {
        const titulo = seccion.querySelector('h2').textContent;
        return { seccion, resumen: seccion.querySelector('.mc-permisos-titulo small'), filas: [...seccion.querySelectorAll('.mc-permiso')].map(fila => ({
            fila, texto: normalizar(titulo + ' ' + fila.querySelector('strong').textContent),
            opciones: [...fila.querySelectorAll('input[type="radio"]')]
        })) };
    });
    function filtrar() {
        const texto = normalizar(buscador.value.trim());
        let total = 0;
        for (const { seccion, filas } of modulos) {
            let visibles = 0;
            for (const { fila, texto: contenido } of filas) {
                fila.hidden = !contenido.includes(texto);
                if (!fila.hidden) visibles++;
            }
            seccion.hidden = visibles === 0;
            total += visibles;
        }
        contador.textContent = texto ? total + (total === 1 ? ' permiso' : ' permisos') : '';
        vacio.hidden = total !== 0;
    }
    function contar() {
        let cambios = 0;
        for (const { resumen, filas } of modulos) {
            let permitidos = 0, sinEfecto = 0;
            for (const { fila, opciones } of filas) {
                const cambio = opciones.some(o => o.checked !== o.defaultChecked);
                fila.classList.toggle('mc-permiso-pendiente', cambio);
                if (cambio) cambios++;
                const elegida = opciones.find(o => o.checked);
                // Una concesión que ya no es admisible sigue configurada, pero no da acceso.
                if (elegida?.value === 'Permitir' && fila.dataset.sinEfecto) sinEfecto++;
                else if (elegida && !elegida.closest('.mc-opcion-no')) permitidos++;
            }
            resumen.textContent = permitidos + ' de ' + filas.length + ' permitidos' + (sinEfecto ? ' · ' + sinEfecto + ' sin efecto' : '');
        }
        boton.disabled = cambios === 0;
        aviso.textContent = cambios === 0 ? 'Sin cambios.' : cambios === 1 ? '1 cambio sin guardar.' : cambios + ' cambios sin guardar.';
    }
    barra.hidden = false;
    buscador.addEventListener('input', filtrar);
    // Enter en el buscador no debe enviar los cambios.
    buscador.addEventListener('keydown', e => { if (e.key === 'Enter') e.preventDefault(); });
    form.addEventListener('change', contar);
    window.addEventListener('pageshow', () => { filtrar(); contar(); });
    filtrar();
    contar();
})();
