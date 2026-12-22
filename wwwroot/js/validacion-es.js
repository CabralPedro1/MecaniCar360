// Mensajes de jQuery Validation en español y depuración de mensajes duplicados entre el resumen y los campos.
(() => {
    'use strict';
    if (window.jQuery && window.jQuery.validator) {
        window.jQuery.extend(window.jQuery.validator.messages, {
            // Con la etiqueta visible del campo, cuando existe.
            required: (parametros, elemento) => {
                const etiqueta = elemento?.id && document.querySelector('label[for="' + CSS.escape(elemento.id) + '"]');
                const texto = etiqueta ? etiqueta.textContent.replace(/[*:]/g, '').trim() : '';
                return texto ? 'El campo ' + texto + ' es obligatorio.' : 'Este campo es obligatorio.';
            },
            remote: 'Corregí este campo.',
            email: 'Ingresá un correo electrónico válido.',
            url: 'Ingresá una dirección válida.',
            date: 'Ingresá una fecha válida.',
            dateISO: 'Ingresá una fecha válida (AAAA-MM-DD).',
            number: 'Ingresá un número válido.',
            digits: 'Ingresá sólo dígitos.',
            equalTo: 'Los valores no coinciden.',
            maxlength: window.jQuery.validator.format('Ingresá como máximo {0} caracteres.'),
            minlength: window.jQuery.validator.format('Ingresá al menos {0} caracteres.'),
            rangelength: window.jQuery.validator.format('Ingresá entre {0} y {1} caracteres.'),
            range: window.jQuery.validator.format('Ingresá un valor entre {0} y {1}.'),
            max: window.jQuery.validator.format('Ingresá un valor menor o igual a {0}.'),
            min: window.jQuery.validator.format('Ingresá un valor mayor o igual a {0}.'),
            step: window.jQuery.validator.format('Ingresá un múltiplo de {0}.')
        });
    }

    // El resumen conserva los errores que no tienen un campo visible. Cada mensaje de campo "consume" un único
    // elemento del resumen con el mismo texto: si hay más elementos iguales que campos, los restantes se conservan.
    function depurar(resumen) {
        const form = resumen.closest('form') || document;
        const enCampos = new Map();
        form.querySelectorAll('.field-validation-error, [data-valmsg-for]').forEach(e => {
            const texto = e.textContent.trim();
            if (texto) enCampos.set(texto, (enCampos.get(texto) || 0) + 1);
        });
        let quedan = 0;
        const items = resumen.querySelectorAll('li');
        items.forEach(item => {
            const texto = item.textContent.trim();
            const pendientes = enCampos.get(texto) || 0;
            const duplicado = pendientes > 0;
            if (duplicado) enCampos.set(texto, pendientes - 1);
            item.hidden = duplicado;
            if (!duplicado) quedan++;
        });
        resumen.hidden = items.length > 0 && quedan === 0;
    }
    function iniciar() {
        for (const resumen of document.querySelectorAll('[data-valmsg-summary="true"]')) {
            depurar(resumen);
            new MutationObserver(() => depurar(resumen)).observe(resumen.closest('form') || document.body,
                { childList: true, subtree: true, characterData: true });
        }
    }
    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', iniciar);
    else iniciar();
})();
