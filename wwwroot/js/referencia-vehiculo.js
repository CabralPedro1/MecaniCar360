document.querySelectorAll('[data-referencia-vehiculo]').forEach(panel => {
    const marca = panel.querySelector('[data-marca]');
    const modelo = panel.querySelector('[data-modelo]');
    const marcaManual = panel.querySelector('[data-marca-manual]');
    const modeloManual = panel.querySelector('[data-modelo-manual]');
    const aviso = panel.querySelector('[data-aviso-modelos]');
    let solicitud;
    function actualizar() {
        marcaManual.disabled = !!marca.value;
        marcaManual.required = !marca.value;
        modeloManual.disabled = !!modelo.value;
        modeloManual.required = !modelo.value;
    }
    modelo.addEventListener('change', actualizar);
    marca.addEventListener('change', async () => {
        solicitud?.abort();
        solicitud = new AbortController();
        const actual = solicitud;
        modelo.replaceChildren(new Option('Otro modelo (indicar abajo)', ''));
        aviso.textContent = '';
        actualizar();
        if (!marca.value) { modelo.disabled = false; return; }
        modelo.disabled = true;
        try {
            const url = new URL(panel.dataset.modelosUrl, window.location.origin);
            url.searchParams.set('marcaId', marca.value);
            const response = await fetch(url, { signal: actual.signal });
            if (!response.ok || response.redirected) throw new Error();
            const datos = await response.json();
            if (!Array.isArray(datos)) throw new Error();
            if (solicitud !== actual) return;
            datos.forEach(m => modelo.add(new Option(m.nombre, m.id)));
            if (!datos.length) aviso.textContent = 'No hay modelos activos para esta marca. Puede indicar otro modelo.';
        } catch (error) {
            if (solicitud === actual && error.name !== 'AbortError') aviso.textContent = 'No se pudieron cargar los modelos. Vuelva a seleccionar la marca o indique otro modelo.';
        } finally {
            if (solicitud === actual) { modelo.disabled = false; actualizar(); }
        }
    });
    actualizar();
});
