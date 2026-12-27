// Pide confirmación antes de enviar una acción difícil de revertir. Se declara en el formulario:
//   data-confirmar="¿Pregunta?"  data-confirmar-detalle="Consecuencia"  data-confirmar-campos="ids a repetir"
//   data-confirmar-boton="Texto" (por defecto, el del botón)  data-confirmar-tipo="principal" (por defecto, destructiva)
// Es una ayuda visual: el servidor autoriza y valida igual. Sin JavaScript el formulario se envía directamente.
(() => {
    'use strict';
    const confirmados = new WeakSet();
    let dialogo, titulo, detalle, datos, aceptar, alAceptar;

    function crear() {
        dialogo = document.createElement('dialog');
        dialogo.id = 'mc-confirmar';
        dialogo.setAttribute('role', 'alertdialog');
        dialogo.setAttribute('aria-labelledby', 'mc-confirmar-titulo');
        dialogo.setAttribute('aria-describedby', 'mc-confirmar-detalle');
        dialogo.innerHTML = '<h2 id="mc-confirmar-titulo"></h2><p id="mc-confirmar-detalle"></p><dl></dl>' +
            '<div class="mc-actions"><button type="button" class="btn btn-secondary" autofocus>Volver</button><button type="button"></button></div>';
        titulo = dialogo.querySelector('h2');
        detalle = dialogo.querySelector('p');
        datos = dialogo.querySelector('dl');
        const [volver, si] = dialogo.querySelectorAll('button');
        aceptar = si;
        volver.addEventListener('click', () => dialogo.close());
        aceptar.addEventListener('click', () => { const enviar = alAceptar; dialogo.close(); enviar?.(); });
        dialogo.addEventListener('close', () => { alAceptar = null; });
        (document.querySelector('main') || document.body).append(dialogo);
    }

    // Repite lo elegido (fecha, importe, medio de pago) para detectar un error antes de confirmar.
    function resumen(ids) {
        datos.replaceChildren();
        for (const id of (ids || '').split(/\s+/).filter(Boolean)) {
            const campo = document.getElementById(id);
            if (!campo?.value) continue;
            const valor = campo.tagName === 'SELECT' ? campo.selectedOptions[0].textContent.trim().split(' — ')[0]
                : campo.type === 'date' ? campo.value.split('-').reverse().join('/') : campo.value;
            const dt = document.createElement('dt'), dd = document.createElement('dd');
            dt.textContent = campo.labels?.[0]?.textContent.trim() || id;
            dd.textContent = valor;
            datos.append(dt, dd);
        }
        datos.hidden = !datos.childElementCount;
    }

    // En captura: corre antes que forms.js, que bloquea el doble envío recién cuando la acción está confirmada.
    document.addEventListener('submit', evento => {
        const form = evento.target;
        const pregunta = form.dataset?.confirmar;
        if (!pregunta || confirmados.has(form)) return;
        // Con datos inválidos se muestran primero los errores.
        const jq = window.jQuery;
        if (jq && jq(form).data('validator') && !jq(form).valid()) return;
        // Un campo todavía deshabilitado (horarios sin cargar o sin cupo) lo explica la propia pantalla.
        if ((form.dataset.confirmarCampos || '').split(/\s+/).some(id => id && document.getElementById(id)?.disabled)) return;
        const boton = evento.submitter;
        evento.preventDefault();
        evento.stopImmediatePropagation();
        if (!dialogo) crear();
        if (dialogo.open) return;
        titulo.textContent = pregunta;
        detalle.textContent = form.dataset.confirmarDetalle || '';
        detalle.hidden = !detalle.textContent;
        resumen(form.dataset.confirmarCampos);
        aceptar.textContent = form.dataset.confirmarBoton || boton?.textContent.trim() || 'Confirmar';
        aceptar.className = form.dataset.confirmarTipo === 'principal' ? 'btn btn-primary' : 'btn btn-danger';
        alAceptar = () => {
            confirmados.add(form);
            try { form.requestSubmit(boton); } finally { confirmados.delete(form); }
        };
        dialogo.showModal();
    }, true);
})();
