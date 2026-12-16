(async () => {
    const token = location.hash.slice(1);
    history.replaceState(null, '', location.pathname);
    if (!/^[A-Za-z0-9_-]{43}$/.test(token)) {
        document.getElementById('estado').textContent = 'La invitacion no esta disponible. Solicite una nueva al taller.';
        return;
    }
    try {
        const respuesta = await fetch(location.pathname, {headers: {'X-Invitacion': token}, cache: 'no-store', credentials: 'same-origin', redirect: 'error'});
        if (!respuesta.ok) throw new Error();
        const html = await respuesta.text();
        document.open(); document.write(html); document.close();
    } catch {
        document.getElementById('estado').textContent = 'No se pudo abrir la invitacion. Intente nuevamente desde el correo.';
    }
})();
