(() => {
    const sidebar = document.getElementById('navigationSidebar');
    if (!sidebar) return;

    // Los destinos y los permisos proceden del HTML emitido por Razor.
    const links = [...sidebar.querySelectorAll('a.nav-link')];
    const toggle = document.getElementById('navigationToggle');
    const desktop = window.matchMedia('(min-width: 68rem)');
    const adapt = () => {
        if (!desktop.matches) return;
        bootstrap.Offcanvas.getInstance(sidebar)?.hide();
        sidebar.querySelectorAll('details:not([hidden])').forEach(group => group.open = true);
    };
    desktop.addEventListener('change', adapt);
    sidebar.addEventListener('hidden.bs.offcanvas', () => {
        sidebar.style.removeProperty('visibility');
    });
    adapt();

    const trigger = document.getElementById('mc-search');
    const sprite = trigger.querySelector('use').getAttribute('href').split('#')[0];
    const icons = {
        Account: 'house', Inicio: 'layout-dashboard', PortalCliente: 'car-front',
        Turno: 'calendar-days', Persona: 'users-round', Vehiculo: 'car-front',
        OrdenTrabajo: 'clipboard-list', Stock: 'package', Factura: 'receipt-text',
        Auditoria: 'shield-check', Usuario: 'contact', Reportes: 'chart-no-axes-combined',
        Proveedor: 'users-round', Categoria: 'tags', Notificacion: 'bell',
        Pendientes: 'inbox', Mecanico: 'wrench', MisOrdenes: 'clipboard-list',
        MisTurnos: 'calendar-days', MisPresupuestos: 'file-text', MisFacturas: 'receipt-text'
    };
    const icon = name => {
        const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
        const use = document.createElementNS(svg.namespaceURI, 'use');
        use.setAttribute('href', sprite + '#' + name);
        svg.setAttribute('aria-hidden', 'true');
        svg.append(use);
        return svg;
    };
    links.forEach(link => {
        const parts = new URL(link.href).pathname.split('/').reverse();
        const key = parts.find(part => Object.hasOwn(icons, part));
        link.prepend(icon(icons[key] || 'file-text'));
    });

    const mobile = document.getElementById('mc-mobile');
    const shortcuts = [
        ['Account/Inicio', 'Inicio'], ['PortalCliente/MisTurnos', 'Turnos'],
        ['PortalCliente/MisOrdenes', 'Órdenes'], ['Turno/Agenda', 'Agenda'],
        ['OrdenTrabajo', 'Órdenes'], ['OrdenTrabajo/Pendientes', 'Libres'],
        ['Stock', 'Repuestos'], ['Proveedor', 'Proveedores'], ['Factura', 'Facturas']
    ];
    for (const [path, label] of shortcuts) {
        const link = links.find(a => new URL(a.href).pathname.replace(/\/Index$/i, '').endsWith('/' + path));
        if (!link) continue;
        const copy = link.cloneNode(false);
        copy.append(link.querySelector('svg').cloneNode(true), label);
        mobile.append(copy);
        if (mobile.children.length === 3) break;
    }
    const menu = document.createElement('button');
    menu.type = 'button';
    menu.append(icon('menu'), 'Menú');
    menu.setAttribute('aria-controls', sidebar.id);
    menu.addEventListener('click', () => {
        sidebar.addEventListener('hidden.bs.offcanvas', () => {
            if (!desktop.matches) menu.focus();
        }, { once: true });
        toggle.click();
    });
    mobile.append(menu);
    mobile.hidden = false;

    const dialog = document.getElementById('mc-finder');
    if (!dialog.showModal) return;
    const term = document.getElementById('mc-term');
    const results = document.getElementById('mc-results');
    const normalize = s => s.toLowerCase().normalize('NFD').replace(/[\u0300-\u036f\s#-]/g, '');
    // El filtro es local: el término no viaja por URL ni se conserva entre sesiones.
    for (const table of document.querySelectorAll('table[data-mc-orders]')) {
        const rows = [...table.tBodies[0].rows];
        const headers = [...table.tHead.rows[0].cells].map(cell => cell.textContent.trim());
        for (const row of rows) {
            for (const cell of row.cells) {
                const name = headers[cell.cellIndex];
                if (name) cell.dataset.label = name;
            }
        }
        table.classList.add('mc-labeled');
        const field = document.createElement('input');
        field.type = 'search';
        field.className = 'form-control';
        field.placeholder = 'Patente, vehículo, estado o número';
        const counter = document.createElement('output');
        const label = document.createElement('label');
        label.append('Filtrar órdenes', field);
        const bar = document.createElement('div');
        bar.className = 'mc-filter-orders';
        bar.append(label, counter);
        table.parentElement.before(bar);
        const entries = rows.map(row => [row, normalize(row.innerText)]);
        function filter() {
            const text = normalize(field.value);
            let count = 0;
            for (const [row, value] of entries) {
                row.hidden = !value.includes(text);
                if (!row.hidden) count++;
            }
            counter.textContent = count + ' de ' + rows.length;
        }
        field.addEventListener('input', filter);
        window.addEventListener('pageshow', filter);
        filter();
    }

    const destinations = links.map(link => ({ link, text: link.textContent.trim() }));
    function indexRows() {
        destinations.length = links.length;
        // Se limita a fichas de órdenes visibles, nunca a acciones POST ni campos ocultos.
        const rows = document.querySelectorAll('main .mc-entry, main [data-mc-orders] tbody tr');
        for (const row of rows) {
            const link = row.querySelector('a[href]');
            if (!link || !row.getClientRects().length) continue;
            const text = row.innerText.trim().replace(/\s+/g, ' ');
            destinations.push({ link, text });
        }
    }

    function search() {
        results.replaceChildren();
        const query = normalize(term.value);
        for (const { link, text } of destinations) {
            if (!normalize(text).includes(query)) continue;
            const result = document.createElement('a');
            result.href = link.href;
            result.textContent = text;
            result.addEventListener('click', () => dialog.close());
            results.append(result);
        }
        if (!results.children.length) results.textContent = 'Sin coincidencias en esta pantalla.';
    }
    function open() {
        indexRows();
        term.value = '';
        search();
        dialog.showModal();
        term.focus();
    }
    trigger.hidden = false;
    trigger.addEventListener('click', open);
    term.addEventListener('input', search);
    term.addEventListener('keydown', event => {
        if (event.key === 'Escape') {
            event.preventDefault();
            dialog.close();
        }
        if (event.key === 'Enter') results.querySelector('a')?.click();
    });
    document.addEventListener('keydown', event => {
        if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'k'
            && !document.querySelector('dialog[open], .offcanvas.show, .modal.show')) {
            event.preventDefault();
            open();
        }
    });
})();
