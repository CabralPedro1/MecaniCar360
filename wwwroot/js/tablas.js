// Tablas: etiquetas para el formato apilado en pantallas angostas y, donde se declara, búsqueda y paginación locales.
// Sin JavaScript las tablas se muestran completas. No sustituye a los filtros del servidor ni a la autorización.
(() => {
    'use strict';
    const normalizar = texto => texto.toLowerCase().normalize('NFD').replace(/[̀-ͯ]/g, '');

    for (const tabla of document.querySelectorAll('table.mc-table--apilada')) {
        // Las columnas de acciones (encabezado sólo para lectores de pantalla) no llevan etiqueta visible.
        const titulos = [...tabla.querySelectorAll('thead th')].map(th => th.querySelector('.visually-hidden') ? '' : th.textContent.trim());
        for (const fila of tabla.querySelectorAll('tbody tr')) {
            [...fila.children].forEach((celda, i) => { if (titulos[i]) celda.dataset.label = titulos[i]; });
        }
    }

    let contador = 0;
    for (const tabla of document.querySelectorAll('table[data-mc-filtrable]')) {
        const cuerpo = tabla.tBodies[0];
        if (!cuerpo) continue;
        const filas = [...cuerpo.rows];
        const tamano = Number(tabla.dataset.mcPagina) || 25;
        const conBusqueda = tabla.dataset.mcSinBusqueda === undefined;
        if (filas.length <= tamano && (!conBusqueda || filas.length <= 8)) continue;

        const id = 'mc-tabla-' + (++contador);
        const textos = filas.map(fila => normalizar(fila.textContent.replace(/\s+/g, ' ')));
        const barra = document.createElement('div');
        barra.className = 'mc-table-tools';
        barra.innerHTML =
            (conBusqueda ? '<label for="' + id + '-q">Buscar en la lista</label><input id="' + id + '-q" type="search" class="form-control" autocomplete="off">' : '') +
            '<output class="text-muted small" aria-live="polite"></output>' +
            '<nav aria-label="Paginación de la lista"><button type="button" class="btn btn-sm btn-outline-secondary" data-paso="-1">Anterior</button>' +
            '<span class="small" data-pagina></span><button type="button" class="btn btn-sm btn-outline-secondary" data-paso="1">Siguiente</button></nav>';
        (tabla.closest('.table-responsive') || tabla).before(barra);

        const campo = barra.querySelector('input');
        const salida = barra.querySelector('output');
        const pagina = barra.querySelector('[data-pagina]');
        const [anterior, siguiente] = barra.querySelectorAll('button');
        let actual = 0;
        let coincidencias = filas;

        function mostrar() {
            const paginas = Math.max(1, Math.ceil(coincidencias.length / tamano));
            actual = Math.min(actual, paginas - 1);
            const visibles = new Set(coincidencias.slice(actual * tamano, (actual + 1) * tamano));
            filas.forEach(fila => { fila.hidden = !visibles.has(fila); });
            salida.textContent = coincidencias.length === filas.length
                ? filas.length + ' registros'
                : coincidencias.length + ' de ' + filas.length + ' registros';
            pagina.textContent = 'Página ' + (actual + 1) + ' de ' + paginas;
            anterior.disabled = actual === 0;
            siguiente.disabled = actual >= paginas - 1;
            barra.querySelector('nav').hidden = paginas === 1;
        }
        campo?.addEventListener('input', () => {
            const termino = normalizar(campo.value.trim());
            coincidencias = termino ? filas.filter((_, i) => textos[i].includes(termino)) : filas;
            actual = 0;
            mostrar();
        });
        barra.addEventListener('click', evento => {
            const paso = Number(evento.target.closest('button')?.dataset.paso);
            if (!paso) return;
            actual += paso;
            mostrar();
        });
        mostrar();
    }
})();
