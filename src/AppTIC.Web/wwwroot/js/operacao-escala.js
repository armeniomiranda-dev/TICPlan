// Escala do tempo da simulação: de 23:00 da véspera (−60) a 01:00 do dia seguinte (1500). Arrastar muda a hora
// simulada; as barras mostram as chegadas previstas por 15 min (verde = já entrou, cinzento = por entrar, azul =
// serviços do dia anterior/seguinte, só para contexto) e clicar numa barra salta para essa hora. Mostra a gama
// horária e as zonas da véspera e do dia seguinte.
(() => {
    const { hora, criar, sim, get, ESCALA_MIN, ESCALA_MAX } = opTic;
    const el = id => document.getElementById(id);
    const escala = el('op-escala');
    const pct = m => (m - ESCALA_MIN) / (ESCALA_MAX - ESCALA_MIN) * 100;
    const BLOCO = 15;
    let margens = [], margensDia = null;

    function zona(de, ate, cls, titulo) {
        return criar('div', { class: `zona ${cls}`, title: titulo, style: `left:${pct(de)}%;width:${pct(ate) - pct(de)}%` });
    }

    function renderZonas() {
        const g = sim.gama();
        el('op-escala-zonas').replaceChildren(...[
            zona(ESCALA_MIN, 0, 'vespera', 'Véspera: os carros dos serviços da meia-noite chegam antes; a azul, os serviços do dia anterior nesta hora'),
            zona(1440, ESCALA_MAX, 'seguinte', 'Dia seguinte: serviços que acabam depois da meia-noite; a azul, os primeiros serviços do dia seguinte'),
            g.ativa ? zona(Math.max(ESCALA_MIN, g.de), Math.min(ESCALA_MAX, g.ate), 'gama', 'Gama horária') : null
        ].filter(Boolean));
    }

    function renderMarcas() {
        const marcas = [[ESCALA_MIN, '23:00 (v)'], ...Array.from({ length: 13 }, (_, i) => [i * 120, hora(i * 120)]), [ESCALA_MAX, '01:00 (+1)']];
        el('op-escala-marcas').replaceChildren(...marcas.map(([m, t]) =>
            criar('span', { class: 'marca' + (m === 0 || m === 1440 ? ' meia-noite' : ''), style: `left:${pct(m)}%` }, t)));
    }

    /** Serviços dos dias vizinhos nas margens (uma vez por dia). */
    async function carregarMargens() {
        if (margensDia === sim.data()) return;
        margensDia = sim.data();
        try { margens = await get(`${el('op-sim').dataset.margens}?data=${margensDia}`); }
        catch { margens = []; }
        renderHistograma();
    }

    function renderHistograma() {
        const bruto = sim.bruto;
        if (!bruto) return;
        const g = sim.gama();
        const n = Math.ceil((ESCALA_MAX - ESCALA_MIN) / BLOCO);
        const blocos = Array.from({ length: n }, () => ({ feitos: 0, porVir: 0, outroDia: 0, servicos: [] }));
        const indice = m => Math.floor((m - ESCALA_MIN) / BLOCO);
        for (const p of bruto.servicos) {
            const b = blocos[indice(p.servico.inicio)];
            if (!b) continue;
            if (p.estado === 'Pendente') b.porVir++; else b.feitos++;
            if (b.servicos.length < 6) b.servicos.push(`${hora(p.servico.inicio)} ${p.servico.operador} ${p.servico.viagemId}`);
        }
        for (const s of margens) {
            const b = blocos[indice(s.minuto)];
            if (!b) continue;
            b.outroDia++;
            if (b.servicos.length < 6) b.servicos.push(`${hora(s.minuto)} ${s.operador} ${s.viagemId} (${s.vespera ? 'dia anterior' : 'dia seguinte'})`);
        }
        const max = Math.max(1, ...blocos.map(b => b.feitos + b.porVir + b.outroDia));
        el('op-escala-hist').replaceChildren(...blocos.map((b, i) => {
            const inicio = ESCALA_MIN + i * BLOCO, total = b.feitos + b.porVir + b.outroDia;
            if (!total) return null;
            const fora = g.ativa && (inicio + BLOCO <= g.de || inicio >= g.ate);
            return criar('button', {
                type: 'button', class: 'barra' + (fora ? ' fora' : ''), tabindex: '-1',
                style: `left:${pct(inicio)}%;width:${pct(inicio + BLOCO) - pct(inicio)}%;height:${Math.max(8, total / max * 100)}%`,
                title: `${hora(inicio)}–${hora(inicio + BLOCO)}: ${b.feitos + b.porVir} chegada(s) do dia, ${b.feitos} já entraram` +
                    (b.outroDia ? `; ${b.outroDia} de outro dia` : '') + `\n${b.servicos.join('\n')}${total > b.servicos.length ? '\n…' : ''}`,
                onclick: () => opTic.definirHora(inicio)
            },
                criar('span', { class: 'feitos', style: `height:${b.feitos / total * 100}%` }),
                criar('span', { class: 'outrodia', style: `height:${b.outroDia / total * 100}%` }));
        }).filter(Boolean));
    }

    function atualizarHora() {
        escala.value = sim.minuto;
        el('op-escala-hora').textContent = hora(sim.minuto) + (sim.minuto >= 1440 ? ' (+1)' : '');
    }

    escala.min = ESCALA_MIN;
    escala.max = ESCALA_MAX;
    escala.addEventListener('input', () => opTic.definirHora(Number(escala.value)));
    document.addEventListener('op:hora', atualizarHora);
    document.addEventListener('op:estado', () => { renderZonas(); renderHistograma(); atualizarHora(); carregarMargens(); });
    renderMarcas();
    renderZonas();
    atualizarHora();
})();
