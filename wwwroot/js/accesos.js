(() => {
    const sidebar = document.getElementById('navigationSidebar');
    if (!sidebar) return;

    // Los selectores de fecha de las consultas (GET) se aplican al elegir la fecha; sin JavaScript queda el botón.
    document.addEventListener('change', event => {
        const form = event.target.closest?.('form[data-mc-auto-submit]');
        if (form && event.target.matches('input[type="date"]') && event.target.checkValidity()) form.requestSubmit();
    });

    // Los destinos y los permisos proceden del HTML emitido por Razor.
    const links = [...sidebar.querySelectorAll('a.nav-link')];
    const toggle = document.getElementById('navigationToggle');
    const desktop = window.matchMedia('(min-width: 68rem)');
    const adapt = () => {
        if (!desktop.matches) return;
        bootstrap.Offcanvas.getInstance(sidebar)?.hide();
        sidebar.querySelectorAll('details:not([hidden])').forEach(group => { group.open = true; });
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
        Pendientes: 'inbox', Mecanico: 'layout-dashboard', DeMecanico: 'clipboard-list', MisOrdenes: 'clipboard-list',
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
    // Primero un inicio (el que corresponda al usuario) y luego los accesos de uso diario.
    const homes = [
        ['Dashboard', 'Inicio'], ['PortalCliente', 'Inicio'], ['Inicio/Mecanico', 'Mi trabajo'],
        ['Inicio/Caja', 'Mostrador'], ['Inicio/Stock', 'Resumen']
    ];
    const shortcuts = [
        ['PortalCliente/MisTurnos', 'Turnos'], ['PortalCliente/MisOrdenes', 'Órdenes'], ['Turno/Agenda', 'Turnos'],
        ['OrdenTrabajo/DeMecanico', 'Mis órdenes'], ['OrdenTrabajo', 'Órdenes'], ['OrdenTrabajo/Pendientes', 'Libres'],
        ['Stock', 'Repuestos'], ['Proveedor', 'Proveedores'], ['Factura', 'Facturas']
    ];
    const find = path => links.find(a => new URL(a.href).pathname.replace(/\/Index$/i, '').endsWith('/' + path));
    const add = (link, label) => {
        if (!link || [...mobile.children].some(item => item.textContent === label)) return false;
        const copy = link.cloneNode(false);
        copy.append(link.querySelector('svg').cloneNode(true), label);
        mobile.append(copy);
        return true;
    };
    for (const [path, label] of homes) if (add(find(path), label)) break;
    for (const [path, label] of shortcuts) {
        if (mobile.children.length === 3) break;
        add(find(path), label);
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
    for (const list of document.querySelectorAll('[data-mc-list]')) {
        const bar = list.querySelector('.mc-filter-orders');
        if (!bar) { openTarget(); continue; } // La búsqueda la resuelve el servidor.
        const field = bar.querySelector('input');
        const counter = bar.querySelector('output');
        const buttons = bar.querySelectorAll('button[data-filter]');
        const entries = [...list.querySelectorAll('details')].map(row => {
            const text = [row.querySelector('summary'), row.querySelector('.mc-order-info > div')];
            return [row, normalize(text.map(element => element.textContent).join(' '))];
        });
        let group = 'todas';
        function filter() {
            const text = normalize(field.value);
            let count = 0;
            for (const [row, value] of entries) {
                row.hidden = (group !== 'todas' && row.dataset.group !== group) || !value.includes(text);
                if (!row.hidden) count++;
            }
            counter.textContent = count + ' de ' + entries.length;
            list.querySelector('.mc-empty').hidden = count !== 0;
        }
        function openTarget() {
            const target = document.getElementById(location.hash.slice(1));
            if (target && list.contains(target) && target.matches('details')) target.open = true;
        }
        for (const button of buttons) {
            button.addEventListener('click', () => {
                group = button.dataset.filter;
                for (const other of buttons) other.setAttribute('aria-pressed', String(other === button));
                filter();
            });
        }
        bar.hidden = false;
        field.addEventListener('input', filter);
        window.addEventListener('pageshow', filter);
        window.addEventListener('hashchange', openTarget);
        openTarget();
        filter();
    }

    const destinations = links.map(link => ({ link, text: link.textContent.trim() }));
    function indexRows() {
        destinations.length = links.length;
        // Se limita a fichas visibles, nunca a acciones POST ni campos ocultos.
        const rows = document.querySelectorAll('main .mc-entry:not(summary), main [data-mc-list] details');
        for (const row of rows) {
            const link = row.matches('details') ? { href: '#' + row.id } : row.querySelector('a[href]');
            if (!link || !row.getClientRects().length) continue;
            const text = (row.querySelector('summary') || row).innerText.trim().replace(/\s+/g, ' ');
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
            result.addEventListener('click', () => {
                dialog.close();
                if (link.href.startsWith('#')) {
                    const row = document.getElementById(link.href.slice(1));
                    row.open = true;
                    row.querySelector('summary').focus();
                }
            });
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
