// Play da simulação: avança o relógio simulado, minuto a minuto, dentro da gama horária. Com "entradas e saídas
// automáticas", as viaturas do plano entram à hora prevista (com atraso aleatório opcional), iniciam o serviço
// seguinte planeado sem sair e saem à hora de saída prevista. As contingências (cais fora de serviço, terminal cheio)
// podem ser lançadas a meio: o play continua com o terminal como estiver.
(() => {
    const { hora, horaApi, criar, chapa, post, sim, ESCALA_MIN, ESCALA_MAX } = opTic;
    const el = id => document.getElementById(id);
    const raiz = el('op-entrada');

    let aCorrer = false, timer = null, inicioPlay = 0, fimPlay = 0, inicioGama = 0;
    let feitos = new Set();           // "circulação|matrícula" já tratados pelo play
    let contagem = { entradas: 0, continuacoes: 0, saidas: 0, receita: 0, espera: 0 };

    const horaAtual = () => sim.horaMin();
    const euros = v => `${Number(v).toFixed(2).replace('.', ',')} €`;

    /** Atraso aleatório mas reprodutível (−5 … +20 min) por dia e serviço. */
    function atraso(circulacaoId) {
        if (!el('op-play-atrasos').checked) return 0;
        let x = (circulacaoId * 2654435761 + Number(sim.data().replaceAll('-', ''))) >>> 0;
        x ^= x << 13; x >>>= 0; x ^= x >> 17; x ^= x << 5; x >>>= 0;
        return (x % 26) - 5;
    }

    function feed(h, icone, cls, ...conteudo) {
        const lista = el('op-play-feed');
        el('op-play-painel').hidden = false;
        lista.prepend(criar('li', { class: cls || '' }, criar('span', { class: 'quando' }, hora(h)), criar('i', { class: `bi ${icone}` }), ' ', ...conteudo));
        while (lista.children.length > 300) lista.lastChild.remove();
        const n = el('op-n-eventos');
        if (n) n.textContent = lista.children.length;
    }
    // Registo geral da simulação: o play e as ações feitas à mão (barreira, saídas, contingências) escrevem aqui.
    opTic.evento = feed;

    /** Recálculo do plano de cais numa só linha (quantos mudaram e quantos ficaram sem cais), com o detalhe recolhido. */
    function eventoRecalculo(h, alteracoes) {
        if (!alteracoes?.length) return;
        const sem = alteracoes.filter(a => a.includes('sem cais livre')).length;
        feed(h, 'bi-signpost-split', sem ? 'text-danger' : 'text-secondary',
            criar('details', { class: 'd-inline' },
                criar('summary', { class: 'd-inline' }, `Plano de cais recalculado: ${alteracoes.length - sem} serviço(s) com novo cais` + (sem ? `, ${sem} sem cais livre` : '')),
                criar('ul', { class: 'mb-0' }, alteracoes.map(a => criar('li', {}, a)))));
    }
    opTic.eventoRecalculo = eventoRecalculo;

    function atualizarContagem(h) {
        el('op-play-contagem').textContent =
            `${contagem.entradas} entradas · ${contagem.continuacoes} sem sair · ${contagem.saidas} saídas · ${euros(contagem.receita)}` +
            (contagem.espera ? ` · ${contagem.espera} esperas` : '');
        const total = Math.max(1, fimPlay - inicioGama);
        el('op-play-prog').style.width = `${Math.min(100, Math.max(0, (h - inicioGama) / total * 100))}%`;
    }

    // ───────────── Operação automática de um minuto ─────────────

    async function operar(h) {
        const st = sim.estado;
        if (!st) return;
        let mudou = false;

        // 1) Saídas: quem já devia ter saído (pela saída prevista) e entrou antes desta hora.
        const aSair = st.estadias.filter(e => e.saida == null && e.entrada <= h && e.saidaPrevista <= h);
        const sairam = new Set();
        for (const e of aSair) {
            try {
                const { estadia: r, atribuidos } = await post(raiz.dataset.saida, { estadiaId: e.id, data: sim.data(), hora: horaApi(h) });
                sairam.add(e.matricula);
                contagem.saidas++; contagem.receita += Number(r.tarifa || 0);
                feed(h, 'bi-box-arrow-right', '', chapa(r.matricula), ` saiu do cais ${e.caisNome || '—'} · ${r.saida - r.entrada} min · ${euros(r.tarifa)}` +
                    (e.cais == null ? ' (nunca teve cais)' : ''));
                for (const a of atribuidos || []) feed(h, 'bi-arrow-down-circle', 'text-success', a);
                mudou = true;
            } catch (err) { feed(h, 'bi-x-octagon', 'text-danger', `${e.matricula}: ${err.message}`); }
        }

        // 2) Entradas: viaturas planeadas cujo serviço (com o atraso) chega agora.
        const dentro = new Map(st.estadias.filter(e => e.saida == null && !sairam.has(e.matricula)).map(e => [e.matricula, e]));
        const aEntrar = st.servicos
            .filter(p => (p.estado === 'Pendente' || p.estado === 'Parcial') && p.matriculas.length)
            .map(p => ({ p, prevista: p.servico.inicio + atraso(p.servico.circulacaoId) }))
            .filter(x => x.prevista <= h && x.prevista >= inicioPlay)
            .sort((a, b) => a.prevista - b.prevista);
        for (const { p, prevista } of aEntrar) {
            const s = p.servico;
            for (const m of p.matriculas) {
                const chave = `${s.circulacaoId}|${m}`;
                if (feitos.has(chave)) continue;
                feitos.add(chave);
                const ja = dentro.get(m);
                if (ja) {
                    // Já está no terminal (terminou outro serviço cá): inicia este sem sair, se começar no TIC.
                    if (!s.iniciaNoTic) { feed(h, 'bi-exclamation-triangle', 'text-warning', chapa(m), ` ainda está no terminal; não fez ${s.viagemId}.`); continue; }
                    try {
                        const r = await post(raiz.dataset.continuar, { estadiaId: ja.id, circulacaoId: s.circulacaoId, hora: horaApi(h) });
                        if (r.resultado === 'erro') { feed(h, 'bi-x-octagon', 'text-danger', `${m}: ${r.mensagem}`); continue; }
                        contagem.continuacoes++;
                        feed(h, 'bi-arrow-repeat', 'text-primary', chapa(m), ` inicia ${s.viagemId} sem sair (cais ${r.estadia.caisNome || '—'}, parte ${hora(s.partida)}).`);
                        mudou = true;
                    } catch (err) { feed(h, 'bi-x-octagon', 'text-danger', `${m}: ${err.message}`); }
                    continue;
                }
                try {
                    const r = await post(raiz.dataset.entrada, { data: sim.data(), hora: horaApi(h), matricula: m });
                    mudou = true;
                    if (r.resultado === 'entrou') {
                        const e = r.estadia;
                        dentro.set(m, e);
                        contagem.entradas++;
                        if (e.cais == null) contagem.espera++;
                        eventoRecalculo(h, r.recalculo);
                        const desvio = h - s.inicio;
                        feed(h, e.cais == null ? 'bi-hourglass-split' : 'bi-box-arrow-in-right', e.cais == null ? 'text-warning' : e.reatribuido ? 'text-warning-emphasis' : '',
                            chapa(m), ` ${s.operador} ${s.viagemId} · ` +
                            (e.cais == null ? 'sem cais livre: em espera' : e.reatribuido ? `cais ${e.caisPlaneadoNome} → ${e.caisNome} (reatribuído)` : `cais ${e.caisNome}`) +
                            (desvio > 0 ? ` · +${desvio} min` : desvio < 0 ? ` · ${desvio} min` : ''));
                        // Serviço seguinte planeado para esta viatura, a partir do TIC: inicia já sem sair (reserva o cais até à partida).
                        const seguinte = r.continuacoes?.find(c => c.planeadoParaMatricula);
                        if (seguinte) {
                            const rc = await post(raiz.dataset.continuar, { estadiaId: e.id, circulacaoId: seguinte.circulacaoId, hora: horaApi(h) });
                            if (rc.resultado !== 'erro') {
                                feitos.add(`${seguinte.circulacaoId}|${m}`);
                                contagem.continuacoes++;
                                feed(h, 'bi-arrow-repeat', 'text-primary', chapa(m), ` depois faz ${seguinte.viagemId} sem sair: mesmo cais ${rc.estadia?.caisNome || '—'} até ${hora(seguinte.partida)}.`);
                                eventoRecalculo(h, rc.recalculo);
                            }
                        }
                    } else if (r.resultado === 'escolher') {
                        feed(h, 'bi-question-circle', 'text-warning', chapa(m), ` não reconhecida no plano (${s.viagemId}): ficou na barreira.`);
                    } else feed(h, 'bi-x-octagon', 'text-danger', `${m}: ${r.mensagem}`);
                } catch (err) { feed(h, 'bi-x-octagon', 'text-danger', `${m}: ${err.message}`); }
            }
        }

        if (mudou) await sim.recarregar();
    }

    // ───────────── Relógio ─────────────

    async function passo() {
        if (!aCorrer) return;
        const h = horaAtual() + 1;
        if (h > fimPlay) {
            const fim = fimPlay;
            pausar();
            fimPlay = -1; // o próximo Play começa de novo
            el('op-play').innerHTML = '<i class="bi bi-play-fill"></i> Play';
            el('op-play-parar').disabled = true;
            feed(fim, 'bi-flag-fill', 'text-success', criar('strong', {}, `Fim da gama horária. ${el('op-play-contagem').textContent}.`));
            return;
        }
        opTic.definirHora(h);
        if (el('op-play-auto').checked) await operar(h);
        atualizarContagem(h);
        if (aCorrer) timer = setTimeout(passo, Number(el('op-play-vel').value));
    }

    /** Sem gama: a escala toda (23:00 da véspera → 01:00 do dia seguinte). Com gama: a gama, dentro da escala. */
    function limites() {
        const g = sim.gama();
        return g.ativa
            ? { de: Math.max(ESCALA_MIN, g.de), ate: Math.min(ESCALA_MAX, g.ate) }
            : { de: ESCALA_MIN, ate: ESCALA_MAX };
    }

    function iniciar() {
        if (!sim.estado) return;
        const { de, ate } = limites();
        let h = horaAtual();
        if (h < de || h >= ate) { h = de; opTic.definirHora(h); }
        if (!aCorrer && !el('op-play-painel').hidden && fimPlay === ate) {
            // Retoma depois de uma pausa: mantém o que já foi feito.
        } else {
            feitos = new Set();
            contagem = { entradas: 0, continuacoes: 0, saidas: 0, receita: 0, espera: 0 };
            inicioPlay = h; inicioGama = de; fimPlay = ate;
            feed(h, 'bi-play-fill', 'text-success', criar('strong', {}, `Play de ${hora(h)} até ${hora(ate)}` +
                (el('op-play-auto').checked ? ' com entradas e saídas automáticas' : ' (só o relógio)') +
                (el('op-play-atrasos').checked ? ', com atrasos aleatórios.' : '.')));
        }
        el('op-play-painel').hidden = false;
        opTic.abrirSeparador?.('eventos');
        aCorrer = true;
        el('op-play').innerHTML = '<i class="bi bi-pause-fill"></i> Pausa';
        el('op-play').className = 'btn btn-sm btn-warning';
        el('op-play-parar').disabled = false;
        atualizarContagem(h);
        timer = setTimeout(passo, Number(el('op-play-vel').value));
    }

    function pausar() {
        aCorrer = false;
        clearTimeout(timer);
        el('op-play').innerHTML = '<i class="bi bi-play-fill"></i> Continuar';
        el('op-play').className = 'btn btn-sm btn-success';
    }

    function parar() {
        pausar();
        fimPlay = -1; // o próximo play começa de novo
        el('op-play').innerHTML = '<i class="bi bi-play-fill"></i> Play';
        el('op-play-parar').disabled = true;
        opTic.definirHora(limites().de);
        feed(limites().de, 'bi-stop-fill', 'text-body-secondary', 'Parado. As entradas e saídas feitas ficam registadas (use "Reiniciar o dia" para as apagar).');
    }

    el('op-play').addEventListener('click', () => aCorrer ? pausar() : iniciar());
    el('op-play-parar').addEventListener('click', parar);
    // Mudar o dia ou a gama a meio pára o play.
    ['op-data', 'op-de', 'op-ate'].forEach(id => el(id).addEventListener('change', () => { if (aCorrer || fimPlay > 0) parar(); }));
    el('op-gama-pre').addEventListener('change', () => { if (aCorrer || fimPlay > 0) parar(); });
})();
