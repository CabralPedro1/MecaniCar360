// Interactividad de los gráficos de reportes: tooltip, resaltado y vínculo con la tabla de datos de cada gráfico.
(function () {
    'use strict';
    var graficos = document.querySelectorAll('.mc-grafico');
    if (graficos.length === 0) { return; }

    var tip = document.createElement('div');
    tip.className = 'mc-grafico-tip';
    tip.setAttribute('aria-hidden', 'true');
    tip.hidden = true;
    document.body.appendChild(tip);

    function ubicar(x, y) {
        var margen = 12;
        var izq = Math.min(x + margen, window.innerWidth - tip.offsetWidth - margen);
        var arr = y - tip.offsetHeight - margen;
        if (arr < 0) { arr = y + margen; }
        tip.style.left = Math.max(margen, izq) + 'px';
        tip.style.top = arr + 'px';
    }

    graficos.forEach(function (grafico) {
        var items = grafico.querySelectorAll('.mc-graf-item');
        var filas = grafico.querySelectorAll('tr[data-indice]');

        function resaltar(indice) {
            grafico.classList.toggle('mc-grafico-activo', indice !== null);
            items.forEach(function (el) { el.classList.toggle('mc-graf-sel', el.getAttribute('data-indice') === indice); });
            filas.forEach(function (fila) { fila.classList.toggle('mc-graf-sel', fila.getAttribute('data-indice') === indice); });
        }

        function mostrar(el, x, y) {
            tip.textContent = '';
            var titulo = document.createElement('strong');
            titulo.textContent = el.getAttribute('data-etiqueta');
            tip.appendChild(titulo);
            tip.appendChild(document.createElement('br'));
            tip.appendChild(document.createTextNode(el.getAttribute('data-valor')));
            tip.hidden = false;
            ubicar(x, y);
        }

        function ocultar() { tip.hidden = true; resaltar(null); }

        items.forEach(function (el) {
            el.addEventListener('pointerenter', function (e) { resaltar(el.getAttribute('data-indice')); mostrar(el, e.clientX, e.clientY); });
            el.addEventListener('pointermove', function (e) {
                if (tip.hidden) { resaltar(el.getAttribute('data-indice')); mostrar(el, e.clientX, e.clientY); } else { ubicar(e.clientX, e.clientY); }
            });
            el.addEventListener('pointerleave', ocultar);
        });

        filas.forEach(function (fila) {
            var indice = fila.getAttribute('data-indice');
            var activar = function () {
                resaltar(indice);
                var el = grafico.querySelector('.mc-graf-item[data-indice="' + indice + '"]');
                if (el) { var r = el.getBoundingClientRect(); mostrar(el, r.left + r.width / 2, r.top + r.height / 2); }
            };
            fila.addEventListener('pointerenter', activar);
            fila.addEventListener('pointerleave', ocultar);
            fila.addEventListener('focusin', activar);
            fila.addEventListener('focusout', ocultar);
        });
    });

    window.addEventListener('scroll', function () { tip.hidden = true; }, { passive: true });
})();
