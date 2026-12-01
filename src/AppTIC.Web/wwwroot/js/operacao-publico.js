// Informação ao público: quadro de partidas e chegadas do TIC à hora (simulada), com o cais.
// O cais mostrado é o real quando a viatura já está no terminal (incluindo a que vai sair com outro serviço sem
// voltar a entrar); senão é o do plano de cais em vigor. Usado no separador "Público" da simulação e na página
// em ecrã inteiro (Operacao/Publico), que acompanha a simulação por BroadcastChannel.
(() => {
    const { hora, criar } = opTic;
    const CANAL = 'apptic-operacao-simulacao';

    const caisPlano = p => (p.caisPlaneadosNomes?.length ? p.caisPlaneadosNomes[0] : p.caisPlaneadoNome) || null;

    /** Viatura de uma estadia vista num serviço: matrícula real, planeada, se coincide e o cais real. */
    const viatura = (e, circulacaoId) => {
        const sv = e.servicos.find(x => x.circulacaoId === circulacaoId);
        return { matricula: e.matricula, planeada: sv?.matriculaPlaneada || null, coincide: !!sv?.coincide, cais: e.caisNome, semCais: e.cais == null,
            modo: sv?.modo, entrada: e.entrada, saida: e.saida, estadiaId: e.id };
    };

    /**
     * Estado de cada partida à hora h: cais a mostrar e situação para o público. Guarda as viaturas (num
     * desdobramento pode haver várias) para a validação: o cais mostrado tem de ser o cais real de quem lá está.
     */
    function partidas(estado, h) {
        const lista = [];
        for (const p of estado.servicos) {
            const s = p.servico;
            if (s.partida == null || s.partida > h + 180) continue;
            const ests = estado.estadias.filter(e => e.entrada <= h && e.servicos.some(x => x.circulacaoId === s.circulacaoId));
            const sairam = ests.filter(e => e.saida != null && e.saida <= h && e.servicos.at(-1)?.circulacaoId === s.circulacaoId);
            const dentro = ests.filter(e => e.saida == null || e.saida > h);
            // Partidas já passadas só ficam se o autocarro ainda está no cais (partida atrasada) ou acabou de sair.
            if (s.partida < h - 10 && !dentro.length && !sairam.some(e => h - e.saida <= 5)) continue;
            const planeado = caisPlano(p);
            const original = p.caisOriginaisNomes?.[0] || null;
            let cais = planeado, situacao, cls = '', alterado = false;
            if (dentro.length) {
                // Quem está no terminal manda: o cais é o real (num desdobramento, os de todas as viaturas).
                cais = [...new Set(dentro.map(e => e.caisNome).filter(Boolean))].join(' + ') || null;
                alterado = !!(cais && ((planeado && !cais.split(' + ').includes(planeado)) || (original && !cais.split(' + ').includes(original))));
                if (dentro.every(e => e.cais == null)) { situacao = 'Aguarda cais'; cls = 'aviso'; }
                else if (s.partida - h <= 15) { situacao = s.partida < h ? `Embarque · atrasado ${h - s.partida} min` : 'Embarque'; cls = 'embarque'; }
                else { situacao = 'Autocarro no cais'; cls = 'nocais'; }
            } else if (sairam.length) {
                const ultima = sairam.reduce((a, b) => (b.saida > a.saida ? b : a));
                if (h - ultima.saida > 5) continue; // já partiu há mais de 5 min: sai do quadro
                cais = ultima.caisNome; situacao = `Partiu ${hora(ultima.saida)}`; cls = 'partiu';
            } else {
                alterado = !!(original && planeado && planeado !== original);
                if (h > s.partida) { situacao = `Atrasado ${h - s.partida} min`; cls = 'atrasado'; }
                else if (h > s.inicio) { situacao = 'Aguarda autocarro'; cls = 'aviso'; }
                else { situacao = 'Previsto'; }
            }
            const viaturas = [...dentro, ...sairam].map(e => viatura(e, s.circulacaoId));
            lista.push({ p, s, cais, situacao, cls, alterado, viaturas, incoerencias: incoerencias(cais, viaturas.filter(v => dentro.some(e => e.id === v.estadiaId))) });
        }
        return lista.sort((a, b) => a.s.partida - b.s.partida);
    }

    /** Chegadas (serviços que terminam ou passam no TIC) à hora h. */
    function chegadas(estado, h) {
        const lista = [];
        for (const p of estado.servicos) {
            const s = p.servico;
            if (s.chegada == null || s.chegada > h + 120) continue;
            const ests = estado.estadias.filter(x => x.entrada <= h && x.servicos.some(y => y.circulacaoId === s.circulacaoId));
            // Chegadas previstas há mais de 30 min só ficam se o autocarro acabou de chegar (muito atrasado).
            if (s.chegada < h - 30 && !ests.some(e => h - e.entrada <= 15)) continue;
            let situacao, cls = '', cais = caisPlano(p);
            if (ests.length) {
                const primeira = ests.reduce((a, b) => (b.entrada < a.entrada ? b : a));
                if (h - primeira.entrada > 15) continue; // chegou há mais de 15 min: sai do quadro
                cais = [...new Set(ests.map(e => e.caisNome).filter(Boolean))].join(' + ') || null;
                const atraso = primeira.entrada - s.chegada;
                situacao = `Chegou ${hora(primeira.entrada)}` + (atraso > 5 ? ` · +${atraso} min` : ''); cls = 'chegou';
            } else if (h > s.chegada + 5) { situacao = `Atrasado ${h - s.chegada} min`; cls = 'atrasado'; }
            else situacao = 'Previsto';
            const viaturas = ests.map(e => viatura(e, s.circulacaoId));
            lista.push({ p, s, cais, situacao, cls, viaturas, incoerencias: incoerencias(cais, viaturas.filter(v => v.saida == null || v.saida > h)) });
        }
        return lista.sort((a, b) => a.s.chegada - b.s.chegada);
    }

    /** O que o quadro mostra tem de bater com o terminal: o cais mostrado é o de cada viatura que lá está. */
    function incoerencias(cais, viaturasDentro) {
        const mostrados = (cais || '').split(' + ').filter(Boolean);
        return viaturasDentro.filter(v => !v.semCais && !mostrados.includes(v.cais))
            .map(v => `${v.matricula} está no cais ${v.cais}, mas o quadro mostra ${cais || 'a indicar'}`);
    }

    /** Coluna de validação (só no separador da simulação): matrículas e identificação da circulação. */
    function celulaValidacao(l) {
        const s = l.s;
        const reais = l.viaturas.map(v => criar('div', { class: 'viatura' },
            criar('span', { class: 'mat' }, v.matricula),
            v.modo === 'Continuacao' ? criar('span', { class: 'ok ms-1', title: 'Iniciou este serviço sem sair do terminal' }, '↻')
                : v.planeada ? criar('span', { class: v.coincide ? 'ok ms-1' : 'mau ms-1', title: v.coincide ? 'Coincide com a planeada' : `Planeada: ${v.planeada}` }, v.coincide ? '✓' : `✗ plan. ${v.planeada}`)
                : criar('span', { class: 'aviso ms-1' }, 'sem plano'),
            criar('span', { class: 'onde ms-1' }, v.semCais ? 'em espera' : `cais ${v.cais}`)));
        const planeadas = l.p.matriculas.filter(m => !l.viaturas.some(v => v.matricula === m));
        return criar('td', { class: 'validacao' },
            reais,
            planeadas.length ? criar('div', { class: 'planeada' }, l.viaturas.length ? 'falta: ' : 'planeada: ', planeadas.join(', ')) : null,
            !l.viaturas.length && !l.p.matriculas.length ? criar('div', { class: 'planeada' }, 'sem matrícula do operador') : null,
            criar('div', { class: 'ids' }, s.idTic ? `ID TIC ${s.idTic} · ` : '', `circ. #${s.circulacaoId}`),
            l.incoerencias.map(t => criar('div', { class: 'mau' }, '⚠ ', t)));
    }

    function tabela(titulo, icone, linhas, colunaLocal, max, validacao) {
        const corpo = linhas.slice(0, max).map(l => criar('tr', { class: l.cls + (l.incoerencias?.length ? ' incoerente' : '') },
            criar('td', { class: 'hora' }, hora(colunaLocal === 'destino' ? l.s.partida : l.s.chegada)),
            criar('td', { class: 'local' }, (colunaLocal === 'destino' ? l.s.destino : l.s.origem) || '—',
                criar('div', { class: 'servico' }, `${l.s.operador} · ${l.s.viagemId}`)),
            criar('td', { class: 'cais' + (l.alterado ? ' alterado' : '') + (l.cais ? '' : ' indicar') }, l.cais || 'a indicar', l.alterado ? criar('div', { class: 'nota' }, 'cais alterado') : null),
            criar('td', { class: 'situacao' }, l.situacao),
            validacao ? celulaValidacao(l) : null));
        const colunas = ['Hora', colunaLocal === 'destino' ? 'Destino' : 'Origem', 'Cais', 'Situação', ...(validacao ? ['Matrícula · circulação (validação)'] : [])];
        return criar('section', { class: 'op-quadro' },
            criar('h2', {}, criar('i', { class: `bi ${icone}` }), ' ', titulo),
            criar('table', {},
                criar('thead', {}, criar('tr', {}, colunas.map(t => criar('th', { scope: 'col' }, t)))),
                criar('tbody', {}, corpo.length ? corpo : [criar('tr', {}, criar('td', { colspan: colunas.length, class: 'vazio' }, 'Sem serviços nesta janela.'))])));
    }

    /**
     * Desenha o quadro (partidas e chegadas) no contentor. validacao: acrescenta as matrículas e os IDs e devolve o
     * resumo de coerência (para o separador da simulação; o ecrã do público não os mostra).
     */
    function render(contentor, estado, h, { max = 12, validacao = false } = {}) {
        if (!estado) return null;
        const ps = partidas(estado, h), cs = chegadas(estado, h);
        contentor.replaceChildren(
            tabela('Partidas', 'bi-box-arrow-up-right', ps, 'destino', max, validacao),
            tabela('Chegadas', 'bi-box-arrow-in-down-right', cs, 'origem', max, validacao));
        const linhas = [...ps.slice(0, max), ...cs.slice(0, max)];
        const viaturas = linhas.flatMap(l => l.viaturas);
        return {
            linhas: linhas.length,
            comViatura: linhas.filter(l => l.viaturas.length).length,
            coincidem: viaturas.filter(v => v.coincide).length,
            diferentes: viaturas.filter(v => v.planeada && !v.coincide && v.modo !== 'Continuacao').map(v => `${v.matricula} (plan. ${v.planeada})`),
            semPlano: viaturas.filter(v => !v.planeada && v.modo !== 'Continuacao').map(v => v.matricula),
            incoerencias: linhas.flatMap(l => l.incoerencias)
        };
    }

    opTic.publico = { render, partidas, chegadas, CANAL };

    // ───────────── Na página da simulação: separador "Público" e envio do estado para o ecrã à parte ─────────────
    const separador = document.getElementById('op-publico');
    if (!separador || !opTic.sim) return;
    const canal = 'BroadcastChannel' in window ? new BroadcastChannel(CANAL) : null;
    let versao = 0, pendente = null;
    const desenhar = () => {
        pendente = null;
        // Na validação mostram-se todas as linhas (o ecrã do público corta nas primeiras).
        const r = render(separador, opTic.sim.estado, opTic.sim.horaMin(), { max: 500, validacao: true });
        const resumo = document.getElementById('op-publico-coerencia');
        if (r && resumo) {
            const ok = r.incoerencias.length === 0;
            resumo.className = `op-coerencia small ${ok ? 'ok' : 'mau'}`;
            resumo.replaceChildren(
                criar('strong', {}, ok ? '✓ Coerente com o terminal' : `⚠ ${r.incoerencias.length} incoerência(s)`),
                ` · ${r.comViatura} de ${r.linhas} linhas com viatura registada · ${r.coincidem} matrícula(s) iguais à planeada`,
                r.diferentes.length ? ` · diferentes: ${r.diferentes.join(', ')}` : '',
                r.semPlano.length ? ` · sem plano: ${r.semPlano.join(', ')}` : '',
                ...r.incoerencias.map(t => criar('div', {}, '⚠ ', t)));
        }
        canal?.postMessage({ data: opTic.sim.data(), minuto: opTic.sim.horaMin(), versao, de: opTic.sim.gama().ativa ? opTic.sim.gama().de : null, ate: opTic.sim.gama().ativa ? opTic.sim.gama().ate : null });
    };
    const agendar = () => { if (!pendente) pendente = setTimeout(desenhar, 300); };
    document.addEventListener('op:estado', () => { versao++; agendar(); });
    document.addEventListener('op:hora', agendar);
    // O ecrã à parte pede o estado quando abre.
    canal?.addEventListener('message', ev => { if (ev.data?.pedido) desenhar(); });
    const link = document.getElementById('op-publico-abrir');
    link?.addEventListener('click', ev => {
        ev.preventDefault();
        window.open(`${link.getAttribute('href')}?data=${opTic.sim.data()}`, 'apptic-publico', 'width=1400,height=850');
    });
})();
