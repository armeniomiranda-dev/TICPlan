const confirmarPerder = mensagem => appTic.confirmar({ titulo: 'Alterações por guardar', mensagem, botao: 'Perder alterações', classe: 'btn-danger', cancelar: 'Continuar a editar' });

// Editor de um calendário, aberto dentro do detalhe da circulação (Calendario/Editor): os dias são calculados no servidor (Prever) sempre que a regra muda.
window.appTic.abrirCalendario = async function (destino, url) {
    const editor = destino.querySelector('#cal_editor');
    if (editor?.dataset.alterado && !await confirmarPerder('Perder as alterações do calendário aberto?')) return;
    try {
        const r = await fetch(url);
        if (!r.ok) throw new Error(await r.text() || 'Não foi possível abrir o calendário.');
        destino.innerHTML = await r.text();
        appTic.calendarioForm(destino.querySelector('#cal_editor'));
        destino.scrollIntoView({ behavior: 'smooth', block: 'start' });
    } catch (e) { appTic.avisar(e.message, 'Erro'); }
};

window.appTic.calendarioForm = function (raiz) {
    const $ = id => raiz.querySelector('#cal_' + id);
    const opcoes = JSON.parse($('opcoes').textContent);
    const MESES = ['Janeiro', 'Fevereiro', 'Março', 'Abril', 'Maio', 'Junho', 'Julho', 'Agosto', 'Setembro', 'Outubro', 'Novembro', 'Dezembro'];
    const excecoes = new Map(opcoes.excecoes.map(e => [e.Data, e.Circula]));
    const escolhidos = new Set(opcoes.escolhidos);
    const alterar = () => { raiz.dataset.alterado = '1'; };

    function pedido() {
        const marcados = sel => [...raiz.querySelectorAll(sel + ':checked')].map(x => Number(x.value));
        return {
            Id: opcoes.id, Descricao: $('descricao').value, Inicio: $('inicio').value || null, Fim: $('fim').value || null,
            DiasSemana: marcados('.dia-semana'), Recorrencia: Number($('recorrencia').value),
            Intervalo: $('intervalo').value ? Number($('intervalo').value) : null, DataReferencia: $('referencia').value || null,
            Ocorrencias: marcados('.ocorrencia'),
            Feriados: [...raiz.querySelectorAll('select.feriado')].filter(s => s.value !== 'normal').map(s => ({ TipoId: Number(s.dataset.tipo), Circula: s.value === 'sim' })),
            Excecoes: [...excecoes].map(([Data, Circula]) => ({ Data, Circula })),
            Horarios: [...escolhidos]
        };
    }

    function erro(mensagem) {
        $('erro').textContent = mensagem || '';
        $('erro').classList.toggle('d-none', !mensagem);
    }

    // ---- Dias ----
    let versao = 0, temporizador;
    function agendar() { clearTimeout(temporizador); temporizador = setTimeout(prever, 250); }

    async function prever() {
        const v = ++versao;
        raiz.querySelectorAll('[data-recorrencia]').forEach(e => e.classList.toggle('d-none', e.dataset.recorrencia !== $('recorrencia').value));
        try {
            const r = await appTic.postJson(opcoes.urlPrever, pedido());
            if (v !== versao) return; // chegou tarde: já há outro pedido
            erro();
            desenhar(r.Dias);
            $('semFeriados').textContent = r.AnosSemFeriados.length ? `Não há feriados gravados em ${r.AnosSemFeriados.join(', ')}: enquanto o Admin não os importar, esses dias contam como normais.` : '';
            $('semFeriados').classList.toggle('d-none', !r.AnosSemFeriados.length);
        } catch (e) {
            if (v !== versao) return;
            $('dias').replaceChildren();
            $('totalDias').textContent = '';
            erro(e.message);
        }
    }

    function desenhar(dias) {
        const ano = document.createElement('div');
        ano.className = 'cal-ano';
        let mesAtual = '', grelha;
        for (const d of dias) {
            const [a, m, dia] = d.Data.split('-').map(Number);
            if (d.Data.slice(0, 7) !== mesAtual) {
                mesAtual = d.Data.slice(0, 7);
                const bloco = document.createElement('div');
                bloco.className = 'cal-mes';
                const titulo = document.createElement('div');
                titulo.className = 'cal-titulo';
                titulo.textContent = `${MESES[m - 1]} ${a}`;
                grelha = document.createElement('div');
                grelha.className = 'cal-grelha';
                ['S', 'T', 'Q', 'Q', 'S', 'S', 'D'].forEach(s => { const c = document.createElement('div'); c.className = 'cal-sem'; c.textContent = s; grelha.append(c); });
                for (let i = (new Date(a, m - 1, dia).getDay() + 6) % 7; i > 0; i--) grelha.append(document.createElement('div'));
                bloco.append(titulo, grelha);
                ano.append(bloco);
            }
            const b = document.createElement('button');
            b.type = 'button';
            b.className = `cal-dia${d.Circula && !d.ForaVigencia ? ' marcado' : ''}${d.ForaVigencia ? ' fora' : ''}${d.Feriado ? ' feriado' : ''}${d.Excecao ? ' excecao' : ''}`;
            b.textContent = dia;
            b.title = [d.Data.split('-').reverse().join('/'), d.ForaVigencia ? 'Fora da vigência do horário' : d.Circula ? 'Circula' : 'Não circula', d.Feriado, d.Excecao ? 'Exceção' : null].filter(Boolean).join(' · ');
            b.setAttribute('aria-label', b.title);
            b.addEventListener('click', () => {
                if (d.Excecao) excecoes.delete(d.Data); else excecoes.set(d.Data, !d.Circula);
                alterar();
                prever();
            });
            grelha.append(b);
        }
        $('dias').replaceChildren(ano);
        $('totalDias').textContent = `${dias.filter(d => d.Circula && !d.ForaVigencia).length} dia(s)`;
        $('limparExcecoes').disabled = excecoes.size === 0;
    }

    $('regra').addEventListener('change', e => {
        alterar();
        if (e.target.matches('.todos-feriados')) {
            if (e.target.value) raiz.querySelectorAll(`select.feriado[data-grupo="${e.target.dataset.grupo}"]`).forEach(s => { s.value = e.target.value; });
            e.target.value = '';
        }
        if (e.target.id !== 'descricao') agendar();
    });
    $('limparExcecoes').addEventListener('click', () => { excecoes.clear(); alterar(); prever(); });

    // ---- Horários ----
    const MAX = 200;
    const data = d => d.split('-').reverse().join('/');
    // Parte do calendário em que o horário vale, quando as horas mudaram a meio.
    const partes = id => (opcoes.partes ?? []).filter(p => p.HorarioId === id).map(p => ` (${data(p.De)} a ${data(p.Ate)})`).join('');
    const texto = c => `${c.ViagemId} ${c.Operador} ${c.Linha} ${c.Horario} ${c.Horas} ${c.Ano ?? ''}`.toLowerCase();
    const todas = opcoes.horarios.map(c => ({ ...c, texto: texto(c) }));
    const filtradas = () => {
        const termos = $('pesquisa').value.toLowerCase().split(/\s+/).filter(Boolean);
        return todas.filter(c => ($('outras').checked || c.Servico || escolhidos.has(c.Id)) && termos.every(t => c.texto.includes(t)));
    };

    function listar() {
        const lista = filtradas();
        const linhas = lista.slice(0, MAX).map(c => {
            const tr = document.createElement('tr');
            const cb = Object.assign(document.createElement('input'), { type: 'checkbox', className: 'form-check-input', checked: escolhidos.has(c.Id), ariaLabel: `Circulação ${c.ViagemId}, horário ${c.Horario}` });
            cb.addEventListener('change', () => { if (cb.checked) escolhidos.add(c.Id); else escolhidos.delete(c.Id); alterar(); contar(lista); agendar(); });
            const td = document.createElement('td');
            td.append(cb);
            tr.append(td, ...[c.ViagemId, c.Operador, c.Linha, c.Horario, c.Horas + partes(c.Id) + (c.Vigencia ? ` · vigência ${c.Vigencia}` : ''), c.Ano ?? '–'].map(t => { const x = document.createElement('td'); x.textContent = t; return x; }));
            return tr;
        });
        if (lista.length > MAX || lista.length === 0) {
            const tr = document.createElement('tr');
            const td = Object.assign(document.createElement('td'), { colSpan: 7, className: 'text-muted' });
            td.textContent = lista.length ? `Mostradas ${MAX} de ${lista.length}: use a pesquisa para ver as outras.` : 'Sem horários.';
            tr.append(td);
            linhas.push(tr);
        }
        $('horarios').replaceChildren(...linhas);
        contar(lista);
    }

    function contar(lista) {
        const n = lista.filter(c => escolhidos.has(c.Id)).length;
        $('totalHorarios').textContent = escolhidos.size;
        $('todosHorarios').checked = n > 0 && n === lista.length;
        $('todosHorarios').indeterminate = n > 0 && n < lista.length;
    }

    $('pesquisa').addEventListener('input', listar);
    $('outras').addEventListener('change', listar);
    $('todosHorarios').addEventListener('change', e => {
        filtradas().forEach(c => { if (e.target.checked) escolhidos.add(c.Id); else escolhidos.delete(c.Id); });
        alterar();
        listar();
        agendar();
    });

    // ---- Guardar ----
    $('guardar').addEventListener('click', async () => {
        const p = pedido();
        if (!p.Descricao.trim()) { erro('Indique a descrição do calendário.'); $('descricao').focus(); return; }
        if (!p.Horarios.length) { erro('Escolha pelo menos um horário.'); return; }
        if (!await appTic.confirmar(`Substituir os dias de ${p.Horarios.length} horário(s) neste período pelos deste calendário?`)) return;
        $('guardar').disabled = true;
        try {
            await appTic.postJson(opcoes.urlGuardar, p);
            delete raiz.dataset.alterado;
            location.reload();
        } catch (e) {
            erro(e.message);
            raiz.scrollIntoView({ behavior: 'smooth', block: 'start' });
            $('guardar').disabled = false;
        }
    });
    $('cancelar').addEventListener('click', async () => {
        if (!raiz.dataset.alterado || await confirmarPerder('Perder as alterações deste calendário?')) raiz.remove();
    });
    window.addEventListener('beforeunload', e => { if (raiz.isConnected && raiz.dataset.alterado) e.preventDefault(); });

    listar();
    prever();
};
