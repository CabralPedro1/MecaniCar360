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

    // El resumen conserva los errores que no tienen un campo visible; los que ya figuran junto a su campo se quitan.
    function depurar(resumen) {
        const form = resumen.closest('form') || document;
        const enCampos = new Set([...form.querySelectorAll('.field-validation-error, [data-valmsg-for]')]
            .map(e => e.textContent.trim()).filter(Boolean));
        let quedan = 0;
        resumen.querySelectorAll('li').forEach(item => {
            const duplicado = enCampos.has(item.textContent.trim());
            item.hidden = duplicado;
            if (!duplicado) quedan++;
        });
        resumen.hidden = resumen.querySelectorAll('li').length > 0 && quedan === 0;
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
