// Muestra el desplegable de servicios sólo cuando el turno es de tipo Servicio.
(() => {
    'use strict';
    const tipo = document.getElementById('Tipo');
    const bloque = document.getElementById('bloque-servicio');
    if (!tipo || !bloque) return;
    const selector = document.getElementById('ServicioId');
    const descripcion = document.getElementById('descripcion-servicio');
    function actualizar() {
        const corresponde = tipo.value === bloque.dataset.tipo;
        bloque.hidden = !corresponde;
        if (!selector) return;
        // Deshabilitado no se envía: un servicio elegido antes no viaja en un turno de diagnóstico.
        selector.disabled = !corresponde;
        selector.required = corresponde && bloque.dataset.obligatorio === 'true';
        descripcion.textContent = selector.selectedOptions[0]?.dataset.descripcion || '';
    }
    tipo.addEventListener('change', actualizar);
    selector?.addEventListener('change', actualizar);
    actualizar();
})();
