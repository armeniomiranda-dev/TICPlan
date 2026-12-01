// Utilitários da simulação de operação (plano de viaturas e entrada no terminal).
window.opTic = (() => {
    /** Hora a mostrar: a véspera com "(v)" (23:30 (v)); depois da meia-noite continua 24:10, 25:00 (como no horário). */
    const hora = m => m == null ? '' : m < 0
        ? `${String(Math.floor((m + 1440) / 60)).padStart(2, '0')}:${String((m + 1440) % 60).padStart(2, '0')} (v)`
        : `${String(Math.floor(m / 60)).padStart(2, '0')}:${String(m % 60).padStart(2, '0')}`;
    // Horas em minutos desde a meia-noite do dia simulado: negativas = véspera (23:30 → −30), ≥ 1440 = dia seguinte (24:30).
    const p2 = n => String(n).padStart(2, '0');
    const horaApi = m => `${m < 0 ? '-' : ''}${p2(Math.floor(Math.abs(m) / 60))}:${p2(Math.abs(m) % 60)}`;
    const lerHora = t => {
        const s = (t || '').trim(), neg = s.startsWith('-');
        const [h, m] = s.replace('-', '').split(':').map(Number);
        return Number.isFinite(h) && Number.isFinite(m) ? (neg ? -1 : 1) * (h * 60 + m) : null;
    };
    const norm = m => (m || '').toUpperCase().replace(/[^A-Z0-9]/g, '');

    function criar(tag, props = {}, ...filhos) {
        const e = document.createElement(tag);
        for (const [k, v] of Object.entries(props)) {
            if (v == null || v === false) continue;
            if (k === 'class') e.className = v;
            else if (k === 'text') e.textContent = v;
            else if (k.startsWith('on')) e.addEventListener(k.slice(2), v);
            else if (k === 'dataset') Object.assign(e.dataset, v);
            else e.setAttribute(k, v === true ? '' : v);
        }
        for (const f of filhos.flat()) if (f != null && f !== false) e.append(f instanceof Node ? f : document.createTextNode(String(f)));
        return e;
    }

    /** usar: ao clicar na chapa (não no ×), p.ex. para a pôr na barreira de entrada. */
    function chapa(matricula, { remover, autorizada, titulo, usar } = {}) {
        const ficticia = /^[A-Z]{3}\d{5,}$/.test(matricula);
        const c = criar('span', {
            class: 'chapa' + (ficticia ? ' ficticia' : '') + (autorizada === false ? ' nao-autorizada' : '') + (usar ? ' usavel' : ''),
            title: titulo || (usar ? `Usar ${matricula} na barreira de entrada` : ficticia ? 'Matrícula fictícia (operador sem frota registada ou frota esgotada)' : null),
            role: usar ? 'button' : null, tabindex: usar ? '0' : null,
            onclick: usar ? e => { if (!e.target.closest('.remover')) usar(matricula); } : null,
            onkeydown: usar ? e => { if (e.key === 'Enter' && !e.target.closest('.remover')) usar(matricula); } : null
        }, matricula);
        if (remover) c.append(criar('button', { type: 'button', class: 'remover', 'aria-label': `Retirar ${matricula}`, onclick: remover }, '×'));
        return c;
    }

    // ───────────── Estado partilhado da simulação (plano + entrada na mesma página) ─────────────
    // Um só pedido ao servidor; os painéis subscrevem 'op:estado'. A hora simulada muda com 'op:hora'.
    // Gama horária: isola uma parte do dia. Os painéis só recebem os serviços com entrada prevista na gama e as
    // estadias que entraram nela (ou que ainda estão dentro do terminal, porque ocupam cais).
    const sim = {
        estado: null,   // estado filtrado pela gama (o que os painéis veem)
        bruto: null,    // estado do dia inteiro, como veio do servidor
        data: () => document.getElementById('op-data').value,
        // Hora simulada (minutos, de ESCALA_MIN a ESCALA_MAX): a fonte é esta variável; o campo de hora mostra-a.
        minuto: 8 * 60,
        horaMin: () => sim.minuto,
        gama() {
            const de = lerHora(document.getElementById('op-de')?.value);
            const ate = lerHora(document.getElementById('op-ate')?.value);
            return { de: de ?? 0, ate: ate ?? 48 * 60, ativa: de != null || ate != null };
        },
        naGama: min => { const g = sim.gama(); return min >= g.de && min < g.ate; },
        filtrar(bruto) {
            const g = sim.gama();
            if (!g.ativa) return bruto;
            return {
                ...bruto,
                servicos: bruto.servicos.filter(p => sim.naGama(p.servico.inicio)),
                estadias: bruto.estadias.filter(e => sim.naGama(e.entrada) || e.saida == null)
            };
        },
        publicar() {
            sim.estado = sim.filtrar(sim.bruto);
            const url = new URL(location.href);
            url.searchParams.set('data', sim.data());
            const de = document.getElementById('op-de')?.value, ate = document.getElementById('op-ate')?.value;
            if (de) url.searchParams.set('de', de); else url.searchParams.delete('de');
            if (ate) url.searchParams.set('ate', ate); else url.searchParams.delete('ate');
            history.replaceState(null, '', url);
            document.dispatchEvent(new CustomEvent('op:estado', { detail: sim.estado }));
        },
        async recarregar() {
            const raiz = document.getElementById('op-sim');
            try {
                sim.bruto = await get(`${raiz.dataset.estado}?data=${sim.data()}`);
                sim.publicar();
            } catch (e) {
                document.dispatchEvent(new CustomEvent('op:erro', { detail: e.message }));
            }
            return sim.estado;
        },
        horaMudou: () => document.dispatchEvent(new CustomEvent('op:hora'))
    };

    async function post(url, corpo) {
        const r = await fetch(url, {
            method: 'POST', credentials: 'same-origin',
            headers: { 'Content-Type': 'application/json', 'RequestVerificationToken': appTic.token() },
            body: JSON.stringify(corpo)
        });
        if (!r.ok) throw new Error((await r.text()) || r.statusText);
        return r.json();
    }

    async function get(url) {
        const r = await fetch(url, { headers: { Accept: 'application/json' }, cache: 'no-store', credentials: 'same-origin' });
        if (!r.ok) throw new Error((await r.text()) || r.statusText);
        return r.json();
    }

    const atraso = min => {
        if (min == null) return criar('span', {}, '—');
        const cls = min > 0 ? 'op-atraso pos' : min < 0 ? 'op-atraso neg' : 'op-atraso';
        return criar('span', { class: cls }, min > 0 ? `+${min} min` : `${min} min`);
    };

    const tipo = t => criar('span', { class: `op-tipo ${t}` }, t === 'Termina' ? 'termina no TIC' : t === 'Inicia' ? 'inicia no TIC' : 'passagem');

    /** Confirmação num modal Bootstrap (#op-modal) em vez do confirm() do browser. Resolve true se confirmar. */
    function confirmar({ titulo, corpo, botao = 'Confirmar', classe = 'btn-danger' }) {
        const elModal = document.getElementById('op-modal');
        const ok = document.getElementById('op-modal-ok');
        document.getElementById('op-modal-titulo').replaceChildren(...[titulo].flat());
        document.getElementById('op-modal-corpo').replaceChildren(...[corpo].flat().filter(x => x != null));
        ok.textContent = botao;
        ok.className = `btn btn-sm ${classe}`;
        const modal = bootstrap.Modal.getOrCreateInstance(elModal);
        return new Promise(resolve => {
            let resposta = false;
            const aoOk = () => { resposta = true; modal.hide(); };
            ok.addEventListener('click', aoOk, { once: true });
            elModal.addEventListener('hidden.bs.modal', () => { ok.removeEventListener('click', aoOk); resolve(resposta); }, { once: true });
            elModal.addEventListener('shown.bs.modal', () => ok.focus(), { once: true });
            modal.show();
        });
    }

    /** Escala do tempo do dia simulado: 1 h antes (os carros dos serviços da meia-noite chegam na véspera) e 1 h depois. */
    const ESCALA_MIN = -60, ESCALA_MAX = 24 * 60 + 60;

    return { hora, horaApi, lerHora, norm, criar, chapa, post, get, atraso, tipo, sim, confirmar, ESCALA_MIN, ESCALA_MAX };
})();
