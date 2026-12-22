// Interactividad de los gráficos de reportes: tooltip, resaltado y vínculo con la tabla de datos de cada gráfico.
// Un único estado (gráfico, índice y origen) mantiene sincronizados el tooltip y el resaltado:
// - hover (mouse o lápiz): dura mientras el puntero está sobre el elemento o la fila;
// - toque: se conserva al levantar el dedo, hasta tocar otra categoría, la misma o fuera del gráfico;
// - foco (teclado): dura mientras la fila tiene el foco.
// Al terminar un hover se vuelve a la fila enfocada, si la hay. Escape cierra la selección.
(function () {
    'use strict';
    var graficos = Array.prototype.slice.call(document.querySelectorAll('.mc-grafico'));
    if (graficos.length === 0) { return; }

    var tip = document.createElement('div');
    tip.className = 'mc-grafico-tip';
    tip.setAttribute('aria-hidden', 'true');
    tip.hidden = true;
    document.body.appendChild(tip);

    var actual = null; // { grafico, indice, origen: 'hover' | 'toque' | 'foco', x, y }

    function elementoDe(estado) {
        return estado.grafico.querySelector('.mc-graf-item[data-indice="' + estado.indice + '"]');
    }

    function ubicar() {
        if (!actual) { tip.hidden = true; return; }
        var x = actual.x, y = actual.y;
        if (x === null) {
            var el = elementoDe(actual);
            if (!el) { tip.hidden = true; return; }
            var r = el.getBoundingClientRect();
            if (r.bottom < 0 || r.top > window.innerHeight) { tip.hidden = true; return; }
            x = r.left + r.width / 2; y = r.top + r.height / 2;
        }
        tip.hidden = false;
        var margen = 12;
        var izq = Math.min(x + margen, window.innerWidth - tip.offsetWidth - margen);
        var arr = y - tip.offsetHeight - margen;
        if (arr < 0) { arr = y + margen; }
        tip.style.left = Math.max(margen, izq) + 'px';
        tip.style.top = arr + 'px';
    }

    function pintar() {
        graficos.forEach(function (g) {
            var activo = actual !== null && actual.grafico === g;
            g.classList.toggle('mc-grafico-activo', activo);
            g.querySelectorAll('[data-indice]').forEach(function (el) {
                el.classList.toggle('mc-graf-sel', activo && el.getAttribute('data-indice') === actual.indice);
            });
        });
        var el = actual ? elementoDe(actual) : null;
        if (!el) { tip.hidden = true; return; }
        tip.textContent = '';
        var titulo = document.createElement('strong');
        titulo.textContent = el.getAttribute('data-etiqueta');
        tip.appendChild(titulo);
        tip.appendChild(document.createElement('br'));
        tip.appendChild(document.createTextNode(el.getAttribute('data-valor')));
        ubicar();
    }

    function filaEnfocada() {
        var f = document.activeElement;
        return f && f.matches && f.matches('.mc-grafico tr[data-indice]') ? f : null;
    }

    function estadoDeFoco() {
        var f = filaEnfocada();
        return f ? { grafico: f.closest('.mc-grafico'), indice: f.getAttribute('data-indice'), origen: 'foco', x: null, y: null } : null;
    }

    function activar(grafico, indice, origen, x, y) {
        actual = { grafico: grafico, indice: indice, origen: origen, x: x === undefined ? null : x, y: y === undefined ? null : y };
        pintar();
    }

    // Termina el estado del origen indicado; si queda una fila enfocada, vuelve a ella.
    function soltar(origen) {
        if (actual && actual.origen !== origen) { return; }
        actual = estadoDeFoco();
        pintar();
    }

    function esTactil(e) { return e.pointerType === 'touch'; }

    graficos.forEach(function (grafico) {
        grafico.querySelectorAll('.mc-graf-item').forEach(function (el) {
            var indice = el.getAttribute('data-indice');
            el.addEventListener('pointerenter', function (e) { if (!esTactil(e)) { activar(grafico, indice, 'hover', e.clientX, e.clientY); } });
            el.addEventListener('pointermove', function (e) {
                if (esTactil(e)) { return; }
                if (actual && actual.origen === 'hover' && actual.grafico === grafico && actual.indice === indice) {
                    actual.x = e.clientX; actual.y = e.clientY; ubicar();
                } else {
                    activar(grafico, indice, 'hover', e.clientX, e.clientY);
                }
            });
            el.addEventListener('pointerleave', function (e) { if (!esTactil(e)) { soltar('hover'); } });
            el.addEventListener('pointerup', function (e) {
                if (!esTactil(e)) { return; }
                if (actual && actual.origen === 'toque' && actual.grafico === grafico && actual.indice === indice) { soltar('toque'); }
                else { activar(grafico, indice, 'toque'); }
            });
        });

        grafico.querySelectorAll('tr[data-indice]').forEach(function (fila) {
            var indice = fila.getAttribute('data-indice');
            fila.addEventListener('pointerenter', function (e) { if (!esTactil(e)) { activar(grafico, indice, 'hover'); } });
            fila.addEventListener('pointerleave', function (e) { if (!esTactil(e)) { soltar('hover'); } });
            fila.addEventListener('focusin', function () { activar(grafico, indice, 'foco'); });
            fila.addEventListener('focusout', function () { soltar('foco'); });
        });
    });

    // Un toque fuera de los elementos del gráfico cierra la selección táctil.
    document.addEventListener('pointerdown', function (e) {
        if (esTactil(e) && actual && actual.origen === 'toque' && !(e.target.closest && e.target.closest('.mc-graf-item'))) { soltar('toque'); }
    });

    document.addEventListener('keydown', function (e) {
        if ((e.key === 'Escape' || e.key === 'Esc') && actual) { actual = null; pintar(); }
    });

    // Al desplazar: el hover termina (el puntero ya no señala lo mismo); toque y foco se reubican sobre su elemento.
    var pendiente = false;
    function alDesplazar() {
        if (pendiente) { return; }
        pendiente = true;
        window.requestAnimationFrame(function () {
            pendiente = false;
            if (!actual) { return; }
            if (actual.origen === 'hover') { soltar('hover'); } else { ubicar(); }
        });
    }
    window.addEventListener('scroll', alDesplazar, { passive: true });
    window.addEventListener('resize', alDesplazar);
})();
