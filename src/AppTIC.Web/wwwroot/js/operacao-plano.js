// Plano de viaturas do dia: matrículas por serviço (N:N), geração automática e vista por viatura.
// Na mesma página da barreira de entrada: o estado vem de opTic.sim e qualquer alteração recarrega os dois painéis.
(() => {
    const raiz = document.getElementById('op-plano');
    const { hora, criar, chapa, post, tipo, norm, sim, atraso } = opTic;
    const el = id => document.getElementById(id);
    let estado = null;
    let vista = 'servicos';

    const dataAtual = () => sim.data();
    const msg = (texto, erro = false) => { el('op-msg-plano').textContent = texto; el('op-msg-plano').className = 'small mb-2' + (erro ? ' text-danger' : ' text-body-secondary'); };

    /** Põe a matrícula na barreira de entrada (lá em cima) e foca o campo. */
    function usarNaEntrada(m) {
        const campo = el('op-matricula');
        campo.value = m;
        campo.scrollIntoView({ behavior: 'smooth', block: 'center' });
        campo.focus({ preventScroll: true });
    }

    // Estado do envio das matrículas pelos operadores (D-1): só muda quando muda o dia ou depois de gravar.
    let envioDia = null;
    async function carregarEnvio(forcar = false) {
        if (!forcar && envioDia === dataAtual()) return;
        envioDia = dataAtual();
        el('op-envio-link').href = `${raiz.dataset.d1}?data=${envioDia}`;
        try {
            const r = await opTic.get(`${raiz.dataset.envio}?data=${envioDia}`);
            const ops = r.operadores;
            const total = ops.reduce((t, o) => t + o.servicos, 0), com = ops.reduce((t, o) => t + o.comMatricula, 0), pelo = ops.reduce((t, o) => t + o.peloOperador, 0);
            const foraDePrazo = ops.reduce((n, o) => n + o.foraDePrazo, 0);
            el('op-envio-resumo').textContent = `${com}/${total} serviços com matrícula (${pelo} enviados pelo operador) · prazo: ${r.antecedencia} min antes de cada entrada` + (foraDePrazo ? ` (${foraDePrazo} sem matrícula e fora de prazo)` : '');
            el('op-envio-tabela').replaceChildren(criar('table', { class: 'table table-sm mb-0 w-auto' },
                criar('thead', {}, criar('tr', {}, ['Operador', 'Serviços', 'Com matrícula', 'Enviados pelo operador', 'Última alteração'].map(t => criar('th', { scope: 'col' }, t)))),
                criar('tbody', {}, ops.map(o => criar('tr', { class: o.comMatricula < o.servicos ? (o.foraDePrazo ? 'table-danger' : 'table-warning') : '' },
                    criar('td', {}, o.operador), criar('td', {}, o.servicos),
                    criar('td', {}, `${o.comMatricula}`, o.comMatricula < o.servicos ? criar('span', { class: 'text-danger ms-1' }, `(faltam ${o.servicos - o.comMatricula})`) : null),
                    criar('td', {}, o.peloOperador ? `${o.peloOperador}` : criar('span', { class: 'text-body-secondary' }, 'nenhum (simulado ou do TIC)')),
                    criar('td', {}, o.ultima ? new Date(o.ultima + (o.ultima.endsWith('Z') ? '' : 'Z')).toLocaleString('pt-PT', { dateStyle: 'short', timeStyle: 'short' }) : '—'))))));
        } catch (e) { el('op-envio-resumo').textContent = 'indisponível (' + e.message + ')'; }
    }

    document.addEventListener('op:estado', e => {
        estado = e.detail;
        carregarEnvio();
        preencherOperadores();
        if (el('op-msg-plano').textContent.startsWith('A carregar')) msg('');
        render();
    });
    document.addEventListener('op:erro', e => msg('Erro ao carregar: ' + e.detail, true));
    // A hora simulada muda a cada minuto durante o play: redesenha a tabela no máximo 2× por segundo.
    let horaPendente = null;
    document.addEventListener('op:hora', () => {
        if (!estado || vista !== 'servicos' || horaPendente) return;
        horaPendente = setTimeout(() => { horaPendente = null; renderServicos(); }, 500);
    });

    function preencherOperadores() {
        const sel = el('op-operador');
        const atual = sel.value;
        const ops = [...new Map(estado.servicos.map(s => [s.servico.operadorId, s.servico.operador])).entries()].sort((a, b) => a[1].localeCompare(b[1]));
        sel.replaceChildren(criar('option', { value: '' }, 'Todos'), ...ops.map(([id, nome]) => criar('option', { value: id }, nome)));
        if (ops.some(([id]) => String(id) === atual)) sel.value = atual;
        // Uma datalist por operador com as matrículas autorizadas da frota.
        document.querySelectorAll('datalist[data-op]').forEach(d => d.remove());
        for (const [id, mats] of Object.entries(estado.frotaPorOperador || {}))
            raiz.append(criar('datalist', { id: `op-frota-${id}`, dataset: { op: id } }, mats.map(m => criar('option', { value: m }))));
    }

    function filtrados() {
        const op = el('op-operador').value;
        const q = norm(el('op-filtro').value);
        const sem = el('op-sem').checked;
        const perto = el('op-perto').checked;
        const h = sim.horaMin();
        return estado.servicos.filter(p => {
            const s = p.servico;
            if (op && String(s.operadorId) !== op) return false;
            if (sem && p.matriculas.length) return false;
            // Perto da hora simulada: −1 h … +2 h, e sempre os que estão no terminal.
            if (perto && p.estado !== 'No terminal' && (s.inicio < h - 60 || s.inicio > h + 120)) return false;
            if (!q) return true;
            return [s.viagemId, s.idTic, s.linha, s.origem, s.destino, s.operador, ...p.matriculas].some(v => norm(v).includes(q));
        });
    }

    function encadeamentos() {
        // Por matrícula, pares (termina no TIC → inicia no TIC do mesmo operador) com partida ≤ 20 min depois da chegada.
        const porMat = new Map();
        for (const p of estado.servicos) for (const m of p.matriculas) (porMat.get(m) || porMat.set(m, []).get(m)).push(p.servico);
        let n = 0;
        for (const lista of porMat.values()) {
            lista.sort((a, b) => a.inicio - b.inicio);
            for (let i = 1; i < lista.length; i++)
                if (lista[i - 1].terminaNoTic && lista[i].iniciaNoTic && lista[i].partida - lista[i - 1].chegada <= 20 && lista[i].partida >= lista[i - 1].chegada) n++;
        }
        return { porMat, n };
    }

    function renderResumo() {
        const total = estado.servicos.length;
        const com = estado.servicos.filter(p => p.matriculas.length).length;
        const desd = estado.servicos.filter(p => p.matriculas.length > 1).length;
        const desdJuntos = estado.servicos.filter(p => p.ladoALado === true).length;
        const feitos = estado.servicos.filter(p => p.estado === 'Realizado').length;
        // Viaturas sem cais no plano (num desdobramento conta cada viatura); calculado sobre os serviços visíveis (gama horária).
        const semCais = estado.servicos.reduce((n, p) => n + Math.max(0, Math.max(1, p.matriculas.length) - (p.caisPlaneados?.length ?? (p.caisPlaneado != null ? 1 : 0))), 0);
        const { porMat, n } = encadeamentos();
        const kpi = (v, t, titulo) => criar('div', { class: 'kpi', title: titulo }, criar('strong', {}, v), criar('span', {}, t));
        // À vista: o essencial (planeado vs realizado). O resto fica em "Mais indicadores".
        el('op-resumo').replaceChildren(
            kpi(total, sim.gama().ativa ? 'serviços na gama' : 'serviços no dia'),
            kpi(`${com} / ${total}`, 'com matrícula do operador'),
            kpi(`${feitos} / ${total}`, 'realizados'),
            kpi(semCais, 'viaturas sem cais no plano', estado.planoCaisOtimo ? 'Plano de cais ótimo' : 'Plano de cais viável (limite de tempo)'),
            kpi(opTic.euros(estado.servicos.reduce((t, p) => t + planeado(p).valor, 0)), 'cobrança planeada',
                'Soma da cobrança pela permanência planeada de cada serviço (tarifário de serviço planeado, por viatura)'),
            kpi(opTic.euros(estado.estadias.filter(e => e.saida != null).reduce((t, e) => t + Number(e.tarifa || 0), 0)), 'cobrado (saídas)'));
        el('op-resumo-mais').replaceChildren(
            kpi(porMat.size, 'viaturas diferentes'),
            kpi(desd, 'com 2+ viaturas (desdobramento)'),
            kpi(`${desdJuntos} / ${desd}`, 'desdobramentos lado a lado', 'As viaturas do mesmo serviço ficam em cais vizinhos no plano de cais'),
            kpi(n, 'encadeamentos ≤ 20 min', 'A viatura termina um serviço no TIC e inicia outro do mesmo operador sem sair'),
            kpi(estado.servicos.filter(p => p.caisOriginaisNomes).length, 'com cais recalculado', 'Serviços cujo cais mudou durante a operação (continuações, contingências, atrasos)'));
    }

    /** Diz quantos serviços a tabela mostra e porquê (gama, perto da hora simulada). */
    function mensagemLista(visiveis) {
        const g = sim.gama(), total = sim.bruto?.servicos.length ?? estado.servicos.length;
        if (!estado.servicos.length) return g.ativa ? 'Não há serviços com entrada prevista nesta gama horária.' : 'Não há circulações registadas neste dia.';
        const partes = [];
        if (g.ativa) partes.push(`gama ${hora(g.de)}–${g.ate >= 48 * 60 ? 'fim do dia' : hora(g.ate)}`);
        if (el('op-perto').checked) partes.push(`perto das ${hora(sim.horaMin())} (−1 h … +2 h) e no terminal`);
        return visiveis === total && !partes.length ? '' : `A mostrar ${visiveis} de ${total} serviços do dia` + (partes.length ? `: ${partes.join(', ')}.` : '.');
    }

    function render() {
        renderResumo();
        el('op-lista-servicos').hidden = vista !== 'servicos';
        el('op-lista-viaturas').hidden = vista !== 'viaturas';
        if (vista === 'servicos') renderServicos(); else renderViaturas();
    }

    /**
     * Permanência planeada (entrada prevista → saída prevista) e a cobrança planeada por essa permanência, pelo
     * tarifário de serviço planeado; num desdobramento conta cada viatura.
     */
    function planeado(p) {
        const min = Math.max(1, p.servico.fim - p.servico.inicio);
        const viaturas = Math.max(1, p.matriculas.length);
        const t = opTic.tarifa(true, min);
        return { min, viaturas, t, valor: t.valor * viaturas };
    }

    function celulaPlaneado(p) {
        const { min, viaturas, t, valor } = planeado(p);
        return criar('td', { class: 'text-end text-nowrap', title: `${hora(p.servico.inicio)} → ${hora(p.servico.fim)} · ${t.formula}${viaturas > 1 ? ` × ${viaturas} viaturas` : ''}` },
            criar('div', {}, `${min} min`),
            criar('div', { class: 'small text-body-secondary' }, opTic.euros(valor), viaturas > 1 ? ` (×${viaturas})` : ''));
    }

    /** Estadias (passagens pelo terminal) que fizeram este serviço; uma continuação sem sair aparece nos dois serviços. */
    function estadiasDe(circulacaoId) {
        return estado.estadias.filter(e => e.servicos.some(x => x.circulacaoId === circulacaoId));
    }

    function renderServicos() {
        const h = sim.horaMin();
        const visiveis = filtrados();
        el('op-lista-info').textContent = mensagemLista(visiveis.length);
        const linhas = visiveis.map(p => {
            const s = p.servico;
            const mats = criar('div', { class: 'matriculas' },
                p.matriculas.map(m => chapa(m, { remover: () => remover(s.circulacaoId, m), usar: usarNaEntrada })),
                criar('input', {
                    class: 'form-control form-control-sm', placeholder: '+ matrícula', list: `op-frota-${s.operadorId}`,
                    'aria-label': `Acrescentar matrícula ao serviço ${s.viagemId}`,
                    onkeydown: e => { if (e.key === 'Enter') { e.preventDefault(); adicionar(s.circulacaoId, e.target.value); } },
                    onchange: e => { if (e.target.value && (estado.frotaPorOperador[s.operadorId] || []).includes(norm(e.target.value))) adicionar(s.circulacaoId, e.target.value); }
                }));
            const estadoCls = { Pendente: 'text-bg-light', 'No terminal': 'text-bg-info', Parcial: 'text-bg-warning', Realizado: 'text-bg-success' }[p.estado] || 'text-bg-light';
            // Pendente e já passou a hora simulada: atrasado.
            const atrasado = p.estado === 'Pendente' && s.inicio < h;

            // Operação: uma linha por viatura que fez o serviço (desdobramento: várias).
            const ests = estadiasDe(s.circulacaoId);
            const col = f => criar('td', { class: 'real' }, ests.map(e => criar('div', { class: 'op-real-linha' }, f(e))));
            const real = col(e => {
                const sv = e.servicos.find(x => x.circulacaoId === s.circulacaoId);
                return [chapa(e.matricula, { autorizada: e.autorizada }),
                    sv?.matriculaPlaneada ? criar('span', { class: sv.coincide ? 'op-coincide ms-1' : 'op-nao-coincide ms-1', title: sv.coincide ? 'Coincide com a planeada' : `Planeada: ${sv.matriculaPlaneada}` }, sv.coincide ? '✓' : '✗') : null,
                    sv && sv.modo === 'Continuacao' ? criar('span', { class: 'small text-primary ms-1', title: 'Iniciou este serviço sem sair do terminal' }, '↻ sem sair') : null];
            });
            const fEntrou = e => {
                const sv = e.servicos.find(x => x.circulacaoId === s.circulacaoId);
                return sv?.modo === 'Continuacao' ? [criar('span', { class: 'text-body-secondary', title: 'Já estava no terminal' }, 'já cá')]
                    : [hora(e.entrada), sv?.atraso != null && sv.atraso !== 0 ? criar('span', { class: 'ms-1' }, atraso(sv.atraso)) : null];
            };
            const fSaiu = e => e.saida != null
                ? [hora(e.saida), e.servicos.at(-1)?.atrasoPartida != null && e.servicos.at(-1).circulacaoId === s.circulacaoId ? criar('span', { class: 'ms-1', title: 'Atraso à partida' }, atraso(e.servicos.at(-1).atrasoPartida)) : null]
                : [criar('span', { class: 'text-info-emphasis' }, `dentro há ${Math.max(0, h - e.entrada)} min`)];
            const passagem = col(e => [...fEntrou(e), criar('span', { class: 'mx-1 text-body-secondary' }, '→'), ...fSaiu(e)]);
            const caisReal = col(e => e.cais == null ? criar('span', { class: 'text-danger' }, 'em espera')
                : [e.caisNome, e.reatribuido ? criar('span', { class: 'text-warning-emphasis ms-1', title: `Planeado ${e.caisPlaneadoNome || '—'}` }, '↷') : null]);
            const cobrar = criar('td', { class: 'real text-end text-nowrap' }, ests.map(e => {
                // A tarifa é da estadia: num encadeamento conta só na linha do primeiro serviço.
                if (e.servicos[0]?.circulacaoId !== s.circulacaoId) return criar('div', { class: 'op-real-linha text-body-secondary small' }, '↳ mesma estadia');
                if (e.saida != null) return criar('div', { class: 'op-real-linha', title: e.categoriaTarifa || '' }, criar('strong', {}, opTic.euros(e.tarifa)));
                const t = opTic.tarifa(e.servicos.some(x => x.modo !== 'NaoPlaneado'), Math.max(0, h - e.entrada));
                return criar('div', { class: 'op-real-linha fst-italic text-body-secondary', title: `Se saísse às ${hora(h)}: ${t.formula}` }, `~${opTic.euros(t.valor)}`);
            }));

            // Ações de marcação: entrou (com a matrícula planeada que ainda não entrou) e saiu (viaturas dentro).
            const dentro = new Set(estado.estadias.filter(e => e.saida == null).map(e => e.matricula));
            const jaFizeram = new Set(ests.map(e => e.matricula));
            const proxima = p.matriculas.find(m => !dentro.has(m) && !jaFizeram.has(m));
            const acoes = criar('div', { class: 'd-flex flex-column gap-1 mt-1' },
                (p.estado === 'Pendente' || p.estado === 'Parcial')
                    ? criar('button', { type: 'button', class: 'btn btn-sm btn-outline-success py-0', title: proxima ? `Ler ${proxima} na barreira às ${hora(h)}` : 'Pôr na barreira (sem matrícula planeada livre)',
                        onclick: () => proxima ? opTic.entrarMatricula(proxima) : usarNaEntrada('') }, criar('i', { class: 'bi bi-box-arrow-in-right' }), ' Entrou')
                    : null,
                ests.filter(e => e.saida == null).map(e => criar('button', { type: 'button', class: 'btn btn-sm btn-outline-dark py-0', title: `Saída de ${e.matricula} às ${hora(Math.max(h, e.entrada))}`, onclick: () => opTic.sairEstadia(e) },
                    criar('i', { class: 'bi bi-box-arrow-right' }), ` Saiu${ests.length > 1 ? ' ' + e.matricula : ''}`)));

            return criar('tr', { class: atrasado ? 'op-linha-atrasada' : '' },
                criar('td', {}, criar('strong', { class: atrasado ? 'text-danger' : '', title: atrasado ? `Por entrar há ${h - s.inicio} min (hora simulada)` : null }, hora(s.inicio)),
                    criar('div', { class: 'small text-body-secondary text-nowrap' }, [s.chegada != null ? `ch ${hora(s.chegada)}` : null, s.partida != null ? `pt ${hora(s.partida)}` : null].filter(Boolean).join(' · '))),
                criar('td', {}, criar('span', { class: 'op-cor', style: `background:${s.cor || '#adb5bd'}` }), s.operador, ' ', tipo(s.tipo),
                    criar('div', { class: 'small' }, s.viagemId, s.idTic ? criar('span', { class: 'text-body-secondary' }, ` · ID TIC ${s.idTic}`) : null),
                    criar('div', { class: 'small text-body-secondary' }, `${s.origem || '—'} → ${s.destino || '—'}`)),
                celulaPlaneado(p),
                criar('td', { class: 'text-nowrap' }, celulaCais(p)),
                criar('td', {}, mats),
                real, passagem, caisReal, cobrar,
                criar('td', {}, criar('span', { class: `badge op-estado ${estadoCls}` }, p.estado), acoes));
        });
        el('op-corpo').replaceChildren(...linhas);
    }

    /** Cais do plano: um por viatura (desdobramento "C3 + C4" com ⇄ se lado a lado); riscado se fora de serviço. */
    function celulaCais(p) {
        const nomes = p.caisPlaneadosNomes?.length ? p.caisPlaneadosNomes : p.caisPlaneadoNome ? [p.caisPlaneadoNome] : [];
        const numeros = p.caisPlaneados?.length ? p.caisPlaneados : [p.caisPlaneado];
        const partes = [];
        // Recalculado durante a operação: o plano inicial riscado e o em vigor.
        if (p.caisOriginaisNomes) partes.push(criar('span', { class: 'op-cais-antigo', title: 'Cais do plano inicial; recalculado durante a operação' }, p.caisOriginaisNomes.join(' + ') || '—'), ' ');
        if (!nomes.length) { partes.push(criar('span', { class: 'text-danger', title: 'Sem cais no plano' }, '—')); return criar('span', {}, partes); }
        nomes.forEach((n, i) => {
            if (i > 0) partes.push(' + ');
            partes.push(estado.caisForaServico.includes(numeros[i])
                ? criar('span', { class: 'op-cais-antigo text-danger', title: 'Cais fora de serviço: será reatribuído à entrada' }, n)
                : n);
        });
        if (p.matriculas.length > nomes.length)
            partes.push(criar('span', { class: 'text-danger ms-1', title: 'Viaturas do desdobramento sem cais no plano' }, `+${p.matriculas.length - nomes.length} sem cais`));
        if (p.ladoALado != null)
            partes.push(criar('span', { class: p.ladoALado ? 'text-success ms-1' : 'text-warning ms-1', title: p.ladoALado ? 'Desdobramento lado a lado' : 'Desdobramento: não havia cais ao lado livre; ficam o mais perto possível' }, p.ladoALado ? '⇄' : '↔'));
        return criar('span', {}, partes);
    }

    function renderViaturas() {
        const { porMat } = encadeamentos();
        const op = el('op-operador').value;
        const q = norm(el('op-filtro').value);
        const linhas = [...porMat.entries()]
            .filter(([m, l]) => (!op || l.some(s => String(s.operadorId) === op)) && (!q || m.includes(q) || l.some(s => norm(s.viagemId).includes(q))))
            .sort((a, b) => b[1].length - a[1].length || a[0].localeCompare(b[0]))
            .map(([m, lista]) => {
                const seq = criar('div', { class: 'op-viatura-seq' });
                lista.forEach((s, i) => {
                    if (i > 0) {
                        const a = lista[i - 1];
                        const enc = a.terminaNoTic && s.iniciaNoTic && s.partida - a.chegada <= 20 && s.partida >= a.chegada;
                        seq.append(criar('span', { class: 'elo' + (enc ? ' encadeado' : '') }, enc ? `⟶ sem sair (${s.partida - a.chegada} min)` : '⟶'));
                    }
                    seq.append(criar('span', { class: 'passo', title: `${s.origem || '—'} → ${s.destino || '—'}` },
                        `${hora(s.inicio)} ${s.viagemId} `, tipo(s.tipo)));
                });
                return criar('tr', {}, criar('td', {}, chapa(m, { usar: usarNaEntrada })), criar('td', {}, [...new Set(lista.map(s => s.operador))].join(', ')),
                    criar('td', {}, lista.length), criar('td', {}, seq));
            });
        el('op-corpo-viaturas').replaceChildren(...linhas);
    }

    async function adicionar(circulacaoId, matricula) {
        if (!norm(matricula)) return;
        try {
            await post(raiz.dataset.adicionar, { data: dataAtual(), circulacaoId, matricula });
            await sim.recarregar();
        } catch (e) { msg(e.message, true); }
    }

    async function remover(circulacaoId, matricula) {
        try {
            await post(raiz.dataset.remover, { data: dataAtual(), circulacaoId, matricula });
            await sim.recarregar();
        } catch (e) { msg(e.message, true); }
    }

    async function gerar(substituir) {
        if (substituir && !await appTic.confirmar('Substituir todo o plano de viaturas deste dia por um gerado automaticamente?')) return;
        msg('A gerar o plano de viaturas…');
        try {
            const r = await post(raiz.dataset.gerar, { data: dataAtual(), substituir });
            await sim.recarregar();
            carregarEnvio(true);
            msg(`Plano gerado: ${r.atribuicoes} matrículas atribuídas a ${r.servicos} serviços, ${r.viaturas} viaturas, ${r.encadeamentos} encadeamentos no TIC, ` +
                `${r.desdobramentos} desdobramentos` + (r.ficticias ? `, ${r.ficticias} matrículas fictícias (operadores sem frota registada ou frota esgotada).` : '.'));
        } catch (e) { msg(e.message, true); }
    }

    ['op-operador', 'op-sem', 'op-perto'].forEach(id => el(id).addEventListener('change', () => estado && render()));
    el('op-filtro').addEventListener('input', () => { clearTimeout(el('op-filtro')._t); el('op-filtro')._t = setTimeout(() => estado && render(), 200); });
    document.querySelectorAll('input[name="op-vista"]').forEach(r => r.addEventListener('change', () => { vista = r.value; if (estado) render(); }));
    el('op-recalcular').addEventListener('click', async () => {
        try {
            const r = await post(raiz.dataset.recalcular, { data: dataAtual(), hora: opTic.horaApi(sim.horaMin()) });
            opTic.mostrarContingencia?.(r);
            msg(r.mensagem);
            await sim.recarregar();
        } catch (e) { msg(e.message, true); }
    });
    el('op-gerar').addEventListener('click', () => gerar(false));
    el('op-gerar-tudo').addEventListener('click', () => gerar(true));
    el('op-limpar').addEventListener('click', async () => {
        if (!await appTic.confirmar('Apagar todas as matrículas planeadas deste dia?')) return;
        try { const r = await post(raiz.dataset.limpar, { data: dataAtual() }); await sim.recarregar(); carregarEnvio(true); msg(`${r.removidas} matrículas retiradas do plano.`); }
        catch (e) { msg(e.message, true); }
    });
    msg('A carregar os serviços do dia e o plano de cais…');
})();
