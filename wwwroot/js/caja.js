// Muestra la diferencia mientras se cuenta. El cálculo que vale es el del servidor.
(() => {
    const salida = document.getElementById('caja-diferencia');
    const fondo = document.getElementById('fondo'), contado = document.getElementById('contado');
    if (!salida || !fondo || !contado) return;
    const inicial = salida.textContent;
    // Las mismas reglas que el servidor: punto o coma decimal, sin separador de miles.
    const leer = texto => /^\d+([.,]\d*)?$/.test(texto.trim()) ? Number(texto.trim().replace(',', '.')) : null;
    const mostrar = () => {
        const f = leer(fondo.value), c = leer(contado.value);
        if (f === null || c === null) { salida.textContent = inicial; return; }
        const diferencia = Math.round((c - f - Number(salida.dataset.efectivo)) * 100) / 100;
        const importe = Math.abs(diferencia).toLocaleString('es-AR', { style: 'currency', currency: 'ARS' });
        salida.textContent = diferencia === 0 ? 'Coincide: no hay diferencia.' : (diferencia > 0 ? 'Sobran ' : 'Faltan ') + importe + '. Explíquelo en las observaciones.';
    };
    fondo.addEventListener('input', mostrar); contado.addEventListener('input', mostrar);
})();
