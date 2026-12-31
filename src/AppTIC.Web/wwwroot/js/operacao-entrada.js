// Ecrã da entrada no terminal: leitura da matrícula, escolha do serviço, continuação sem sair (≤ 20 min) e saída.
(() => {
    const raiz = document.getElementById('op-entrada');
    const { hora, horaApi, lerHora, norm, criar, chapa, post, atraso, tipo, sim, ESCALA_MIN, ESCALA_MAX } = opTic;
    const el = id => document.getElementById(id);
    let estado = null;

    const dataAtual = () => sim.data();
    const horaAtual = () => sim.horaMin();
    const horaTxt = () => horaApi(horaAtual()); // o que se envia ao servidor (aceita a véspera: "-00:30")
    const msg = (texto, erro = false) => { el('op-msg').textContent = texto; el('op-msg').className = 'small mt-2' + (erro ? ' text-danger' : ' text-body-secondary'); };
    const aleatorio = lista => lista[Math.floor(Math.random() * lista.length)];
    const entre = (a, b) => a + Math.floor(Math.random() * (b - a + 1));

    /**
     * Hora simulada, de 23:00 da véspera (−60) à 01:00 do dia seguinte (1500). O campo de hora mostra a hora do
     * relógio; a etiqueta ao lado diz se é a véspera ou o dia seguinte.
     */
    function definirHora(min) {
        sim.minuto = Math.max(ESCALA_MIN, Math.min(ESCALA_MAX, Math.round(min)));
        const relogio = ((sim.minuto % 1440) + 1440) % 1440;
        el('op-hora').value = horaApi(relogio);
        el('op-relogio').textContent = hora(sim.minuto);
        const dia = el('op-hora-dia');
        dia.textContent = sim.minuto < 0 ? 'véspera' : sim.minuto >= 1440 ? 'dia seguinte' : '';
        dia.hidden = !dia.textContent;
        sim.horaMudou();
    }

    const carregar = () => sim.recarregar();
    opTic.definirHora = definirHora; // usado pelo play

    document.addEventListener('op:estado', ev => {
        estado = ev.detail;
        // Com gama horária, a hora simulada fica dentro dela.
        const g = sim.gama();
        if (g.ativa && !sim.naGama(horaAtual())) definirHora(g.de);
        el('op-link-registo').href = `${raiz.dataset.registo}?data=${dataAtual()}`;
        renderCais();
        renderDentro();
        renderSaidas();
        renderProximos();
        renderSituacao();
        const semPlano = estado.servicos.length && !estado.servicos.some(p => p.matriculas.length);
        msg(!estado.servicos.length ? (g.ativa ? 'Não há serviços com entrada prevista nesta gama horária.' : 'Não há circulações neste dia.')
            : semPlano ? 'Este dia ainda não tem matrículas dos operadores: no plano (em baixo) use Plano ▸ "Simular matrículas dos operadores (D-1)" para haver check-in automático.' : '');
    });
    document.addEventListener('op:erro', ev => msg('Erro ao carregar: ' + ev.detail, true));
    document.addEventListener('op:hora', () => { if (estado) { renderProximos(); renderDentro(); renderCais(); renderSituacao(); } });

    // ───────────── Tarifa (mesma regra que TarifarioTic no servidor) ─────────────

    const TARIFA_PERIODO = Number(raiz.dataset.tarifaPeriodo);
    const TARIFA_NP_BASE = Number(raiz.dataset.tarifaNpBase);
    const euros = v => `${Number(v).toFixed(2).replace('.', ',')} €`;
    const planeada = e => e.servicos.some(s => s.modo !== 'NaoPlaneado');

    /** Tarifa ao fim de `minutos`, com a explicação do cálculo. */
    function tarifa(planeado, minutos) {
        const periodos = Math.max(1, Math.ceil(minutos / 15));
        return planeado
            ? { valor: periodos * TARIFA_PERIODO, periodos, categoria: 'Planeado', formula: `${periodos} × 15 min × ${euros(TARIFA_PERIODO)}` }
            : { valor: TARIFA_NP_BASE + (periodos - 1) * TARIFA_PERIODO, periodos, categoria: 'Não planeado',
                formula: `${euros(TARIFA_NP_BASE)} (1.º período)` + (periodos > 1 ? ` + ${periodos - 1} × ${euros(TARIFA_PERIODO)}` : '') };
    }

    // ───────────── Painéis ─────────────

    function renderDentro() {
        const h = horaAtual();
        const dentro = estado.estadias.filter(e => e.saida == null && e.entrada <= h).sort((a, b) => a.entrada - b.entrada);
        el('op-n-dentro').textContent = dentro.length;
        if (!dentro.length) { el('op-dentro').replaceChildren(criar('p', { class: 'small text-body-secondary mb-0' }, 'Nenhuma viatura dentro do terminal.')); return; }
        el('op-dentro').replaceChildren(...dentro.map(e => {
            const cais = criar('div', {
                class: 'cais' + (e.cais == null ? ' sem' : e.reatribuido ? ' reatribuido' : ''),
                title: e.reatribuido ? `Planeado ${e.caisPlaneadoNome}, reatribuído` : e.cais == null ? 'Sem cais: aguarda' : 'Cais do plano'
            }, e.caisNome || '—');
            const servicos = e.servicos.map(s => criar('div', {},
                criar('strong', {}, s.viagemId || 'não planeado'), ' ', s.tipo ? tipo(s.tipo) : null, ' ',
                criar('span', { class: 'text-body-secondary' }, rotuloModo(s.modo)),
                s.matriculaPlaneada && !s.coincide ? criar('span', { class: 'op-nao-coincide ms-1', title: 'Matrícula planeada' }, `(plan. ${s.matriculaPlaneada})`) : null));

            // Tempo decorrido à hora simulada, face ao previsto, e a tarifa que pagaria se saísse agora.
            const decorrido = Math.max(0, h - e.entrada);
            const previsto = Math.max(1, e.saidaPrevista - e.entrada);
            const excede = h > e.saidaPrevista;
            const t = tarifa(planeada(e), decorrido);
            const barra = criar('div', { class: 'op-perm-barra', title: `${decorrido} de ${previsto} min previstos` },
                criar('div', { class: 'cheio' + (excede ? ' excede' : ''), style: `width:${Math.min(100, decorrido / previsto * 100)}%` }));
            // Com que serviço sai: o último, se parte do TIC; se o último termina cá, ainda não se sabe (pode indicar-se).
            const ultimo = e.servicos[e.servicos.length - 1];
            const saiCom = ultimo && (ultimo.tipo === 'Inicia' || ultimo.tipo === 'Passagem') ? ultimo : null;
            const linhaSaida = saiCom
                ? criar('div', { class: 'op-sai-com' }, criar('i', { class: 'bi bi-signpost-2 me-1' }), 'Sai com ', criar('strong', {}, saiCom.viagemId),
                    saiCom.destino ? ` → ${saiCom.destino}` : '', ` · parte ${hora(e.saidaPrevista)}`)
                : criar('div', { class: 'op-sai-com pendente' }, criar('i', { class: 'bi bi-question-circle me-1' }),
                    ultimo?.tipo === 'Termina' ? 'Terminou o serviço: sai vazio ou inicia outro?' : 'Serviço de saída por indicar');
            const caixaEscolha = criar('div', { class: 'op-sai-escolha' });
            return criar('div', { class: 'estadia' + (excede ? ' excede' : '') },
                cais,
                criar('div', { class: 'det' },
                    chapa(e.matricula, { autorizada: e.autorizada }), ' ',
                    criar('span', { class: 'text-body-secondary' }, `entrou ${hora(e.entrada)} · sai prev. ${hora(e.saidaPrevista)}`),
                    servicos,
                    linhaSaida,
                    barra,
                    criar('div', { class: 'op-perm-info' },
                        criar('span', { class: excede ? 'text-danger fw-semibold' : '' }, `${decorrido} min` + (excede ? ` (+${h - e.saidaPrevista} além do previsto)` : '')),
                        criar('span', { title: t.formula }, `${t.categoria}: `, criar('strong', {}, euros(t.valor)))),
                    caixaEscolha),
                criar('div', { class: 'd-flex flex-column gap-1' },
                    criar('button', { type: 'button', class: 'btn btn-sm btn-outline-primary', title: 'Indicar o serviço com que esta viatura parte do TIC, sem sair e voltar a entrar',
                        onclick: () => escolherSaida(e, caixaEscolha) }, criar('i', { class: 'bi bi-signpost-2' }), saiCom ? ' Outro serviço' : ' Sai com…'),
                    criar('button', { type: 'button', class: 'btn btn-sm btn-outline-dark', title: `Registar a saída às ${hora(Math.max(h, e.entrada))}`, onclick: () => sair(e) },
                        criar('i', { class: 'bi bi-box-arrow-right' }), ' Saída')));
        }));
    }

    /**
     * Escolha do serviço de saída de uma viatura que está no terminal: lista os serviços que partem do TIC do
     * operador (ou grupo), o planeado para a viatura primeiro, e regista a continuação (mesmo cais; recalcula os outros).
     */
    async function escolherSaida(e, caixa) {
        if (caixa.childElementCount) { caixa.replaceChildren(); return; }
        caixa.replaceChildren(criar('div', { class: 'small text-body-secondary' }, 'A procurar serviços que partem do TIC…'));
        try {
            const lista = await opTic.get(`${raiz.dataset.servicosSaida}?estadiaId=${e.id}&hora=${encodeURIComponent(horaTxt())}`);
            if (!lista.length) { caixa.replaceChildren(criar('div', { class: 'small text-body-secondary' }, 'Nenhum serviço deste operador (ou grupo) parte do TIC entre 30 min antes e 2 h depois da hora simulada.')); return; }
            caixa.replaceChildren(criar('table', { class: 'table table-sm mb-0 mt-1' }, criar('tbody', {}, lista.map((c, i) =>
                criar('tr', { class: c.planeadoParaMatricula ? 'table-success' : '' },
                    criar('td', { class: 'text-nowrap' }, criar('strong', {}, `parte ${hora(c.partida)}`), criar('div', { class: 'small text-body-secondary' }, `${c.probabilidade}%`)),
                    criar('td', {}, c.operador, ' · ', c.viagemId, criar('div', { class: 'small' }, `→ ${c.destino || '—'}`), criar('div', { class: 'small text-body-secondary' }, c.motivo)),
                    criar('td', {}, c.matriculas.length ? c.matriculas.map(m => chapa(m)) : criar('em', { class: 'small' }, 'sem matrícula')),
                    criar('td', { class: 'text-end' }, criar('button', { type: 'button', class: `btn btn-sm ${i === 0 ? 'btn-primary' : 'btn-outline-primary'}`,
                        onclick: () => confirmarSaida(e, c, caixa) }, 'É este')))))));
        } catch (err) { caixa.replaceChildren(criar('div', { class: 'small text-danger' }, err.message)); }
    }

    async function confirmarSaida(e, c, caixa) {
        try {
            const r = await post(raiz.dataset.continuar, { estadiaId: e.id, circulacaoId: c.circulacaoId, hora: horaTxt() });
            if (r.resultado === 'erro') { caixa.replaceChildren(criar('div', { class: 'small text-danger' }, r.mensagem)); return; }
            const cais = r.estadia.caisNome || '—';
            opTic.evento?.(horaAtual(), 'bi-signpost-2', 'text-primary', chapa(e.matricula), ` sai com ${c.viagemId} (${c.operador}) sem voltar a entrar: mesmo cais ${cais}, parte ${hora(c.partida)}.`);
            opTic.evento?.(horaAtual(), 'bi-megaphone', 'text-success', 'Informação ao público: ', criar('strong', {}, `${hora(c.partida)} ${c.destino || c.viagemId}`), ` · ${c.operador} · cais ${cais}.`);
            opTic.eventoRecalculo?.(horaAtual(), r.recalculo);
            caixa.replaceChildren();
            await carregar();
        } catch (err) { caixa.replaceChildren(criar('div', { class: 'small text-danger' }, err.message)); }
    }

    // ───────────── Cais do terminal e contingências ─────────────

    function renderCais() {
        const fora = new Set(estado.caisForaServico);
        const dentro = estado.estadias.filter(e => e.saida == null && e.entrada <= horaAtual());
        const porCais = new Map(dentro.filter(e => e.cais != null).map(e => [e.cais, e]));
        const espera = dentro.filter(e => e.cais == null);
        const livres = estado.caisTerminal.filter(c => !fora.has(c.numero) && !porCais.has(c.numero)).length;
        el('op-cais').replaceChildren(...estado.caisTerminal.map(c => {
            const e = porCais.get(c.numero);
            const estadoCais = fora.has(c.numero) ? 'fora' : e ? 'ocupado' : 'livre';
            const titulo = estadoCais === 'fora' ? `${c.nome}: fora de serviço (clique para repor)`
                : e ? `${c.nome}: ${e.matricula} desde ${hora(e.entrada)} (clique para pôr fora de serviço)` : `${c.nome}: livre (clique para pôr fora de serviço)`;
            return criar('button', { type: 'button', class: `op-cais-lugar ${estadoCais}`, title: titulo, 'aria-label': titulo, onclick: () => alternarCais(c, estadoCais === 'fora') },
                criar('span', { class: 'nome' }, c.nome),
                criar('span', { class: 'ocup' }, estadoCais === 'fora' ? 'fora' : e ? e.matricula : 'livre'));
        }));
        el('op-cais-resumo').replaceChildren(...[
            criar('span', { class: 'badge text-bg-success me-1' }, `${livres} livres`),
            criar('span', { class: 'badge text-bg-dark me-1' }, `${porCais.size} ocupados`),
            fora.size ? criar('span', { class: 'badge text-bg-danger me-1' }, `${fora.size} fora de serviço`) : null,
            espera.length ? criar('span', { class: 'badge text-bg-warning', title: espera.map(e => e.matricula).join(', ') }, `${espera.length} em espera`) : null
        ].filter(Boolean));
    }

    function mostrarContingencia(r, tipoCaixa = 'contingencia') {
        const detalhes = r.detalhes || [];
        const plano = detalhes.filter(d => d.startsWith('Plano recalculado: ')).map(d => d.slice('Plano recalculado: '.length));
        const viaturas = detalhes.filter(d => !d.startsWith('Plano recalculado: '));
        opTic.evento?.(horaAtual(), 'bi-cone-striped', 'text-danger', viaturas.length
            ? criar('details', { class: 'd-inline' }, criar('summary', { class: 'd-inline' }, r.mensagem), criar('ul', { class: 'mb-0' }, viaturas.map(d => criar('li', {}, d))))
            : r.mensagem);
        opTic.eventoRecalculo?.(horaAtual(), plano);
        el('op-contingencia').replaceChildren(criar('div', { class: `op-resultado ${tipoCaixa} mt-2 mb-0` },
            criar('div', { class: 'd-flex justify-content-between gap-2' },
                criar('strong', {}, criar('i', { class: 'bi bi-cone-striped me-1' }), r.mensagem),
                criar('button', { type: 'button', class: 'btn-close btn-sm', 'aria-label': 'Fechar', onclick: () => el('op-contingencia').replaceChildren() })),
            r.detalhes?.length ? criar('ul', { class: 'small mb-0 mt-1' }, r.detalhes.map(d => criar('li', {}, d))) : null));
    }

    async function alternarCais(c, estaFora) {
        if (!estaFora && !await confirmarForaServico(c)) return;
        try {
            const r = await post(raiz.dataset.fora, { data: dataAtual(), cais: c.numero, fora: !estaFora, hora: horaTxt() });
            mostrarContingencia(r);
            await carregar();
        } catch (e) { msg(e.message, true); }
    }

    /** Modal: o que muda se o cais sair de serviço (a viatura lá dentro e os próximos serviços com ele no plano). */
    function confirmarForaServico(c) {
        const h = horaAtual();
        const ocupante = estado.estadias.find(e => e.saida == null && e.cais === c.numero);
        const afetados = estado.servicos.filter(p => p.estado === 'Pendente' && p.servico.inicio >= h &&
            (p.caisPlaneados?.length ? p.caisPlaneados : [p.caisPlaneado]).includes(c.numero)).sort((a, b) => a.servico.inicio - b.servico.inicio);
        return opTic.confirmar({
            titulo: [criar('i', { class: 'bi bi-cone-striped text-danger me-1' }), `Pôr o cais ${c.nome} fora de serviço?`],
            corpo: [
                criar('p', { class: 'mb-2' }, `A partir das ${hora(horaAtual())} (hora simulada) o cais ${c.nome} deixa de ser usado nas entradas.`),
                criar('p', { class: 'mb-2' }, ocupante
                    ? ['Está lá ', chapa(ocupante.matricula), ` desde ${hora(ocupante.entrada)}: é reatribuída ao melhor cais livre (ou fica em espera se não houver).`]
                    : 'O cais está livre neste momento.'),
                afetados.length
                    ? criar('div', {},
                        criar('div', { class: 'mb-1' }, `${afetados.length} serviço(s) por entrar têm este cais no plano e serão reatribuídos à entrada:`),
                        criar('ul', { class: 'mb-0' }, afetados.slice(0, 6).map(p => criar('li', {}, `${hora(p.servico.inicio)} · ${p.servico.operador} ${p.servico.viagemId}`)),
                            afetados.length > 6 ? criar('li', { class: 'text-body-secondary' }, `… e mais ${afetados.length - 6}`) : null))
                    : criar('p', { class: 'mb-0 text-body-secondary' }, 'Nenhum serviço por entrar tem este cais no plano.')
            ],
            botao: 'Pôr fora de serviço'
        });
    }

    function renderSaidas() {
        const saidas = estado.estadias.filter(e => e.saida != null).sort((a, b) => b.saida - a.saida);
        el('op-n-saidas').textContent = saidas.length;
        el('op-total-tarifas').textContent = euros(saidas.reduce((s, e) => s + Number(e.tarifa || 0), 0));
        if (!saidas.length) { el('op-saidas').replaceChildren(criar('p', { class: 'small text-body-secondary m-2' }, 'Ainda nenhuma saída.')); return; }
        el('op-saidas').replaceChildren(criar('table', { class: 'table table-sm mb-0' },
            criar('thead', { class: 'table-light' }, criar('tr', {}, ['Matrícula', 'Entrada → saída', 'Perm.', 'Tarifa'].map(c => criar('th', { scope: 'col' }, c)))),
            criar('tbody', {}, saidas.map(e => {
                const min = e.saida - e.entrada;
                const t = tarifa(planeada(e), min);
                return criar('tr', {},
                    criar('td', {}, chapa(e.matricula, { autorizada: e.autorizada }),
                        criar('div', { class: 'text-body-secondary' }, e.servicos.map(s => s.viagemId || 'não planeado').join(' + '))),
                    criar('td', {}, `${hora(e.entrada)} → ${hora(e.saida)}`, criar('div', { class: 'text-body-secondary' }, `cais ${e.caisNome || '—'}`)),
                    criar('td', {}, `${min} min`, criar('div', { class: 'text-body-secondary' }, `${t.periodos} × 15`)),
                    criar('td', { title: t.formula }, criar('strong', {}, euros(e.tarifa ?? t.valor)), criar('div', { class: 'text-body-secondary' }, e.categoriaTarifa || t.categoria)));
            }))));
    }

    /** Abre um separador do painel da direita (chegar, dentro, saidas, eventos). */
    const abrirSeparador = nome => bootstrap.Tab.getOrCreateInstance(el(`op-tab-${nome}`)).show();
    opTic.abrirSeparador = abrirSeparador;

    function mostrarSaida(r) {
        abrirSeparador('saidas');
        const min = r.saida - r.entrada;
        const t = tarifa(planeada(r), min);
        const ult = r.servicos[r.servicos.length - 1];
        el('op-ultima-saida').replaceChildren(criar('div', { class: 'op-resultado saiu mt-0 mb-2' },
            criar('div', { class: 'd-flex justify-content-between gap-2 align-items-start' },
                criar('div', {},
                    criar('h3', {}, criar('i', { class: 'bi bi-box-arrow-right me-1' }), 'Saída registada · ', chapa(r.matricula, { autorizada: r.autorizada })),
                    criar('div', { class: 'small' }, `${hora(r.entrada)} → ${hora(r.saida)} · ${min} min no terminal · cais ${r.caisNome || '—'}`),
                    ult?.atrasoPartida != null ? criar('div', { class: 'small' }, 'Atraso à partida: ', atraso(ult.atrasoPartida)) : null,
                    criar('div', { class: 'small mt-1' }, criar('strong', {}, r.categoriaTarifa || t.categoria), ': ', t.formula)),
                criar('div', { class: 'op-cais-grande text-nowrap' }, euros(r.tarifa ?? t.valor)))));
    }

    function renderProximos() {
        const h = horaAtual();
        const dentro = new Set(estado.estadias.filter(e => e.saida == null).map(e => e.matricula));
        const pendentes = estado.servicos
            .filter(p => (p.estado === 'Pendente' || p.estado === 'Parcial') && p.servico.inicio >= h - 240 && p.servico.inicio <= h + 60)
            .sort((a, b) => a.servico.inicio - b.servico.inicio);
        // Mais de 1 h de atraso: já não se esperam aqui (contam-se só); continuam no plano.
        const antigos = pendentes.filter(p => p.servico.inicio < h - 60).length;
        const lista = pendentes.filter(p => p.servico.inicio >= h - 60);
        if (!lista.length) {
            el('op-proximos').replaceChildren(criar('p', { class: 'text-body-secondary mb-0' },
                'Nenhum serviço por entrar na próxima hora.' + (antigos ? ` ${antigos} com mais de 1 h de atraso (ver no plano).` : '')));
            return;
        }
        el('op-proximos').replaceChildren(...[
            criar('table', { class: 'table table-sm mb-0 align-middle' },
                criar('thead', {}, criar('tr', {}, ['Hora', '', 'Serviço', 'Cais', 'Matrícula planeada'].map(t => criar('th', { scope: 'col', class: 'small text-body-secondary fw-normal' }, t)))),
                criar('tbody', {}, lista.map(p => {
                    const s = p.servico, d = s.inicio - h;
                    const livres = p.matriculas.filter(m => !dentro.has(m));
                    return criar('tr', { class: d < 0 ? 'op-linha-atrasada' : '' },
                        criar('td', {}, criar('strong', { class: d < 0 ? 'text-danger' : '' }, hora(s.inicio))),
                        criar('td', { class: 'text-nowrap ' + (d < 0 ? 'text-danger' : 'text-body-secondary') }, d < 0 ? `há ${-d} min` : d === 0 ? 'agora' : `em ${d} min`),
                        criar('td', {}, s.operador, ' ', tipo(s.tipo), criar('div', { class: 'text-body-secondary' }, s.viagemId)),
                        criar('td', { class: 'text-nowrap' }, (p.caisPlaneadosNomes?.length ? p.caisPlaneadosNomes.join(' + ') : p.caisPlaneadoNome) || criar('span', { class: 'text-danger' }, '—')),
                        criar('td', {}, livres.length
                            ? livres.map(m => criar('button', { type: 'button', class: 'btn btn-link p-0 me-1', title: `Ler ${m} na barreira`, onclick: () => { el('op-matricula').value = m; el('op-matricula').focus(); } }, chapa(m)))
                            : criar('span', { class: 'text-body-secondary' }, p.matriculas.length ? 'já dentro' : 'sem matrícula')));
                }))),
            antigos ? criar('p', { class: 'text-body-secondary mb-0 mt-1' }, `… e ${antigos} com mais de 1 h de atraso (ver no plano).`) : null
        ].filter(Boolean));
    }

    /** Uma frase com o estado do terminal à hora simulada, para se perceber de relance o que se está a ver. */
    function renderSituacao() {
        const h = horaAtual();
        const dentro = estado.estadias.filter(e => e.saida == null && e.entrada <= h);
        const espera = dentro.filter(e => e.cais == null).length;
        const fora = new Set(estado.caisForaServico);
        const ocupados = new Set(dentro.filter(e => e.cais != null).map(e => e.cais));
        const livres = estado.caisTerminal.filter(c => !fora.has(c.numero) && !ocupados.has(c.numero)).length;
        const pendentes = estado.servicos.filter(p => p.estado === 'Pendente' || p.estado === 'Parcial');
        const atrasados = pendentes.filter(p => p.servico.inicio < h && p.servico.inicio >= h - 60);
        const proximo = pendentes.filter(p => p.servico.inicio >= h).sort((a, b) => a.servico.inicio - b.servico.inicio)[0];
        const aSair = dentro.filter(e => e.saidaPrevista <= h).length;
        const item = (icone, cls, ...c) => criar('span', { class: `item ${cls || ''}` }, criar('i', { class: `bi ${icone}` }), ' ', ...c);
        el('op-situacao').replaceChildren(...[
            item('bi-p-square', '', criar('strong', {}, dentro.length), ' no terminal'),
            espera ? item('bi-hourglass-split', 'text-danger', criar('strong', {}, espera), ' em espera de cais') : null,
            item('bi-grid-3x2', livres === 0 ? 'text-danger' : '', criar('strong', {}, livres), ` cais livres${fora.size ? ` (${fora.size} fora de serviço)` : ''}`),
            aSair ? item('bi-box-arrow-right', 'text-warning-emphasis', criar('strong', {}, aSair), ' já deviam ter saído') : null,
            atrasados.length ? item('bi-clock-history', 'text-danger', criar('strong', {}, atrasados.length), ` atrasados (o mais antigo há ${h - Math.min(...atrasados.map(p => p.servico.inicio))} min)`) : null,
            proximo
                ? item('bi-arrow-right-circle', '', 'próximo: ', criar('strong', {}, hora(proximo.servico.inicio)), ` ${proximo.servico.operador} ${proximo.servico.viagemId}`,
                    ` · cais ${(proximo.caisPlaneadosNomes?.length ? proximo.caisPlaneadosNomes.join(' + ') : proximo.caisPlaneadoNome) || '—'} · em ${proximo.servico.inicio - h} min`)
                : item('bi-check2-all', 'text-body-secondary', 'sem mais serviços por entrar' + (sim.gama().ativa ? ' na gama' : ''))
        ].filter(Boolean));
    }

    const rotuloModo = m => ({ Automatica: 'automática', Manual: 'escolha manual', Continuacao: 'continuação', NaoPlaneado: 'não planeado' })[m] || m;

    // ───────────── Entrada ─────────────

    async function entrar(evento) {
        evento?.preventDefault();
        const matricula = norm(el('op-matricula').value);
        if (!matricula) return;
        try {
            const r = await post(raiz.dataset.entrada, { data: dataAtual(), hora: horaTxt(), matricula });
            mostrar(r, matricula);
            if (r.resultado === 'entrou') await carregar();
        } catch (e) { mostrar({ resultado: 'erro', mensagem: e.message }); }
    }

    async function confirmar(matricula, circulacaoId) {
        try {
            const r = await post(raiz.dataset.confirmar, { data: dataAtual(), hora: horaTxt(), matricula, circulacaoId });
            mostrar(r, matricula);
            if (r.resultado === 'entrou') await carregar();
        } catch (e) { mostrar({ resultado: 'erro', mensagem: e.message }); }
    }

    function mostrar(r, matricula) {
        const caixa = el('op-resultado');
        if (r.resultado === 'erro') { caixa.replaceChildren(criar('div', { class: 'op-resultado erro' }, criar('i', { class: 'bi bi-x-octagon me-1' }), r.mensagem)); return; }
        if (r.resultado === 'escolher') {
            opTic.evento?.(horaAtual(), 'bi-question-circle', 'text-warning', chapa(matricula), ' na barreira sem serviço associado: a escolher entre os serviços prováveis.');
            caixa.replaceChildren(painelEscolha(r, matricula));
            return;
        }
        registarEntradaNosEventos(r);
        caixa.replaceChildren(...blocosEntrou(r));
        el('op-matricula').value = '';
    }

    const blocosEntrou = r => r.continuacoes?.length ? [painelEntrou(r), painelContinuacao(r)] : [painelEntrou(r)];

    /** Entrada nos acontecimentos: matrícula, serviço, cais e, se parte do TIC, o que se mostra ao público. */
    function registarEntradaNosEventos(r) {
        const e = r.estadia, s = e.servicos[e.servicos.length - 1], h = horaAtual();
        const problemas = (r.verificacoes || []).filter(v => v.estado !== 'ok').map(v => v.texto);
        opTic.evento?.(h, e.cais == null ? 'bi-hourglass-split' : 'bi-box-arrow-in-right', e.cais == null ? 'text-warning' : problemas.length ? 'text-warning-emphasis' : '',
            chapa(e.matricula), ` ${s.operador || ''} ${s.viagemId || 'não planeado'} · ` +
            (e.cais == null ? 'sem cais livre: em espera' : e.reatribuido ? `cais ${e.caisPlaneadoNome} → ${e.caisNome} (reatribuído)` : `cais ${e.caisNome}`) +
            (problemas.length ? ` · ${problemas.join('; ')}` : ''));
        if (e.cais != null && (s.tipo === 'Inicia' || s.tipo === 'Passagem'))
            opTic.evento?.(h, 'bi-megaphone', 'text-success', 'Informação ao público: ', criar('strong', {}, `${hora(e.saidaPrevista)} ${s.destino || s.viagemId}`), ` · ${s.operador} · cais ${e.caisNome}.`);
        opTic.eventoRecalculo?.(h, r.recalculo);
    }

    function infoFrota(info) {
        if (!info) return null;
        const txt = !info.operadoresFrota.length ? 'fora da frota registada'
            : `frota: ${info.operadoresFrota.join(', ')}` + (info.autorizada === false ? ' · NÃO autorizada' : ' · autorizada');
        return criar('div', { class: 'small ' + (info.autorizada === false ? 'text-danger' : 'text-body-secondary') }, txt);
    }

    /** Lista do que o dispositivo da barreira verificou (✓ ok, ⚠ aviso, ✗ erro). */
    function listaVerificacoes(v) {
        if (!v?.length) return null;
        const icone = { ok: 'bi-check-circle-fill text-success', aviso: 'bi-exclamation-triangle-fill text-warning', erro: 'bi-x-circle-fill text-danger' };
        return criar('ul', { class: 'op-verificacoes list-unstyled small mb-0 mt-1' },
            v.map(x => criar('li', { class: x.estado }, criar('i', { class: `bi ${icone[x.estado] || 'bi-dot'} me-1`, 'aria-label': x.estado }), x.texto)));
    }

    /** Cais de outros serviços que mudaram por causa desta operação. */
    function listaRecalculo(rec) {
        if (!rec?.length) return null;
        return criar('details', { class: 'small mt-2 op-recalculo' },
            criar('summary', {}, criar('i', { class: 'bi bi-arrow-repeat me-1' }), `Plano de cais recalculado: ${rec.length} serviço(s) com novo cais`),
            criar('ul', { class: 'mb-0' }, rec.map(a => criar('li', {}, a))));
    }

    function painelEntrou(r) {
        const e = r.estadia;
        const s = e.servicos[e.servicos.length - 1];
        const erros = (r.verificacoes || []).filter(v => v.estado === 'erro').length;
        const avisos = (r.verificacoes || []).filter(v => v.estado === 'aviso').length;
        const caisBloco = criar('div', { class: 'text-center' },
            criar('div', { class: 'small text-body-secondary' }, e.reatribuido ? 'Cais reatribuído' : 'Cais'),
            criar('div', { class: 'op-cais-grande' },
                e.reatribuido && e.caisPlaneadoNome ? criar('span', { class: 'op-cais-antigo' }, e.caisPlaneadoNome) : null,
                e.caisNome || criar('span', { class: 'text-danger' }, 'aguarda')));
        return criar('div', { class: 'op-resultado entrou' + (erros ? ' com-erros' : avisos ? ' com-avisos' : '') },
            criar('div', { class: 'd-flex justify-content-between gap-3 align-items-start' },
                criar('div', {},
                    criar('h3', {}, criar('i', { class: `bi ${erros ? 'bi-x-octagon-fill text-danger' : avisos ? 'bi-exclamation-circle-fill text-warning' : 'bi-check-circle-fill text-success'} me-1` }),
                        erros ? 'Entrada com problemas' : avisos ? 'Entrada registada com avisos' : 'Check-in automático: tudo coerente'),
                    criar('div', {}, r.mensagem),
                    listaVerificacoes(r.verificacoes),
                    criar('div', { class: 'small mt-1' },
                        'Matrícula planeada: ', s.matriculaPlaneada ? criar('strong', {}, s.matriculaPlaneada) : criar('em', {}, 'nenhuma'),
                        ' · real: ', criar('strong', {}, e.matricula), ' ',
                        s.matriculaPlaneada ? criar('span', { class: s.coincide ? 'op-coincide' : 'op-nao-coincide' }, s.coincide ? '✓ coincide' : '✗ diferente') : null),
                    listaRecalculo(r.recalculo)),
                caisBloco));
    }

    function painelEscolha(r, matricula) {
        // O servidor já filtra pelo operador da matrícula (e pelo seu grupo); sem operador conhecido vêm todos.
        // Com gama horária ativa, só os serviços com entrada prevista na gama.
        const foraGama = r.candidatos.filter(c => !sim.naGama(c.horaPrevista)).length;
        r = { ...r, candidatos: r.candidatos.filter(c => sim.naGama(c.horaPrevista)) };
        // Probabilidades recalculadas só entre os que se mostram (a gama pode esconder alguns).
        const soma = r.candidatos.reduce((t, c) => t + (c.probabilidade || 0), 0) || 1;
        const corpo = criar('tbody');
        const desenhar = () => corpo.replaceChildren(...r.candidatos.map((c, i) => {
            const pct = Math.round(100 * (c.probabilidade || 0) / soma);
            return criar('tr', { class: i === 0 ? 'planeado' : '' },
                criar('td', { class: 'op-prob' },
                    criar('strong', {}, `${pct}%`), i === 0 ? criar('div', { class: 'small text-success fw-semibold' }, 'mais provável') : null,
                    criar('div', { class: 'op-prob-barra' }, criar('div', { style: `width:${pct}%` }))),
                criar('td', {}, criar('strong', {}, hora(c.horaPrevista)), criar('div', {}, atraso(c.desvioMinutos))),
                criar('td', {}, c.operador, ' ', tipo(c.tipo), criar('div', { class: 'text-body-secondary' }, c.viagemId),
                    criar('div', { class: 'small' }, `${c.origem || '—'} → ${c.destino || '—'}`)),
                criar('td', {}, c.matriculas.length ? c.matriculas.map(m => chapa(m)) : criar('em', { class: 'small text-body-secondary' }, 'sem matrícula'),
                    c.motivo ? criar('div', { class: 'small text-body-secondary' }, c.motivo) : null),
                criar('td', { class: 'text-end' }, criar('button', { type: 'button', class: `btn btn-sm ${i === 0 ? 'btn-warning' : 'btn-outline-warning'}`, onclick: () => confirmar(matricula, c.circulacaoId) }, 'É este')));
        }));
        desenhar();
        return criar('div', { class: 'op-resultado escolher' },
            criar('h3', {}, criar('i', { class: 'bi bi-exclamation-triangle-fill text-warning me-1' }), 'Matrícula sem serviço associado · ', chapa(matricula, { autorizada: r.matricula?.autorizada })),
            criar('div', { class: 'small mb-1' }, r.mensagem),
            criar('div', { class: 'small text-body-secondary mb-1' }, 'Serviços prováveis ordenados pela hora e pelo que já entrou hoje (viatura planeada que ainda não apareceu = mais provável; já no terminal = pouco provável).'),
            foraGama ? criar('div', { class: 'small text-body-secondary' }, `${foraGama} serviço(s) fora da gama horária não mostrados.`) : null,
            infoFrota(r.matricula),
            r.candidatos.length
                ? criar('div', { class: 'op-candidatos' }, criar('table', { class: 'table table-sm mb-1' },
                    criar('thead', {}, criar('tr', {}, ['Prob.', 'Prevista / desvio', 'Serviço', 'Planeada · porquê', ''].map(t => criar('th', { scope: 'col', class: 'small' }, t)))), corpo))
                : criar('p', { class: 'small' }, 'Não há serviços por realizar nesta janela horária.'),
            criar('button', { type: 'button', class: 'btn btn-sm btn-outline-secondary', onclick: () => confirmar(matricula, null) },
                criar('i', { class: 'bi bi-plus-circle' }), ' Entrar como serviço não planeado'));
    }

    function painelContinuacao(r) {
        const e = r.estadia;
        const caixa = criar('div', { class: 'op-resultado continuar' });
        const lista = () => criar('table', { class: 'table table-sm mb-0' }, criar('tbody', {}, r.continuacoes.map(c =>
            criar('tr', { class: c.planeadoParaMatricula ? 'table-success' : '' },
                criar('td', {}, criar('strong', {}, `parte ${hora(c.partida)}`), criar('div', { class: 'small text-body-secondary' }, `${c.partida - e.entrada} min depois de chegar`)),
                criar('td', {}, c.viagemId, criar('div', { class: 'small' }, `→ ${c.destino || '—'}`)),
                criar('td', {}, c.matriculas.length ? c.matriculas.map(m => chapa(m)) : criar('em', { class: 'small' }, 'sem matrícula'),
                    c.planeadoParaMatricula ? criar('div', { class: 'small text-success' }, 'planeado para esta viatura') : null),
                criar('td', { class: 'text-end' }, criar('button', { type: 'button', class: 'btn btn-sm btn-primary', onclick: () => continuar(e.id, c.circulacaoId, caixa) }, 'Iniciar'))))));
        const planeado = r.continuacoes.find(c => c.planeadoParaMatricula);
        caixa.append(...[
            criar('h3', {}, criar('i', { class: 'bi bi-arrow-repeat me-1' }), 'Vai iniciar outro serviço sem sair do terminal?'),
            criar('div', { class: 'small mb-1' }, `O serviço termina no TIC e o operador (ou o grupo) tem ${r.continuacoes.length} serviço(s) a partir do TIC nos próximos 20 min.`),
            planeado ? criar('div', { class: 'small mb-1' }, 'Indicado: ', criar('strong', {}, `${planeado.viagemId} (parte ${hora(planeado.partida)})`), ', planeado para esta viatura.') : null,
            criar('div', { class: 'small mb-2 text-body-secondary' }, `Se sim, os dois serviços ficam no mesmo cais (${e.caisNome || '—'}) até à partida e os cais dos outros serviços são recalculados.`),
            criar('div', { class: 'd-flex gap-2' },
                criar('button', { type: 'button', class: 'btn btn-sm btn-primary', onclick: ev => { ev.target.parentElement.replaceWith(lista()); } }, 'Sim'),
                criar('button', { type: 'button', class: 'btn btn-sm btn-outline-secondary', onclick: () => caixa.replaceChildren(criar('div', { class: 'small' }, 'Termina o serviço; a saída regista-se em "Permanência" ou no plano.')) }, 'Não'))
        ].filter(Boolean));
        return caixa;
    }

    async function continuar(estadiaId, circulacaoId, caixa) {
        try {
            const r = await post(raiz.dataset.continuar, { estadiaId, circulacaoId, hora: horaTxt() });
            if (r.resultado === 'erro') { caixa.replaceChildren(criar('div', { class: 'text-danger' }, r.mensagem)); return; }
            const s = r.estadia.servicos[r.estadia.servicos.length - 1];
            opTic.evento?.(horaAtual(), 'bi-arrow-repeat', 'text-primary', chapa(r.estadia.matricula), ` inicia ${s.viagemId} sem sair: mesmo cais ${r.estadia.caisNome || '—'}, parte ${hora(r.estadia.saidaPrevista)}.`);
            opTic.evento?.(horaAtual(), 'bi-megaphone', 'text-success', 'Informação ao público: ', criar('strong', {}, `${hora(r.estadia.saidaPrevista)} ${s.destino || s.viagemId}`), ` · ${s.operador} · cais ${r.estadia.caisNome || '—'}.`);
            opTic.eventoRecalculo?.(horaAtual(), r.recalculo);
            caixa.replaceChildren(
                criar('h3', {}, criar('i', { class: 'bi bi-check2-circle text-primary me-1' }), 'Continuação registada · mesmo cais'),
                criar('div', {}, r.mensagem),
                criar('div', { class: 'small' }, 'Matrícula planeada: ', criar('strong', {}, s.matriculaPlaneada || 'nenhuma'), ' · real: ', criar('strong', {}, r.estadia.matricula), ' ',
                    s.matriculaPlaneada ? criar('span', { class: s.coincide ? 'op-coincide' : 'op-nao-coincide' }, s.coincide ? '✓ coincide' : '✗ diferente') : null),
                listaRecalculo(r.recalculo) ?? criar('div', { class: 'small text-body-secondary mt-1' }, 'Plano de cais verificado: nenhum outro serviço precisou de mudar.'));
            await carregar();
        } catch (e) { caixa.replaceChildren(criar('div', { class: 'text-danger' }, e.message)); }
    }

    async function sair(e) {
        const h = Math.max(horaAtual(), e.entrada);
        try {
            const { estadia: r, atribuidos } = await post(raiz.dataset.saida, { estadiaId: e.id, data: dataAtual(), hora: horaApi(h) });
            mostrarSaida(r);
            opTic.evento?.(h, 'bi-box-arrow-right', '', chapa(r.matricula), ` saiu do cais ${r.caisNome || '—'} · ${r.saida - r.entrada} min · ${euros(r.tarifa)}`);
            if (atribuidos?.length) mostrarContingencia({ mensagem: `Cais ${r.caisNome || ''} libertado: espera e plano de cais atualizados.`, detalhes: atribuidos });
            await carregar();
        } catch (err) { msg(err.message, true); }
    }

    // Para o quadro do plano (botões Entrou/Saiu na linha) e para o cálculo da tarifa em curso.
    Object.assign(opTic, {
        tarifa, euros, mostrarContingencia,
        sairEstadia: sair,
        entrarMatricula(m) {
            el('op-matricula').value = m;
            el('op-portico-titulo').scrollIntoView({ behavior: 'smooth', block: 'start' });
            return entrar();
        }
    });

    // ───────────── Desdobramento manual: um serviço e as duas matrículas que o fazem ─────────────

    let desdServicos = [];

    /** Serviços por entrar perto da hora simulada (−1 h … +2 h) e os desdobramentos já planeados mais à frente. */
    function abrirDesdobramento() {
        const h = horaAtual();
        desdServicos = estado.servicos
            .filter(p => p.estado === 'Pendente' && p.servico.inicio >= h - 60 && (p.servico.inicio <= h + 120 || p.matriculas.length > 1))
            .sort((a, b) => a.servico.inicio - b.servico.inicio);
        el('op-desd').hidden = !desdServicos.length;
        el('op-cenario-nota').textContent = desdServicos.length ? '' : 'Não há serviços por entrar a partir da hora simulada.';
        if (!desdServicos.length) return;
        el('op-desd-servico').replaceChildren(...desdServicos.map(p => criar('option', { value: p.servico.circulacaoId },
            `${hora(p.servico.inicio)} · ${p.servico.operador} ${p.servico.viagemId} · ${p.servico.origem || '—'} → ${p.servico.destino || '—'}` +
            (p.matriculas.length > 1 ? ` (${p.matriculas.length} viaturas planeadas)` : ''))));
        // Sugere o próximo desdobramento planeado; senão, o próximo serviço.
        const sugerido = desdServicos.find(p => p.matriculas.length > 1 && p.servico.inicio >= h) ?? desdServicos.find(p => p.servico.inicio >= h) ?? desdServicos[0];
        el('op-desd-servico').value = sugerido.servico.circulacaoId;
        preencherDesdobramento();
        el('op-desd-servico').focus();
    }

    const desdEscolhido = () => desdServicos.find(p => String(p.servico.circulacaoId) === el('op-desd-servico').value);

    /** Matrículas planeadas do serviço como ponto de partida (editáveis), com a frota do operador como sugestão. */
    function preencherDesdobramento() {
        const p = desdEscolhido();
        ['op-desd-m1', 'op-desd-m2'].forEach((id, i) => {
            el(id).value = p.matriculas[i] || '';
            el(id).setAttribute('list', `op-frota-${p.servico.operadorId}`);
        });
        el('op-desd-msg').textContent = '';
    }

    async function simularDesdobramento(evento) {
        evento.preventDefault();
        const p = desdEscolhido();
        const matriculas = [norm(el('op-desd-m1').value), norm(el('op-desd-m2').value)];
        const dentro = matriculas.find(m => estado.estadias.some(e => e.saida == null && e.matricula === m));
        const erro = matriculas.some(m => m.length < 2) ? 'Indique as duas matrículas.'
            : matriculas[0] === matriculas[1] ? 'As duas matrículas têm de ser diferentes.'
            : dentro ? `A viatura ${dentro} já está dentro do terminal.` : '';
        el('op-desd-msg').textContent = erro;
        if (erro) return;

        // O relógio só avança (voltar atrás baralha a ocupação dos cais).
        definirHora(Math.max(horaAtual(), p.servico.inicio));
        const blocos = [];
        el('op-desd-entrar').disabled = true;
        try {
            for (const matricula of matriculas) {
                const r = await post(raiz.dataset.confirmar, { data: dataAtual(), hora: horaTxt(), matricula, circulacaoId: p.servico.circulacaoId, viaturas: matriculas.length });
                if (r.resultado !== 'entrou') throw new Error(r.mensagem);
                registarEntradaNosEventos(r);
                blocos.push(...blocosEntrou(r));
            }
            el('op-desd').hidden = true;
        } catch (e) {
            blocos.push(criar('div', { class: 'op-resultado erro' }, criar('i', { class: 'bi bi-x-octagon me-1' }), e.message));
        } finally { el('op-desd-entrar').disabled = false; }
        el('op-resultado').replaceChildren(...blocos);
        await carregar();
    }

    // ───────────── Cenários ─────────────

    async function cenario(tipoCenario) {
        await carregar(); // o plano pode ter mudado noutra página
        if (!estado) return;
        const nota = el('op-cenario-nota');
        const dentro = new Set(estado.estadias.filter(e => e.saida == null).map(e => e.matricula));
        const pendentes = estado.servicos.filter(p => p.estado === 'Pendente' && p.matriculas.length && p.servico.chega && !p.matriculas.some(m => dentro.has(m)));
        const planeadas = new Set(estado.servicos.flatMap(p => p.matriculas));

        if (tipoCenario === 'desconhecida') {
            const m = `ZZ${entre(10, 99)}Z${String.fromCharCode(65 + entre(0, 25))}`;
            el('op-matricula').value = m;
            nota.textContent = `Matrícula ${m} (fora da frota e do plano), à hora atual: deve aparecer a lista de todos os serviços possíveis.`;
            return;
        }
        if (tipoCenario === 'terminal-cheio') {
            try {
                const r = await post(raiz.dataset.encher, { data: dataAtual(), hora: horaTxt(), de: el('op-de').value || null, ate: el('op-ate').value || null });
                mostrarContingencia(r);
                if (r.proximaMatricula) el('op-matricula').value = r.proximaMatricula;
                nota.textContent = r.proximaMatricula
                    ? `A próxima viatura (${r.proximaMatricula}) já está na barreira: ao entrar fica em espera sem cais. Registe uma saída (ou reponha um cais) e veja-a receber cais automaticamente.`
                    : 'Não há mais viaturas planeadas nesta janela para testar a espera; use "Matrícula desconhecida".';
                await carregar();
            } catch (e) { nota.textContent = e.message; }
            return;
        }

        if (tipoCenario === 'cais-fora') {
            // De preferência um cais ocupado (para ver a reatribuição); senão o cais planeado do próximo serviço.
            const fora = new Set(estado.caisForaServico);
            const ocupadas = estado.estadias.filter(e => e.saida == null && e.cais != null);
            const ocupada = ocupadas.length ? aleatorio(ocupadas) : null;
            const proximo = estado.servicos.filter(p => p.estado === 'Pendente' && p.caisPlaneado != null && !fora.has(p.caisPlaneado) && p.servico.inicio >= horaAtual())
                .sort((a, b) => a.servico.inicio - b.servico.inicio)[0];
            const alvo = ocupada?.cais ?? proximo?.caisPlaneado;
            const c = estado.caisTerminal.find(x => x.numero === alvo && !fora.has(x.numero));
            if (!c) { nota.textContent = 'Não encontrei um cais em uso ou planeado para pôr fora de serviço; clique num cais na faixa "Cais do terminal".'; return; }
            try {
                const r = await post(raiz.dataset.fora, { data: dataAtual(), cais: c.numero, fora: true, hora: horaTxt() });
                mostrarContingencia(r);
                if (!ocupada && proximo?.matriculas.length) {
                    definirHora(Math.max(horaAtual(), proximo.servico.inicio));
                    el('op-matricula').value = proximo.matriculas[0];
                    nota.textContent = `${proximo.servico.viagemId} tem o cais ${c.nome} no plano, agora fora de serviço: ao entrar com ${proximo.matriculas[0]} o cais é reatribuído.`;
                } else nota.textContent = `Cais ${c.nome} fora de serviço. Clique nele na faixa "Cais do terminal" para o repor (as viaturas em espera recebem cais).`;
                await carregar();
            } catch (e) { nota.textContent = e.message; }
            return;
        }

        if (tipoCenario === 'desdobramento') { abrirDesdobramento(); return; }

        if (!pendentes.length) { nota.textContent = 'Não há serviços pendentes com matrícula planeada: gere o plano de viaturas do dia.'; return; }

        if (tipoCenario === 'encadeado') {
            const pares = [];
            for (const a of pendentes.filter(p => p.servico.terminaNoTic))
                for (const b of estado.servicos.filter(p => p.estado === 'Pendente' && p.servico.iniciaNoTic && p.servico.operadorId === a.servico.operadorId))
                    if (b.servico.partida >= a.servico.chegada && b.servico.partida - a.servico.chegada <= 20)
                        pares.push({ a, b, mesma: b.matriculas.some(m => a.matriculas.includes(m)) });
            const escolhidos = pares.filter(p => p.mesma).length ? pares.filter(p => p.mesma) : pares;
            if (!escolhidos.length) { nota.textContent = 'Não há neste dia um serviço que termine no TIC seguido de outro do mesmo operador a partir em ≤ 20 min.'; return; }
            const { a, b, mesma } = aleatorio(escolhidos);
            const h = a.servico.chegada + entre(0, Math.max(0, Math.min(8, b.servico.partida - a.servico.chegada - 2)));
            definirHora(h);
            el('op-matricula').value = a.matriculas[0];
            nota.textContent = `${a.servico.operador} ${a.servico.viagemId} termina no TIC às ${hora(a.servico.chegada)}; ${b.servico.viagemId} parte às ${hora(b.servico.partida)}` +
                (mesma ? ' com a mesma viatura no plano.' : ' (outra matrícula no plano).') + ' Depois de entrar, responda "Sim" à pergunta.';
            return;
        }

        // Atrasado: entre 5 e 45 min depois da hora prevista.
        const p = aleatorio(pendentes);
        const atrasoMin = entre(5, 45);
        definirHora(p.servico.inicio + atrasoMin);
        if (tipoCenario === 'atrasado-certa') {
            el('op-matricula').value = p.matriculas[0];
            nota.textContent = `${p.servico.operador} ${p.servico.viagemId} previsto às ${hora(p.servico.inicio)} (cais ${p.caisPlaneadoNome || '—'}) entra com +${atrasoMin} min e a matrícula planeada ${p.matriculas[0]}: entrada automática.`;
        } else {
            const frota = (estado.frotaPorOperador[p.servico.operadorId] || []).filter(m => !planeadas.has(m) && !dentro.has(m));
            const m = frota.length ? aleatorio(frota) : `${p.matriculas[0].slice(0, 2)}${entre(10, 99)}${String.fromCharCode(65 + entre(0, 25))}${String.fromCharCode(65 + entre(0, 25))}`;
            el('op-matricula').value = m;
            nota.textContent = `${p.servico.operador} ${p.servico.viagemId} previsto às ${hora(p.servico.inicio)} com ${p.matriculas.join(', ')}, mas chega com +${atrasoMin} min na viatura ${m}` +
                (frota.length ? ' (da frota do operador).' : ' (fora da frota).') + ' Escolha o serviço na lista.';
        }
    }

    // ───────────── Eventos ─────────────

    // Gama horária: filtra no cliente (sem novo pedido) e reposiciona a hora simulada.
    const aplicarGama = () => { if (sim.bruto) sim.publicar(); };
    ['op-de', 'op-ate'].forEach(id => el(id).addEventListener('change', aplicarGama));
    el('op-gama-pre').addEventListener('change', ev => {
        if (!ev.target.value) return;
        const [de, ate] = ev.target.value.split('|');
        el('op-de').value = de; el('op-ate').value = ate;
        ev.target.value = '';
        aplicarGama();
    });

    el('op-form').addEventListener('submit', entrar);
    el('op-desd').addEventListener('submit', simularDesdobramento);
    el('op-desd-servico').addEventListener('change', preencherDesdobramento);
    el('op-desd-fechar').addEventListener('click', () => { el('op-desd').hidden = true; });
    el('op-data').addEventListener('change', () => { el('op-desd').hidden = true; el('op-resultado').replaceChildren(); el('op-ultima-saida').replaceChildren(); carregar(); });
    // Escrever uma hora no campo mantém a parte do dia em que se está (véspera / dia / dia seguinte).
    el('op-hora').addEventListener('change', () => {
        const relogio = lerHora(el('op-hora').value);
        if (relogio == null) return;
        definirHora(sim.minuto < 0 && relogio >= 23 * 60 ? relogio - 1440 : sim.minuto >= 1440 && relogio < 60 ? relogio + 1440 : relogio);
    });
    document.querySelectorAll('[data-avancar]').forEach(b => b.addEventListener('click', () => definirHora(horaAtual() + Number(b.dataset.avancar))));
    document.querySelectorAll('[data-cenario]').forEach(b => b.addEventListener('click', () => cenario(b.dataset.cenario)));
    el('op-reiniciar').addEventListener('click', async () => {
        if (!await appTic.confirmar('Apagar todas as entradas e saídas simuladas deste dia? O plano de viaturas mantém-se.')) return;
        try { const r = await post(raiz.dataset.reiniciar, { data: dataAtual() }); el('op-resultado').replaceChildren(); el('op-ultima-saida').replaceChildren(); el('op-contingencia').replaceChildren(); await carregar(); msg(`${r.removidas} estadias apagadas.`); }
        catch (e) { msg(e.message, true); }
    });

    const agora = new Date();
    if (new URLSearchParams(location.search).get('data') == null && el('op-data').value === agora.toISOString().slice(0, 10)) definirHora(agora.getHours() * 60 + agora.getMinutes());
    else definirHora(horaAtual());
    carregar();
})();
