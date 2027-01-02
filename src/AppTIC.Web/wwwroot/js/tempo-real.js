// Página Tempo real: liga a tabela única de passagens por Campanhã ao mapa (tempo-real-mapa.js).
//  - separadores por tipo de serviço (autocarro / autocarros TIC / comboio / metro) e filtros (texto, operador, movimento,
//    estado, esconder passados), guardados na sessão do browser;
//  - clique numa linha isola o veículo no mapa (e mostra o rasto de 10 min); clique num veículo no mapa marca a linha;
//  - a cada 10 s troca a tabela pela versão nova do servidor sem recarregar (o mapa mantém zoom e seleção).
(function () {
    const INTERVALO = 10000;
    const CHAVE_TIPO = 'tempoReal.tipo';
    const $ = id => document.getElementById(id);
    const ler = k => { try { return sessionStorage.getItem(k); } catch { return null; } };
    const gravar = (k, v) => { try { sessionStorage.setItem(k, v); } catch { } };

    let tipo = ler(CHAVE_TIPO) || 'todos';
    // Os utilizadores dos operadores não têm separadores (só veem o seu operador).
    if (!document.querySelector(`#filtro-tipo [data-tipo="${CSS.escape(tipo)}"]`)) tipo = 'todos';

    const mapa = tempoRealMapa($('tempo-real-mapa'), $('tempo-real-popup'), {
        intervaloMs: INTERVALO,
        onContagem: n => ['ACaminho', 'NoTic', 'Partiu', 'FlixBus', 'Stcp', 'Cp']
            .forEach(s => { const e = $('n-' + s); if (e) e.textContent = `(${n[s]})`; }),
        onSelecionar: chave => { marcarLinha(chave, true); mostrarSelecao(chave); },
        onTransito: $('transito-painel') ? mostrarTransito : null,
        onCamada: (op, visivel) => { const cb = $('mostrar-' + op); if (cb) cb.checked = visivel; }
    });

    // ---- Camadas e rasto ----
    for (const op of ['flixbus', 'stcp', 'cp']) {
        const cb = $('mostrar-' + op);
        if (!cb) continue;   // operador que o utilizador não vê
        cb.checked = mapa.visivel(op);
        cb.addEventListener('change', () => mapa.mostrar(op, cb.checked));
    }
    const cbRastos = $('mostrar-rastos');
    cbRastos.checked = mapa.rastosVisiveis;
    cbRastos.addEventListener('change', () => mapa.mostrarRastos(cbRastos.checked));

    // ---- Trânsito na zona do Porto (só existe com a chave da TomTom configurada) ----
    const cbTransito = $('mostrar-transito');
    if (cbTransito) {
        cbTransito.checked = mapa.transitoVisivel;
        cbTransito.addEventListener('change', () => mapa.mostrarTransito(cbTransito.checked));
    }

    function mostrarTransito(dados) {
        const n = dados.Ocorrencias.length;
        $('n-Transito').textContent = `(${n})`;
        const obtido = dados.ObtidoEm ? new Date(dados.ObtidoEm) : null;
        // Os últimos dados sobrevivem a um reinício: se não forem de hoje, mostra também o dia.
        const dia = obtido && obtido.toDateString() !== new Date().toDateString() ? { day: '2-digit', month: '2-digit' } : {};
        const hora = obtido?.toLocaleString('pt-PT', { ...dia, hour: '2-digit', minute: '2-digit' });
        $('transito-estado').textContent = [hora ? `${n} ${n === 1 ? 'ocorrência' : 'ocorrências'} · ${hora}` : '', dados.Erro].filter(Boolean).join(' · ');
        $('transito-estado').classList.toggle('text-danger', !!dados.Erro);
        $('transito-lista').replaceChildren(...dados.Ocorrencias.map(o => {
            const b = document.createElement('button');
            b.type = 'button';
            b.className = 'list-group-item list-group-item-action py-1 px-2';
            b.style.borderLeft = `4px solid ${mapa.corTransito(o)}`;
            b.append(mapa.textoTransito(o));
            b.addEventListener('click', () => {
                if (!cbTransito.checked) { cbTransito.checked = true; mapa.mostrarTransito(true); }
                mapa.irParaTransito(o);
            });
            return b;
        }));
    }

    // ---- Separadores (tipo de serviço / Autocarros TIC) e filtros da tabela ----
    // "tic" = autocarros que param no terminal (FlixBus no TIC, RNE, STCP na paragem TIC3).
    const doSeparador = (tr, t) => t === 'todos' || (t === 'tic' ? tr.dataset.tic === '1' : tr.dataset.tipo === t);

    const CHAVE_FILTROS = 'tempoReal.filtros';
    const campos = {
        texto: $('filtro-texto'), operador: $('filtro-operador'), movimento: $('filtro-movimento'),
        estado: $('filtro-estado'), passados: $('filtro-esconder-passados')
    };
    try {
        const f = JSON.parse(ler(CHAVE_FILTROS) || '{}');
        campos.texto.value = f.texto ?? '';
        campos.operador.value = [...campos.operador.options].some(o => o.value === f.operador) ? f.operador : '';
        campos.movimento.value = f.movimento ?? '';
        campos.estado.value = f.estado ?? '';
        campos.passados.checked = !!f.passados;
    } catch { }

    function filtros() {
        return {
            texto: campos.texto.value.trim().toLowerCase(), operador: campos.operador.value,
            movimento: campos.movimento.value, estado: campos.estado.value, passados: campos.passados.checked
        };
    }

    function passaFiltros(tr, f) {
        const d = tr.dataset;
        if (f.operador && d.operador !== f.operador) return false;
        // Uma passagem (chega e parte) conta como chegada e como partida.
        if (f.movimento && d.movimento !== f.movimento && d.movimento !== 'Passagem') return false;
        if (f.passados && d.passada === '1') return false;
        switch (f.estado) {
            case '': break;
            case 'ahoras': if (d.estado !== 'ahoras' && d.estado !== 'adiantado') return false; break;
            case 'temporeal': if (d.temporeal !== '1') return false; break;
            default: if (d.estado !== f.estado) return false;
        }
        if (f.texto && !f.texto.split(/\s+/).every(p => (d.pesquisa || '').includes(p))) return false;
        return true;
    }

    function aplicarTipo() {
        const f = filtros();
        const linhas = [...$('tempo-real-tabelas').querySelectorAll('tr.linha-passagem')];
        const filtradas = linhas.filter(tr => passaFiltros(tr, f));
        const passam = new Set(filtradas);
        let visiveis = 0;
        for (const tr of linhas) {
            const mostrar = doSeparador(tr, tipo) && passam.has(tr);
            tr.classList.toggle('d-none', !mostrar);
            if (mostrar) visiveis++;
        }
        for (const b of document.querySelectorAll('#filtro-tipo [data-tipo]')) {
            b.classList.toggle('active', b.dataset.tipo === tipo);
            b.setAttribute('aria-pressed', b.dataset.tipo === tipo);
        }
        // Contagens de cada separador já com os filtros aplicados.
        for (const e of document.querySelectorAll('[data-contagem]'))
            e.textContent = filtradas.filter(tr => doSeparador(tr, e.dataset.contagem)).length;
        const comFiltros = !!(f.texto || f.operador || f.movimento || f.estado || f.passados);
        $('filtro-resumo').textContent = linhas.length ? `${visiveis} de ${linhas.length} passagens` : '';
        $('filtro-limpar').classList.toggle('d-none', !comFiltros);
        $('tempo-real-vazio').classList.toggle('d-none', !(linhas.length && visiveis === 0));
    }

    function filtrosAlterados() {
        gravar(CHAVE_FILTROS, JSON.stringify(filtros()));
        aplicarTipo();
    }
    campos.texto.addEventListener('input', filtrosAlterados);
    for (const c of [campos.operador, campos.movimento, campos.estado, campos.passados])
        c.addEventListener('change', filtrosAlterados);
    $('filtro-limpar').addEventListener('click', () => {
        campos.texto.value = campos.operador.value = campos.movimento.value = campos.estado.value = '';
        campos.passados.checked = false;
        filtrosAlterados();
    });

    document.querySelectorAll('#filtro-tipo [data-tipo]').forEach(b => b.addEventListener('click', () => {
        tipo = b.dataset.tipo;
        gravar(CHAVE_TIPO, tipo);
        aplicarTipo();
    }));

    // ---- Seleção (tabela <-> mapa) ----
    let descricao = null;   // texto do veículo selecionado (guardado ao clicar, a linha pode sair da tabela)

    function linhaDe(chave) {
        return chave ? $('tempo-real-tabelas').querySelector(`tr[data-chave="${CSS.escape(chave)}"]`) : null;
    }

    function descrever(tr) {
        if (!tr) return null;
        const c = tr.cells;
        // Colunas: 0 Data, 1 Prevista, 2 Estimada, 3 Em, 4 Serviço, 5 Linha, 6 Circulação, 7 Origem → Destino, 8 Paragem, 9 Estado.
        const t = i => c[i].textContent.trim().replace(/\s+/g, ' ');
        return `${t(4)} ${t(5)} · ${t(7)} · ${t(8)} · ${t(0)} ${t(2)}`;
    }

    function marcarLinha(chave, rolar) {
        for (const tr of $('tempo-real-tabelas').querySelectorAll('tr.selecionada')) tr.classList.remove('selecionada');
        const tr = linhaDe(chave);
        if (!tr) return;
        tr.classList.add('selecionada');
        descricao = descrever(tr);
        if (rolar) {
            // Rola só a tabela (não a página) até à linha.
            const caixa = tr.closest('.tabela-tempo-real');
            const topo = tr.offsetTop - caixa.querySelector('thead').offsetHeight;
            if (topo < caixa.scrollTop || tr.offsetTop + tr.offsetHeight > caixa.scrollTop + caixa.clientHeight)
                caixa.scrollTo({ top: Math.max(0, topo - caixa.clientHeight / 3), behavior: 'smooth' });
        }
    }

    function mostrarSelecao(chave, semPosicao) {
        const caixa = $('selecao-mapa');
        caixa.classList.toggle('d-none', !chave);
        if (!chave) { descricao = null; return; }
        $('selecao-texto').textContent = (descricao ?? chave) +
            (semPosicao ? ' — sem posição GPS, a mostrar a estação' : '');
    }

    function selecionar(chave) {
        marcarLinha(chave, false);
        const r = mapa.selecionar(chave, true);
        mostrarSelecao(chave, chave && r.semPosicao);
    }

    $('tempo-real-tabelas').closest('.tabela-tempo-real').addEventListener('click', e => {
        const tr = e.target.closest('tr.linha-passagem');
        if (!tr) return;
        selecionar(tr.dataset.chave === mapa.filtro ? null : tr.dataset.chave);
    });
    $('selecao-limpar').addEventListener('click', () => selecionar(null));

    // ---- Atualização da tabela a cada 10 s ----
    setInterval(async () => {
        try {
            const r = await fetch(location.href, { headers: { Accept: 'text/html' } });
            if (!r.ok || r.redirected) return; // sessão expirada: mantém o que está
            const doc = new DOMParser().parseFromString(await r.text(), 'text/html');
            for (const id of ['tempo-real-hora', 'tempo-real-erro', 'tempo-real-tabelas']) {
                const novo = doc.getElementById(id), atual = $(id);
                if (novo && atual) atual.replaceWith(novo);
            }
            aplicarTipo();
            marcarLinha(mapa.filtro, false);
        } catch { /* mantém o último estado */ }
    }, INTERVALO);

    aplicarTipo();
    if (mapa.filtro) {
        marcarLinha(mapa.filtro, true);
        mostrarSelecao(mapa.filtro);
    }
})();
