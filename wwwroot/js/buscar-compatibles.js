document.querySelectorAll('[data-buscar-opciones]').forEach(input => {
    input.addEventListener('input', () => {
        const select = document.getElementById(input.dataset.buscarOpciones);
        const texto = input.value.trim().toLocaleLowerCase();
        Array.from(select.options).forEach(option => {
            option.hidden = !!option.value && !option.selected && !option.text.toLocaleLowerCase().includes(texto);
        });
    });
});
