// Lo cubierto por la garantía va sin cargo: el precio queda en 0 y no se edita. El servidor lo vuelve a exigir.
(() => {
    const garantia = document.getElementById('presupuesto-garantia');
    const precio = garantia && document.getElementById(garantia.dataset.precio);
    if (!precio) return;
    let anterior = precio.value;
    const aplicar = () => {
        if (garantia.value) {
            if (!precio.readOnly) anterior = precio.value;
            precio.value = '0';
        } else if (precio.readOnly) precio.value = anterior;
        precio.readOnly = !!garantia.value;
    };
    garantia.addEventListener('change', aplicar);
    aplicar();
})();
